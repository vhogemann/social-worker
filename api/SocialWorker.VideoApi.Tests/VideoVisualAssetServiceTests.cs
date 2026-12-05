using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Infrastructure;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.CodeImages;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;
using SocialWorker.VisualClients.LinkPreviews.Services;
using SocialWorker.VisualClients.OpenRouter;

namespace SocialWorker.VideoApi.Tests;

public class VideoVisualAssetServiceTests
{
    private static readonly byte[] MinimalPng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x07, 0x80, 0x00, 0x00, 0x04, 0x38,
        0x08, 0x02, 0x00, 0x00, 0x00
    ];

    [Fact]
    public async Task GenerateChartDiagramAndImage_PersistsAssetsAndSignedUrls()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            OpenRouterApiKey = "or-test-key"
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);

        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var datasources = new FakeChartDatasourceOrchestrator();
        var imageGen = new FakeImageGenerationClient(MinimalPng);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var service = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            datasources,
            imageGen,
            signedUrls,
            credentialsResolver,
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Visuals Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var manualChart = await service.GenerateChartAsync(
            userId,
            project.Id,
            new GenerateVideoChartRequest(
                Type: "bar",
                Labels: ["Q1", "Q2"],
                Datasets: [new ChartDataset("Revenue", [10, 22])],
                Title: "Quarterly Revenue"));

        Assert.True(manualChart.IsSuccess);
        Assert.Equal(VideoVisualAssetKind.Chart, manualChart.Asset!.Kind);
        Assert.Equal(1920, manualChart.Asset.Width);
        Assert.Equal(1080, manualChart.Asset.Height);
        Assert.True(File.Exists(Path.Combine(workspace.VideosRoot, manualChart.FilePath!)));

        var dsChart = await service.GenerateChartAsync(
            userId,
            project.Id,
            new GenerateVideoChartRequest(
                Datasource: new ChartDatasourceSpec(Datasource: "stock_price", Ticker: "NVDA", Range: "1y")));

        Assert.True(dsChart.IsSuccess);
        Assert.Equal("NVDA 1Y", dsChart.Asset!.Title);

        var diagram = await service.GenerateDiagramAsync(
            userId,
            project.Id,
            new GenerateVideoDiagramRequest("flowchart LR\nA-->B", Title: "Architecture Flow"));

        Assert.True(diagram.IsSuccess);
        Assert.Equal(VideoVisualAssetKind.Diagram, diagram.Asset!.Kind);

        var image = await service.GenerateImageAsync(
            userId,
            project.Id,
            new GenerateVideoImageRequest("Futuristic studio desk", Title: "Studio B-roll"));

        Assert.True(image.IsSuccess);
        Assert.Equal(VideoVisualAssetKind.GeneratedImage, image.Asset!.Kind);
        Assert.Contains("/assets/", image.Asset.SignedUrl);
        Assert.Equal("or-test-key", imageGen.LastApiKey);
        Assert.Equal(4, testDb.Db.VideoVisualAssets.Count());
    }

    [Fact]
    public async Task GenerateImage_ResolvesOpenRouterKeyFromDatabaseWhenStaticKeysEmpty()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            OpenRouterApiKey = string.Empty
        });
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "https://192.168.0.216/api/v1",
            ApiKey = string.Empty,
            Model = "gemma"
        });

        testDb.Db.LlmProviders.Add(new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "sk-or-from-db",
            Model = "auto",
            IsDefault = true,
            IsActive = true
        });
        await testDb.Db.SaveChangesAsync();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);

        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var datasources = new FakeChartDatasourceOrchestrator();
        var imageGen = new FakeImageGenerationClient(MinimalPng);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var service = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            datasources,
            imageGen,
            signedUrls,
            credentialsResolver,
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "DB OpenRouter Key Test");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var image = await service.GenerateImageAsync(
            userId,
            project.Id,
            new GenerateVideoImageRequest("Minimalist tech studio"));

        Assert.True(image.IsSuccess);
        Assert.Equal("sk-or-from-db", imageGen.LastApiKey);
    }

    [Fact]
    public async Task ListAndRenderTemplate_SupportsSlotNormalizationVideoAssetsAndSharedMediaAssets()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();
        var uploadsRoot = Path.Combine(workspace.Root, "uploads");
        Directory.CreateDirectory(uploadsRoot);

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot,
            UploadsRootPath = uploadsRoot
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);

        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var datasources = new FakeChartDatasourceOrchestrator();
        var imageGen = new FakeImageGenerationClient(MinimalPng);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var service = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            datasources,
            imageGen,
            signedUrls,
            credentialsResolver,
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Template Cards Episode", aspectRatio: VideoAspectRatio.Portrait9x16);
        var brollAssetRel = $"projects/{project.Id:D}/assets/broll.png";
        var brollFullPath = Path.Combine(workspace.VideosRoot, brollAssetRel);
        Directory.CreateDirectory(Path.GetDirectoryName(brollFullPath)!);
        await File.WriteAllBytesAsync(brollFullPath, MinimalPng);
        var brollAsset = VideoVisualAsset.Create(
            project.Id,
            VideoVisualAssetKind.GeneratedImage,
            "Background Photo",
            brollAssetRel,
            1080,
            1920);

        var sharedMediaId = Guid.NewGuid();
        var sharedMediaRel = "2026/brand-logo.png";
        var sharedMediaFullPath = Path.Combine(uploadsRoot, sharedMediaRel);
        Directory.CreateDirectory(Path.GetDirectoryName(sharedMediaFullPath)!);
        await File.WriteAllBytesAsync(sharedMediaFullPath, MinimalPng);

        var templateId = Guid.NewGuid();
        var schemaJson = $$"""
            {
              "width": 1080,
              "height": 1080,
              "slots": [
                { "name": "quote_text", "type": "text", "required": true, "description": "Quote body" },
                { "name": "background_image", "type": "image", "required": false, "description": "BG" }
              ],
              "layers": [
                { "type": "image", "src": "/api/media/{{sharedMediaId:D}}" }
              ]
            }
            """;

        testDb.Db.VideoProjects.Add(project);
        testDb.Db.VideoVisualAssets.Add(brollAsset);
        testDb.Db.MediaAssets.Add(new SharedMediaAssetRecord
        {
            Id = sharedMediaId,
            FilePath = sharedMediaRel,
            MimeType = "image/png"
        });
        testDb.Db.Templates.Add(new SharedTemplateRecord
        {
            Id = templateId,
            UserId = userId,
            Name = "Quote Card",
            Description = "Editorial quote card",
            Width = 1080,
            Height = 1080,
            Schema = schemaJson,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });
        await testDb.Db.SaveChangesAsync();

        var listed = await service.ListTemplatesAsync(userId, "quote");
        Assert.Single(listed);
        Assert.Equal("Quote Card", listed[0].Name);
        Assert.Equal(2, listed[0].Slots.Count);
        Assert.Equal([], await service.ListTemplatesAsync(userId, "nonexistent"));

        var rendered = await service.RenderTemplateAsync(
            userId,
            project.Id,
            new RenderVideoTemplateRequest(
                TemplateId: "quote card",
                Slots: new Dictionary<string, string>
                {
                    ["quote"] = "Diesel prices drive food inflation",
                    ["bg"] = $"asset://{brollAsset.Id:D}"
                },
                Title: "Diesel Quote"));

        Assert.True(rendered.IsSuccess);
        Assert.NotNull(rendered.Asset);
        Assert.Equal(VideoVisualAssetKind.TemplateCard, rendered.Asset!.Kind);
        Assert.Equal(VideoAspectRatio.Portrait9x16, rendered.ProjectAspectRatio);
        Assert.Equal("Diesel prices drive food inflation", imageEngine.LastTemplateSlots["quote_text"]);
        Assert.Equal("background_image", imageEngine.LastTemplateSlots["background_image"]);
        Assert.Contains("background_image", imageEngine.LastTemplateImageKeys);
        Assert.Contains($"/api/media/{sharedMediaId:D}", imageEngine.LastTemplateImageKeys);
    }

    [Fact]
    public async Task ImportImageFromUrl_SucceedsOnPublicImageAndRejectsUnsafeOrNonImageUrls()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);

        var service = new VideoVisualAssetService(
            testDb.Db,
            new FakeImageEngineClient(MinimalPng),
            new FakeChartDatasourceOrchestrator(),
            new FakeImageGenerationClient(MinimalPng),
            signedUrls,
            new VideoLlmCredentialsResolver(testDb.Db, llmOptions, studioOptions, NullLogger<VideoLlmCredentialsResolver>.Instance),
            new FakeHttpClientFactory(req =>
            {
                if (req.RequestUri!.AbsoluteUri.Contains("not-image"))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("<html>hello</html>")
                        {
                            Headers = { ContentType = new MediaTypeHeaderValue("text/html") }
                        }
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(MinimalPng)
                    {
                        Headers = { ContentType = new MediaTypeHeaderValue("image/png") }
                    }
                };
            }),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "URL Import Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var imported = await service.ImportImageFromUrlAsync(
            userId,
            project.Id,
            new ImportVideoImageRequest("https://93.184.216.34/photo.png", Title: "Remote Photo"));

        Assert.True(imported.IsSuccess);
        Assert.NotNull(imported.Asset);
        Assert.Equal(VideoVisualAssetKind.UploadedImage, imported.Asset!.Kind);
        Assert.Contains("/api/videos/", imported.Asset.SignedUrl);
        Assert.Contains("sig=", imported.Asset.SignedUrl);
        Assert.True(File.Exists(Path.Combine(workspace.VideosRoot, imported.FilePath!)));

        var loopback = await service.ImportImageFromUrlAsync(
            userId,
            project.Id,
            new ImportVideoImageRequest("http://127.0.0.1/secret.png"));
        Assert.False(loopback.IsSuccess);

        var localhost = await service.ImportImageFromUrlAsync(
            userId,
            project.Id,
            new ImportVideoImageRequest("http://localhost:8080/secret.png"));
        Assert.False(localhost.IsSuccess);

        var privateNet = await service.ImportImageFromUrlAsync(
            userId,
            project.Id,
            new ImportVideoImageRequest("http://10.0.0.1/internal.png"));
        Assert.False(privateNet.IsSuccess);

        var nonImage = await service.ImportImageFromUrlAsync(
            userId,
            project.Id,
            new ImportVideoImageRequest("https://93.184.216.34/not-image.html"));
        Assert.False(nonImage.IsSuccess);
        Assert.Contains("not an image", nonImage.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderCodeBlock_InspectAndDeleteAsset_RespectActiveEdlGuards()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);

        var service = new VideoVisualAssetService(
            testDb.Db,
            new FakeImageEngineClient(MinimalPng),
            new FakeChartDatasourceOrchestrator(),
            new FakeImageGenerationClient(MinimalPng),
            signedUrls,
            new VideoLlmCredentialsResolver(testDb.Db, llmOptions, studioOptions, NullLogger<VideoLlmCredentialsResolver>.Instance),
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Code & Inspection Episode", aspectRatio: VideoAspectRatio.Portrait9x16);
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var rendered = await service.RenderCodeBlockAsync(
            userId,
            project.Id,
            new RenderVideoCodeBlockRequest(
                Code: "public record Metric(string Name, int Value);",
                Language: "csharp",
                Title: "Metric.cs",
                Theme: "Dark"));

        Assert.True(rendered.IsSuccess);
        Assert.NotNull(rendered.Asset);
        Assert.Equal(VideoVisualAssetKind.CodeBlock, rendered.Asset!.Kind);
        Assert.True(rendered.Asset.Width > 0);
        Assert.True(rendered.Asset.Height > 0);

        var diskPath = Path.Combine(workspace.VideosRoot, rendered.FilePath!);
        Assert.True(File.Exists(diskPath));
        var bytes = await File.ReadAllBytesAsync(diskPath);
        Assert.True(bytes.Length > 8);
        Assert.Equal(0x89, bytes[0]);
        Assert.Equal(0x50, bytes[1]);
        Assert.Equal(0x4E, bytes[2]);
        Assert.Equal(0x47, bytes[3]);

        var inspected = await service.InspectAssetAsync(userId, project.Id, rendered.Asset.Id);
        Assert.True(inspected.IsSuccess);
        Assert.NotNull(inspected.Value);
        Assert.Equal("image/png", inspected.Value!.MimeType);
        Assert.Equal(Convert.ToBase64String(MinimalPng), inspected.Value.Base64Data);
        Assert.Equal(["fullscreen", "split_top"], inspected.Value.DisplayHint.RecommendedLayouts);

        var edl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0, SourceEnd = 10 }],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov_01",
                    MediaAssetId = rendered.Asset.Id,
                    TimelineStart = 1,
                    TimelineEnd = 4,
                    Layout = "fullscreen"
                }
            ]
        };
        project.ApplyEdlRevision(JsonSerializer.Serialize(edl, new JsonSerializerOptions(JsonSerializerDefaults.Web)), 2);
        await testDb.Db.SaveChangesAsync();

        var blockedDelete = await service.DeleteAssetAsync(userId, project.Id, rendered.Asset.Id);
        Assert.False(blockedDelete.IsSuccess);
        Assert.Contains("referenced", blockedDelete.Error!, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(diskPath));

        edl.Overlays.Clear();
        project.ApplyEdlRevision(JsonSerializer.Serialize(edl, new JsonSerializerOptions(JsonSerializerDefaults.Web)), 3);
        await testDb.Db.SaveChangesAsync();

        var deleted = await service.DeleteAssetAsync(userId, project.Id, rendered.Asset.Id);
        Assert.True(deleted.IsSuccess);
        Assert.False(File.Exists(diskPath));
        Assert.Null(await testDb.Db.VideoVisualAssets.FindAsync(rendered.Asset.Id));
    }

    [Fact]
    public async Task RenderLinkCard_SupportsAutoScrapeManualFallbackAndBlockedFailure()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);
        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var html = """
        <html><head>
          <meta property="og:title" content="Linux 7.0 Boosts Battery Life" />
          <meta property="og:description" content="New power governor trims idle wattage." />
          <meta property="og:site_name" content="Kernel Weekly" />
        </head></html>
        """;

        var httpFactory = new FakeHttpClientFactory(req =>
        {
            var u = req.RequestUri!.ToString();
            if (u.Contains("blocked.example.com", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden) { ReasonPhrase = "Forbidden" };
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new System.Net.Http.StringContent(html, System.Text.Encoding.UTF8, "text/html")
            };
        });

        var fetcher = new LinkPreviewMetadataFetcher(
            httpFactory,
            NullLogger<LinkPreviewMetadataFetcher>.Instance,
            dnsResolver: (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));

        var service = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            new FakeChartDatasourceOrchestrator(),
            new FakeImageGenerationClient(MinimalPng),
            signedUrls,
            credentialsResolver,
            httpFactory,
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance,
            fetcher);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Link Card Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        var scraped = await service.RenderLinkCardAsync(
            userId,
            project.Id,
            new RenderVideoLinkCardRequest(
                Url: "https://kernel.example.com/linux-7",
                Badge: "NEWS",
                HighlightQuote: "Idle wattage dropped by 18%."));

        Assert.True(scraped.IsSuccess);
        Assert.Equal(VideoVisualAssetKind.LinkCard, scraped.Asset!.Kind);
        Assert.NotNull(imageEngine.LastLinkCardRequest);
        Assert.Equal("Linux 7.0 Boosts Battery Life", imageEngine.LastLinkCardRequest!.Headline);
        Assert.Equal("Kernel Weekly", imageEngine.LastLinkCardRequest.SiteName);
        Assert.Equal("NEWS", imageEngine.LastLinkCardRequest.Badge);

        var blockedNoFallback = await service.RenderLinkCardAsync(
            userId,
            project.Id,
            new RenderVideoLinkCardRequest(Url: "https://blocked.example.com/paywall"));

        Assert.False(blockedNoFallback.IsSuccess);
        Assert.Contains("403", blockedNoFallback.Error!);

        var blockedWithFallback = await service.RenderLinkCardAsync(
            userId,
            project.Id,
            new RenderVideoLinkCardRequest(
                Url: "https://blocked.example.com/paywall",
                Headline: "Paywalled Headline Override",
                Excerpt: "Manual summary from search",
                Layout: "compact",
                Theme: "light"));

        Assert.True(blockedWithFallback.IsSuccess);
        Assert.Equal("compact", imageEngine.LastLinkCardRequest.Layout);
        Assert.Equal("light", imageEngine.LastLinkCardRequest.Theme);
        Assert.Equal("Paywalled Headline Override", imageEngine.LastLinkCardRequest.Headline);
    }

    [Fact]
    public async Task UploadImageAsync_PersistsUploadedImageAndRejectsInvalidInputs()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        using var workspace = new TempVideoWorkspace();

        var studioOptions = Options.Create(new VideoStudioOptions
        {
            VideosRootPath = workspace.VideosRoot,
            TranscriptsRootPath = workspace.TranscriptsRoot
        });
        var llmOptions = Options.Create(new LlmOptions());
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:JwtSecret"] = "test-secret-key-for-signed-urls-32-chars"
            })
            .Build();
        var signedUrls = new SignedMediaUrlService(config, studioOptions);
        var imageEngine = new FakeImageEngineClient(MinimalPng);
        var credentialsResolver = new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);

        var service = new VideoVisualAssetService(
            testDb.Db,
            imageEngine,
            new FakeChartDatasourceOrchestrator(),
            new FakeImageGenerationClient(MinimalPng),
            signedUrls,
            credentialsResolver,
            new FakeHttpClientFactory(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new CodeImageRenderer(),
            studioOptions,
            NullLogger<VideoVisualAssetService>.Instance);

        var userId = Guid.NewGuid();
        var project = VideoProject.Create(userId, "Upload Image Episode");
        testDb.Db.VideoProjects.Add(project);
        await testDb.Db.SaveChangesAsync();

        await using var pngStream = new MemoryStream(MinimalPng);
        var uploaded = await service.UploadImageAsync(
            userId,
            project.Id,
            new UploadVideoImageCommand(pngStream, "architecture-slide.png", "application/octet-stream", MinimalPng.Length));

        Assert.True(uploaded.IsSuccess);
        Assert.NotNull(uploaded.Asset);
        Assert.Equal(VideoVisualAssetKind.UploadedImage, uploaded.Asset!.Kind);
        Assert.Equal("architecture-slide", uploaded.Asset.Title);
        Assert.Equal(1920, uploaded.Asset.Width);
        Assert.Equal(1080, uploaded.Asset.Height);

        await using var svgStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("<svg></svg>"));
        var rejectedSvg = await service.UploadImageAsync(
            userId,
            project.Id,
            new UploadVideoImageCommand(svgStream, "vector.svg", "image/svg+xml", 11));
        Assert.False(rejectedSvg.IsSuccess);

        await using var textStream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("hello"));
        var rejectedText = await service.UploadImageAsync(
            userId,
            project.Id,
            new UploadVideoImageCommand(textStream, "notes.txt", "text/plain", 5));
        Assert.False(rejectedText.IsSuccess);

        await using var emptyStream = new MemoryStream();
        var rejectedEmpty = await service.UploadImageAsync(
            userId,
            project.Id,
            new UploadVideoImageCommand(emptyStream, "empty.png", "image/png", 0));
        Assert.False(rejectedEmpty.IsSuccess);
    }

    private sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHttpMessageHandler(handler));
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(handler(request));
    }

    private sealed class FakeImageEngineClient(byte[] pngBytes) : IImageEngineClient
    {
        public Dictionary<string, string> LastTemplateSlots { get; } = new();
        public List<string> LastTemplateImageKeys { get; } = [];

        public Task<ImageTransformResult> ResizeImageAsync(Stream stream, string mimeType, int maxDimension = 1200, CancellationToken ct = default)
            => Task.FromResult(new ImageTransformResult(pngBytes, 1920, 1080, "image/png"));

        public Task<ImageTransformResult> FormatAspectRatioAsync(Stream stream, string mimeType, string targetRatio = "1:1", string fitMode = "blur_padding", CancellationToken ct = default)
            => Task.FromResult(new ImageTransformResult(pngBytes, 1920, 1080, "image/png"));

        public Task<byte[]> RenderTemplateAsync(string templateJson, IDictionary<string, string>? slots = null, IDictionary<string, (Stream Stream, string FileName, string MimeType)>? images = null, CancellationToken ct = default)
        {
            LastTemplateSlots.Clear();
            if (slots is not null)
            {
                foreach (var kv in slots)
                {
                    LastTemplateSlots[kv.Key] = kv.Value;
                }
            }

            LastTemplateImageKeys.Clear();
            if (images is not null)
            {
                LastTemplateImageKeys.AddRange(images.Keys);
            }

            return Task.FromResult(pngBytes);
        }

        public Task<byte[]> RenderChartAsync(ChartRenderRequest request, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public Task<byte[]> RenderDiagramAsync(DiagramRenderRequest request, CancellationToken ct = default)
            => Task.FromResult(pngBytes);

        public LinkCardRenderRequest? LastLinkCardRequest { get; private set; }

        public Task<byte[]> RenderLinkCardAsync(LinkCardRenderRequest request, CancellationToken ct = default)
        {
            LastLinkCardRequest = request;
            return Task.FromResult(pngBytes);
        }

        public Task<bool> HealthCheckAsync(CancellationToken ct = default)
            => Task.FromResult(true);
    }

    private sealed class FakeChartDatasourceOrchestrator : IChartDatasourceOrchestrator
    {
        public IReadOnlyList<DatasourceDescriptor> ListDatasources()
            => [new DatasourceDescriptor("stock_price", "Stock Price", "Equity prices", "line", ["ticker"], new Dictionary<string, string>(), new { })];

        public Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default)
            => Task.FromResult(DatasourceResolutionResult.Ok(new ResolvedChartData(
                "line",
                "NVDA 1Y",
                "NASDAQ",
                ["Jan", "Feb"],
                [new ChartDataset("NVDA", [100, 140])],
                "Yahoo Finance")));
    }

    private sealed class FakeImageGenerationClient(byte[] bytes) : IImageGenerationClient
    {
        public string? LastApiKey { get; private set; }

        public Task<byte[]> GenerateImageAsync(string prompt, string? model = null, string? aspectRatio = "1:1", string? apiKey = null, CancellationToken ct = default)
        {
            LastApiKey = apiKey;
            return Task.FromResult(bytes);
        }
    }
}
