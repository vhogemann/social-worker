using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.Api.Data;
using SocialWorker.Api.Data.Entities;
using SocialWorker.Api.Features.Feeds;
using SocialWorker.Api.Features.Workflows.Handlers;
using SocialWorker.Api.Features.Workflows.Models;
using SocialWorker.Api.Features.Workflows.Services;
using SocialWorker.BackgroundTasks.Abstractions;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Workflows;

public sealed class VideoStudioVersionWorkflowTests : SqliteTestBase
{
    private sealed class FakeFeedOrchestrationService : FeedOrchestrationService
    {
        public List<(Draft Draft, AutomationWorkflow Workflow, string Link)> Calls { get; } = [];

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

    private sealed class FakeVersionVideoStudioClient : IVideoStudioClient
    {
        public List<VideoStudioRenderedProjectDto> Rendered { get; init; } = [];
        public Dictionary<(Guid ProjectId, Guid? VersionId), VideoStudioPackageDto> VersionPackages { get; init; } = [];

        public Task<IReadOnlyList<VideoStudioRenderedProjectDto>> ListRenderedProjectsAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<VideoStudioRenderedProjectDto>>(Rendered.Where(r => r.UserId == userId).ToList());

        public Task<VideoStudioPackageDto?> GetProjectPackageAsync(Guid projectId, CancellationToken ct = default)
            => GetProjectPackageAsync(projectId, null, ct);

        public Task<VideoStudioPackageDto?> GetProjectPackageAsync(Guid projectId, Guid? versionId, CancellationToken ct = default)
        {
            if (VersionPackages.TryGetValue((projectId, versionId), out var exact))
            {
                return Task.FromResult<VideoStudioPackageDto?>(exact);
            }

            if (VersionPackages.TryGetValue((projectId, null), out var fallback))
            {
                return Task.FromResult<VideoStudioPackageDto?>(fallback);
            }

            return Task.FromResult<VideoStudioPackageDto?>(null);
        }
    }

    private sealed class DummyTaskExecutionContext : ITaskExecutionContext
    {
        public Guid TaskId => Guid.NewGuid();
        public string TaskType => WorkflowVideoReadyTaskHandler.TaskTypeName;
        public int AttemptCount => 1;
        public int MaxAttempts => 3;
        public CancellationToken CancellationToken => CancellationToken.None;
        public Task<bool> ExtendLockAsync(TimeSpan additionalTime, CancellationToken ct = default) => Task.FromResult(true);
    }

    [Fact]
    public async Task WorkflowVideoReady_RespectsAspectAndKindFilters_UsesVersionDedupAndTitle_AndIsIdempotentOnRerender()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var user = new AppUser { Id = Guid.NewGuid(), Username = "creator", Email = "creator@example.com", PasswordHash = "h" };
        db.Users.Add(user);

        var shortsCfg = JsonSerializer.Serialize(new VideoStudioSourceConfig(
            RequiredTags: ["launch"],
            AttachVisualAssets: false,
            AllowedAspectRatios: ["Portrait9x16"],
            AllowedVersionKinds: ["Short"]));
        var shortsWorkflow = AutomationWorkflow.Create(user.Id, "Shorts Distributor", "Write punchy short caption");
        db.AutomationWorkflows.Add(shortsWorkflow);
        db.AutomationWorkflowSources.Add(AutomationWorkflowSource.CreateVideoStudioSource(shortsWorkflow.Id, shortsCfg));

        var allVersionsCfg = JsonSerializer.Serialize(new VideoStudioSourceConfig(
            RequiredTags: ["launch"],
            AttachVisualAssets: false));
        var allVersionsWorkflow = AutomationWorkflow.Create(user.Id, "All Renders Archiver", "Write thread for any render");
        db.AutomationWorkflows.Add(allVersionsWorkflow);
        db.AutomationWorkflowSources.Add(AutomationWorkflowSource.CreateVideoStudioSource(allVersionsWorkflow.Id, allVersionsCfg));

        await db.SaveChangesAsync();

        var projectId = Guid.NewGuid();
        var primaryVersionId = projectId;
        var shortVersionId = Guid.NewGuid();

        var primaryPkg = new VideoStudioPackageDto(
            projectId,
            user.Id,
            "Keynote Replay",
            "Rendered",
            "en",
            ["launch"],
            "Full keynote walkthrough.",
            [new VideoStudioTranscriptSegmentDto(0, 0.0, 20.0, "Full keynote walkthrough.")],
            [],
            $"projects/{projectId:D}/versions/{primaryVersionId:D}/output.mp4",
            120.0,
            null,
            DateTime.UtcNow,
            primaryVersionId,
            "Main Edit",
            "Landscape16x9",
            "Main",
            true);

        var shortPkg = new VideoStudioPackageDto(
            projectId,
            user.Id,
            "Keynote Replay",
            "Rendered",
            "en",
            ["launch"],
            "Biggest announcement clip.",
            [new VideoStudioTranscriptSegmentDto(0, 0.0, 8.0, "Biggest announcement clip.")],
            [],
            $"projects/{projectId:D}/versions/{shortVersionId:D}/output.mp4",
            28.0,
            null,
            DateTime.UtcNow,
            shortVersionId,
            "Hook Short",
            "Portrait9x16",
            "Short",
            false);

        var client = new FakeVersionVideoStudioClient
        {
            Rendered =
            [
                new VideoStudioRenderedProjectDto(
                    projectId, user.Id, "Keynote Replay", primaryPkg.OutputVideoPath, 120.0, ["launch"], DateTime.UtcNow,
                    primaryVersionId, "Main Edit", "Landscape16x9", "Main", true),
                new VideoStudioRenderedProjectDto(
                    projectId, user.Id, "Keynote Replay", shortPkg.OutputVideoPath, 28.0, ["launch"], DateTime.UtcNow,
                    shortVersionId, "Hook Short", "Portrait9x16", "Short", false)
            ],
            VersionPackages =
            {
                [(projectId, primaryVersionId)] = primaryPkg,
                [(projectId, shortVersionId)] = shortPkg
            }
        };

        var orchestration = new FakeFeedOrchestrationService(db);
        var sourceHandler = new VideoStudioWorkflowSourceHandler(
            db,
            client,
            orchestration,
            NullLogger<VideoStudioWorkflowSourceHandler>.Instance);
        var taskHandler = new WorkflowVideoReadyTaskHandler(
            db,
            sourceHandler,
            NullLogger<WorkflowVideoReadyTaskHandler>.Instance);

        var primaryPayload = new WorkflowVideoReadyPayload(
            projectId,
            user.Id,
            "Keynote Replay",
            primaryPkg.OutputVideoPath,
            120.0,
            primaryVersionId,
            "Main Edit",
            "Landscape16x9",
            "Main",
            IsPrimary: true);

        await taskHandler.ExecuteAsync(primaryPayload, new DummyTaskExecutionContext(), CancellationToken.None);

        Assert.Single(orchestration.Calls);
        Assert.Equal(allVersionsWorkflow.Id, orchestration.Calls[0].Workflow.Id);
        Assert.Equal("Keynote Replay", orchestration.Calls[0].Draft.Title);
        Assert.Equal($"videostudio://project/{projectId:D}", orchestration.Calls[0].Link);

        var shortPayload = new WorkflowVideoReadyPayload(
            projectId,
            user.Id,
            "Keynote Replay",
            shortPkg.OutputVideoPath,
            28.0,
            shortVersionId,
            "Hook Short",
            "Portrait9x16",
            "Short",
            IsPrimary: false);

        await taskHandler.ExecuteAsync(shortPayload, new DummyTaskExecutionContext(), CancellationToken.None);

        Assert.Equal(3, orchestration.Calls.Count);
        var shortsDraftCall = orchestration.Calls.Single(c => c.Workflow.Id == shortsWorkflow.Id);
        Assert.Equal("Keynote Replay — Hook Short", shortsDraftCall.Draft.Title);
        Assert.Equal($"videostudio://project/{projectId:D}/version/{shortVersionId:D}", shortsDraftCall.Link);

        var allVersionsShortCall = orchestration.Calls.Last(c => c.Workflow.Id == allVersionsWorkflow.Id);
        Assert.Equal($"videostudio://project/{projectId:D}/version/{shortVersionId:D}", allVersionsShortCall.Link);

        await taskHandler.ExecuteAsync(shortPayload, new DummyTaskExecutionContext(), CancellationToken.None);
        Assert.Equal(3, orchestration.Calls.Count);

        var totalDrafts = await db.Drafts.CountAsync();
        Assert.Equal(3, totalDrafts);
    }
}
