using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SocialWorker.Api.Data;
using SocialWorker.Api.Features.Workflows.Models;
using SocialWorker.Api.Features.Workflows.Services;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;

namespace SocialWorker.Api.Features.Workflows.Handlers;

public sealed class WorkflowVideoReadyTaskHandler : BackgroundTaskHandlerBase<WorkflowVideoReadyPayload>
{
    public const string TaskTypeName = "workflow-video-ready";

    private readonly AppDbContext _db;
    private readonly VideoStudioWorkflowSourceHandler _sourceHandler;
    private readonly ILogger<WorkflowVideoReadyTaskHandler> _logger;

    public WorkflowVideoReadyTaskHandler(
        AppDbContext db,
        VideoStudioWorkflowSourceHandler sourceHandler,
        ILogger<WorkflowVideoReadyTaskHandler> logger)
    {
        _db = db;
        _sourceHandler = sourceHandler;
        _logger = logger;
    }

    public override string TaskType => TaskTypeName;
    public override TimeSpan DefaultLeaseTimeout => TimeSpan.FromMinutes(10);

    public override async Task<TaskResult> ExecuteAsync(
        WorkflowVideoReadyPayload payload,
        ITaskExecutionContext context,
        CancellationToken ct)
    {
        if (payload.VideoProjectId == Guid.Empty || payload.UserId == Guid.Empty)
        {
            return TaskResult.Fatal("Invalid workflow-video-ready payload.");
        }

        var workflows = await _db.AutomationWorkflows
            .Include(w => w.WorkflowSources)
            .Include(w => w.Destinations)
                .ThenInclude(d => d.Account)
            .Include(w => w.Destinations)
                .ThenInclude(d => d.Schedule)
            .Where(w => w.UserId == payload.UserId
                && w.WorkflowSources.Any(s => s.Kind == WorkflowSourceKind.VideoStudio))
            .ToListAsync(ct);

        if (workflows.Count == 0)
        {
            _logger.LogInformation(
                "No Video Studio workflows configured for user {UserId}; skipping project {VideoProjectId}.",
                payload.UserId,
                payload.VideoProjectId);
            return TaskResult.Success();
        }

        var triggered = 0;
        foreach (var workflow in workflows)
        {
            var videoSource = workflow.WorkflowSources.FirstOrDefault(s => s.Kind == WorkflowSourceKind.VideoStudio);
            if (videoSource is null)
            {
                continue;
            }

            if (await _sourceHandler.ProcessVideoProjectAsync(
                workflow,
                videoSource,
                payload.VideoProjectId,
                payload.VersionId,
                payload.IsPrimary,
                ct))
            {
                triggered++;
            }
        }

        _logger.LogInformation(
            "Processed workflow-video-ready for project {VideoProjectId} across {Count} workflow(s).",
            payload.VideoProjectId,
            triggered);

        return TaskResult.Success();
    }
}
