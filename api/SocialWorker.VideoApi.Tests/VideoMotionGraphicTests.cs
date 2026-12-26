using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Tools;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;
using SocialWorker.Mcp.Services;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Agent.Tools;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.CodeImages;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;
using SocialWorker.VisualClients.MotionEngine;
using SocialWorker.VisualClients.OpenRouter;

namespace SocialWorker.VideoApi.Tests;

public class VideoMotionGraphicTests
{
    private static readonly byte[] MinimalPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x07, 0x80, 0x00, 0x00, 0x04, 0x38,
        0x08, 0x02, 0x00, 0x00, 0x00
    ];

    private static readonly byte[] MinimalWebm = [0x1A, 0x45, 0xDF, 0xA3, 0x01, 0x02, 0x03, 0x04];

    private static (SignedMediaUrlService SignedUrls, IOptions<VideoStudioOptions> StudioOptions) BuildOptions(TempVideoWorkspace workspace)
    {
        var studioOptions = Options.Create(new VideoStudioOptions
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
        return (new SignedMediaUrlService(config, studioOptions), studioOptions);
    }

    private static VideoVisualAssetService BuildAssetService(
        SqliteTestDb testDb,
        IOptions<VideoStudioOptions> studioOptions,
        SignedMediaUrlService signedUrls,
        FakeImageEngineClient imageEngine,
        IMotionEngineClient motionEngine)
    {
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            Options.Create(new LlmOptions()),
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        return new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            new FakeChartDatasourceOrchestrator(),
            new FakeImageGenerationClient(),
            signedUrls,
            credentialsResolver,
            new FakeHttpClientFactory(),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance,
            motionEngineClient: motionEngine);
    }

    [Fact]
    public async Task GenerateInspectResolveAndDeleteMotionGraphic_ManagesWebmAndPoster()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (signedUrls, studioOptions) = BuildOptions(workspace);
        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var motionEngine = new FakeMotionEngineClient(workspace.VideosRoot);
        var service = BuildAssetService(testDb, studioOptions, signedUrls, imageEngine, motionEngine);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Motion Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var props = new Dictionary<string, JsonElement>
        {
            ["title"] = JsonDocument.Parse("\"Jane Doe\"").RootElement.Clone(),
            ["subtitle"] = JsonDocument.Parse("\"Staff Engineer\"").RootElement.Clone()
        };

        var result = await service.GenerateMotionGraphicAsync(
            userId,
            project.Id,
            new RenderVideoMotionGraphicRequest(
                PresetId: "lower_third",
                Props: props,
                Title: "Speaker Intro",
                DurationSeconds: 3.5,
                Theme: "dark",
                AccentColor: "#38bdf8"));

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Asset);
        Assert.Equal(VideoVisualAssetKind.MotionGraphic, result.Asset!.Kind);
        Assert.Equal("video/webm", result.Asset.MimeType);
        Assert.Equal(3.5, result.Asset.DurationSeconds);
        Assert.NotNull(result.Asset.PosterSignedUrl);
        Assert.Contains("/poster", result.Asset.PosterSignedUrl);
        Assert.Equal("lower_third", motionEngine.LastRequest?.PresetId);

        var entity = await testDb.Db.VideoVisualAssets.FindAsync(result.Asset.Id);
        Assert.NotNull(entity);
        Assert.NotNull(entity!.PosterFilePath);

        var fullWebmPath = Path.Combine(workspace.VideosRoot, entity.FilePath);
        var fullPosterPath = Path.Combine(workspace.VideosRoot, entity.PosterFilePath!);
        Assert.True(File.Exists(fullWebmPath));
        Assert.True(File.Exists(fullPosterPath));

        var inspection = await service.InspectAssetAsync(userId, project.Id, entity.Id, 512);
        Assert.True(inspection.IsSuccess);
        Assert.Equal(MinimalPng.Length, imageEngine.LastInspectedLength);
        Assert.Equal("image/png", inspection.Value!.MimeType);

        var projectService = new VideoProjectService(
            testDb.Db,
            new VideoEdlValidator(),
            new VideoBaselineEdlBuilder(studioOptions),
            new VideoPackageBuilder(studioOptions, NullLogger<VideoPackageBuilder>.Instance),
            signedUrls,
            new FakeBackgroundTaskQueue(),
            studioOptions,
            NullLogger<VideoProjectService>.Instance);

        var webmFile = await projectService.ResolveMediaFileAsync(project.Id, "asset", entity.Id);
        Assert.NotNull(webmFile);
        Assert.Equal("video/webm", webmFile!.Value.ContentType);

        var posterFile = await projectService.ResolveMediaFileAsync(project.Id, "asset-poster", entity.Id);
        Assert.NotNull(posterFile);
        Assert.Equal("image/png", posterFile!.Value.ContentType);

        var deleted = await service.DeleteAssetAsync(userId, project.Id, entity.Id);
        Assert.True(deleted.IsSuccess);
        Assert.False(File.Exists(fullWebmPath));
        Assert.False(File.Exists(fullPosterPath));
    }

    [Fact]
    public async Task MotionTools_WorkViaAgentExecutorAndMcpServer()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var (signedUrls, studioOptions) = BuildOptions(workspace);
        var service = BuildAssetService(
            testDb,
            studioOptions,
            signedUrls,
            new FakeImageEngineClient(MinimalPng),
            new FakeMotionEngineClient(workspace.VideosRoot));

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Motion MCP Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var tools = new IAgentTool[]
        {
            new ListMotionPresetsTool(service),
            new GenerateMotionGraphicTool(service)
        };
        var executor = new AgentToolExecutor(tools, NullLogger<AgentToolExecutor>.Instance);
        var mcpServer = new McpServer(
            new AgentToolMcpAdapter(tools, executor),
            options: new McpServerOptions { ServerName = "SocialWorker.VideoStudio", ServerVersion = "1.0.0" });

        var listRes = await mcpServer.HandleRequestAsync(new McpRequest("2.0", 1, "tools/list", null), userId, CancellationToken.None);
        var listJson = JsonSerializer.Serialize(listRes!.Result);
        Assert.Contains("list_motion_presets", listJson);
        Assert.Contains("generate_motion_graphic", listJson);

        var listPresetsRes = await executor.ExecuteAsync(
            "list_motion_presets",
            JsonSerializer.Serialize(new { projectId = project.Id }),
            new AgentToolContext(userId, CancellationToken: CancellationToken.None));
        var listPresetsJson = JsonSerializer.Serialize(listPresetsRes.Result);
        Assert.Contains("lower_third", listPresetsJson);
        Assert.DoesNotContain("\"error\"", listPresetsJson);

        var renderRes = await executor.ExecuteAsync(
            "generate_motion_graphic",
            JsonSerializer.Serialize(new
            {
                projectId = project.Id,
                presetId = "lower_third",
                title = "MCP Lower Third",
                durationSeconds = 4.0,
                props = new { title = "Hello", subtitle = "World" }
            }),
            new AgentToolContext(userId, CancellationToken: CancellationToken.None));
        var renderJson = JsonSerializer.Serialize(renderRes.Result);
        Assert.Contains("video/webm", renderJson);
        Assert.Contains("posterSignedUrl", renderJson);
    }

    [Fact]
    public void VideoOverlayLayoutGuide_RecommendsFullscreenTransparentForMotionGraphicWithoutWarning()
    {
        var landscape = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1920,
            1080,
            VideoVisualAssetKind.MotionGraphic,
            VideoAspectRatio.Landscape16x9);

        Assert.Equal("fullscreen_transparent", landscape.RecommendedLayouts[0]);
        Assert.Contains("lower_third", landscape.RecommendedLayouts);
        Assert.Null(landscape.VisibilityWarning);

        var portrait = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1080,
            1920,
            VideoVisualAssetKind.MotionGraphic,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal("fullscreen_transparent", portrait.RecommendedLayouts[0]);
        Assert.Null(portrait.VisibilityWarning);
    }

    private sealed class FakeMotionEngineClient(string videosRoot) : IMotionEngineClient
    {
        public RenderMotionPresetRequest? LastRequest { get; private set; }

        public Task<IReadOnlyList<MotionPresetDescriptor>> ListPresetsAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<MotionPresetDescriptor>>(
            [
                new MotionPresetDescriptor(
                    "lower_third",
                    "Lower Third",
                    "Animated speaker badge",
                    4.0,
                    "fullscreen_transparent",
                    [new MotionPresetFieldDescriptor("title", "Title", "text", true)])
            ]);

        public async Task<MotionRenderResult> RenderPresetAsync(RenderMotionPresetRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            var fullOutput = Path.Combine(videosRoot, request.OutputRelativePath);
            var fullPoster = Path.Combine(videosRoot, request.PosterRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullOutput)!);
            await File.WriteAllBytesAsync(fullOutput, MinimalWebm, ct);
            await File.WriteAllBytesAsync(fullPoster, MinimalPng, ct);

            var width = request.AspectRatio == "9:16" ? 1080 : 1920;
            var height = request.AspectRatio == "9:16" ? 1920 : 1080;
            return new MotionRenderResult(
                request.OutputRelativePath,
                request.PosterRelativePath,
                width,
                height,
                request.DurationSeconds,
                "video/webm");
        }
    }

    private sealed class FakeImageEngineClient(byte[] pngBytes) : IImageEngineClient
    {
        public long LastInspectedLength { get; private set; }

        public Task<ImageTransformResult> ResizeImageAsync(Stream stream, string mimeType, int maxDimension = 1200, CancellationToken ct = default)
        {
            LastInspectedLength = stream.Length;
            return Task.FromResult(new ImageTransformResult(pngBytes, 1920, 1080, "image/png"));
        }

        public Task<ImageTransformResult> FormatAspectRatioAsync(Stream stream, string mimeType, string targetRatio = "1:1", string fitMode = "blur_padding", CancellationToken ct = default)
            => Task.FromResult(new ImageTransformResult(pngBytes, 1920, 1080, "image/png"));

        public Task<byte[]> RenderTemplateAsync(string templateJson, IDictionary<string, string>? slots = null, IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public Task<byte[]> RenderChartAsync(ChartRenderRequest request, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public Task<byte[]> RenderDiagramAsync(DiagramRenderRequest request, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public Task<byte[]> RenderLinkCardAsync(LinkCardRenderRequest request, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public Task<bool> HealthCheckAsync(CancellationToken ct = default)
            => Task.FromResult(true);
    }

    private sealed class FakeChartDatasourceOrchestrator : IChartDatasourceOrchestrator
    {
        public IReadOnlyList<DatasourceDescriptor> ListDatasources() => [];

        public Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
            => Task.FromResult(DatasourceResolutionResult.Fail("Not used"));
    }

    private sealed class FakeImageGenerationClient : IImageGenerationClient
    {
        public Task<byte[]> GenerateImageAsync(string prompt, string? model = null, string? aspectRatio = "1:1", string? apiKey = null, CancellationToken ct = default)
            => Task.FromResult(MinimalPng);
    }

    private sealed class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler());

        private sealed class StubHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
