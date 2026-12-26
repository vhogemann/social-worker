using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.Api.Data;
using SocialWorker.Api.Data.Entities;
using SocialWorker.Api.Features.Feeds;
using SocialWorker.Api.Features.Media;
using SocialWorker.Api.Features.Workflows;
using SocialWorker.Api.Features.Workflows.Handlers;
using SocialWorker.Api.Features.Workflows.Models;
using SocialWorker.Api.Features.Workflows.Services;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VisualClients.Charts.Models;
using SocialWorker.VisualClients.Diagrams.Models;
using SocialWorker.VisualClients.ImageEngine;
using SocialWorker.VisualClients.LinkPreviews.Models;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Workflows;

public sealed class VideoStudioWorkflowSourceTests : SqliteTestBase
{
    private sealed class FakeFeedOrchestrationService : FeedOrchestrationService
    {
        public List<(Draft Draft, AutomationWorkflow Workflow, string ItemLink)> Calls { get; } = new();

        public FakeFeedOrchestrationService(AppDbContext db)
            : base(db, null!, null!, null!, null!, NullLogger<FeedOrchestrationService>.Instance)
        {
        }

        public override Task ProcessCanonicalDraftOrchestrationAsync(
            Draft canonicalDraft,
            AutomationWorkflow workflow,
            string itemLink,
            Guid userId,
            CancellationToken ct)
        {
            Calls.Add((canonicalDraft, workflow, itemLink));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeVideoStudioClient : IVideoStudioClient
    {
        public List<VideoStudioRenderedProjectDto> Rendered { get; init; } = new();
        public Dictionary<Guid, VideoStudioPackageDto> Packages { get; init; } = new();

        public Task<IReadOnlyList<VideoStudioRenderedProjectDto>> ListRenderedProjectsAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VideoStudioRenderedProjectDto>>(Rendered.Where(r => r.UserId == userId).ToList());

        public Task<VideoStudioPackageDto?> GetProjectPackageAsync(Guid projectId, CancellationToken ct = default)
            => Task.FromResult(Packages.TryGetValue(projectId, out var pkg) ? pkg : null);
    }

    private sealed class DummyTaskExecutionContext : ITaskExecutionContext
    {
        public Guid TaskId { get; } = Guid.NewGuid();
        public string TaskType => WorkflowVideoReadyTaskHandler.TaskTypeName;
        public int AttemptCount => 1;
        public int MaxAttempts => 3;
        public CancellationToken CancellationToken => CancellationToken.None;
        public Task<bool> ExtendLockAsync(TimeSpan additionalTime, CancellationToken ct = default) => Task.FromResult(true);
    }

    [Fact]
    public async Task HandlerAndBackgroundTask_RespectRequiredTagsDeduplicateAndOrchestrate()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();
        var user = CreateSeedUser(db);

        var matchingWf = AutomationWorkflow.Create(user.Id, "AI Launch Threads", "Write launch thread");
        matchingWf.WorkflowSources.Add(AutomationWorkflowSource.CreateVideoStudioSource(
            matchingWf.Id,
            JsonSerializer.Serialize(new VideoStudioSourceConfig(["ai", "launch"], AttachVisualAssets: false))));

        var otherTagWf = AutomationWorkflow.Create(user.Id, "Cooking Threads", "Write cooking thread");
        otherTagWf.WorkflowSources.Add(AutomationWorkflowSource.CreateVideoStudioSource(
            otherTagWf.Id,
            JsonSerializer.Serialize(new VideoStudioSourceConfig(["cooking"], AttachVisualAssets: false))));

        db.AutomationWorkflows.AddRange(matchingWf, otherTagWf);
        await db.SaveChangesAsync();

        var videoProjectId = Guid.NewGuid();
        var client = new FakeVideoStudioClient
        {
            Rendered =
            [
                new VideoStudioRenderedProjectDto(videoProjectId, user.Id, "New AI Studio", "/videos/out.mp4", 420.0, ["ai", "launch"], DateTime.UtcNow)
            ],
            Packages = new Dictionary<Guid, VideoStudioPackageDto>
            {
                [videoProjectId] = new VideoStudioPackageDto(
                    videoProjectId,
                    user.Id,
                    "New AI Studio",
                    "Rendered",
                    "en",
                    ["ai", "launch"],
                    "Full transcript of our launch.",
                    [new VideoStudioTranscriptSegmentDto(0, 0.0, 5.0, "Full transcript of our launch.")],
                    [],
                    "/videos/out.mp4",
                    420.0,
                    "/videos/proxy.mp4",
                    DateTime.UtcNow,
                    Description: "AI-generated launch episode overview.\n\n- Benchmark gains")
            }
        };

        var orchestration = new FakeFeedOrchestrationService(db);
        var sourceHandler = new VideoStudioWorkflowSourceHandler(
            db,
            client,
            orchestration,
            NullLogger<VideoStudioWorkflowSourceHandler>.Instance);

        var readyHandler = new WorkflowVideoReadyTaskHandler(
            db,
            sourceHandler,
            NullLogger<WorkflowVideoReadyTaskHandler>.Instance);

        var res1 = await readyHandler.ExecuteAsync(
            new WorkflowVideoReadyPayload(videoProjectId, user.Id, "New AI Studio", "/videos/out.mp4", 420.0),
            new DummyTaskExecutionContext(),
            CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, res1.Outcome);
        Assert.Single(orchestration.Calls);
        Assert.Equal(matchingWf.Id, orchestration.Calls[0].Workflow.Id);
        Assert.Equal(VideoStudioWorkflowSourceHandler.BuildSourceReference(videoProjectId), orchestration.Calls[0].ItemLink);

        var createdDraftId = orchestration.Calls[0].Draft.Id;
        var linkedSource = await db.DraftSources
            .Where(ds => ds.DraftId == createdDraftId)
            .Select(ds => ds.Source)
            .FirstAsync();
        Assert.Contains("## Description", linkedSource.Content);
        Assert.Contains("AI-generated launch episode overview.", linkedSource.Content);
        Assert.Contains("AI-generated launch episode overview.", linkedSource.Summary);

        var res2 = await readyHandler.ExecuteAsync(
            new WorkflowVideoReadyPayload(videoProjectId, user.Id, "New AI Studio", "/videos/out.mp4", 420.0),
            new DummyTaskExecutionContext(),
            CancellationToken.None);

        Assert.Equal(TaskOutcome.Success, res2.Outcome);
        Assert.Single(orchestration.Calls);
    }

    [Fact]
    public async Task WorkflowPortabilityService_RoundTripsVideoStudioSource()
    {
        using var db = CreateDbContext();
        var user = CreateSeedUser(db);

        var cfgJson = JsonSerializer.Serialize(new VideoStudioSourceConfig(["product"], AttachVisualAssets: true));
        var wf = AutomationWorkflow.Create(user.Id, "Video Pipeline", "Create summary thread");
        wf.WorkflowSources.Add(AutomationWorkflowSource.CreateVideoStudioSource(wf.Id, cfgJson));
        wf.Destinations.Add(AutomationWorkflowDestination.Create(wf.Id, "Bluesky", WorkflowPublishingMode.Manual, null, null));
        db.AutomationWorkflows.Add(wf);
        await db.SaveChangesAsync();

        var portability = new WorkflowPortabilityService(db);
        var exported = await portability.ExportAsync(user.Id, wf.Id);

        Assert.Single(exported.Workflows);
        Assert.Single(exported.Workflows[0].Sources);
        Assert.Equal(WorkflowSourceKind.VideoStudio, exported.Workflows[0].Sources[0].Kind);
        Assert.Equal(cfgJson, exported.Workflows[0].Sources[0].ConfigurationJson);

        var importUser = new AppUser { Id = Guid.NewGuid(), Username = "import_u", Email = "imp@e.com", PasswordHash = "h" };
        db.Users.Add(importUser);
        await db.SaveChangesAsync();

        var imported = await portability.ImportAsync(importUser.Id, exported);
        Assert.Equal(1, imported.ImportedWorkflowsCount);

        var importedWf = await db.AutomationWorkflows
            .Include(w => w.WorkflowSources)
            .FirstAsync(w => w.Id == imported.ImportedWorkflowIds[0]);

        Assert.Single(importedWf.WorkflowSources);
        Assert.Equal(WorkflowSourceKind.VideoStudio, importedWf.WorkflowSources.First().Kind);
        Assert.Equal(cfgJson, importedWf.WorkflowSources.First().ConfigurationJson);
    }

    private sealed class FakeImageEngineClient(byte[] pngBytes) : IImageEngineClient
    {
        public Task<ImageTransformResult> ResizeImageAsync(Stream stream, string mimeType, int maxDimension = 1200, CancellationToken ct = default)
            => Task.FromResult(new ImageTransformResult(pngBytes, 1920, 1080, "image/png"));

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

    [Fact]
    public async Task Handler_AttachesPosterPngForVideoWebmVisualAssets()
    {
        byte[] minimalPng =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
            0x00, 0x00, 0x07, 0x80, 0x00, 0x00, 0x04, 0x38,
            0x08, 0x02, 0x00, 0x00, 0x00
        ];

        var tempDir = Path.Combine(Path.GetTempPath(), $"sw-wf-motion-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var webmPath = Path.Combine(tempDir, "motion.webm");
            var posterPath = Path.Combine(tempDir, "motion_poster.png");
            await File.WriteAllBytesAsync(webmPath, [0x1A, 0x45, 0xDF, 0xA3]);
            await File.WriteAllBytesAsync(posterPath, minimalPng);

            using var db = CreateDbContext();
            db.Database.EnsureCreated();
            var user = CreateSeedUser(db);

            var wf = AutomationWorkflow.Create(user.Id, "Motion Attachment Workflow", "Draft thread");
            var wfSource = AutomationWorkflowSource.CreateVideoStudioSource(
                wf.Id,
                JsonSerializer.Serialize(new VideoStudioSourceConfig([], AttachVisualAssets: true)));
            wf.WorkflowSources.Add(wfSource);
            db.AutomationWorkflows.Add(wf);
            await db.SaveChangesAsync();

            var videoProjectId = Guid.NewGuid();
            var assetId = Guid.NewGuid();
            var assetWithNoPosterId = Guid.NewGuid();
            var client = new FakeVideoStudioClient
            {
                Packages = new Dictionary<Guid, VideoStudioPackageDto>
                {
                    [videoProjectId] = new VideoStudioPackageDto(
                        videoProjectId,
                        user.Id,
                        "Motion Graphic Video",
                        "Rendered",
                        "en",
                        [],
                        "Transcript text",
                        [new VideoStudioTranscriptSegmentDto(0, 0.0, 3.0, "Transcript text")],
                        [
                            new VideoStudioPackageAssetDto(
                                assetId,
                                "MotionGraphic",
                                "Lower Third",
                                webmPath,
                                1920,
                                1080,
                                MimeType: "video/webm",
                                PosterFilePath: posterPath),
                            new VideoStudioPackageAssetDto(
                                assetWithNoPosterId,
                                "MotionGraphic",
                                "No Poster Motion",
                                webmPath,
                                1920,
                                1080,
                                MimeType: "video/webm",
                                PosterFilePath: null)
                        ],
                        "/videos/out.mp4",
                        60.0,
                        "/videos/proxy.mp4",
                        DateTime.UtcNow)
                }
            };

            var mediaService = new MediaService(
                db,
                new FakeImageEngineClient(minimalPng),
                new FileStorageProvider(Path.Combine(tempDir, "uploads")));
            var orchestration = new FakeFeedOrchestrationService(db);
            var handler = new VideoStudioWorkflowSourceHandler(
                db,
                client,
                orchestration,
                NullLogger<VideoStudioWorkflowSourceHandler>.Instance,
                mediaService);

            var processed = await handler.ProcessVideoProjectAsync(wf, wfSource, videoProjectId, CancellationToken.None);

            Assert.True(processed);
            var attached = await db.MediaAssets.ToListAsync();
            Assert.Single(attached);
            Assert.Equal("image/png", attached[0].MimeType);
            Assert.Equal($"{assetId:D}.png", attached[0].FileName);
            Assert.Equal("Lower Third", attached[0].AltText);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
