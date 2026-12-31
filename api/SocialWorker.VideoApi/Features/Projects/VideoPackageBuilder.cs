using System.Text.Json;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Projects;

public interface IVideoPackageBuilder
{
    Task<TranscriptDocumentDto?> LoadTranscriptAsync(VideoProject project, CancellationToken ct = default);
    Task<TranscriptDocumentDto?> LoadTranscriptByPathAsync(string? transcriptPath, CancellationToken ct = default);
    Task<VideoPackageDto> BuildPackageAsync(VideoProject project, CancellationToken ct = default);
    Task<VideoPackageDto> BuildPackageAsync(VideoProject project, VideoProjectVersion? version, CancellationToken ct = default)
        => BuildPackageAsync(project, ct);
}

public sealed class VideoPackageBuilder : IVideoPackageBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly VideoStudioOptions _options;
    private readonly ILogger<VideoPackageBuilder> _logger;

    public VideoPackageBuilder(
        IOptions<VideoStudioOptions> options,
        ILogger<VideoPackageBuilder> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task<TranscriptDocumentDto?> LoadTranscriptAsync(VideoProject project, CancellationToken ct = default)
        => LoadTranscriptByPathAsync(project.TranscriptPath, ct);

    public async Task<TranscriptDocumentDto?> LoadTranscriptByPathAsync(string? transcriptPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(transcriptPath))
        {
            return null;
        }

        try
        {
            var fullPath = VideoStoragePathHelper.ResolveSafePath(_options.TranscriptsRootPath, transcriptPath);
            if (!File.Exists(fullPath))
            {
                return null;
            }

            await using var fs = File.OpenRead(fullPath);
            return await JsonSerializer.DeserializeAsync<TranscriptDocumentDto>(fs, JsonOptions, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed reading transcript at path {TranscriptPath}.", transcriptPath);
            return null;
        }
    }

    public Task<VideoPackageDto> BuildPackageAsync(VideoProject project, CancellationToken ct = default)
        => BuildPackageAsync(project, null, ct);

    public async Task<VideoPackageDto> BuildPackageAsync(
        VideoProject project,
        VideoProjectVersion? version,
        CancellationToken ct = default)
    {
        var transcript = await LoadTranscriptAsync(project, ct);
        var speakerNames = project.GetSpeakerNames();
        var activeEdlJson = version?.CurrentEdlJson ?? project.CurrentEdlJson;
        var edl = TryDeserializeEdl(activeEdlJson);

        if (project.SourceClips.Count > 0)
        {
            var clipTranscripts = new Dictionary<Guid, TranscriptDocumentDto>();
            foreach (var clip in project.SourceClips.OrderBy(c => c.ClipIndex))
            {
                var doc = await LoadTranscriptByPathAsync(clip.TranscriptPath, ct);
                if (doc is not null)
                {
                    clipTranscripts[clip.Id] = doc;
                }
            }

            if (clipTranscripts.Count > 0)
            {
                if (edl is not null && edl.Segments.Count > 0)
                {
                    var orderedSegments = new List<TranscriptSegmentDto>();
                    var orderedTexts = new List<string>();
                    var defaultClipId = project.SourceClips.OrderBy(c => c.ClipIndex).First().Id;
                    double timelineCursor = 0;

                    foreach (var seg in edl.Segments)
                    {
                        var segDur = Math.Max(0, seg.SourceEnd - seg.SourceStart);
                        var clipId = seg.ClipId ?? defaultClipId;
                        if (clipTranscripts.TryGetValue(clipId, out var clipDoc))
                        {
                            foreach (var line in clipDoc.Segments)
                            {
                                if (line.End > seg.SourceStart + 0.05 && line.Start < seg.SourceEnd - 0.05)
                                {
                                    var text = line.Text.Trim();
                                    if (!string.IsNullOrEmpty(text))
                                    {
                                        orderedTexts.Add(VideoSpeakerHelper.FormatPrefixedLine(text, line.Speaker, speakerNames));
                                    }
                                    var offsetStart = Math.Max(0, line.Start - seg.SourceStart);
                                    var offsetEnd = Math.Min(segDur, line.End - seg.SourceStart);
                                    orderedSegments.Add(new TranscriptSegmentDto(
                                        orderedSegments.Count,
                                        Math.Round(timelineCursor + offsetStart, 3),
                                        Math.Round(timelineCursor + Math.Max(offsetStart, offsetEnd), 3),
                                        line.Text,
                                        line.Words,
                                        line.Speaker));
                                }
                            }
                        }

                        timelineCursor += segDur;
                    }

                    if (orderedTexts.Count > 0 || (version is not null && !version.IsPrimary))
                    {
                        var combinedSpeakers = orderedSegments
                            .Select(s => s.Speaker)
                            .Where(s => !string.IsNullOrWhiteSpace(s))
                            .Select(s => s!)
                            .Distinct()
                            .ToList();
                        transcript = new TranscriptDocumentDto(
                            project.TranscriptPath,
                            clipTranscripts.Values.Select(d => d.Language).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)),
                            Math.Round(timelineCursor, 3),
                            string.Join(" ", orderedTexts),
                            orderedSegments,
                            combinedSpeakers.Count > 0 ? combinedSpeakers : null);
                    }
                }
                else
                {
                    var combinedSegments = new List<TranscriptSegmentDto>();
                    var combinedTexts = new List<string>();
                    double offset = 0;
                    foreach (var clip in project.SourceClips.OrderBy(c => c.ClipIndex))
                    {
                        if (!clipTranscripts.TryGetValue(clip.Id, out var clipDoc))
                        {
                            continue;
                        }

                        if (clipDoc.Segments.Any(s => !string.IsNullOrWhiteSpace(s.Speaker)))
                        {
                            foreach (var line in clipDoc.Segments)
                            {
                                var lineText = line.Text.Trim();
                                if (!string.IsNullOrEmpty(lineText))
                                {
                                    combinedTexts.Add(VideoSpeakerHelper.FormatPrefixedLine(lineText, line.Speaker, speakerNames));
                                }
                            }
                        }
                        else if (!string.IsNullOrWhiteSpace(clipDoc.Transcript))
                        {
                            combinedTexts.Add(clipDoc.Transcript.Trim());
                        }

                        foreach (var line in clipDoc.Segments)
                        {
                            combinedSegments.Add(new TranscriptSegmentDto(
                                combinedSegments.Count,
                                Math.Round(offset + line.Start, 3),
                                Math.Round(offset + line.End, 3),
                                line.Text,
                                line.Words,
                                line.Speaker));
                        }

                        offset += clip.DurationSeconds ?? clipDoc.Duration ?? 0;
                    }

                    var allSpeakers = combinedSegments
                        .Select(s => s.Speaker)
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .Select(s => s!)
                        .Distinct()
                        .ToList();
                    transcript = new TranscriptDocumentDto(
                        project.TranscriptPath,
                        clipTranscripts.Values.Select(d => d.Language).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)),
                        Math.Round(offset, 3),
                        string.Join(" ", combinedTexts),
                        combinedSegments,
                        allSpeakers.Count > 0 ? allSpeakers : null);
                }
            }
        }
        else if (transcript is not null && edl is not null && edl.Segments.Count > 0 && version is not null && !version.IsPrimary)
        {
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
                            orderedTexts.Add(VideoSpeakerHelper.FormatPrefixedLine(text, line.Speaker, speakerNames));
                        }
                        var offsetStart = Math.Max(0, line.Start - seg.SourceStart);
                        var offsetEnd = Math.Min(segDur, line.End - seg.SourceStart);
                        orderedSegments.Add(new TranscriptSegmentDto(
                            orderedSegments.Count,
                            Math.Round(timelineCursor + offsetStart, 3),
                            Math.Round(timelineCursor + Math.Max(offsetStart, offsetEnd), 3),
                            line.Text,
                            line.Words,
                            line.Speaker));
                    }
                }

                timelineCursor += segDur;
            }

            var slicedSpeakers = orderedSegments
                .Select(s => s.Speaker)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s!)
                .Distinct()
                .ToList();
            transcript = new TranscriptDocumentDto(
                transcript.FilePath,
                transcript.Language,
                Math.Round(timelineCursor, 3),
                string.Join(" ", orderedTexts),
                orderedSegments,
                slicedSpeakers.Count > 0 ? slicedSpeakers : null);
        }

        var referencedAssetIds = edl?.Overlays
            .Where(o => o.MediaAssetId.HasValue)
            .Select(o => o.MediaAssetId!.Value)
            .ToHashSet() ?? [];

        var filteredAssets = version is not null && !version.IsPrimary
            ? project.VisualAssets.Where(a => referencedAssetIds.Contains(a.Id))
            : (referencedAssetIds.Count > 0
                ? project.VisualAssets.Where(a => referencedAssetIds.Contains(a.Id))
                : project.VisualAssets);

        var assets = filteredAssets
            .OrderBy(a => a.CreatedAt)
            .Select(a => new VideoPackageAssetDto(
                a.Id,
                a.Kind,
                a.Title,
                VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, a.FilePath),
                a.Width,
                a.Height,
                a.MimeType,
                !string.IsNullOrWhiteSpace(a.PosterFilePath)
                    ? VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, a.PosterFilePath)
                    : null))
            .ToList();

        var effectiveOutputPath = version is not null ? version.OutputVideoPath : project.OutputVideoPath;
        var resolvedOutputPath = string.IsNullOrWhiteSpace(effectiveOutputPath)
            ? null
            : VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, effectiveOutputPath);

        var resolvedProxyPath = string.IsNullOrWhiteSpace(project.ProxyVideoPath)
            ? null
            : VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, project.ProxyVideoPath);

        var mergedTags = version is not null
            ? project.GetTags()
                .Concat(version.GetTags())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()
            : project.GetTags();

        var effectiveAspect = version?.AspectRatio ?? project.AspectRatio;
        if (effectiveAspect == VideoAspectRatio.Auto)
        {
            effectiveAspect = edl?.AspectRatio == "9:16"
                ? VideoAspectRatio.Portrait9x16
                : VideoAspectRatio.Landscape16x9;
        }

        return new VideoPackageDto(
            project.Id,
            project.UserId,
            project.Title,
            project.Status,
            project.Language,
            mergedTags,
            transcript?.Transcript ?? string.Empty,
            transcript?.Segments ?? [],
            assets,
            resolvedOutputPath,
            version is not null ? version.OutputDurationSeconds : project.OutputDurationSeconds,
            resolvedProxyPath,
            version is not null ? version.CompletedAt : project.CompletedAt,
            version?.Id ?? project.Id,
            version?.Title ?? "Main Edit",
            effectiveAspect,
            version?.Kind ?? VideoVersionKind.Main,
            version?.IsPrimary ?? true,
            version?.Description ?? project.Description);
    }

    private static VideoEdl? TryDeserializeEdl(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<VideoEdl>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
