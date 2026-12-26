using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Tools;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;
using SocialWorker.Mcp.Services;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Agent.Tools;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Search;

namespace SocialWorker.VideoApi.Tests;

public class VideoAgentToolsAndMcpTests
{
    [Fact]
    public async Task AllSevenTools_WorkViaMcpServerAndAgentExecutor()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, options);
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var validator = new VideoEdlValidator();

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "MCP Edit Episode");
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(30.0, 1920, 1080, 30.0, "audio.wav", "proxy.mp4", "[]", "[]");
        var baseline = edlBuilder.BuildBaseline(project, 30.0, [], null);
        project.ApplyTranscriptAndInitialEdl("transcript.json", "en", JsonSerializer.Serialize(baseline), 1);
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var fakeAssetService = new FakeVisualAssetService(testDb.Db, signedUrls);
        var fakeSearchEngine = new FakeSearchEngine();
        var fakeProjectService = new FakeVideoProjectService(testDb.Db);
        var tools = new IAgentTool[]
        {
            new GetVideoStateTool(testDb.Db, packageBuilder, edlBuilder, signedUrls),
            new UpdateVideoEdlTool(testDb.Db, validator),
            new AskUserQuestionsTool(testDb.Db),
            new GenerateVideoChartTool(fakeAssetService),
            new GenerateVideoDiagramTool(fakeAssetService),
            new GenerateVideoImageTool(fakeAssetService),
            new ListVideoTemplatesTool(fakeAssetService),
            new RenderVideoTemplateTool(fakeAssetService),
            new ProposeRenderTool(testDb.Db, validator),
            new VideoWebSearchTool(fakeSearchEngine),
            new SearchVideoImagesTool(fakeSearchEngine),
            new ImportVideoImageFromUrlTool(fakeAssetService),
            new RenderVideoCodeBlockTool(fakeAssetService),
            new ViewVideoAssetTool(fakeAssetService),
            new DeleteVideoAssetTool(fakeAssetService),
            new ListVideoRevisionsTool(testDb.Db),
            new RestoreVideoRevisionTool(fakeProjectService),
            new ConfigureCaptionsTool(testDb.Db, validator),
            new ManageTextOverlaysTool(testDb.Db, validator),
            new RenderVideoLinkCardTool(fakeAssetService)
        };

        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var mcpAdapter = new AgentToolMcpAdapter(tools, executor);
        var mcpServer = new McpServer(mcpAdapter, options: new McpServerOptions
        {
            ServerName = "SocialWorker.VideoStudio",
            ServerVersion = "1.0.0"
        });

        var listRes = await mcpServer.HandleRequestAsync(new McpRequest("2.0", 1, "tools/list", null), userId, CancellationToken.None);
        Assert.NotNull(listRes);
        var listJson = JsonSerializer.Serialize(listRes!.Result);
        var expectedTools = new[]
        {
            "get_video_state",
            "update_video_edl",
            "ask_user_questions",
            "generate_video_chart",
            "generate_video_diagram",
            "generate_video_image",
            "list_video_templates",
            "render_video_template",
            "propose_render",
            "web_search",
            "search_video_images",
            "import_video_image_from_url",
            "render_video_code_block",
            "view_video_asset",
            "delete_video_asset",
            "list_video_revisions",
            "restore_video_revision",
            "configure_captions",
            "manage_text_overlays",
            "render_link_preview_card"
        };
        foreach (var toolName in expectedTools)
        {
            Assert.Contains(toolName, listJson);
        }

        var stateCall = await CallMcpToolAsync(mcpServer, userId, "get_video_state", new { projectId = project.Id });
        Assert.False(stateCall.IsError);
        Assert.Contains("MCP Edit Episode", stateCall.Content[0].Text);

        var chartCall = await CallMcpToolAsync(mcpServer, userId, "generate_video_chart", new { projectId = project.Id, title = "Growth", type = "line", labels = new[] { "A" }, datasets = new[] { new { label = "x", data = new[] { 1.0 } } } });
        Assert.False(chartCall.IsError);
        var chartDoc = JsonDocument.Parse(chartCall.Content[0].Text!);
        var chartAssetId = chartDoc.RootElement.GetProperty("assetId").GetGuid();
        Assert.True(chartDoc.RootElement.TryGetProperty("renderedSizes", out _));
        Assert.True(chartDoc.RootElement.TryGetProperty("recommendedLayouts", out _));

        var diagramCall = await CallMcpToolAsync(mcpServer, userId, "generate_video_diagram", new { projectId = project.Id, code = "graph TD;A-->B", title = "Flow" });
        Assert.False(diagramCall.IsError);
        var diagramDoc = JsonDocument.Parse(diagramCall.Content[0].Text!);
        Assert.True(diagramDoc.RootElement.TryGetProperty("renderedSizes", out _));
        Assert.True(diagramDoc.RootElement.TryGetProperty("recommendedLayouts", out _));

        var imageCall = await CallMcpToolAsync(mcpServer, userId, "generate_video_image", new { projectId = project.Id, prompt = "Studio background", title = "BG" });
        Assert.False(imageCall.IsError);

        var templatesCall = await CallMcpToolAsync(mcpServer, userId, "list_video_templates", new { projectId = project.Id });
        Assert.False(templatesCall.IsError);
        Assert.Contains("Quote Card", templatesCall.Content[0].Text);

        var renderTemplateCall = await CallMcpToolAsync(mcpServer, userId, "render_video_template", new
        {
            projectId = project.Id,
            templateId = "Quote Card",
            slots = new Dictionary<string, string> { ["quote_text"] = "Test quote" }
        });
        Assert.False(renderTemplateCall.IsError);
        var templateDoc = JsonDocument.Parse(renderTemplateCall.Content[0].Text!);
        Assert.True(templateDoc.RootElement.TryGetProperty("assetId", out _));
        Assert.True(templateDoc.RootElement.TryGetProperty("renderedSizes", out _));
        Assert.True(templateDoc.RootElement.TryGetProperty("recommendedLayouts", out _));
        Assert.Equal("TemplateCard", templateDoc.RootElement.GetProperty("kind").GetString());

        var askCall = await CallMcpToolAsync(mcpServer, userId, "ask_user_questions", new
        {
            projectId = project.Id,
            contextSummary = "Pick pacing",
            questions = new[]
            {
                new { id = "q1", prompt = "Keep intro?", multiSelect = false, allowFreeText = true }
            }
        });
        Assert.False(askCall.IsError);

        var edlCall = await CallMcpToolAsync(mcpServer, userId, "update_video_edl", new
        {
            projectId = project.Id,
            summary = "Add chart overlay",
            edl = new
            {
                schemaVersion = 1,
                aspectRatio = "16:9",
                framingMode = "crop",
                segments = new[]
                {
                    new { id = "seg_01", sourceStart = 0.0, sourceEnd = 12.0, label = "Main", reason = "Kept" }
                },
                overlays = new[]
                {
                    new { id = "ov_01", mediaAssetId = chartAssetId, timelineStart = 2.0, timelineEnd = 6.0, layout = "fullscreen", transition = "fade", transitionDurationMs = 300 }
                }
            }
        });
        Assert.False(edlCall.IsError);

        var proposeCall = await CallMcpToolAsync(mcpServer, userId, "propose_render", new { projectId = project.Id });
        Assert.False(proposeCall.IsError);
        Assert.Contains("\"requiresUserConfirmation\":true", proposeCall.Content[0].Text, StringComparison.OrdinalIgnoreCase);

        var webSearchCall = await CallMcpToolAsync(mcpServer, userId, "web_search", new { query = "dotnet 10 release notes" });
        Assert.False(webSearchCall.IsError);
        Assert.Contains("https://example.com/article", webSearchCall.Content[0].Text);

        var imageSearchCall = await CallMcpToolAsync(mcpServer, userId, "search_video_images", new { query = "server rack" });
        Assert.False(imageSearchCall.IsError);
        Assert.Contains("https://example.com/photo.png", imageSearchCall.Content[0].Text);

        var importCall = await CallMcpToolAsync(mcpServer, userId, "import_video_image_from_url", new { projectId = project.Id, url = "https://example.com/photo.png", title = "Photo" });
        Assert.False(importCall.IsError);
        var importDoc = JsonDocument.Parse(importCall.Content[0].Text!);
        Assert.Equal("UploadedImage", importDoc.RootElement.GetProperty("kind").GetString());
        var importedAssetId = importDoc.RootElement.GetProperty("assetId").GetGuid();

        var codeCall = await CallMcpToolAsync(mcpServer, userId, "render_video_code_block", new { projectId = project.Id, code = "Console.WriteLine(42);", language = "csharp", title = "Program.cs" });
        Assert.False(codeCall.IsError);
        var codeDoc = JsonDocument.Parse(codeCall.Content[0].Text!);
        Assert.Equal("CodeBlock", codeDoc.RootElement.GetProperty("kind").GetString());

        var viewCall = await CallMcpToolAsync(mcpServer, userId, "view_video_asset", new { projectId = project.Id, assetId = importedAssetId });
        Assert.False(viewCall.IsError);
        Assert.Equal(2, viewCall.Content.Count);
        Assert.Equal("text", viewCall.Content[0].Type);
        Assert.Equal("image", viewCall.Content[1].Type);
        Assert.Equal("image/png", viewCall.Content[1].MimeType);
        Assert.False(string.IsNullOrWhiteSpace(viewCall.Content[1].Data));

        var deleteCall = await CallMcpToolAsync(mcpServer, userId, "delete_video_asset", new { projectId = project.Id, assetId = importedAssetId });
        Assert.False(deleteCall.IsError);
        Assert.Contains("\"deleted\":true", deleteCall.Content[0].Text);

        var revisionsCall = await CallMcpToolAsync(mcpServer, userId, "list_video_revisions", new { projectId = project.Id });
        Assert.False(revisionsCall.IsError);
        var revDoc = JsonDocument.Parse(revisionsCall.Content[0].Text!);
        var firstRevisionNumber = revDoc.RootElement.GetProperty("revisions")[0].GetProperty("revisionNumber").GetInt32();

        var restoreCall = await CallMcpToolAsync(mcpServer, userId, "restore_video_revision", new { projectId = project.Id, revisionNumber = firstRevisionNumber });
        Assert.False(restoreCall.IsError);
        Assert.Contains($"\"restoredFromRevision\":{firstRevisionNumber}", restoreCall.Content[0].Text);

        var capCall = await CallMcpToolAsync(mcpServer, userId, "configure_captions", new
        {
            projectId = project.Id,
            enabled = true,
            style = "word_highlight",
            maxWordsPerCue = 3,
            cueOverrides = new[] { new { index = 0, text = "Updated opener", hidden = false } }
        });
        Assert.False(capCall.IsError);
        Assert.Contains("\"enabled\":true", capCall.Content[0].Text);
        Assert.Contains("Updated opener", capCall.Content[0].Text);

        var textAddCall = await CallMcpToolAsync(mcpServer, userId, "manage_text_overlays", new
        {
            projectId = project.Id,
            action = "add",
            overlay = new
            {
                text = "Benchmarks 2026",
                subtitle = "1080p Render",
                timelineStart = 1.0,
                timelineEnd = 4.0,
                preset = "callout",
                position = "top"
            }
        });
        Assert.False(textAddCall.IsError);
        Assert.Contains("txt_01", textAddCall.Content[0].Text);
        Assert.Contains("Benchmarks 2026", textAddCall.Content[0].Text);

        var partialEdlCall = await CallMcpToolAsync(mcpServer, userId, "update_video_edl", new
        {
            projectId = project.Id,
            summary = "Trimmed without resending captions",
            edl = new
            {
                schemaVersion = 1,
                aspectRatio = "16:9",
                framingMode = "crop",
                segments = new[] { new { id = "seg_01", sourceStart = 0.0, sourceEnd = 10.0 } },
                overlays = Array.Empty<object>()
            }
        });
        Assert.False(partialEdlCall.IsError);
        Assert.Contains("\"textOverlayCount\":1", partialEdlCall.Content[0].Text);
        Assert.Contains("\"captionsEnabled\":true", partialEdlCall.Content[0].Text);

        var linkCardCall = await CallMcpToolAsync(mcpServer, userId, "render_link_preview_card", new
        {
            projectId = project.Id,
            url = "https://arstechnica.com/news/ai-chips",
            layout = "compact",
            theme = "dark",
            headline = "AI Chips Benchmark 2026",
            badge = "NEWS"
        });
        Assert.False(linkCardCall.IsError);
        Assert.Contains("AI Chips Benchmark 2026", linkCardCall.Content[0].Text);
    }

    [Fact]
    public async Task VersionTools_AndVisualAssetVersionContext_WorkViaMcpAndAgentExecutor()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var queue = new FakeBackgroundTaskQueue();
        var options = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, options);
        var edlValidator = new VideoEdlValidator();
        var edlBuilder = new VideoBaselineEdlBuilder(options);
        var edlDeriver = new VideoVersionEdlDeriver();
        var packageBuilder = new VideoPackageBuilder(options, NullLogger<VideoPackageBuilder>.Instance);
        var versionService = new VideoVersionService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            edlDeriver,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoVersionService>.Instance);
        var projectService = new VideoProjectService(
            testDb.Db,
            edlValidator,
            edlBuilder,
            packageBuilder,
            signedUrls,
            queue,
            options,
            NullLogger<VideoProjectService>.Instance,
            captionBuilder: null,
            versionService: versionService);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Version Tools Demo", aspectRatio: VideoAspectRatio.Landscape16x9);
        var initialEdlJson = JsonSerializer.Serialize(new VideoEdl
        {
            AspectRatio = "16:9",
            FramingMode = "crop",
            TargetDurationSeconds = 120,
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 20, Label = "Intro" }]
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        project.MarkRawUploaded($"projects/{project.Id:D}/raw.mp4");
        project.ApplyAnalysisResults(20.0, 1920, 1080, 30.0, $"projects/{project.Id:D}/audio.wav", $"projects/{project.Id:D}/proxy.mp4", "[]", "[]");
        project.ApplyTranscriptAndInitialEdl($"projects/{project.Id:D}/transcript.json", "en", initialEdlJson, 1);

        var primary = VideoProjectVersion.CreatePrimaryFromProject(project);
        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoProjectVersions.Add(primary);
        testDb.Db.VideoEdlRevisions.Add(VideoEdlRevision.Create(project.Id, 1, VideoEdlRevisionAuthor.Baseline, "Baseline", initialEdlJson, 20.0, primary.Id));
        await testDb.Db.SaveChangesAsync();

        var fakeAssetService = new FakeVisualAssetService(testDb.Db, signedUrls);
        var tools = new IAgentTool[]
        {
            new GetVideoStateTool(testDb.Db, packageBuilder, edlBuilder, signedUrls),
            new ListVideoVersionsTool(versionService),
            new CreateVideoVersionTool(versionService),
            new UpdateVideoVersionTool(versionService),
            new UpdateVideoMetadataTool(testDb.Db, projectService, versionService),
            new DeleteVideoVersionTool(versionService),
            new GenerateVideoChartTool(fakeAssetService)
        };

        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var mcpServer = new McpServer(new AgentToolMcpAdapter(tools, executor), logger: NullLogger<McpServer>.Instance);

        var createCall = await CallMcpToolAsync(mcpServer, userId, "create_video_version", new
        {
            projectId = project.Id,
            title = "Vertical Teaser",
            kind = "Short",
            aspectRatio = "9:16",
            segmentIds = new[] { "seg_01" },
            initialAssistantNote = "Pitched 9:16 teaser hook with word-highlight captions."
        });
        Assert.False(createCall.IsError);
        var createdDoc = JsonDocument.Parse(createCall.Content[0].Text!);
        var shortId = (createdDoc.RootElement.TryGetProperty("id", out var idProp)
            ? idProp
            : createdDoc.RootElement.GetProperty("Id")).GetGuid();

        var shortEntity = await testDb.Db.VideoProjectVersions.FindAsync(shortId);
        Assert.NotNull(shortEntity);
        Assert.Contains("Pitched 9:16 teaser hook", shortEntity!.AgentMessagesJson);

        var listCall = await CallMcpToolAsync(mcpServer, userId, "list_video_versions", new { projectId = project.Id });
        Assert.False(listCall.IsError);
        var listDoc = JsonDocument.Parse(listCall.Content[0].Text!);
        Assert.Equal(2, listDoc.RootElement.GetProperty("versions").GetArrayLength());

        var stateCall = await CallMcpToolAsync(mcpServer, userId, "get_video_state", new { projectId = project.Id, versionId = shortId });
        Assert.False(stateCall.IsError);
        var stateDoc = JsonDocument.Parse(stateCall.Content[0].Text!);
        Assert.Equal(shortId, stateDoc.RootElement.GetProperty("activeVersionId").GetGuid());
        Assert.Equal(2, stateDoc.RootElement.GetProperty("versions").GetArrayLength());

        var updateCall = await CallMcpToolAsync(mcpServer, userId, "update_video_version", new
        {
            projectId = project.Id,
            versionId = shortId,
            title = "Vertical Teaser v2",
            description = "Punchy short description",
            tags = new[] { "shorts", "teaser" }
        });
        Assert.False(updateCall.IsError);
        Assert.Contains("Vertical Teaser v2", updateCall.Content[0].Text);
        Assert.Contains("Punchy short description", updateCall.Content[0].Text);

        var updateMetadataShortCall = await CallMcpToolAsync(mcpServer, userId, "update_video_metadata", new
        {
            projectId = project.Id,
            versionId = shortId,
            title = "Vertical Teaser v3",
            description = "Updated short metadata description"
        });
        Assert.False(updateMetadataShortCall.IsError);
        Assert.Contains("Vertical Teaser v3", updateMetadataShortCall.Content[0].Text);
        Assert.Contains("Updated short metadata description", updateMetadataShortCall.Content[0].Text);

        var updateMetadataMainCall = await CallMcpToolAsync(mcpServer, userId, "update_video_metadata", new
        {
            projectId = project.Id,
            title = "Updated Main Project Title",
            description = "Updated main episode description"
        });
        Assert.False(updateMetadataMainCall.IsError);
        Assert.Contains("Updated Main Project Title", updateMetadataMainCall.Content[0].Text);
        Assert.Contains("Updated main episode description", updateMetadataMainCall.Content[0].Text);

        var mainStateCall = await CallMcpToolAsync(mcpServer, userId, "get_video_state", new { projectId = project.Id });
        Assert.False(mainStateCall.IsError);
        var mainStateDoc = JsonDocument.Parse(mainStateCall.Content[0].Text!);
        Assert.Equal("Updated Main Project Title", mainStateDoc.RootElement.GetProperty("title").GetString());
        Assert.Equal("Updated main episode description", mainStateDoc.RootElement.GetProperty("description").GetString());

        var chartCall = await CallMcpToolAsync(mcpServer, userId, "generate_video_chart", new
        {
            projectId = project.Id,
            versionId = shortId,
            type = "bar",
            title = "Short Chart",
            labels = new[] { "A", "B" },
            datasets = new[] { new { label = "Latency", data = new[] { 10, 20 } } }
        });
        Assert.False(chartCall.IsError);
        Assert.Equal(shortId, fakeAssetService.LastChartVersionId);

        var deleteCall = await CallMcpToolAsync(mcpServer, userId, "delete_video_version", new
        {
            projectId = project.Id,
            versionId = shortId
        });
        Assert.False(deleteCall.IsError);
        Assert.Contains("\"deleted\":true", deleteCall.Content[0].Text);

        var listAfterCall = await CallMcpToolAsync(mcpServer, userId, "list_video_versions", new { projectId = project.Id });
        var listAfterDoc = JsonDocument.Parse(listAfterCall.Content[0].Text!);
        Assert.Single(listAfterDoc.RootElement.GetProperty("versions").EnumerateArray());
    }

    private static async Task<McpToolCallResult> CallMcpToolAsync(McpServer server, Guid userId, string toolName, object arguments)
    {
        var paramsElement = JsonSerializer.SerializeToElement(new { name = toolName, arguments });
        var resp = await server.HandleRequestAsync(new McpRequest("2.0", 2, "tools/call", paramsElement), userId, CancellationToken.None);
        Assert.Null(resp!.Error);
        return JsonSerializer.Deserialize<McpToolCallResult>(JsonSerializer.Serialize(resp.Result))!;
    }

    private sealed class FakeVisualAssetService(SocialWorker.VideoApi.Data.VideoStudioDbContext db, ISignedMediaUrlService urls) : IVideoVisualAssetService
    {
        public Guid? LastChartVersionId { get; private set; }

        public IReadOnlyList<DatasourceDescriptor> ListChartDatasources() => [];

        public Task<VisualAssetOperationResult> GenerateChartAsync(Guid userId, Guid projectId, GenerateVideoChartRequest request, CancellationToken ct = default)
        {
            LastChartVersionId = request.VersionId;
            return CreateAsync(projectId, VideoVisualAssetKind.Chart, request.Title ?? "Chart", ct);
        }

        public Task<VisualAssetOperationResult> GenerateDiagramAsync(Guid userId, Guid projectId, GenerateVideoDiagramRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.Diagram, request.Title ?? "Diagram", ct);

        public Task<VisualAssetOperationResult> GenerateImageAsync(Guid userId, Guid projectId, GenerateVideoImageRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.GeneratedImage, request.Title ?? "Image", ct);

        public Task<IReadOnlyList<VideoTemplateSummaryDto>> ListTemplatesAsync(Guid userId, string? search = null, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VideoTemplateSummaryDto>>(
            [
                new VideoTemplateSummaryDto(
                    Guid.NewGuid(),
                    "Quote Card",
                    "Quote card template",
                    1080,
                    1080,
                    [new VideoTemplateSlotDto("quote_text", "text", true, "Quote text")])
            ]);

        public Task<VisualAssetOperationResult> RenderTemplateAsync(Guid userId, Guid projectId, RenderVideoTemplateRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.TemplateCard, request.Title ?? "Quote Card", ct);

        public Task<VisualAssetOperationResult> ImportImageFromUrlAsync(Guid userId, Guid projectId, ImportVideoImageRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.UploadedImage, request.Title ?? "Imported Image", ct);

        public Task<VisualAssetOperationResult> UploadImageAsync(Guid userId, Guid projectId, UploadVideoImageCommand command, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.UploadedImage, command.Title ?? "Uploaded Image", ct);

        public Task<VisualAssetOperationResult> RenderCodeBlockAsync(Guid userId, Guid projectId, RenderVideoCodeBlockRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.CodeBlock, request.Title ?? "Code Snippet", ct);

        public Task<VideoOperationResult<LinkMetadataPreviewDto>> PreviewLinkMetadataAsync(string url, CancellationToken ct = default)
            => Task.FromResult(VideoOperationResult<LinkMetadataPreviewDto>.Ok(new LinkMetadataPreviewDto(
                url, "example.com", "Example", "Example Headline", "Summary", null, null, true, null)));

        public Task<VisualAssetOperationResult> RenderLinkCardAsync(Guid userId, Guid projectId, RenderVideoLinkCardRequest request, CancellationToken ct = default)
            => CreateAsync(projectId, VideoVisualAssetKind.LinkCard, request.Title ?? request.Headline ?? "Link Card", ct);

        public async Task<VideoOperationResult<VideoAssetInspectionResult>> InspectAssetAsync(Guid userId, Guid projectId, Guid assetId, int maxDimension = 512, CancellationToken ct = default)
        {
            var asset = await db.VideoVisualAssets.FindAsync([assetId], ct);
            if (asset is null)
            {
                return VideoOperationResult<VideoAssetInspectionResult>.NotFound("Not found");
            }

            var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(asset.Width, asset.Height, asset.Kind, VideoAspectRatio.Landscape16x9);
            return VideoOperationResult<VideoAssetInspectionResult>.Ok(new VideoAssetInspectionResult(
                asset.Id,
                asset.Title,
                asset.Kind,
                asset.Width,
                asset.Height,
                "image/png",
                Convert.ToBase64String([137, 80, 78, 71]),
                hint));
        }

        public async Task<VideoAssetDeleteResult> DeleteAssetAsync(Guid userId, Guid projectId, Guid assetId, CancellationToken ct = default)
        {
            var asset = await db.VideoVisualAssets.FindAsync([assetId], ct);
            if (asset is null)
            {
                return VideoAssetDeleteResult.NotFound("Not found");
            }

            db.VideoVisualAssets.Remove(asset);
            await db.SaveChangesAsync(ct);
            return VideoAssetDeleteResult.Ok();
        }

        private async Task<VisualAssetOperationResult> CreateAsync(Guid projectId, VideoVisualAssetKind kind, string title, CancellationToken ct)
        {
            var rel = $"projects/{projectId:D}/assets/{Guid.NewGuid():D}.png";
            var asset = VideoVisualAsset.Create(projectId, kind, title, rel, 1920, 1080);
            db.VideoVisualAssets.Add(asset);
            await db.SaveChangesAsync(ct);
            return VisualAssetOperationResult.Ok(new VideoVisualAssetDto(asset, urls), rel);
        }
    }

    private sealed class FakeSearchEngine : ISearchEngine
    {
        public Task<List<SearchResult>> SearchAsync(string query, CancellationToken ct)
            => Task.FromResult(new List<SearchResult>
            {
                new("Official Docs", "https://example.com/article", "Release details")
            });

        public Task<List<SearchResult>> SearchImagesAsync(string query, CancellationToken ct)
            => Task.FromResult(new List<SearchResult>
            {
                new("Server Rack Photo", "https://example.com/photo.png", "example.com")
            });
    }

    private sealed class FakeVideoProjectService(SocialWorker.VideoApi.Data.VideoStudioDbContext db) : IVideoProjectService
    {
        public Task<IReadOnlyList<VideoProjectSummaryDto>> ListAsync(Guid userId, VideoProjectStatus? status, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoProjectSummaryDto>> CreateAsync(Guid userId, CreateVideoProjectRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(Guid userId, Guid projectId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoProjectSummaryDto>> UpdateMetadataAsync(Guid userId, Guid projectId, UpdateVideoProjectRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<bool>> DeleteAsync(Guid userId, Guid projectId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(Guid userId, Guid projectId, UpdateEdlRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public async Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(Guid userId, Guid projectId, int revisionNumber, CancellationToken ct = default)
        {
            var target = db.VideoEdlRevisions.FirstOrDefault(r => r.ProjectId == projectId && r.RevisionNumber == revisionNumber);
            if (target is null)
            {
                return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Revision not found");
            }

            var nextRev = (db.VideoEdlRevisions.Where(r => r.ProjectId == projectId).Select(r => (int?)r.RevisionNumber).Max() ?? revisionNumber) + 1;
            var restored = VideoEdlRevision.Create(projectId, nextRev, VideoEdlRevisionAuthor.User, $"Restored from revision {revisionNumber}", target.EdlJson, target.EstimatedDurationSeconds);
            db.VideoEdlRevisions.Add(restored);
            await db.SaveChangesAsync(ct);
            return VideoOperationResult<VideoEdlRevisionDto>.Ok(new VideoEdlRevisionDto(restored, null));
        }

        public Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(Guid userId, Guid projectId, RebuildBaselineRequest? request = null, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoSourceClipDto>> RenameClipAsync(Guid userId, Guid projectId, Guid clipId, UpdateVideoClipRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<bool>> DeleteClipAsync(Guid userId, Guid projectId, Guid clipId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoSourceClipDto>> RetryClipIngestAsync(Guid userId, Guid projectId, Guid clipId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<RenderQueuedResponse>> TriggerRenderAsync(Guid userId, Guid projectId, TriggerRenderRequest request, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<InternalRenderedProjectItemDto>> ListRenderedInternalAsync(Guid? userId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(Guid projectId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(Guid projectId, CancellationToken ct = default)
            => throw new NotImplementedException();

        public Task<(string FullPath, string ContentType)?> ResolveMediaFileAsync(Guid projectId, string kind, Guid? assetId, CancellationToken ct = default)
            => throw new NotImplementedException();
    }
}
