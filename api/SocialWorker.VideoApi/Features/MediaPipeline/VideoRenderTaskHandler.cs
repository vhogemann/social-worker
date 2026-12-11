using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed class VideoRenderTaskHandler : BackgroundTaskHandlerBase<VideoRenderTaskPayload>
{
    public const string TaskTypeName = "video-render";
    public const string WorkflowVideoReadyTaskType = "workflow-video-ready";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(1500);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEngineClient _videoEngine;
    private readonly IVideoEdlValidator _edlValidator;
    private readonly IBackgroundTaskQueue _taskQueue;
    private readonly IVideoPackageBuilder? _packageBuilder;
    private readonly IVideoCaptionBuilder _captionBuilder;
    private readonly VideoStudioOptions? _studioOptions;
    private readonly ILogger<VideoRenderTaskHandler> _logger;

    public VideoRenderTaskHandler(
        VideoStudioDbContext db,
        IVideoEngineClient videoEngine,
        IVideoEdlValidator edlValidator,
        IBackgroundTaskQueue taskQueue,
        ILogger<VideoRenderTaskHandler> logger,
        IVideoPackageBuilder? packageBuilder = null,
        IVideoCaptionBuilder? captionBuilder = null,
        IOptions<VideoStudioOptions>? studioOptions = null)
    {
        _db = db;
        _videoEngine = videoEngine;
        _edlValidator = edlValidator;
        _taskQueue = taskQueue;
        _logger = logger;
        _packageBuilder = packageBuilder;
        _captionBuilder = captionBuilder ?? new VideoCaptionBuilder();
        _studioOptions = studioOptions?.Value;
    }

    public override string TaskType => TaskTypeName;
    public override TimeSpan DefaultLeaseTimeout => TimeSpan.FromMinutes(60);

    public override async Task<TaskResult> ExecuteAsync(
        VideoRenderTaskPayload payload,
        ITaskExecutionContext context,
        CancellationToken ct)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == payload.ProjectId, ct);

        if (project is null)
        {
            return TaskResult.Fatal($"Video project '{payload.ProjectId}' not found.");
        }

        var hasAnyRaw = !string.IsNullOrWhiteSpace(project.RawVideoPath) ||
            project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.RawVideoPath));
        if (!hasAnyRaw)
        {
            return TaskResult.Fatal($"Video project '{payload.ProjectId}' has no raw video.");
        }

        VideoProjectVersion? targetVersion;
        if (payload.VersionId.HasValue)
        {
            targetVersion = project.Versions.FirstOrDefault(v => v.Id == payload.VersionId.Value);
            if (targetVersion is null && payload.VersionId.Value == project.Id)
            {
                targetVersion = VideoProjectVersion.CreatePrimaryFromProject(project);
                _db.VideoProjectVersions.Add(targetVersion);
                if (!project.Versions.Any(v => v.Id == targetVersion.Id))
                {
                    project.Versions.Add(targetVersion);
                }
            }
            else if (targetVersion is null)
            {
                return TaskResult.Fatal($"Video version '{payload.VersionId.Value}' not found.");
            }
        }
        else
        {
            targetVersion = project.Versions.FirstOrDefault(v => v.IsPrimary);
            if (targetVersion is null)
            {
                targetVersion = VideoProjectVersion.CreatePrimaryFromProject(project);
                _db.VideoProjectVersions.Add(targetVersion);
                if (!project.Versions.Any(v => v.Id == targetVersion.Id))
                {
                    project.Versions.Add(targetVersion);
                }
            }
        }

        string? edlJson = targetVersion.CurrentEdlJson ?? project.CurrentEdlJson;
        if (payload.RevisionNumber.HasValue)
        {
            var rev = await _db.VideoEdlRevisions
                .FirstOrDefaultAsync(
                    r => r.ProjectId == project.Id
                        && (r.VersionId == targetVersion.Id || (targetVersion.IsPrimary && r.VersionId == null))
                        && r.RevisionNumber == payload.RevisionNumber.Value,
                    ct);
            if (rev is null)
            {
                return TaskResult.Fatal($"EDL revision {payload.RevisionNumber.Value} not found.");
            }

            edlJson = rev.EdlJson;
        }

        if (string.IsNullOrWhiteSpace(edlJson))
        {
            return TaskResult.Fatal("Version has no EDL to render.");
        }

        VideoEdl? edl;
        try
        {
            edl = JsonSerializer.Deserialize<VideoEdl>(edlJson, JsonOptions);
        }
        catch (JsonException ex)
        {
            targetVersion.MarkFailed($"Invalid EDL JSON: {ex.Message}");
            if (targetVersion.IsPrimary)
            {
                project.SyncFromPrimaryVersion(targetVersion);
            }
            await _db.SaveChangesAsync(ct);
            return TaskResult.Fatal(ex.Message);
        }

        if (edl is null)
        {
            return TaskResult.Fatal("EDL payload deserialized to null.");
        }

        var assetById = project.VisualAssets.ToDictionary(a => a.Id);
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, edl, project, assetById.Keys.ToHashSet());
        if (!validation.IsValid)
        {
            var err = string.Join("; ", validation.Errors);
            targetVersion.MarkFailed($"EDL validation failed: {err}");
            if (targetVersion.IsPrimary)
            {
                project.SyncFromPrimaryVersion(targetVersion);
            }
            await _db.SaveChangesAsync(ct);
            return TaskResult.Fatal(err);
        }

        var defaultClipId = project.SourceClips
            .OrderBy(c => c.ClipIndex)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefault();

        var sourceClipsMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var clip in project.SourceClips.Where(c => !string.IsNullOrWhiteSpace(c.RawVideoPath)))
        {
            sourceClipsMap[clip.Id.ToString("D")] = clip.RawVideoPath!;
        }

        var normalizedSegments = edl.Segments
            .Select(s => s.ClipId.HasValue || !defaultClipId.HasValue ? s : s with { ClipId = defaultClipId })
            .ToList();

        var resolvedOverlays = edl.Overlays.Select(o =>
        {
            var resolvedFilePath = o.FilePath;
            if (string.IsNullOrWhiteSpace(resolvedFilePath)
                && o.MediaAssetId.HasValue
                && assetById.TryGetValue(o.MediaAssetId.Value, out var asset))
            {
                resolvedFilePath = asset.FilePath;
            }

            return o with { FilePath = resolvedFilePath };
        }).ToList();

        var renderEdl = edl with { Segments = normalizedSegments, Overlays = resolvedOverlays };
        List<VideoCaptionCueDto>? renderCaptionCues = null;

        if (_packageBuilder is not null)
        {
            var clipTranscripts = new Dictionary<Guid, TranscriptDocumentDto>();
            foreach (var clip in project.SourceClips)
            {
                if (!string.IsNullOrWhiteSpace(clip.TranscriptPath))
                {
                    var doc = await _packageBuilder.LoadTranscriptByPathAsync(clip.TranscriptPath, ct);
                    if (doc is not null)
                    {
                        clipTranscripts[clip.Id] = doc;
                    }
                }
            }

            var fallbackTranscript = await _packageBuilder.LoadTranscriptAsync(project, ct);
            if (clipTranscripts.Count > 0 || fallbackTranscript is not null)
            {
                var allCues = _captionBuilder.BuildCaptionCues(renderEdl, clipTranscripts, defaultClipId, fallbackTranscript);
                var visibleCues = allCues.Where(c => !c.IsHidden).ToList();

                if (_studioOptions is not null && !string.IsNullOrWhiteSpace(_studioOptions.VideosRootPath))
                {
                    var srtContent = _captionBuilder.BuildSrt(visibleCues);
                    if (!string.IsNullOrWhiteSpace(srtContent))
                    {
                        var srtFullPath = VideoStoragePathHelper.ResolveSafePath(
                            _studioOptions.VideosRootPath,
                            $"projects/{project.Id:D}/versions/{targetVersion.Id:D}/output.srt");
                        Directory.CreateDirectory(Path.GetDirectoryName(srtFullPath)!);
                        await File.WriteAllTextAsync(srtFullPath, srtContent, ct);
                    }
                }

                if (renderEdl.Captions.Enabled && visibleCues.Count > 0)
                {
                    renderCaptionCues = visibleCues;
                }
            }
        }

        var outputRelativePath = $"projects/{project.Id:D}/versions/{targetVersion.Id:D}/output.mp4";
        var requestedJobId = $"render_{project.Id:N}_{targetVersion.Id:N}_{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
        var renderedEdlRevision = payload.RevisionNumber ?? Math.Max(1, targetVersion.CurrentEdlRevision);

        try
        {
            var start = await _videoEngine.StartRenderAsync(new VideoEngineRenderRequest(
                project.RawVideoPath,
                outputRelativePath,
                renderEdl,
                requestedJobId,
                SourceClips: sourceClipsMap.Count > 0 ? sourceClipsMap : null,
                CaptionCues: renderCaptionCues), ct);

            targetVersion.MarkRendering(start.JobId, start.Encoder);
            if (targetVersion.IsPrimary)
            {
                project.SyncFromPrimaryVersion(targetVersion);
            }
            await _db.SaveChangesAsync(ct);

            var lastProgress = 0;
            var lastLeaseExtend = DateTime.UtcNow;

            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(PollInterval, ct);

                if (DateTime.UtcNow - lastLeaseExtend >= TimeSpan.FromSeconds(30))
                {
                    await context.ExtendLockAsync(TimeSpan.FromMinutes(15), ct);
                    lastLeaseExtend = DateTime.UtcNow;
                }

                var status = await _videoEngine.GetRenderStatusAsync(start.JobId, ct);
                if (status.ProgressPercent != lastProgress)
                {
                    lastProgress = status.ProgressPercent;
                    targetVersion.UpdateRenderProgress(status.ProgressPercent);
                    if (targetVersion.IsPrimary)
                    {
                        project.SyncFromPrimaryVersion(targetVersion);
                    }
                    await _db.SaveChangesAsync(ct);
                }

                if (string.Equals(status.Status, "completed", StringComparison.OrdinalIgnoreCase))
                {
                    var finalPath = string.IsNullOrWhiteSpace(status.OutputPath) ? outputRelativePath : status.OutputPath;
                    var finalDuration = status.OutputDurationSeconds ?? validation.EstimatedDurationSeconds;
                    targetVersion.MarkRendered(finalPath, finalDuration, renderedEdlRevision, status.Encoder);
                    if (targetVersion.IsPrimary)
                    {
                        project.SyncFromPrimaryVersion(targetVersion);
                    }
                    await _db.SaveChangesAsync(ct);

                    await _taskQueue.EnqueueAsync(
                        WorkflowVideoReadyTaskType,
                        new WorkflowVideoReadyPayload(
                            project.Id,
                            project.UserId,
                            project.Title,
                            targetVersion.OutputVideoPath,
                            targetVersion.OutputDurationSeconds,
                            targetVersion.Id,
                            targetVersion.Title,
                            targetVersion.AspectRatio.ToString(),
                            targetVersion.Kind.ToString(),
                            targetVersion.IsPrimary),
                        new EnqueueTaskOptions
                        {
                            DeduplicationKey = $"{WorkflowVideoReadyTaskType}:{project.Id:D}:{targetVersion.Id:D}",
                            MaxAttempts = 5
                        },
                        ct);

                    return TaskResult.Success();
                }

                if (string.Equals(status.Status, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    var err = status.Error ?? "video-engine render failed.";
                    targetVersion.MarkFailed(err);
                    if (targetVersion.IsPrimary)
                    {
                        project.SyncFromPrimaryVersion(targetVersion);
                    }
                    await _db.SaveChangesAsync(ct);
                    return TaskResult.Fatal(err);
                }
            }

            return TaskResult.Retry(TimeSpan.FromSeconds(10), "Render cancelled before completion.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Transient HTTP error rendering video project {ProjectId} version {VersionId}.", payload.ProjectId, targetVersion.Id);
            return TaskResult.Retry(TimeSpan.FromSeconds(15), ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Render failed for video project {ProjectId} version {VersionId}.", payload.ProjectId, targetVersion.Id);
            targetVersion.MarkFailed($"Render failed: {ex.Message}");
            if (targetVersion.IsPrimary)
            {
                project.SyncFromPrimaryVersion(targetVersion);
            }
            await _db.SaveChangesAsync(ct);
            return TaskResult.Fatal(ex.Message);
        }
    }
}
