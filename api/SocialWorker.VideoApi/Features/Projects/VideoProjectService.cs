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
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Projects;

public interface IVideoProjectService
{
    Task<IReadOnlyList<VideoProjectSummaryDto>> ListAsync(Guid userId, VideoProjectStatus? status, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectSummaryDto>> CreateAsync(Guid userId, CreateVideoProjectRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(Guid userId, Guid projectId, CancellationToken ct = default);
    Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(Guid userId, Guid projectId, Guid? versionId, CancellationToken ct = default)
        => GetDetailAsync(userId, projectId, ct);
    Task<VideoOperationResult<VideoProjectSummaryDto>> UpdateMetadataAsync(Guid userId, Guid projectId, UpdateVideoProjectRequest request, CancellationToken ct = default);
    Task<VideoOperationResult<RegenerateVideoMetadataResponse>> RegenerateMetadataAsync(Guid userId, Guid projectId, Guid? versionId, RegenerateVideoMetadataRequest request, CancellationToken ct = default)
        => Task.FromResult(VideoOperationResult<RegenerateVideoMetadataResponse>.Fail("Metadata regeneration is not supported."));
    Task<VideoOperationResult<IReadOnlyDictionary<string, string>>> UpdateSpeakerNamesAsync(Guid userId, Guid projectId, UpdateSpeakerNamesRequest request, CancellationToken ct = default)
        => Task.FromResult(VideoOperationResult<IReadOnlyDictionary<string, string>>.Fail("Speaker naming is not supported."));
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
    Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(Guid projectId, Guid? versionId, CancellationToken ct = default)
        => GetPackageInternalAsync(projectId, ct);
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
    private readonly IVideoVersionService _versionService;
    private readonly ISignedMediaUrlService _signedUrlService;
    private readonly IBackgroundTaskQueue _taskQueue;
    private readonly IVideoMetadataGenerator? _metadataGenerator;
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
        IVideoCaptionBuilder? captionBuilder = null,
        IVideoVersionService? versionService = null,
        IVideoMetadataGenerator? metadataGenerator = null)
    {
        _db = db;
        _edlValidator = edlValidator;
        _edlBuilder = edlBuilder;
        _packageBuilder = packageBuilder;
        _captionBuilder = captionBuilder ?? new VideoCaptionBuilder();
        _signedUrlService = signedUrlService;
        _taskQueue = taskQueue;
        _metadataGenerator = metadataGenerator;
        _options = options.Value;
        _logger = logger;
        _versionService = versionService ?? new VideoVersionService(
            db,
            edlValidator,
            edlBuilder,
            new VideoVersionEdlDeriver(),
            packageBuilder,
            signedUrlService,
            taskQueue,
            options,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<VideoVersionService>.Instance,
            _captionBuilder);
    }

    public async Task<IReadOnlyList<VideoProjectSummaryDto>> ListAsync(
        Guid userId,
        VideoProjectStatus? status,
        CancellationToken ct = default)
    {
        var query = _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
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
                request.Tags,
                request.Description);

            var primaryVersion = VideoProjectVersion.CreatePrimaryFromProject(project);
            _db.VideoProjects.Add(project);
            _db.VideoProjectVersions.Add(primaryVersion);
            if (!project.Versions.Any(v => v.Id == primaryVersion.Id))
            {
                project.Versions.Add(primaryVersion);
            }
            await _db.SaveChangesAsync(ct);

            return VideoOperationResult<VideoProjectSummaryDto>.Ok(new VideoProjectSummaryDto(project));
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoProjectSummaryDto>.Fail(ex.Message);
        }
    }

    public Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default)
        => GetDetailAsync(userId, projectId, null, ct);

    public async Task<VideoOperationResult<VideoProjectDetailDto>> GetDetailAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.EdlRevisions)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoProjectDetailDto>.NotFound("Video project not found.");
        }

        var versions = project.Versions
            .OrderBy(v => v.VersionIndex)
            .ThenBy(v => v.CreatedAt)
            .ToList();

        if (versions.Count == 0)
        {
            versions.Add(VideoProjectVersion.CreatePrimaryFromProject(project));
        }

        var activeVersion = versionId.HasValue
            ? versions.FirstOrDefault(v => v.Id == versionId.Value)
            : (versions.FirstOrDefault(v => v.IsPrimary) ?? versions[0]);

        if (activeVersion is null)
        {
            return VideoOperationResult<VideoProjectDetailDto>.NotFound("Video version not found.");
        }

        var currentEdl = TryDeserialize<VideoEdl>(activeVersion.CurrentEdlJson);
        var silences = TryDeserialize<List<SilenceIntervalDto>>(project.SilenceIntervalsJson) ?? [];
        var waveform = TryDeserialize<List<double>>(project.WaveformPeaksJson) ?? [];
        var transcript = await _packageBuilder.LoadTranscriptAsync(project, ct);
        var retakeClusters = _edlBuilder.DetectRetakeClusters(transcript);

        var signedProxyUrl = !string.IsNullOrWhiteSpace(project.ProxyVideoPath)
            ? _signedUrlService.BuildSignedProxyUrl(project.Id)
            : null;

        var signedOutputUrl = !string.IsNullOrWhiteSpace(activeVersion.OutputVideoPath)
            ? (activeVersion.IsPrimary && !versionId.HasValue
                ? _signedUrlService.BuildSignedOutputUrl(project.Id)
                : _signedUrlService.BuildSignedVersionOutputUrl(project.Id, activeVersion.Id))
            : null;

        var assets = project.VisualAssets
            .OrderBy(a => a.CreatedAt)
            .Select(a => new VideoVisualAssetDto(a, _signedUrlService))
            .ToList();

        var revisions = project.EdlRevisions
            .Where(r => r.VersionId == activeVersion.Id || (activeVersion.IsPrimary && r.VersionId == null))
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

        var versionsById = new Dictionary<Guid, VideoProjectVersion>();
        foreach (var v in versions)
        {
            versionsById.TryAdd(v.Id, v);
        }
        var versionDtos = versionsById.Values
            .OrderBy(v => v.VersionIndex)
            .ThenBy(v => v.CreatedAt)
            .Select(v =>
            {
                int? parentRev = null;
                if (v.SourceVersionId.HasValue && versionsById.TryGetValue(v.SourceVersionId.Value, out var parent))
                {
                    parentRev = parent.CurrentEdlRevision;
                }

                return new VideoVersionSummaryDto(v, _signedUrlService, hasAnyTranscript, parentRev, _options.VideosRootPath);
            })
            .ToList();

        var activeVersionDto = versionDtos.First(v => v.Id == activeVersion.Id);
        var signedSubtitlesUrl = activeVersionDto.SignedSubtitlesUrl;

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
            signedSubtitlesUrl,
            activeVersion.Id,
            versionDtos,
            project.GetSpeakerNames()));
    }

    public async Task<VideoOperationResult<IReadOnlyDictionary<string, string>>> UpdateSpeakerNamesAsync(
        Guid userId,
        Guid projectId,
        UpdateSpeakerNamesRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<IReadOnlyDictionary<string, string>>.NotFound("Video project not found.");
        }

        project.UpdateSpeakerNames(request.SpeakerNames);
        await _db.SaveChangesAsync(ct);

        return VideoOperationResult<IReadOnlyDictionary<string, string>>.Ok(project.GetSpeakerNames());
    }

    public async Task<VideoOperationResult<VideoProjectSummaryDto>> UpdateMetadataAsync(
        Guid userId,
        Guid projectId,
        UpdateVideoProjectRequest request,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.Versions)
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
                request.Tags,
                request.Description);

            var primary = await _versionService.EnsurePrimaryVersionAsync(project, ct);
            primary.UpdateMetadata(
                null,
                null,
                request.GoalPrompt,
                request.AspectRatio,
                request.FramingMode,
                request.TargetDurationSeconds,
                request.Tags,
                project.SourceWidth,
                project.SourceHeight,
                request.Description);

            await _db.SaveChangesAsync(ct);
            return VideoOperationResult<VideoProjectSummaryDto>.Ok(new VideoProjectSummaryDto(project));
        }
        catch (ArgumentException ex)
        {
            return VideoOperationResult<VideoProjectSummaryDto>.Fail(ex.Message);
        }
    }

    public async Task<VideoOperationResult<RegenerateVideoMetadataResponse>> RegenerateMetadataAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        RegenerateVideoMetadataRequest request,
        CancellationToken ct = default)
    {
        if (!request.IncludeTitle && !request.IncludeDescription)
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.Fail("Select at least one of title or description to generate.");
        }

        if (_metadataGenerator is null)
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.Fail("Metadata generator is not configured.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.NotFound("Video project not found.");
        }

        var primary = await _versionService.EnsurePrimaryVersionAsync(project, ct);
        var targetVersion = versionId.HasValue
            ? project.Versions.FirstOrDefault(v => v.Id == versionId.Value)
            : primary;

        if (targetVersion is null)
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.NotFound("Video version not found.");
        }

        var package = await _packageBuilder.BuildPackageAsync(project, targetVersion, ct);
        if (string.IsNullOrWhiteSpace(package.TranscriptText) && package.TranscriptSegments.Count == 0)
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.Fail(
                "Transcript is not available yet. Complete ingestion before generating title and description.");
        }

        var durationSeconds = package.OutputDurationSeconds
            ?? package.TranscriptSegments.LastOrDefault()?.End
            ?? project.SourceDurationSeconds;

        var generated = await _metadataGenerator.GenerateAsync(
            new VideoMetadataGenerationContext(
                project,
                targetVersion,
                package.TranscriptText,
                package.TranscriptSegments,
                durationSeconds,
                request.Instructions),
            ct);

        if (generated is null
            || (request.IncludeTitle && string.IsNullOrWhiteSpace(generated.Title) && request.IncludeDescription && string.IsNullOrWhiteSpace(generated.Description))
            || (request.IncludeTitle && !request.IncludeDescription && string.IsNullOrWhiteSpace(generated.Title))
            || (!request.IncludeTitle && request.IncludeDescription && string.IsNullOrWhiteSpace(generated.Description)))
        {
            return VideoOperationResult<RegenerateVideoMetadataResponse>.Fail(
                "Failed to generate video title and description from the configured LLM.");
        }

        var generatedTitle = request.IncludeTitle ? generated.Title : null;
        var generatedDescription = request.IncludeDescription ? generated.Description : null;

        if (targetVersion.IsPrimary)
        {
            project.ApplyGeneratedMetadata(generatedTitle, generatedDescription, overwriteTitle: request.IncludeTitle);
            targetVersion.ApplyGeneratedMetadata(null, generatedDescription, overwriteTitle: false);
        }
        else
        {
            targetVersion.ApplyGeneratedMetadata(generatedTitle, generatedDescription, overwriteTitle: request.IncludeTitle);
        }

        await _db.SaveChangesAsync(ct);

        var effectiveTitle = targetVersion.IsPrimary ? project.Title : targetVersion.Title;
        var effectiveDescription = targetVersion.IsPrimary ? project.Description : targetVersion.Description;

        return VideoOperationResult<RegenerateVideoMetadataResponse>.Ok(new RegenerateVideoMetadataResponse(
            effectiveTitle,
            effectiveDescription,
            targetVersion.Id,
            targetVersion.IsPrimary));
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

    public Task<VideoOperationResult<VideoEdlRevisionDto>> UpdateEdlAsync(
        Guid userId,
        Guid projectId,
        UpdateEdlRequest request,
        CancellationToken ct = default)
        => _versionService.UpdateEdlAsync(userId, projectId, null, request, ct);

    public Task<VideoOperationResult<VideoEdlRevisionDto>> RestoreRevisionAsync(
        Guid userId,
        Guid projectId,
        int revisionNumber,
        CancellationToken ct = default)
        => _versionService.RestoreRevisionAsync(userId, projectId, null, revisionNumber, ct);

    public Task<VideoOperationResult<VideoEdlRevisionDto>> RebuildBaselineEdlAsync(
        Guid userId,
        Guid projectId,
        RebuildBaselineRequest? request = null,
        CancellationToken ct = default)
        => _versionService.RebuildBaselineEdlAsync(userId, projectId, null, request, ct);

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
            .Include(p => p.Versions)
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

        if (VideoClipEdlHelper.AnyVersionUsesClip(project, clipId))
        {
            return VideoOperationResult<bool>.Fail("Clip is referenced by active EDL segments in one or more project versions. Remove those cuts from the timeline first.");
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
        var res = await _versionService.TriggerRenderAsync(userId, projectId, null, request, ct);
        if (!res.IsSuccess || res.Value is null)
        {
            return res.IsNotFound
                ? VideoOperationResult<RenderQueuedResponse>.NotFound(res.Error!)
                : VideoOperationResult<RenderQueuedResponse>.Fail(res.Error!);
        }

        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        return project is null
            ? VideoOperationResult<RenderQueuedResponse>.NotFound("Video project not found.")
            : VideoOperationResult<RenderQueuedResponse>.Ok(new RenderQueuedResponse(res.Value.TaskId, new VideoProjectSummaryDto(project)));
    }

    public async Task<IReadOnlyList<InternalRenderedProjectItemDto>> ListRenderedInternalAsync(
        Guid? userId,
        CancellationToken ct = default)
    {
        var versionsQuery = _db.VideoProjectVersions
            .AsNoTracking()
            .Include(v => v.Project)
            .Where(v => v.Status == VideoVersionStatus.Rendered && v.OutputVideoPath != null);

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            versionsQuery = versionsQuery.Where(v => v.Project != null && v.Project.UserId == userId.Value);
        }

        var renderedVersions = await versionsQuery
            .OrderByDescending(v => v.CompletedAt ?? v.UpdatedAt)
            .ToListAsync(ct);

        var items = new List<InternalRenderedProjectItemDto>();
        var coveredProjectIds = new HashSet<Guid>();

        foreach (var version in renderedVersions)
        {
            if (version.Project is null)
            {
                continue;
            }

            if (version.IsPrimary)
            {
                coveredProjectIds.Add(version.ProjectId);
            }

            var mergedTags = version.Project.GetTags()
                .Concat(version.GetTags())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            items.Add(new InternalRenderedProjectItemDto(
                version.ProjectId,
                version.Project.UserId,
                version.Project.Title,
                version.OutputVideoPath,
                version.OutputDurationSeconds,
                mergedTags,
                version.CompletedAt,
                version.Id,
                version.Title,
                version.AspectRatio,
                version.Kind,
                version.IsPrimary));
        }

        var legacyQuery = _db.VideoProjects
            .AsNoTracking()
            .Where(p => p.Status == VideoProjectStatus.Rendered && p.OutputVideoPath != null);

        if (userId.HasValue && userId.Value != Guid.Empty)
        {
            legacyQuery = legacyQuery.Where(p => p.UserId == userId.Value);
        }

        var legacyProjects = await legacyQuery.ToListAsync(ct);
        foreach (var p in legacyProjects)
        {
            if (coveredProjectIds.Contains(p.Id))
            {
                continue;
            }

            if (renderedVersions.Any(v => v.ProjectId == p.Id && v.IsPrimary))
            {
                continue;
            }

            items.Add(new InternalRenderedProjectItemDto(
                p.Id,
                p.UserId,
                p.Title,
                p.OutputVideoPath,
                p.OutputDurationSeconds,
                p.GetTags(),
                p.CompletedAt,
                p.Id,
                "Main Edit",
                p.AspectRatio,
                VideoVersionKind.Main,
                true));
        }

        return items;
    }

    public Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(
        Guid projectId,
        CancellationToken ct = default)
        => GetPackageInternalAsync(projectId, null, ct);

    public async Task<VideoOperationResult<VideoPackageDto>> GetPackageInternalAsync(
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoPackageDto>.NotFound("Video project not found.");
        }

        VideoProjectVersion? targetVersion = null;
        if (versionId.HasValue)
        {
            targetVersion = project.Versions.FirstOrDefault(v => v.Id == versionId.Value);
            if (targetVersion is null && versionId.Value != project.Id)
            {
                return VideoOperationResult<VideoPackageDto>.NotFound("Video version not found.");
            }
        }

        targetVersion ??= project.Versions.FirstOrDefault(v => v.IsPrimary)
            ?? VideoProjectVersion.CreatePrimaryFromProject(project);

        var package = await _packageBuilder.BuildPackageAsync(project, targetVersion, ct);
        return VideoOperationResult<VideoPackageDto>.Ok(package);
    }

    public Task<(string Content, string FileName)?> BuildSubtitlesSrtAsync(
        Guid projectId,
        CancellationToken ct = default)
        => _versionService.BuildSubtitlesSrtAsync(projectId, null, ct);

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

        string? relativePath;
        string contentType;
        if (kind == "asset" && assetId.HasValue)
        {
            var asset = project.VisualAssets.FirstOrDefault(a => a.Id == assetId.Value);
            relativePath = asset?.FilePath;
            contentType = ResolveAssetContentType(asset?.MimeType, relativePath);
        }
        else if (kind == "asset-poster" && assetId.HasValue)
        {
            var asset = project.VisualAssets.FirstOrDefault(a => a.Id == assetId.Value);
            if (!string.IsNullOrWhiteSpace(asset?.PosterFilePath))
            {
                relativePath = asset.PosterFilePath;
                contentType = "image/png";
            }
            else if (asset is not null && asset.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                relativePath = asset.FilePath;
                contentType = ResolveAssetContentType(asset.MimeType, relativePath);
            }
            else
            {
                return null;
            }
        }
        else
        {
            relativePath = kind switch
            {
                "proxy" => project.ProxyVideoPath,
                "clip-proxy" when assetId.HasValue => project.SourceClips.FirstOrDefault(c => c.Id == assetId.Value)?.ProxyVideoPath,
                "output" => project.OutputVideoPath,
                _ => null
            };
            contentType = "video/mp4";
        }

        if (string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var fullPath = VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, relativePath);
        if (!File.Exists(fullPath))
        {
            return null;
        }

        return (fullPath, contentType);
    }

    private static string ResolveAssetContentType(string? mimeType, string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(mimeType))
        {
            return mimeType.Trim();
        }

        var ext = Path.GetExtension(filePath ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".webm" => "video/webm",
            ".mov" => "video/quicktime",
            ".mp4" => "video/mp4",
            ".webp" => "image/webp",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            _ => "image/png"
        };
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
