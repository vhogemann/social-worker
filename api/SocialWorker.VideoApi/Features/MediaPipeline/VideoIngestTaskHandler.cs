using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed class VideoIngestTaskHandler : BackgroundTaskHandlerBase<VideoIngestTaskPayload>
{
    public const string TaskTypeName = "video-ingest";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEngineClient _videoEngine;
    private readonly ITranscriberClient _transcriber;
    private readonly IVideoBaselineEdlBuilder _edlBuilder;
    private readonly IVideoEdlValidator _edlValidator;
    private readonly IVideoMetadataGenerator? _metadataGenerator;
    private readonly VideoStudioOptions _options;
    private readonly ILogger<VideoIngestTaskHandler> _logger;

    public VideoIngestTaskHandler(
        VideoStudioDbContext db,
        IVideoEngineClient videoEngine,
        ITranscriberClient transcriber,
        IVideoBaselineEdlBuilder edlBuilder,
        IVideoEdlValidator edlValidator,
        IOptions<VideoStudioOptions> options,
        ILogger<VideoIngestTaskHandler> logger,
        IVideoMetadataGenerator? metadataGenerator = null)
    {
        _db = db;
        _videoEngine = videoEngine;
        _transcriber = transcriber;
        _edlBuilder = edlBuilder;
        _edlValidator = edlValidator;
        _metadataGenerator = metadataGenerator;
        _options = options.Value;
        _logger = logger;
    }

    public override string TaskType => TaskTypeName;
    public override TimeSpan DefaultLeaseTimeout => TimeSpan.FromMinutes(30);

    public override async Task<TaskResult> ExecuteAsync(
        VideoIngestTaskPayload payload,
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

        var clip = payload.ClipId.HasValue
            ? project.SourceClips.FirstOrDefault(c => c.Id == payload.ClipId.Value)
            : project.SourceClips.OrderBy(c => c.ClipIndex).FirstOrDefault();

        if (clip is null && !payload.ClipId.HasValue && !string.IsNullOrWhiteSpace(project.RawVideoPath))
        {
            clip = VideoSourceClip.Create(project.Id, 1, project.Title);
            clip.MarkRawUploaded(project.RawVideoPath);
            _db.VideoSourceClips.Add(clip);
            project.SourceClips.Add(clip);
            await _db.SaveChangesAsync(ct);
        }

        var rawVideoPath = clip?.RawVideoPath ?? project.RawVideoPath;
        if (string.IsNullOrWhiteSpace(rawVideoPath))
        {
            return TaskResult.Fatal($"Video project '{payload.ProjectId}' has no uploaded raw video.");
        }

        var isInitialProjectIngest = project.CurrentEdlRevision == 0;
        var useClipSubfolder = clip is not null &&
            (clip.ClipIndex > 1 || (clip.RawVideoPath?.Contains("/clips/", StringComparison.Ordinal) ?? false));

        try
        {
            clip?.MarkIngesting("Analyzing audio, silence intervals, and building streaming proxy...");
            if (isInitialProjectIngest)
            {
                project.MarkIngesting("Analyzing audio, silence intervals, and building streaming proxy...");
            }
            await _db.SaveChangesAsync(ct);

            var audioPath = useClipSubfolder
                ? $"projects/{project.Id:D}/clips/{clip!.Id:D}/audio.wav"
                : $"projects/{project.Id:D}/audio.wav";
            var proxyPath = useClipSubfolder
                ? $"projects/{project.Id:D}/clips/{clip!.Id:D}/proxy.mp4"
                : $"projects/{project.Id:D}/proxy.mp4";

            var analyzeResult = await _videoEngine.AnalyzeAsync(new VideoEngineAnalyzeRequest(
                rawVideoPath,
                audioPath,
                proxyPath), ct);

            var silencesJson = JsonSerializer.Serialize(analyzeResult.SilenceIntervals, JsonOptions);
            var waveformJson = JsonSerializer.Serialize(analyzeResult.WaveformPeaks, JsonOptions);

            clip?.ApplyAnalysisResults(
                analyzeResult.Probe.Duration,
                analyzeResult.Probe.Width,
                analyzeResult.Probe.Height,
                analyzeResult.Probe.Fps,
                analyzeResult.AudioPath,
                analyzeResult.ProxyPath,
                silencesJson,
                waveformJson);

            if (clip is null || clip.ClipIndex == 1 || !project.SourceDurationSeconds.HasValue)
            {
                project.ApplyAnalysisResults(
                    analyzeResult.Probe.Duration,
                    analyzeResult.Probe.Width,
                    analyzeResult.Probe.Height,
                    analyzeResult.Probe.Fps,
                    analyzeResult.AudioPath,
                    analyzeResult.ProxyPath,
                    silencesJson,
                    waveformJson);
            }

            clip?.MarkIngesting("Transcribing audio with word-level timestamps...");
            if (isInitialProjectIngest)
            {
                project.MarkIngesting("Transcribing audio with word-level timestamps...");
            }
            await _db.SaveChangesAsync(ct);
            await context.ExtendLockAsync(TimeSpan.FromMinutes(20), ct);

            var transcriptRelativePath = useClipSubfolder
                ? $"projects/{project.Id:D}/clips/{clip!.Id:D}/transcript.json"
                : $"projects/{project.Id:D}/transcript.json";
            var transcriptFullPath = VideoStoragePathHelper.ResolveSafePath(_options.TranscriptsRootPath, transcriptRelativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(transcriptFullPath)!);

            var transcribeResult = await _transcriber.TranscribeFileAsync(new TranscriberFileRequest(
                analyzeResult.AudioPath,
                transcriptRelativePath,
                project.Language,
                WordTimestamps: true,
                Diarize: true), ct);

            if (!string.Equals(transcribeResult.Status, "success", StringComparison.OrdinalIgnoreCase))
            {
                var err = transcribeResult.Error ?? "Transcription failed.";
                clip?.MarkFailed(err);
                if (isInitialProjectIngest)
                {
                    project.MarkFailed(err);
                }
                await _db.SaveChangesAsync(ct);
                return TaskResult.Fatal(err);
            }

            var effectiveTranscriptRel = string.IsNullOrWhiteSpace(transcribeResult.TranscriptPath)
                ? transcriptRelativePath
                : transcribeResult.TranscriptPath;

            clip?.MarkReady(effectiveTranscriptRel);

            TranscriptDocumentDto? transcriptDoc = null;
            var resolvedTranscriptFull = VideoStoragePathHelper.ResolveSafePath(_options.TranscriptsRootPath, effectiveTranscriptRel);
            if (File.Exists(resolvedTranscriptFull))
            {
                await using var fs = File.OpenRead(resolvedTranscriptFull);
                transcriptDoc = await JsonSerializer.DeserializeAsync<TranscriptDocumentDto>(fs, JsonOptions, ct);
            }

            var primary = project.Versions.FirstOrDefault(v => v.IsPrimary);
            if (primary is null)
            {
                primary = VideoProjectVersion.CreatePrimaryFromProject(project);
                _db.VideoProjectVersions.Add(primary);
                if (!project.Versions.Any(v => v.Id == primary.Id))
                {
                    project.Versions.Add(primary);
                }
            }

            primary.ResolveAspectRatioIfAuto(analyzeResult.Probe.Width, analyzeResult.Probe.Height);

            if (string.IsNullOrWhiteSpace(primary.CurrentEdlJson))
            {
                var baselineEdl = _edlBuilder.BuildBaseline(
                    project,
                    analyzeResult.Probe.Duration,
                    analyzeResult.SilenceIntervals,
                    transcriptDoc);

                var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, baselineEdl, project);
                var edlJson = JsonSerializer.Serialize(baselineEdl, JsonOptions);
                var nextRev = primary.CurrentEdlRevision + 1;

                if (_metadataGenerator is not null
                    && transcriptDoc is not null
                    && (!string.IsNullOrWhiteSpace(transcriptDoc.Transcript) || transcriptDoc.Segments.Count > 0)
                    && (project.HasPlaceholderTitle() || string.IsNullOrWhiteSpace(project.Description)))
                {
                    project.MarkIngesting("Generating video title and description...");
                    await _db.SaveChangesAsync(ct);

                    var (timelineSegments, timelineText, timelineDuration) = BuildTimelineTranscriptForEdl(
                        baselineEdl,
                        transcriptDoc,
                        validation.IsValid ? validation.EstimatedDurationSeconds : analyzeResult.Probe.Duration);

                    try
                    {
                        var generated = await _metadataGenerator.GenerateAsync(
                            new VideoMetadataGenerationContext(
                                project,
                                primary,
                                timelineText,
                                timelineSegments,
                                timelineDuration),
                            ct);

                        if (generated is not null)
                        {
                            var applyTitle = project.HasPlaceholderTitle() ? generated.Title : null;
                            var applyDescription = string.IsNullOrWhiteSpace(project.Description) ? generated.Description : null;
                            project.ApplyGeneratedMetadata(applyTitle, applyDescription, overwriteTitle: false);
                            primary.ApplyGeneratedMetadata(null, project.Description, overwriteTitle: false);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger.LogError(ex, "Failed generating title and description during ingest for video project {ProjectId}.", project.Id);
                    }
                }

                var revision = VideoEdlRevision.Create(
                    project.Id,
                    nextRev,
                    VideoEdlRevisionAuthor.Baseline,
                    "Baseline rough cut (silence trimmed + retake hints)",
                    edlJson,
                    validation.IsValid ? validation.EstimatedDurationSeconds : analyzeResult.Probe.Duration,
                    primary.Id);

                _db.VideoEdlRevisions.Add(revision);
                primary.ApplyEdlRevision(edlJson, nextRev);
                project.ApplyTranscriptAndInitialEdl(
                    effectiveTranscriptRel,
                    transcribeResult.Language ?? transcriptDoc?.Language,
                    edlJson,
                    nextRev);
                project.SyncFromPrimaryVersion(primary);
            }
            else if (clip is not null)
            {
                var existingEdl = JsonSerializer.Deserialize<VideoEdl>(primary.CurrentEdlJson, JsonOptions);
                if (existingEdl is not null && !existingEdl.Segments.Any(s => s.ClipId == clip.Id))
                {
                    var nextSegNum = VideoClipEdlHelper.ResolveNextSegmentNumber(existingEdl);
                    var appendedSegments = _edlBuilder.BuildClipSegments(
                        clip.Id,
                        analyzeResult.Probe.Duration,
                        analyzeResult.SilenceIntervals,
                        transcriptDoc,
                        nextSegNum);

                    if (appendedSegments.Count > 0)
                    {
                        var updatedEdl = existingEdl with
                        {
                            Segments = [.. existingEdl.Segments, .. appendedSegments]
                        };
                        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
                        var validation = VideoClipEdlHelper.ValidateEdlForProject(_edlValidator, updatedEdl, project, knownAssets);
                        if (validation.IsValid)
                        {
                            var edlJson = JsonSerializer.Serialize(updatedEdl, JsonOptions);
                            var nextRev = primary.CurrentEdlRevision + 1;
                            var revision = VideoEdlRevision.Create(
                                project.Id,
                                nextRev,
                                VideoEdlRevisionAuthor.Baseline,
                                $"Added Clip {clip.ClipIndex}: {clip.Title}",
                                edlJson,
                                validation.EstimatedDurationSeconds,
                                primary.Id);

                            _db.VideoEdlRevisions.Add(revision);
                            primary.ApplyEdlRevision(edlJson, nextRev);
                            project.SyncFromPrimaryVersion(primary);
                        }
                    }
                }
            }

            await _db.SaveChangesAsync(ct);
            return TaskResult.Success();
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Transient HTTP error ingesting video project {ProjectId}.", payload.ProjectId);
            clip?.MarkIngesting($"Waiting on media service retry: {ex.Message}");
            if (isInitialProjectIngest)
            {
                project.MarkIngesting($"Waiting on media service retry: {ex.Message}");
            }
            await _db.SaveChangesAsync(ct);
            return TaskResult.Retry(TimeSpan.FromSeconds(15), ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Fatal ingest failure for video project {ProjectId}.", payload.ProjectId);
            clip?.MarkFailed($"Ingest failed: {ex.Message}");
            if (isInitialProjectIngest)
            {
                project.MarkFailed($"Ingest failed: {ex.Message}");
            }
            await _db.SaveChangesAsync(ct);
            return TaskResult.Fatal(ex.Message);
        }
    }

    private static (IReadOnlyList<TranscriptSegmentDto> Segments, string Text, double Duration) BuildTimelineTranscriptForEdl(
        VideoEdl edl,
        TranscriptDocumentDto transcript,
        double fallbackDuration)
    {
        if (edl.Segments.Count == 0 || transcript.Segments.Count == 0)
        {
            return (transcript.Segments, transcript.Transcript ?? string.Empty, fallbackDuration);
        }

        var orderedSegments = new List<TranscriptSegmentDto>();
        var orderedTexts = new List<string>();
        double timelineCursor = 0;

        foreach (var seg in edl.Segments)
        {
            var segDur = Math.Max(0, seg.SourceEnd - seg.SourceStart);
            foreach (var line in transcript.Segments)
            {
                if (line.End > seg.SourceStart + 0.05 && line.Start < seg.SourceEnd - 0.05)
                {
                    var text = line.Text.Trim();
                    if (!string.IsNullOrEmpty(text))
                    {
                        orderedTexts.Add(text);
                    }

                    var offsetStart = Math.Max(0, line.Start - seg.SourceStart);
                    var offsetEnd = Math.Min(segDur, line.End - seg.SourceStart);
                    orderedSegments.Add(new TranscriptSegmentDto(
                        orderedSegments.Count,
                        Math.Round(timelineCursor + offsetStart, 3),
                        Math.Round(timelineCursor + Math.Max(offsetStart, offsetEnd), 3),
                        line.Text,
                        line.Words));
                }
            }

            timelineCursor += segDur;
        }

        if (orderedSegments.Count == 0)
        {
            return (transcript.Segments, transcript.Transcript ?? string.Empty, fallbackDuration);
        }

        return (orderedSegments, string.Join(" ", orderedTexts), Math.Round(timelineCursor, 3));
    }
}
