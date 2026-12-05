using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Edl.Services;

public sealed record BaselineEdlBuildOptions(
    double? MinWordGapSeconds = null,
    int? LeadPadMs = null,
    int? TrailPadMs = null);

public sealed record ClipBaselineInput(
    Guid ClipId,
    int ClipIndex,
    string Title,
    double DurationSeconds,
    IReadOnlyList<SilenceIntervalDto> SilenceIntervals,
    TranscriptDocumentDto? Transcript);

public interface IVideoBaselineEdlBuilder
{
    VideoEdl BuildBaseline(
        VideoProject project,
        double sourceDurationSeconds,
        IReadOnlyList<SilenceIntervalDto> silenceIntervals,
        TranscriptDocumentDto? transcript,
        BaselineEdlBuildOptions? overrides = null);

    VideoEdl BuildMultiClipBaseline(
        VideoProject project,
        IReadOnlyList<ClipBaselineInput> clips,
        BaselineEdlBuildOptions? overrides = null);

    List<VideoEdlSegment> BuildClipSegments(
        Guid? clipId,
        double sourceDurationSeconds,
        IReadOnlyList<SilenceIntervalDto> silenceIntervals,
        TranscriptDocumentDto? transcript,
        int startSegmentNumber = 1,
        BaselineEdlBuildOptions? overrides = null);

    IReadOnlyList<RetakeClusterHint> DetectRetakeClusters(TranscriptDocumentDto? transcript);
}

public sealed partial class VideoBaselineEdlBuilder : IVideoBaselineEdlBuilder
{
    private const double MinRemovableSilenceSeconds = 0.15;
    private const double MinSegmentDurationSeconds = 0.25;
    private const double MergeGapSeconds = 0.12;
    private const double RetakeMaxGapSeconds = 20.0;
    private const double RetakeSimilarityThreshold = 0.55;

    private readonly VideoStudioOptions _options;

    public VideoBaselineEdlBuilder(IOptions<VideoStudioOptions> options)
    {
        _options = options.Value;
    }

    public VideoEdl BuildBaseline(
        VideoProject project,
        double sourceDurationSeconds,
        IReadOnlyList<SilenceIntervalDto> silenceIntervals,
        TranscriptDocumentDto? transcript,
        BaselineEdlBuildOptions? overrides = null)
    {
        var clipId = project.SourceClips
            .OrderBy(c => c.ClipIndex)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefault();

        var segments = BuildClipSegments(
            clipId,
            sourceDurationSeconds,
            silenceIntervals,
            transcript,
            startSegmentNumber: 1,
            overrides);

        return CreateEdlShell(project, segments);
    }

    public VideoEdl BuildMultiClipBaseline(
        VideoProject project,
        IReadOnlyList<ClipBaselineInput> clips,
        BaselineEdlBuildOptions? overrides = null)
    {
        var allSegments = new List<VideoEdlSegment>();
        var nextNumber = 1;

        foreach (var clip in clips.OrderBy(c => c.ClipIndex))
        {
            var clipSegments = BuildClipSegments(
                clip.ClipId,
                clip.DurationSeconds,
                clip.SilenceIntervals,
                clip.Transcript,
                nextNumber,
                overrides);

            allSegments.AddRange(clipSegments);
            nextNumber += clipSegments.Count;
        }

        return CreateEdlShell(project, allSegments);
    }

    public List<VideoEdlSegment> BuildClipSegments(
        Guid? clipId,
        double sourceDurationSeconds,
        IReadOnlyList<SilenceIntervalDto> silenceIntervals,
        TranscriptDocumentDto? transcript,
        int startSegmentNumber = 1,
        BaselineEdlBuildOptions? overrides = null)
    {
        var duration = Math.Max(0, sourceDurationSeconds);
        var minWordGapSec = Math.Clamp(overrides?.MinWordGapSeconds ?? _options.WordGapMinSilenceSeconds, 0.2, 10.0);
        var leadPadMs = Math.Clamp(overrides?.LeadPadMs ?? _options.SilencePaddingLeadMs, 0, 500);
        var trailPadMs = Math.Clamp(overrides?.TrailPadMs ?? _options.SilencePaddingTrailMs, 0, 500);

        var wordSpans = CollectWordSpans(transcript);
        var safeAcousticSilences = SubtractSpokenWords(silenceIntervals, wordSpans);
        var wordGapSilences = ExtractWordGapSilences(duration, wordSpans, minWordGapSec);
        var combinedSilences = safeAcousticSilences.Concat(wordGapSilences).ToList();

        var speechSpans = BuildSpeechSpansFromSilences(duration, combinedSilences, leadPadMs, trailPadMs);
        var retakeHints = DetectRetakeClusters(transcript);
        var droppedRanges = BuildDroppedRetakeRanges(retakeHints, transcript);

        var filteredSpans = ApplyRetakeExclusions(speechSpans, droppedRanges);
        if (filteredSpans.Count == 0 && duration > 0.05)
        {
            filteredSpans = [(0.0, duration, "Full recording")];
        }

        var segments = new List<VideoEdlSegment>(filteredSpans.Count);
        var offset = Math.Max(1, startSegmentNumber);
        for (var i = 0; i < filteredSpans.Count; i++)
        {
            var span = filteredSpans[i];
            var num = offset + i;
            var label = ResolveSegmentLabel(span.Start, span.End, transcript, num);
            segments.Add(new VideoEdlSegment
            {
                Id = $"seg_{num:D2}",
                ClipId = clipId,
                SourceStart = Math.Round(span.Start, 3),
                SourceEnd = Math.Round(span.End, 3),
                Label = label,
                Reason = span.Reason
            });
        }

        return segments;
    }

    private static VideoEdl CreateEdlShell(VideoProject project, List<VideoEdlSegment> segments)
    {
        return new VideoEdl
        {
            SchemaVersion = 1,
            AspectRatio = project.AspectRatio == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9",
            FramingMode = project.FramingMode == VideoFramingMode.BlurPad ? "blur_pad" : "crop",
            TargetDurationSeconds = project.TargetDurationSeconds,
            Audio = new VideoEdlAudioSettings
            {
                NormalizeLoudness = true,
                TargetLufs = -14.0,
                CrossfadeMs = 25
            },
            JumpCutSmoothing = new VideoEdlJumpCutSettings
            {
                Enabled = true,
                AlternatingZoomFactor = 1.04
            },
            Segments = segments,
            Overlays = []
        };
    }

    public IReadOnlyList<RetakeClusterHint> DetectRetakeClusters(TranscriptDocumentDto? transcript)
    {
        if (transcript?.Segments is null || transcript.Segments.Count < 2)
        {
            return [];
        }

        var tokenized = transcript.Segments
            .Select(s => (Segment: s, Tokens: Tokenize(s.Text)))
            .Where(x => x.Tokens.Count >= 3)
            .ToList();

        if (tokenized.Count < 2)
        {
            return [];
        }

        var hints = new List<RetakeClusterHint>();
        var i = 0;
        while (i < tokenized.Count - 1)
        {
            var clusterIndices = new List<int> { i };
            var maxSimilarity = 0.0;

            var j = i + 1;
            while (j < tokenized.Count)
            {
                var prev = tokenized[clusterIndices[^1]].Segment;
                var curr = tokenized[j].Segment;
                if (curr.Start - prev.End > RetakeMaxGapSeconds)
                {
                    break;
                }

                var similarity = ComputeTokenSimilarity(tokenized[clusterIndices[^1]].Tokens, tokenized[j].Tokens);
                if (similarity >= RetakeSimilarityThreshold)
                {
                    clusterIndices.Add(j);
                    maxSimilarity = Math.Max(maxSimilarity, similarity);
                    j++;
                    continue;
                }

                break;
            }

            if (clusterIndices.Count > 1)
            {
                var kept = tokenized[clusterIndices[^1]].Segment;
                var dropped = clusterIndices
                    .Take(clusterIndices.Count - 1)
                    .Select(idx => tokenized[idx].Segment.Id)
                    .ToList();

                hints.Add(new RetakeClusterHint(
                    tokenized[clusterIndices[0]].Segment.Start,
                    kept.End,
                    kept.Id,
                    dropped,
                    Math.Round(maxSimilarity, 3)));

                i = clusterIndices[^1] + 1;
            }
            else
            {
                i++;
            }
        }

        return hints;
    }

    private static List<(double Start, double End)> CollectWordSpans(TranscriptDocumentDto? transcript)
    {
        if (transcript?.Segments is null || transcript.Segments.Count == 0)
        {
            return [];
        }

        var raw = new List<(double Start, double End)>();
        foreach (var seg in transcript.Segments)
        {
            if (seg.Words is { Count: > 0 })
            {
                foreach (var w in seg.Words)
                {
                    if (w.End > w.Start)
                    {
                        raw.Add((Math.Max(0, w.Start), w.End));
                    }
                }
            }
            else if (seg.End > seg.Start)
            {
                raw.Add((Math.Max(0, seg.Start), seg.End));
            }
        }

        if (raw.Count == 0)
        {
            return [];
        }

        raw.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(double Start, double End)> { raw[0] };
        for (var i = 1; i < raw.Count; i++)
        {
            var prev = merged[^1];
            var curr = raw[i];
            if (curr.Start <= prev.End)
            {
                merged[^1] = (prev.Start, Math.Max(prev.End, curr.End));
            }
            else
            {
                merged.Add(curr);
            }
        }

        return merged;
    }

    private static List<SilenceIntervalDto> ExtractWordGapSilences(
        double duration,
        IReadOnlyList<(double Start, double End)> wordSpans,
        double minGapSeconds)
    {
        if (wordSpans.Count == 0 || duration <= 0.05)
        {
            return [];
        }

        var gaps = new List<SilenceIntervalDto>();

        if (wordSpans[0].Start >= minGapSeconds)
        {
            gaps.Add(new SilenceIntervalDto(0.0, wordSpans[0].Start, Math.Round(wordSpans[0].Start, 3)));
        }

        for (var i = 1; i < wordSpans.Count; i++)
        {
            var gapStart = wordSpans[i - 1].End;
            var gapEnd = Math.Min(duration, wordSpans[i].Start);
            var gapDur = gapEnd - gapStart;
            if (gapDur >= minGapSeconds)
            {
                gaps.Add(new SilenceIntervalDto(gapStart, gapEnd, Math.Round(gapDur, 3)));
            }
        }

        var lastEnd = wordSpans[^1].End;
        if (duration - lastEnd >= minGapSeconds)
        {
            gaps.Add(new SilenceIntervalDto(lastEnd, duration, Math.Round(duration - lastEnd, 3)));
        }

        return gaps;
    }

    private static List<SilenceIntervalDto> SubtractSpokenWords(
        IReadOnlyList<SilenceIntervalDto> acousticSilences,
        IReadOnlyList<(double Start, double End)> wordSpans)
    {
        if (acousticSilences.Count == 0 || wordSpans.Count == 0)
        {
            return acousticSilences.ToList();
        }

        var safe = new List<SilenceIntervalDto>();
        foreach (var sil in acousticSilences)
        {
            var pieces = new List<(double Start, double End)> { (sil.Start, sil.End) };
            foreach (var word in wordSpans)
            {
                if (word.End <= sil.Start || word.Start >= sil.End)
                {
                    continue;
                }

                var next = new List<(double Start, double End)>();
                foreach (var p in pieces)
                {
                    if (word.End <= p.Start || word.Start >= p.End)
                    {
                        next.Add(p);
                        continue;
                    }

                    if (word.Start > p.Start)
                    {
                        next.Add((p.Start, word.Start));
                    }

                    if (p.End > word.End)
                    {
                        next.Add((word.End, p.End));
                    }
                }

                pieces = next;
                if (pieces.Count == 0) break;
            }

            foreach (var p in pieces)
            {
                var dur = p.End - p.Start;
                if (dur > 0.05)
                {
                    safe.Add(new SilenceIntervalDto(p.Start, p.End, Math.Round(dur, 3)));
                }
            }
        }

        return safe;
    }

    private List<(double Start, double End, string Reason)> BuildSpeechSpansFromSilences(
        double duration,
        IReadOnlyList<SilenceIntervalDto> silenceIntervals,
        int leadPadMs,
        int trailPadMs)
    {
        if (duration <= 0.05)
        {
            return [];
        }

        var leadPadSec = leadPadMs / 1000.0;
        var trailPadSec = trailPadMs / 1000.0;

        var cuts = silenceIntervals
            .Select(s => (
                CutStart: Math.Max(0.0, s.Start + leadPadSec),
                CutEnd: Math.Min(duration, s.End - trailPadSec)))
            .Where(c => c.CutEnd - c.CutStart >= MinRemovableSilenceSeconds)
            .OrderBy(c => c.CutStart)
            .ToList();

        if (cuts.Count == 0)
        {
            return [(0.0, duration, "Continuous speech")];
        }

        var mergedCuts = new List<(double CutStart, double CutEnd)>();
        foreach (var cut in cuts)
        {
            if (mergedCuts.Count == 0)
            {
                mergedCuts.Add(cut);
                continue;
            }

            var prev = mergedCuts[^1];
            if (cut.CutStart <= prev.CutEnd + MergeGapSeconds)
            {
                mergedCuts[^1] = (prev.CutStart, Math.Max(prev.CutEnd, cut.CutEnd));
            }
            else
            {
                mergedCuts.Add(cut);
            }
        }

        var spans = new List<(double Start, double End, string Reason)>();
        var cursor = 0.0;

        foreach (var cut in mergedCuts)
        {
            if (cut.CutStart - cursor >= MinSegmentDurationSeconds)
            {
                spans.Add((cursor, cut.CutStart, "Silence trimmed"));
            }

            cursor = Math.Max(cursor, cut.CutEnd);
        }

        if (duration - cursor >= MinSegmentDurationSeconds)
        {
            spans.Add((cursor, duration, "Silence trimmed"));
        }

        return spans;
    }

    private static List<(double Start, double End)> BuildDroppedRetakeRanges(
        IReadOnlyList<RetakeClusterHint> retakeHints,
        TranscriptDocumentDto? transcript)
    {
        if (retakeHints.Count == 0 || transcript?.Segments is null)
        {
            return [];
        }

        var segmentById = transcript.Segments.ToDictionary(s => s.Id);
        var ranges = new List<(double Start, double End)>();

        foreach (var hint in retakeHints)
        {
            foreach (var droppedId in hint.DroppedSegmentIds)
            {
                if (segmentById.TryGetValue(droppedId, out var seg) && seg.End > seg.Start)
                {
                    ranges.Add((Math.Max(0, seg.Start - 0.04), seg.End + 0.04));
                }
            }
        }

        return ranges;
    }

    private static List<(double Start, double End, string Reason)> ApplyRetakeExclusions(
        List<(double Start, double End, string Reason)> spans,
        List<(double Start, double End)> droppedRanges)
    {
        if (droppedRanges.Count == 0)
        {
            return spans;
        }

        var result = new List<(double Start, double End, string Reason)>();

        foreach (var span in spans)
        {
            var currentParts = new List<(double Start, double End)> { (span.Start, span.End) };
            var touchedByRetake = false;

            foreach (var drop in droppedRanges)
            {
                var nextParts = new List<(double Start, double End)>();
                foreach (var part in currentParts)
                {
                    if (drop.End <= part.Start || drop.Start >= part.End)
                    {
                        nextParts.Add(part);
                        continue;
                    }

                    touchedByRetake = true;
                    if (drop.Start - part.Start >= MinSegmentDurationSeconds)
                    {
                        nextParts.Add((part.Start, drop.Start));
                    }

                    if (part.End - drop.End >= MinSegmentDurationSeconds)
                    {
                        nextParts.Add((drop.End, part.End));
                    }
                }

                currentParts = nextParts;
            }

            foreach (var part in currentParts)
            {
                var reason = touchedByRetake ? "Kept later take (earlier retake trimmed)" : span.Reason;
                result.Add((part.Start, part.End, reason));
            }
        }

        return result;
    }

    private static string ResolveSegmentLabel(
        double start,
        double end,
        TranscriptDocumentDto? transcript,
        int index)
    {
        if (transcript?.Segments is null || transcript.Segments.Count == 0)
        {
            return $"Segment {index}";
        }

        var overlapping = transcript.Segments
            .Where(s => s.End > start && s.Start < end && !string.IsNullOrWhiteSpace(s.Text))
            .Select(s => s.Text.Trim())
            .ToList();

        if (overlapping.Count == 0)
        {
            return $"Segment {index}";
        }

        var combined = string.Join(" ", overlapping);
        return combined.Length > 64 ? combined[..61].TrimEnd() + "..." : combined;
    }

    private static List<string> Tokenize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return WordRegex()
            .Matches(text.ToLowerInvariant())
            .Select(m => m.Value)
            .ToList();
    }

    private static double ComputeTokenSimilarity(List<string> left, List<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
        {
            return 0.0;
        }

        var leftSet = left.ToHashSet(StringComparer.Ordinal);
        var rightSet = right.ToHashSet(StringComparer.Ordinal);

        var intersection = leftSet.Count(rightSet.Contains);
        var union = leftSet.Count + rightSet.Count - intersection;
        var jaccard = union > 0 ? (double)intersection / union : 0.0;

        var prefixLen = Math.Min(4, Math.Min(left.Count, right.Count));
        var prefixMatches = 0;
        for (var i = 0; i < prefixLen; i++)
        {
            if (string.Equals(left[i], right[i], StringComparison.Ordinal))
            {
                prefixMatches++;
            }
        }

        var prefixRatio = prefixLen > 0 ? (double)prefixMatches / prefixLen : 0.0;
        return Math.Max(jaccard, prefixRatio * 0.9);
    }

    [GeneratedRegex("[a-z0-9']+")]
    private static partial Regex WordRegex();
}
