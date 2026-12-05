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

public interface IVideoProjectService
{
    Task<IReadOnlyList<VideoProjectSummaryDto>> ListAsync(Guid userId, VideoProjectStatus? status, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectSummaryDto>> CreateAsync(Guid userId, CreateVideoProjectRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(Guid userId, Guid projectId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectSummaryDto>> UpdateMetadataAsync(Guid userId, Guid projectId, UpdateVideoProjectRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<bool>> DeleteAsync(Guid userId, Guid projectId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(Guid userId, Guid projectId, UpdateEdlRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(Guid userId, Guid projectId, int revisionNumber, CancellationToken ct = default);
    Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(Guid userId, Guid projectId, RebuildBaselineRequest? request = null, CancellationToken ct = default);
    Task<VideoOperationResult<VideoSourceClipDto>> RenameClipAsync(Guid userId, Guid projectId, Guid clipId, UpdateVideoClipRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<bool>> DeleteClipAsync(Guid userId, Guid projectId, Guid clipId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoSourceClipDto>> RetryClipIngestAsync(Guid userId, Guid projectId, Guid clipId, CancellationToken ct = default);
    Task<VideoOperationResult<RenderQueuedResponse>> TriggerRenderAsync(Guid userId, Guid projectId, TriggerRenderRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<InternalRenderedProjectItemDto>> ListRenderedInternalAsync(Guid? userId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(Guid projectId, CancellationToken ct = default);
    Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(Guid projectId, CancellationToken ct = default);
    Task<(string FullPath, string ContentType)?> ResolveMediaFileAsync(Guid projectId, string kind, Guid? assetId, CancellationToken ct = default);
}

public sealed class VideoProjectService : IVideoProjectService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _edlValidator;
    private readonly IVideoBaselineEdlBuilder _edlBuilder;
    private readonly IVideoPackageBuilder _packageBuilder;
    private readonly IVideoCaptionBuilder _captionBuilder;
    private readonly ISignedMediaUrlService _signedUrlService;
    private readonly IBackgroundTaskQueue _taskQueue;
    private readonly VideoStudioOptions _options;
    private readonly ILogger<VideoProjectService> _logger;

    public VideoProjectService(
        VideoStudioDbContext db,
        IVideoEdlValidator edlValidator,
        IVideoBaselineEdlBuilder edlBuilder,
        IVideoPackageBuilder packageBuilder,
        ISignedMediaUrlService signedUrlService,
        IBackgroundTaskQueue taskQueue,
        IOptions<VideoStudioOptions> options,
        ILogger<VideoProjectService> logger,
        IVideoCaptionBuilder? captionBuilder = null)
    {
        _db = db;
        _edlValidator = edlValidator;
        _edlBuilder = edlBuilder;
        _packageBuilder = packageBuilder;
        _captionBuilder = captionBuilder ?? new VideoCaptionBuilder();
        _signedUrlService = signedUrlService;
        _taskQueue = taskQueue;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<VideoProjectSummaryDto>> ListAsync(
        Guid userId,
        VideoProjectStatus? status,
        CancellationToken ct = default)
    {
        var query = _db.VideoProjects
            .AsNoTracking()
            .Where(p => p.UserId == userId);

        if (status.HasValue)
        {
            query = query.Where(p => p.Status == status.Value);
        }

        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);

        return items.Select(p => new VideoProjectSummaryDto(p)).ToList();
    }

    public async Task<VideoOperationResult<VideoProjectSummaryDto>> CreateAsync(
        Guid userId,
        CreateVideoProjectRequest request,
        CancellationToken ct = default)
    {
        try
        {
            var project = VideoProject.Create(
                userId,
                request.Title,
                request.GoalPrompt,
                request.AspectRatio,
                request.FramingMode,
                request.TargetDurationSeconds,
                request.Language,
                request.Tags);

            _db.VideoProjects.Add(project);
            await _db.SaveChangesAsync(ct);

            return VideoOperationResult<VideoProjectSummaryDto>.Ok(new VideoProjectSummaryDto(project));
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoProjectSummaryDto>.Fail(ex.Message);
        }
    }

    public async Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.EdlRevisions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoProjectDetailDto>.NotFound("Video project not found.");
        }

        var currentEdl = TryDeserialize<VideoEdl>(project.CurrentEdlJson);
        var silences = TryDeserialize<List<SilenceIntervalDto>>(project.SilenceIntervalsJson) ?? [];
        var waveform = TryDeserialize<List<double>>(project.WaveformPeaksJson) ?? [];
        var transcript = await _packageBuilder.LoadTranscriptAsync(project, ct);
        var retakeClusters = _edlBuilder.DetectRetakeClusters(transcript);

        var signedProxyUrl = !string.IsNullOrWhiteSpace(project.ProxyVideoPath)
            ? _signedUrlService.BuildSignedProxyUrl(project.Id)
            : null;

        var signedOutputUrl = !string.IsNullOrWhiteSpace(project.OutputVideoPath)
            ? _signedUrlService.BuildSignedOutputUrl(project.Id)
            : null;

        var assets = project.VisualAssets
            .OrderBy(a => a.CreatedAt)
            .Select(a => new VideoVisualAssetDto(a, _signedUrlService))
            .ToList();

        var revisions = project.EdlRevisions
            .OrderByDescending(r => r.RevisionNumber)
            .Select(r => new VideoEdlRevisionDto(r, TryDeserialize<VideoEdl>(r.EdlJson)))
            .ToList();

        var sourceClips = new List<VideoSourceClipDto>();
        foreach (var clip in project.SourceClips.OrderBy(c => c.ClipIndex))
        {
            sourceClips.Add(await BuildSourceClipDtoAsync(project.Id, clip, ct));
        }

        var hasAnyTranscript = !string.IsNullOrWhiteSpace(project.TranscriptPath)
            || project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.TranscriptPath));
        var savedSrtPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, $"projects/{project.Id:D}/output.srt");
        var signedSubtitlesUrl = (currentEdl is not null && hasAnyTranscript) || File.Exists(savedSrtPath)
            ? _signedUrlService.BuildSignedSubtitlesUrl(project.Id)
            : null;

        return VideoOperationResult<VideoProjectDetailDto>.Ok(new VideoProjectDetailDto(
            new VideoProjectSummaryDto(project),
            currentEdl,
            silences,
            waveform,
            transcript,
            retakeClusters,
            signedProxyUrl,
            signedOutputUrl,
            assets,
            revisions,
            sourceClips,
            signedSubtitlesUrl));
    }

    public async Task<VideoOperationResult<VideoProjectSummaryDto>> UpdateMetadataAsync(
        Guid userId,
        Guid projectId,
        UpdateVideoProjectRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoProjectSummaryDto>.NotFound("Video project not found.");
        }

        try
        {
            project.UpdateMetadata(
                request.Title,
                request.GoalPrompt,
                request.AspectRatio,
                request.FramingMode,
                request.TargetDurationSeconds,
                request.Language,
                request.Tags);

            await _db.SaveChangesAsync(ct);
            return VideoOperationResult<VideoProjectSummaryDto>.Ok(new VideoProjectSummaryDto(project));
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoProjectSummaryDto>.Fail(ex.Message);
        }
    }

    public async Task<VideoOperationResult<bool>> DeleteAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<bool>.NotFound("Video project not found.");
        }

        _db.VideoProjects.Remove(project);
        await _db.SaveChangesAsync(ct);

        TryDeleteDirectory(VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, $"projects/{projectId:D}"));
        TryDeleteDirectory(VideoStoragePathHelper.ResolveSafePath(_options.TranscriptsRootPath, $"projects/{projectId:D}"));

        return VideoOperationResult<bool>.Ok(true);
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(
        Guid userId,
        Guid projectId,
        UpdateEdlRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
        }

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, request.Edl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.Fail(string.Join("; ", validation.Errors));
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(project.Id, ct);
        var edlJson = JsonSerializer.Serialize(request.Edl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(request.Summary) ? "Manual EDL update" : request.Summary;

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.User,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds);

        _db.VideoEdlRevisions.Add(revision);
        project.ApplyEdlRevision(edlJson, nextRevisionNumber);
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<VideoEdlRevisionDto>.Ok(new VideoEdlRevisionDto(revision, request.Edl));
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(
        Guid userId,
        Guid projectId,
        int revisionNumber,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
        }

        var target = await _db.VideoEdlRevisions
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.ProjectId == project.Id && r.RevisionNumber == revisionNumber, ct);

        if (target is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound($"EDL revision {revisionNumber} not found.");
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(project.Id, ct);
        var restored = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.User,
            $"Restored from revision {revisionNumber}",
            target.EdlJson,
            target.EstimatedDurationSeconds);

        _db.VideoEdlRevisions.Add(restored);
        project.ApplyEdlRevision(target.EdlJson, nextRevisionNumber);
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<VideoEdlRevisionDto>.Ok(
            new VideoEdlRevisionDto(restored, TryDeserialize<VideoEdl>(restored.EdlJson)));
    }

    public async Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(
        Guid userId,
        Guid projectId,
        RebuildBaselineRequest? request = null,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.NotFound("Video project not found.");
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

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, baselineEdl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<VideoEdlRevisionDto>.Fail(string.Join("; ", validation.Errors));
        }

        var nextRevisionNumber = await GetNextRevisionNumberAsync(project.Id, ct);
        var edlJson = JsonSerializer.Serialize(baselineEdl, JsonOptions);
        var summary = $"Rebuilt rough cut ({baselineEdl.Segments.Count} segments, {validation.EstimatedDurationSeconds:F1}s)";

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevisionNumber,
            VideoEdlRevisionAuthor.Baseline,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds);

        _db.VideoEdlRevisions.Add(revision);
        project.ApplyEdlRevision(edlJson, nextRevisionNumber);
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<VideoEdlRevisionDto>.Ok(new VideoEdlRevisionDto(revision, baselineEdl));
    }

    public async Task<VideoOperationResult<VideoSourceClipDto>> RenameClipAsync(
        Guid userId,
        Guid projectId,
        Guid clipId,
        UpdateVideoClipRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return VideoOperationResult<VideoSourceClipDto>.Fail("Clip title cannot be empty.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoSourceClipDto>.NotFound("Video project not found.");
        }

        var clip = project.SourceClips.FirstOrDefault(c => c.Id == clipId);
        if (clip is null)
        {
            return VideoOperationResult<VideoSourceClipDto>.NotFound("Video source clip not found.");
        }

        clip.Rename(request.Title);
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<VideoSourceClipDto>.Ok(await BuildSourceClipDtoAsync(project.Id, clip, ct));
    }

    public async Task<VideoOperationResult<bool>> DeleteClipAsync(
        Guid userId,
        Guid projectId,
        Guid clipId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<bool>.NotFound("Video project not found.");
        }

        var clip = project.SourceClips.FirstOrDefault(c => c.Id == clipId);
        if (clip is null)
        {
            return VideoOperationResult<bool>.NotFound("Video source clip not found.");
        }

        var currentEdl = TryDeserialize<VideoEdl>(project.CurrentEdlJson);
        if (VideoClipEdlHelper.ProjectUsesClip(currentEdl, project, clipId))
        {
            return VideoOperationResult<bool>.Fail("Clip is referenced by active EDL segments. Remove those cuts from the timeline first.");
        }

        var rawPath = clip.RawVideoPath;
        var audioPath = clip.AudioPath;
        var proxyPath = clip.ProxyVideoPath;
        var transcriptPath = clip.TranscriptPath;

        _db.VideoSourceClips.Remove(clip);
        await _db.SaveChangesAsync(ct);

        TryDeleteRelativeFile(_options.VideosRootPath, rawPath);
        TryDeleteRelativeFile(_options.VideosRootPath, audioPath);
        TryDeleteRelativeFile(_options.VideosRootPath, proxyPath);
        TryDeleteRelativeFile(_options.TranscriptsRootPath, transcriptPath);

        return VideoOperationResult<bool>.Ok(true);
    }

    public async Task<VideoOperationResult<VideoSourceClipDto>> RetryClipIngestAsync(
        Guid userId,
        Guid projectId,
        Guid clipId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoSourceClipDto>.NotFound("Video project not found.");
        }

        var clip = project.SourceClips.FirstOrDefault(c => c.Id == clipId);
        if (clip is null)
        {
            return VideoOperationResult<VideoSourceClipDto>.NotFound("Video source clip not found.");
        }

        if (clip.Status == VideoSourceClipStatus.Ready
            || (clip.Status != VideoSourceClipStatus.Failed && project.Status != VideoProjectStatus.Failed))
        {
            return VideoOperationResult<VideoSourceClipDto>.Fail("Only failed clips can be retried.");
        }

        var rawPath = clip.RawVideoPath;
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return VideoOperationResult<VideoSourceClipDto>.Fail("Raw video file is no longer available on disk. Please upload the clip again.");
        }

        var fullRawPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, rawPath);
        if (!File.Exists(fullRawPath))
        {
            return VideoOperationResult<VideoSourceClipDto>.Fail("Raw video file is no longer available on disk. Please upload the clip again.");
        }

        clip.MarkIngesting("Retrying analysis and transcription...");
        if (project.Status == VideoProjectStatus.Failed || project.CurrentEdlRevision == 0)
        {
            project.MarkIngesting("Retrying analysis and transcription...");
        }

        await _db.SaveChangesAsync(ct);

        await _taskQueue.EnqueueAsync(
            VideoIngestTaskHandler.TaskTypeName,
            new VideoIngestTaskPayload(project.Id, clip.Id),
            new EnqueueTaskOptions
            {
                DeduplicationKey = $"video-ingest:{project.Id:D}:{clip.Id:D}:retry:{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}",
                MaxAttempts = 3
            },
            ct);

        return VideoOperationResult<VideoSourceClipDto>.Ok(await BuildSourceClipDtoAsync(project.Id, clip, ct));
    }

    public async Task<VideoOperationResult<RenderQueuedResponse>> TriggerRenderAsync(
        Guid userId,
        Guid projectId,
        TriggerRenderRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<RenderQueuedResponse>.NotFound("Video project not found.");
        }

        if (string.IsNullOrWhiteSpace(project.RawVideoPath) && !project.SourceClips.Any(c => !string.IsNullOrWhiteSpace(c.RawVideoPath)))
        {
            return VideoOperationResult<RenderQueuedResponse>.Fail("Upload raw video before rendering.");
        }

        if (project.Status == VideoProjectStatus.Rendering)
        {
            return VideoOperationResult<RenderQueuedResponse>.Fail("A render job is already running for this project.");
        }

        var edlJson = project.CurrentEdlJson;
        if (request.RevisionNumber.HasValue)
        {
            var rev = await _db.VideoEdlRevisions
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.ProjectId == project.Id && r.RevisionNumber == request.RevisionNumber.Value, ct);
            if (rev is null)
            {
                return VideoOperationResult<RenderQueuedResponse>.NotFound($"Revision {request.RevisionNumber.Value} not found.");
            }

            edlJson = rev.EdlJson;
        }

        var edl = TryDeserialize<VideoEdl>(edlJson);
        if (edl is null)
        {
            return VideoOperationResult<RenderQueuedResponse>.Fail("Project has no valid EDL to render.");
        }

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, edl, project, knownAssets);
        if (!validation.IsValid)
        {
            return VideoOperationResult<RenderQueuedResponse>.Fail(string.Join("; ", validation.Errors));
        }

        var taskId = await _taskQueue.EnqueueAsync(
            VideoRenderTaskHandler.TaskTypeName,
            new VideoRenderTaskPayload(project.Id, request.RevisionNumber),
            new EnqueueTaskOptions
            {
                DeduplicationKey = $"video-render:{project.Id:D}",
                MaxAttempts = 2
            },
            ct);

        project.UpdateRenderProgress(0, "Queued for final FFmpeg render.");
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<RenderQueuedResponse>.Ok(
            new RenderQueuedResponse(taskId, new VideoProjectSummaryDto(project)));
    }

    public async Task<IReadOnlyList<InternalRenderedProjectItemDto>> ListRenderedInternalAsync(
        Guid? userId,
        CancellationToken ct = default)
    {
        var query = _db.VideoProjects
            .AsNoTracking()
            .Where(p => p.Status == VideoProjectStatus.Rendered && p.OutputVideoPath != null);

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            query = query.Where(p => p.UserId == userId.Value);
        }

        var projects = await query
            .OrderByDescending(p => p.CompletedAt ?? p.UpdatedAt)
            .ToListAsync(ct);

        return projects
            .Select(p => new InternalRenderedProjectItemDto(
                p.Id,
                p.UserId,
                p.Title,
                p.OutputVideoPath,
                p.OutputDurationSeconds,
                p.GetTags(),
                p.CompletedAt))
            .ToList();
    }

    public async Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(
        Guid projectId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoPackageDto>.NotFound("Video project not found.");
        }

        var package = await _packageBuilder.BuildPackageAsync(project, ct);
        return VideoOperationResult<VideoPackageDto>.Ok(package);
    }

    public async Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(
        Guid projectId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return null;
        }

        var safeFileBase = string.Concat(project.Title
            .Select(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' || ch == ' ' ? ch : '_'))
            .Trim();
        if (string.IsNullOrWhiteSpace(safeFileBase))
        {
            safeFileBase = "subtitles";
        }
        var fileName = $"{safeFileBase}.srt";

        var edl = TryDeserialize<VideoEdl>(project.CurrentEdlJson);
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

        var savedSrtPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, $"projects/{project.Id:D}/output.srt");
        if (File.Exists(savedSrtPath))
        {
            var content = await File.ReadAllTextAsync(savedSrtPath, ct);
            if (!string.IsNullOrWhiteSpace(content))
            {
                return (content, fileName);
            }
        }

        return null;
    }

    public async Task<(string FullPath, string ContentType)?> ResolveMediaFileAsync(
        Guid projectId,
        string kind,
        Guid? assetId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return null;
        }

        string? relativePath = kind switch
        {
            "proxy" => project.ProxyVideoPath,
            "clip-proxy" when assetId.HasValue => project.SourceClips.FirstOrDefault(c => c.Id == assetId.Value)?.ProxyVideoPath,
            "output" => project.OutputVideoPath,
            "asset" when assetId.HasValue => project.VisualAssets.FirstOrDefault(a => a.Id == assetId.Value)?.FilePath,
            _ => null
        };

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var fullPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, relativePath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        var contentType = kind == "asset" ? "image/png" : "video/mp4";
        return (fullPath, contentType);
    }

    private async Task<VideoSourceClipDto> BuildSourceClipDtoAsync(
        Guid projectId,
        VideoSourceClip clip,
        CancellationToken ct)
    {
        var clipTranscript = await _packageBuilder.LoadTranscriptByPathAsync(clip.TranscriptPath, ct);
        var clipSilences = TryDeserialize<List<SilenceIntervalDto>>(clip.SilenceIntervalsJson) ?? [];
        var clipWaveform = TryDeserialize<List<double>>(clip.WaveformPeaksJson) ?? [];
        var clipRetakes = _edlBuilder.DetectRetakeClusters(clipTranscript);
        var clipProxyUrl = !string.IsNullOrWhiteSpace(clip.ProxyVideoPath)
            ? _signedUrlService.BuildSignedClipProxyUrl(projectId, clip.Id)
            : null;

        return new VideoSourceClipDto(
            clip.Id,
            clip.ClipIndex,
            clip.Title,
            clip.Status,
            clip.StatusMessage,
            clip.ErrorMessage,
            clip.DurationSeconds,
            clip.Width,
            clip.Height,
            clip.Fps,
            clipProxyUrl,
            clipSilences,
            clipWaveform,
            clipTranscript,
            clipRetakes,
            clip.CreatedAt);
    }

    private async Task<int> GetNextRevisionNumberAsync(Guid projectId, CancellationToken ct)
    {
        var maxRev = await _db.VideoEdlRevisions
            .Where(r => r.ProjectId == projectId)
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
            _logger.LogWarning(ex, "Failed deleting project directory {Path}.", path);
        }
    }

    private void TryDeleteRelativeFile(string rootPath, string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return;
        }

        try
        {
            var fullPath = VideoStoragePathHelper.ResolveSafePath(rootPath, relativePath);
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed deleting clip file {RelativePath}.", relativePath);
        }
    }
}
