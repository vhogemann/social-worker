using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.MediaPipeline;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Projects;

public interface IVideoVersionService
{
    Task<VideoProjectVersion> EnsurePrimaryVersionAsync(VideoProject project, CancellationToken ct = default);
    Task<VideoOperationResult<IReadOnlyList<VideoVersionSummaryDto>>> ListAsync(Guid userId, Guid projectId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoVersionSummaryDto>> GetAsync(Guid userId, Guid projectId, Guid versionId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoVersionSummaryDto>> CreateAsync(Guid userId, Guid projectId, CreateVideoVersionRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<VideoVersionSummaryDto>> UpdateMetadataAsync(Guid userId, Guid projectId, Guid versionId, UpdateVideoVersionRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<bool>> DeleteAsync(Guid userId, Guid projectId, Guid versionId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(Guid userId, Guid projectId, Guid? versionId, UpdateEdlRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(Guid userId, Guid projectId, Guid? versionId, int revisionNumber, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(Guid userId, Guid projectId, Guid? versionId, RebuildBaselineRequest? request = null, CancellationToken ct = default);
    Task<VideoOperationResult<VersionRenderQueuedResponse>> TriggerRenderAsync(Guid userId, Guid projectId, Guid? versionId, TriggerRenderRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<BatchRenderResponse>> TriggerBatchRenderAsync(Guid userId, Guid projectId, BatchRenderRequest request, CancellationToken ct = default);
    Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(Guid projectId, Guid? versionId = null, CancellationToken ct = default);
    Task<(string FullPath, string ContentType)?> ResolveOutputFileAsync(Guid projectId, Guid versionId, CancellationToken ct = default);
}

public sealed class VideoVersionService : IVideoVersionService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _edlValidator;
    private readonly IVideoBaselineEdlBuilder _edlBuilder;
    private readonly IVideoVersionEdlDeriver _edlDeriver;
    private readonly IVideoPackageBuilder _packageBuilder;
    private readonly IVideoCaptionBuilder _captionBuilder;
    private readonly ISignedMediaUrlService _signedUrlService;
    private readonly IBackgroundTaskQueue _taskQueue;
    private readonly VideoStudioOptions _options;
    private readonly ILogger<VideoVersionService> _logger;

    public VideoVersionService(
        VideoStudioDbContext db,
        IVideoEdlValidator edlValidator,
        IVideoBaselineEdlBuilder edlBuilder,
        IVideoVersionEdlDeriver edlDeriver,
        IVideoPackageBuilder packageBuilder,
        ISignedMediaUrlService signedUrlService,
        IBackgroundTaskQueue taskQueue,
        IOptions<VideoStudioOptions> options,
        ILogger<VideoVersionService> logger,
        IVideoCaptionBuilder? captionBuilder = null)
    {
        _db = db;
        _edlValidator = edlValidator;
        _edlBuilder = edlBuilder;
        _edlDeriver = edlDeriver;
        _packageBuilder = packageBuilder;
        _captionBuilder = captionBuilder ?? new VideoCaptionBuilder();
        _signedUrlService = signedUrlService;
        _taskQueue = taskQueue;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<VideoProjectVersion> EnsurePrimaryVersionAsync(VideoProject project, CancellationToken ct = default)
    {
        var existing = project.Versions.FirstOrDefault(v => v.IsPrimary);
        if (existing is not null)
        {
            return existing;
        }

        existing = await _db.VideoProjectVersions
            .FirstOrDefaultAsync(v => v.ProjectId == project.Id && v.IsPrimary, ct);
        if (existing is not null)
        {
            if (!project.Versions.Contains(existing))
            {
                project.Versions.Add(existing);
            }
            return existing;
        }

        var created = VideoProjectVersion.CreatePrimaryFromProject(project);
        _db.VideoProjectVersions.Add(created);
        if (!project.Versions.Any(v => v.Id == created.Id))
        {
            project.Versions.Add(created);
        }

        var unlinkedRevs = await _db.VideoEdlRevisions
            .Where(r => r.ProjectId == project.Id && r.VersionId == null)
            .ToListAsync(ct);
        foreach (var rev in unlinkedRevs)
        {
            _db.Entry(rev).Property(nameof(VideoEdlRevision.VersionId)).CurrentValue = created.Id;
        }

        await _db.SaveChangesAsync(ct);
        return created;
    }

    public async Task<VideoOperationResult<IReadOnlyList<VideoVersionSummaryDto>>> ListAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<IReadOnlyList<VideoVersionSummaryDto>>.NotFound("Video project not found.");
        }

        await EnsurePrimaryVersionAsync(project, ct);

        var hasAnyTranscript = HasAnyTranscript(project);
        var versionsById = BuildVersionsDictionary(project.Versions);
        var items = versionsById.Values
            .OrderBy(v => v.VersionIndex)
            .ThenBy(v => v.CreatedAt)
            .Select(v => BuildSummaryDto(v, versionsById, hasAnyTranscript))
            .ToList();

        return VideoOperationResult<IReadOnlyList<VideoVersionSummaryDto>>.Ok(items);
    }

    public async Task<VideoOperationResult<VideoVersionSummaryDto>> GetAsync(
        Guid userId,
        Guid projectId,
        Guid versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Video project not found.");
        }

        await EnsurePrimaryVersionAsync(project, ct);

        var version = project.Versions.FirstOrDefault(v => v.Id == versionId);
        if (version is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Video version not found.");
        }

        var versionsById = BuildVersionsDictionary(project.Versions);
        return VideoOperationResult<VideoVersionSummaryDto>.Ok(
            BuildSummaryDto(version, versionsById, HasAnyTranscript(project)));
    }

    public async Task<VideoOperationResult<VideoVersionSummaryDto>> CreateAsync(
        Guid userId,
        Guid projectId,
        CreateVideoVersionRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Video project not found.");
        }

        var primary = await EnsurePrimaryVersionAsync(project, ct);
        var sourceVersion = request.SourceVersionId.HasValue
            ? project.Versions.FirstOrDefault(v => v.Id == request.SourceVersionId.Value)
            : primary;

        if (sourceVersion is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Source version not found.");
        }

        if (request.Kind == VideoVersionKind.Main)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.Fail("Only one primary Main Edit version is allowed per project.");
        }

        var targetAspect = request.AspectRatio ?? (request.Kind == VideoVersionKind.Short
            ? VideoAspectRatio.Portrait9x16
            : sourceVersion.AspectRatio);
        if (targetAspect == VideoAspectRatio.Auto)
        {
            targetAspect = request.Kind == VideoVersionKind.Short
                ? VideoAspectRatio.Portrait9x16
                : VideoAspectRatio.Landscape16x9;
        }

        var targetFraming = request.FramingMode ?? sourceVersion.FramingMode;
        var targetDuration = request.TargetDurationSeconds ?? (request.Kind == VideoVersionKind.Short ? 45 : sourceVersion.TargetDurationSeconds);
        var nextIndex = (project.Versions.Count > 0 ? project.Versions.Max(v => v.VersionIndex) : 1) + 1;

        var sourceEdl = TryDeserialize<VideoEdl>(sourceVersion.CurrentEdlJson);
        VideoEdl? derivedEdl = null;
        double estimatedDuration = 0;

        if (sourceEdl is not null || request.ExplicitSegments is { Count: > 0 })
        {
            var baseEdl = sourceEdl ?? new VideoEdl
            {
                AspectRatio = targetAspect == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9",
                FramingMode = targetFraming == VideoFramingMode.BlurPad ? "blur_pad" : "crop",
                TargetDurationSeconds = targetDuration
            };

            var enableWordHighlightCaptions = request.EnableWordHighlightCaptions
                ?? (request.Kind == VideoVersionKind.Short && targetAspect == VideoAspectRatio.Portrait9x16);

            var assetKindsById = project.VisualAssets.ToDictionary(a => a.Id, a => a.Kind);

            try
            {
                derivedEdl = _edlDeriver.Derive(
                    baseEdl,
                    new DeriveVersionEdlOptions(
                        targetAspect,
                        targetFraming,
                        targetDuration,
                        request.SegmentIds,
                        request.SourceTimelineStart,
                        request.SourceTimelineEnd,
                        request.ExplicitSegments,
                        request.IncludeOverlays,
                        request.IncludeTextOverlays,
                        enableWordHighlightCaptions,
                        assetKindsById));
            }
            catch (ArgumentException ex)
            {
                return VideoOperationResult<VideoVersionSummaryDto>.Fail(ex.Message);
            }

            var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
            var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, derivedEdl, project, knownAssets);
            if (!validation.IsValid)
            {
                return VideoOperationResult<VideoVersionSummaryDto>.Fail(string.Join("; ", validation.Errors));
            }

            estimatedDuration = validation.EstimatedDurationSeconds;
        }

        VideoProjectVersion created;
        try
        {
            created = VideoProjectVersion.Create(
                project.Id,
                nextIndex,
                request.Title,
                request.Kind,
                targetAspect,
                targetFraming,
                targetDuration,
                request.GoalPrompt,
                request.Tags,
                sourceVersion.Id,
                sourceVersion.CurrentEdlRevision > 0 ? sourceVersion.CurrentEdlRevision : null,
                isPrimary: false,
                description: request.Description);
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.Fail(ex.Message);
        }

        if (!string.IsNullOrWhiteSpace(request.InitialAssistantNote))
        {
            created.AppendAgentMessage("assistant", request.InitialAssistantNote);
        }

        _db.VideoProjectVersions.Add(created);
        if (!project.Versions.Any(v => v.Id == created.Id))
        {
            project.Versions.Add(created);
        }

        if (derivedEdl is not null)
        {
            var edlJson = JsonSerializer.Serialize(derivedEdl, JsonOptions);
            var rev = VideoEdlRevision.Create(
                project.Id,
                1,
                string.IsNullOrWhiteSpace(request.InitialAssistantNote)
                    ? VideoEdlRevisionAuthor.User
                    : VideoEdlRevisionAuthor.Agent,
                $"Derived from {sourceVersion.Title}",
                edlJson,
                estimatedDuration,
                created.Id);

            _db.VideoEdlRevisions.Add(rev);
            created.ApplyEdlRevision(edlJson, 1);
        }

        await _db.SaveChangesAsync(ct);

        var versionsById = BuildVersionsDictionary(project.Versions);
        return VideoOperationResult<VideoVersionSummaryDto>.Ok(
            BuildSummaryDto(created, versionsById, HasAnyTranscript(project)));
    }

    public async Task<VideoOperationResult<VideoVersionSummaryDto>> UpdateMetadataAsync(
        Guid userId,
        Guid projectId,
        Guid versionId,
        UpdateVideoVersionRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Video project not found.");
        }

        await EnsurePrimaryVersionAsync(project, ct);

        var version = project.Versions.FirstOrDefault(v => v.Id == versionId);
        if (version is null)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.NotFound("Video version not found.");
        }

        try
        {
            version.UpdateMetadata(
                request.Title,
                request.Kind,
                request.GoalPrompt,
                request.AspectRatio,
                request.FramingMode,
                request.TargetDurationSeconds,
                request.Tags,
                project.SourceWidth,
                project.SourceHeight,
                request.Description);

            if (version.IsPrimary)
            {
                project.SyncFromPrimaryVersion(version);
            }

            await _db.SaveChangesAsync(ct);

            var versionsById = BuildVersionsDictionary(project.Versions);
            return VideoOperationResult<VideoVersionSummaryDto>.Ok(
                BuildSummaryDto(version, versionsById, HasAnyTranscript(project)));
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoVersionSummaryDto>.Fail(ex.Message);
        }
    }

    public async Task<VideoOperationResult<bool>> DeleteAsync(
        Guid userId,
        Guid projectId,
        Guid versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<bool>.NotFound("Video project not found.");
        }

        await EnsurePrimaryVersionAsync(project, ct);

        var version = project.Versions.FirstOrDefault(v => v.Id == versionId);
        if (version is null)
        {
            return VideoOperationResult<bool>.NotFound("Video version not found.");
        }

        if (version.IsPrimary)
        {
            return VideoOperationResult<bool>.Fail("Cannot delete the primary Main Edit version.");
        }

        if (version.Status == VideoVersionStatus.Rendering)
        {
            return VideoOperationResult<bool>.Fail("Cannot delete a version while it is rendering.");
        }

        _db.VideoProjectVersions.Remove(version);
        await _db.SaveChangesAsync(ct);

        var versionDir = VideoStoragePathHelper.ResolveSafePath(
            _options.VideosRootPath,
            $"projects/{projectId:D}/versions/{versionId:D}");
        TryDeleteDirectory(versionDir);

        return VideoOperationResult<bool>.Ok(true);
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        UpdateEdlRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
        }

        var version = await ResolveTargetVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video version not found.");
        }

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, request.Edl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.Fail(string.Join("; ", validation.Errors));
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(version.Id, ct);
        var edlJson = JsonSerializer.Serialize(request.Edl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(request.Summary) ? "Manual EDL update" : request.Summary;

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.User,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds,
            version.Id);

        _db.VideoEdlRevisions.Add(revision);
        version.ApplyEdlRevision(edlJson, nextRevisionNumber);
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }

        await _db.SaveChangesAsync(ct);
        return VideoOperationResult<VideoEdlRevisionDto>.Ok(new VideoEdlRevisionDto(revision, request.Edl));
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        int revisionNumber,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
        }

        var version = await ResolveTargetVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video version not found.");
        }

        var target = await _db.VideoEdlRevisions
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.ProjectId == project.Id
                    && (r.VersionId == version.Id || (version.IsPrimary && r.VersionId == null))
                    && r.RevisionNumber == revisionNumber,
                ct);

        if (target is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound($"EDL revision {revisionNumber} not found.");
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(version.Id, ct);
        var restored = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.User,
            $"Restored from revision {revisionNumber}",
            target.EdlJson,
            target.EstimatedDurationSeconds,
            version.Id);

        _db.VideoEdlRevisions.Add(restored);
        version.ApplyEdlRevision(target.EdlJson, nextRevisionNumber);
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }

        await _db.SaveChangesAsync(ct);
        return VideoOperationResult<VideoEdlRevisionDto>.Ok(
            new VideoEdlRevisionDto(restored, TryDeserialize<VideoEdl>(restored.EdlJson)));
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        RebuildBaselineRequest? request = null,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
        }

        var version = await ResolveTargetVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video version not found.");
        }

        var buildOptions = request is null
            ? null
            : new BaselineEdlBuildOptions(request.MinWordGapSeconds, request.LeadPadMs, request.TrailPadMs);

        var readyClips = project.SourceClips
            .Where(c => c.Status == VideoSourceClipStatus.Ready && c.DurationSeconds is > 0)
            .OrderBy(c => c.ClipIndex)
            .ToList();

        VideoEdl baselineEdl;
        if (readyClips.Count > 0)
        {
            var inputs = new List<ClipBaselineInput>(readyClips.Count);
            foreach (var clip in readyClips)
            {
                var clipSilences = TryDeserialize<List<SilenceIntervalDto>>(clip.SilenceIntervalsJson) ?? [];
                var clipTranscript = await _packageBuilder.LoadTranscriptByPathAsync(clip.TranscriptPath, ct);
                inputs.Add(new ClipBaselineInput(
                    clip.Id,
                    clip.ClipIndex,
                    clip.Title,
                    clip.DurationSeconds!.Value,
                    clipSilences,
                    clipTranscript));
            }

            baselineEdl = _edlBuilder.BuildMultiClipBaseline(project, inputs, buildOptions);
        }
        else
        {
            if (!project.SourceDurationSeconds.HasValue || project.SourceDurationSeconds.Value <= 0)
            {
                return VideoOperationResult<VideoEdlRevisionDto>.Fail("Project must finish analysis before rebuilding the rough cut.");
            }

            var silences = TryDeserialize<List<SilenceIntervalDto>>(project.SilenceIntervalsJson) ?? [];
            var transcript = await _packageBuilder.LoadTranscriptAsync(project, ct);

            baselineEdl = _edlBuilder.BuildBaseline(
                project,
                project.SourceDurationSeconds.Value,
                silences,
                transcript,
                buildOptions);
        }

        var aspectLabel = version.AspectRatio == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9";
        var framingLabel = version.FramingMode == VideoFramingMode.BlurPad ? "blur_pad" : "crop";
        baselineEdl = baselineEdl with
        {
            AspectRatio = aspectLabel,
            FramingMode = framingLabel,
            TargetDurationSeconds = version.TargetDurationSeconds
        };

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, baselineEdl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.Fail(string.Join("; ", validation.Errors));
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(version.Id, ct);
        var edlJson = JsonSerializer.Serialize(baselineEdl, JsonOptions);
        var summary = $"Rebuilt rough cut ({baselineEdl.Segments.Count} segments, {validation.EstimatedDurationSeconds:F1}s)";

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.Baseline,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds,
            version.Id);

        _db.VideoEdlRevisions.Add(revision);
        version.ApplyEdlRevision(edlJson, nextRevisionNumber);
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }

        await _db.SaveChangesAsync(ct);
        return VideoOperationResult<VideoEdlRevisionDto>.Ok(new VideoEdlRevisionDto(revision, baselineEdl));
    }

    public async Task<VideoOperationResult<VersionRenderQueuedResponse>> TriggerRenderAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        TriggerRenderRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.NotFound("Video project not found.");
        }

        if (string.IsNullOrWhiteSpace(project.RawVideoPath) && !project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.RawVideoPath)))
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.Fail("Upload raw video before rendering.");
        }

        var version = await ResolveTargetVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.NotFound("Video version not found.");
        }

        if (version.Status == VideoVersionStatus.Rendering)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.Fail("A render job is already running for this version.");
        }

        var queueResult = await QueueVersionRenderInternalAsync(project, version, request.RevisionNumber, ct);
        if (!queueResult.IsSuccess)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.Fail(queueResult.Error!);
        }

        await _db.SaveChangesAsync(ct);
        return queueResult;
    }

    public async Task<VideoOperationResult<BatchRenderResponse>> TriggerBatchRenderAsync(
        Guid userId,
        Guid projectId,
        BatchRenderRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<BatchRenderResponse>.NotFound("Video project not found.");
        }

        if (string.IsNullOrWhiteSpace(project.RawVideoPath) && !project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.RawVideoPath)))
        {
            return VideoOperationResult<BatchRenderResponse>.Fail("Upload raw video before rendering.");
        }

        await EnsurePrimaryVersionAsync(project, ct);

        var requestedIds = request.VersionIds is { Count: > 0 }
            ? request.VersionIds.ToHashSet()
            : null;

        var candidates = project.Versions
            .Where(v => requestedIds is null || requestedIds.Contains(v.Id))
            .OrderBy(v => v.VersionIndex)
            .ToList();

        var queued = new List<VersionRenderQueuedResponse>();
        var skipped = new List<Guid>();

        foreach (var version in candidates)
        {
            if (version.Status == VideoVersionStatus.Rendering)
            {
                skipped.Add(version.Id);
                continue;
            }

            if (!request.IncludeUpToDate && version.Status == VideoVersionStatus.Rendered && !version.IsRenderStale())
            {
                skipped.Add(version.Id);
                continue;
            }

            var queueResult = await QueueVersionRenderInternalAsync(project, version, null, ct);
            if (!queueResult.IsSuccess || queueResult.Value is null)
            {
                skipped.Add(version.Id);
                continue;
            }

            queued.Add(queueResult.Value);
        }

        await _db.SaveChangesAsync(ct);
        return VideoOperationResult<BatchRenderResponse>.Ok(new BatchRenderResponse(queued, skipped));
    }

    public async Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(
        Guid projectId,
        Guid? versionId = null,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return null;
        }

        var version = versionId.HasValue
            ? project.Versions.FirstOrDefault(v => v.Id == versionId.Value)
            : project.Versions.FirstOrDefault(v => v.IsPrimary);

        if (versionId.HasValue && version is null && versionId.Value != project.Id)
        {
            return null;
        }

        var titleSource = version is not null && !version.IsPrimary
            ? $"{project.Title} - {version.Title}"
            : project.Title;

        var safeFileBase = string.Concat(titleSource
            .Select(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == ' ' ? ch : '_'))
            .Trim();
        if (string.IsNullOrWhiteSpace(safeFileBase))
        {
            safeFileBase = "subtitles";
        }
        var fileName = $"{safeFileBase}.srt";

        var edlJson = version?.CurrentEdlJson ?? project.CurrentEdlJson;
        var edl = TryDeserialize<VideoEdl>(edlJson);
        if (edl is not null && edl.Segments.Count > 0)
        {
            var clipTranscripts = new Dictionary<Guid, TranscriptDocumentDto>();
            foreach (var clip in project.SourceClips.OrderBy(c => c.ClipIndex))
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

            var defaultClipId = project.SourceClips
                .OrderBy(c => c.ClipIndex)
                .Select(c => (Guid?)c.Id)
                .FirstOrDefault();
            var fallbackTranscript = await _packageBuilder.LoadTranscriptAsync(project, ct);

            if (clipTranscripts.Count > 0 || fallbackTranscript is not null)
            {
                var cues = _captionBuilder.BuildCaptionCues(edl, clipTranscripts, defaultClipId, fallbackTranscript);
                var srt = _captionBuilder.BuildSrt(cues);
                if (!string.IsNullOrWhiteSpace(srt))
                {
                    return (srt, fileName);
                }
            }
        }

        var effectiveVersionId = version?.Id ?? versionId ?? project.Id;
        var versionSrtPath = VideoStoragePathHelper.ResolveSafePath(
            _options.VideosRootPath,
            $"projects/{project.Id:D}/versions/{effectiveVersionId:D}/output.srt");
        if (File.Exists(versionSrtPath))
        {
            var content = await File.ReadAllTextAsync(versionSrtPath, ct);
            if (!string.IsNullOrWhiteSpace(content))
            {
                return (content, fileName);
            }
        }

        if (version?.IsPrimary != false)
        {
            var legacySrtPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, $"projects/{project.Id:D}/output.srt");
            if (File.Exists(legacySrtPath))
            {
                var content = await File.ReadAllTextAsync(legacySrtPath, ct);
                if (!string.IsNullOrWhiteSpace(content))
                {
                    return (content, fileName);
                }
            }
        }

        return null;
    }

    public async Task<(string FullPath, string ContentType)?> ResolveOutputFileAsync(
        Guid projectId,
        Guid versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return null;
        }

        var version = project.Versions.FirstOrDefault(v => v.Id == versionId);
        var relativePath = version?.OutputVideoPath
            ?? (versionId == project.Id ? project.OutputVideoPath : null);

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var fullPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, relativePath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        return (fullPath, "video/mp4");
    }

    private async Task<VideoOperationResult<VersionRenderQueuedResponse>> QueueVersionRenderInternalAsync(
        VideoProject project,
        VideoProjectVersion version,
        int? revisionNumber,
        CancellationToken ct)
    {
        var edlJson = version.CurrentEdlJson;
        if (revisionNumber.HasValue)
        {
            var rev = await _db.VideoEdlRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.ProjectId == project.Id
                        && (r.VersionId == version.Id || (version.IsPrimary && r.VersionId == null))
                        && r.RevisionNumber == revisionNumber.Value,
                    ct);
            if (rev is null)
            {
                return VideoOperationResult<VersionRenderQueuedResponse>.NotFound($"Revision {revisionNumber.Value} not found.");
            }

            edlJson = rev.EdlJson;
        }

        var edl = TryDeserialize<VideoEdl>(edlJson);
        if (edl is null)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.Fail("Version has no valid EDL to render.");
        }

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, edl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<VersionRenderQueuedResponse>.Fail(string.Join("; ", validation.Errors));
        }

        var taskId = await _taskQueue.EnqueueAsync(
            VideoRenderTaskHandler.TaskTypeName,
            new VideoRenderTaskPayload(project.Id, revisionNumber, version.Id),
            new EnqueueTaskOptions
            {
                DeduplicationKey = $"video-render:{project.Id:D}:{version.Id:D}",
                MaxAttempts = 2
            },
            ct);

        version.MarkQueuedForRender("Queued for final FFmpeg render.");
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }

        var versionsById = BuildVersionsDictionary(project.Versions);
        var dto = BuildSummaryDto(version, versionsById, HasAnyTranscript(project));
        return VideoOperationResult<VersionRenderQueuedResponse>.Ok(new VersionRenderQueuedResponse(taskId, version.Id, dto));
    }

    private static Dictionary<Guid, VideoProjectVersion> BuildVersionsDictionary(IEnumerable<VideoProjectVersion> versions)
    {
        var dict = new Dictionary<Guid, VideoProjectVersion>();
        foreach (var v in versions)
        {
            dict.TryAdd(v.Id, v);
        }

        return dict;
    }

    private async Task<VideoProjectVersion?> ResolveTargetVersionAsync(
        VideoProject project,
        Guid? versionId,
        CancellationToken ct)
    {
        var primary = await EnsurePrimaryVersionAsync(project, ct);
        if (!versionId.HasValue)
        {
            return primary;
        }

        return project.Versions.FirstOrDefault(v => v.Id == versionId.Value);
    }

    private VideoVersionSummaryDto BuildSummaryDto(
        VideoProjectVersion version,
        IReadOnlyDictionary<Guid, VideoProjectVersion> versionsById,
        bool hasAnyTranscript)
    {
        int? parentRev = null;
        if (version.SourceVersionId.HasValue && versionsById.TryGetValue(version.SourceVersionId.Value, out var parent))
        {
            parentRev = parent.CurrentEdlRevision;
        }

        return new VideoVersionSummaryDto(version, _signedUrlService, hasAnyTranscript, parentRev, _options.VideosRootPath);
    }

    private static bool HasAnyTranscript(VideoProject project)
        => !string.IsNullOrWhiteSpace(project.TranscriptPath)
           || project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.TranscriptPath));

    private async Task<int> GetNextRevisionNumberAsync(Guid versionId, CancellationToken ct)
    {
        var maxRev = await _db.VideoEdlRevisions
            .Where(r => r.VersionId == versionId || (r.VersionId == null && r.ProjectId == versionId))
            .Select(r => (int?)r.RevisionNumber)
            .MaxAsync(ct);

        return (maxRev ?? 0) + 1;
    }

    private static T? TryDeserialize<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed deleting version directory {Path}.", path);
        }
    }
}
