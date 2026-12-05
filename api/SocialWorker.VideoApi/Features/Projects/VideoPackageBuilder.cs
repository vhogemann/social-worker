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

    public async Task<VideoPackageDto> BuildPackageAsync(VideoProject project, CancellationToken ct = default)
    {
        var transcript = await LoadTranscriptAsync(project, ct);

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
                var edl = TryDeserializeEdl(project.CurrentEdlJson);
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
                        }

                        timelineCursor += segDur;
                    }

                    if (orderedTexts.Count > 0)
                    {
                        transcript = new TranscriptDocumentDto(
                            project.TranscriptPath,
                            clipTranscripts.Values.Select(d => d.Language).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)),
                            Math.Round(timelineCursor, 3),
                            string.Join(" ", orderedTexts),
                            orderedSegments);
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

                        if (!string.IsNullOrWhiteSpace(clipDoc.Transcript))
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
                                line.Words));
                        }

                        offset += clip.DurationSeconds ?? clipDoc.Duration ?? 0;
                    }

                    transcript = new TranscriptDocumentDto(
                        project.TranscriptPath,
                        clipTranscripts.Values.Select(d => d.Language).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)),
                        Math.Round(offset, 3),
                        string.Join(" ", combinedTexts),
                        combinedSegments);
                }
            }
        }

        var assets = project.VisualAssets
            .OrderBy(a => a.CreatedAt)
            .Select(a => new VideoPackageAssetDto(
                a.Id,
                a.Kind,
                a.Title,
                VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, a.FilePath),
                a.Width,
                a.Height))
            .ToList();

        var resolvedOutputPath = string.IsNullOrWhiteSpace(project.OutputVideoPath)
            ? null
            : VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, project.OutputVideoPath);

        var resolvedProxyPath = string.IsNullOrWhiteSpace(project.ProxyVideoPath)
            ? null
            : VideoStoragePathHelper.ResolveSafePath(_options.VideosRootPath, project.ProxyVideoPath);

        return new VideoPackageDto(
            project.Id,
            project.UserId,
            project.Title,
            project.Status,
            project.Language,
            project.GetTags(),
            transcript?.Transcript ?? string.Empty,
            transcript?.Segments ?? [],
            assets,
            resolvedOutputPath,
            project.OutputDurationSeconds,
            resolvedProxyPath,
            project.CompletedAt);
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
