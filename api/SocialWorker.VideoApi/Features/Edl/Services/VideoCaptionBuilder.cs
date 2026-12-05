using System.Globalization;
using System.Text;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Edl.Services;

public interface IVideoCaptionBuilder
{
    IReadOnlyList<VideoCaptionCueDto> BuildCaptionCues(
        VideoEdl edl,
        IReadOnlyDictionary<Guid, TranscriptDocumentDto> clipTranscripts,
        Guid? defaultClipId = null,
        TranscriptDocumentDto? fallbackTranscript = null);

    string BuildSrt(IReadOnlyList<VideoCaptionCueDto> cues);
}

public sealed class VideoCaptionBuilder : IVideoCaptionBuilder
{
    private const double PauseBreakSeconds = 0.6;
    private const double MaxCueSpanSeconds = 3.2;
    private const double MinWordDurationSeconds = 0.04;

    public IReadOnlyList<VideoCaptionCueDto> BuildCaptionCues(
        VideoEdl edl,
        IReadOnlyDictionary<Guid, TranscriptDocumentDto> clipTranscripts,
        Guid? defaultClipId = null,
        TranscriptDocumentDto? fallbackTranscript = null)
    {
        ArgumentNullException.ThrowIfNull(edl);

        var maxWords = Math.Clamp(edl.Captions?.MaxWordsPerCue ?? 4, 1, 10);
        var projectedWords = new List<(int SegmentIndex, VideoCaptionWordDto Word)>();
        double timelineCursor = 0;

        for (var segIdx = 0; segIdx < edl.Segments.Count; segIdx++)
        {
            var seg = edl.Segments[segIdx];
            var segDur = Math.Max(0, seg.SourceEnd - seg.SourceStart);
            if (segDur <= 0)
            {
                continue;
            }

            TranscriptDocumentDto? doc = null;
            var resolvedClipId = seg.ClipId ?? defaultClipId;
            if (resolvedClipId.HasValue && clipTranscripts.TryGetValue(resolvedClipId.Value, out var clipDoc))
            {
                doc = clipDoc;
            }
            else if (fallbackTranscript is not null)
            {
                doc = fallbackTranscript;
            }

            if (doc is not null)
            {
                var rawWords = ExtractWordsForSegment(doc, seg.SourceStart, seg.SourceEnd);
                foreach (var w in rawWords)
                {
                    var trimmed = w.Word.Trim();
                    if (string.IsNullOrEmpty(trimmed))
                    {
                        continue;
                    }

                    var clampedStart = Math.Max(seg.SourceStart, w.Start);
                    var clampedEnd = Math.Min(seg.SourceEnd, Math.Max(clampedStart + MinWordDurationSeconds, w.End));
                    if (clampedEnd <= seg.SourceStart || clampedStart >= seg.SourceEnd)
                    {
                        continue;
                    }

                    var outStart = Math.Round(timelineCursor + (clampedStart - seg.SourceStart), 3);
                    var outEnd = Math.Round(Math.Max(outStart + MinWordDurationSeconds, timelineCursor + (clampedEnd - seg.SourceStart)), 3);
                    projectedWords.Add((segIdx, new VideoCaptionWordDto(trimmed, outStart, outEnd)));
                }
            }

            timelineCursor += segDur;
        }

        if (projectedWords.Count == 0)
        {
            return [];
        }

        var overrideMap = (edl.Captions?.CueOverrides ?? [])
            .ToDictionary(o => o.Index);

        var cues = new List<VideoCaptionCueDto>();
        var current = new List<VideoCaptionWordDto>();
        var currentSegIdx = projectedWords[0].SegmentIndex;

        void FlushCurrent()
        {
            if (current.Count == 0)
            {
                return;
            }

            var cueIndex = cues.Count;
            var cueStart = current[0].Start;
            var cueEnd = Math.Max(cueStart + 0.1, current[^1].End);
            var rawWords = current.ToList();
            var cueText = string.Join(" ", rawWords.Select(w => w.Word));
            var isOverridden = false;
            var isHidden = false;

            if (overrideMap.TryGetValue(cueIndex, out var ov))
            {
                isHidden = ov.Hidden;
                if (!string.IsNullOrWhiteSpace(ov.Text))
                {
                    var overrideText = ov.Text.Trim();
                    isOverridden = true;
                    cueText = overrideText;
                    rawWords = RemapWordsForOverride(overrideText, rawWords, cueStart, cueEnd);
                }
            }

            cues.Add(new VideoCaptionCueDto(
                cueIndex,
                cueStart,
                cueEnd,
                cueText,
                rawWords,
                isOverridden,
                isHidden));

            current.Clear();
        }

        foreach (var (segIdx, word) in projectedWords)
        {
            if (current.Count > 0)
            {
                var prev = current[^1];
                var pauseGap = word.Start - prev.End;
                var spanIfAdded = word.End - current[0].Start;
                var prevEndsSentence = EndsSentence(prev.Word) && current.Count >= 2;

                if (segIdx != currentSegIdx
                    || current.Count >= maxWords
                    || pauseGap > PauseBreakSeconds
                    || prevEndsSentence
                    || spanIfAdded > MaxCueSpanSeconds)
                {
                    FlushCurrent();
                }
            }

            currentSegIdx = segIdx;
            current.Add(word);
        }

        FlushCurrent();
        return cues;
    }

    public string BuildSrt(IReadOnlyList<VideoCaptionCueDto> cues)
    {
        if (cues is null || cues.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        var seq = 1;
        foreach (var cue in cues)
        {
            if (cue.IsHidden || string.IsNullOrWhiteSpace(cue.Text))
            {
                continue;
            }

            sb.AppendLine(seq.ToString(CultureInfo.InvariantCulture));
            sb.Append(FormatSrtTimestamp(cue.Start));
            sb.Append(" --> ");
            sb.AppendLine(FormatSrtTimestamp(Math.Max(cue.Start + 0.05, cue.End)));
            sb.AppendLine(cue.Text.Trim());
            sb.AppendLine();
            seq++;
        }

        return sb.ToString();
    }

    private static List<TranscriptWordDto> ExtractWordsForSegment(
        TranscriptDocumentDto doc,
        double segStart,
        double segEnd)
    {
        var result = new List<TranscriptWordDto>();
        foreach (var line in doc.Segments)
        {
            if (line.End <= segStart + 0.01 || line.Start >= segEnd - 0.01)
            {
                continue;
            }

            if (line.Words is { Count: > 0 })
            {
                foreach (var word in line.Words)
                {
                    if (word.End > segStart + 0.01 && word.Start < segEnd - 0.01)
                    {
                        result.Add(word);
                    }
                }
            }
            else
            {
                var tokens = line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (tokens.Length == 0)
                {
                    continue;
                }

                var span = Math.Max(0.1, line.End - line.Start);
                var perWord = span / tokens.Length;
                for (var i = 0; i < tokens.Length; i++)
                {
                    var wStart = line.Start + i * perWord;
                    var wEnd = i == tokens.Length - 1 ? line.End : line.Start + (i + 1) * perWord;
                    if (wEnd > segStart + 0.01 && wStart < segEnd - 0.01)
                    {
                        result.Add(new TranscriptWordDto(tokens[i], wStart, wEnd, 1.0));
                    }
                }
            }
        }

        return result;
    }

    private static List<VideoCaptionWordDto> RemapWordsForOverride(
        string overrideText,
        List<VideoCaptionWordDto> originalWords,
        double cueStart,
        double cueEnd)
    {
        var tokens = overrideText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0)
        {
            return [];
        }

        if (tokens.Length == originalWords.Count)
        {
            return tokens
                .Select((t, i) => new VideoCaptionWordDto(t, originalWords[i].Start, originalWords[i].End))
                .ToList();
        }

        var totalSpan = Math.Max(MinWordDurationSeconds * tokens.Length, cueEnd - cueStart);
        var totalChars = Math.Max(1, tokens.Sum(t => t.Length));
        var mapped = new List<VideoCaptionWordDto>(tokens.Length);
        var cursor = cueStart;

        for (var i = 0; i < tokens.Length; i++)
        {
            var weight = (double)tokens[i].Length / totalChars;
            var wordDur = i == tokens.Length - 1
                ? Math.Max(MinWordDurationSeconds, cueEnd - cursor)
                : Math.Max(MinWordDurationSeconds, totalSpan * weight);
            var end = i == tokens.Length - 1 ? Math.Max(cursor + MinWordDurationSeconds, cueEnd) : Math.Round(cursor + wordDur, 3);
            mapped.Add(new VideoCaptionWordDto(tokens[i], Math.Round(cursor, 3), end));
            cursor = end;
        }

        return mapped;
    }

    private static bool EndsSentence(string word)
        => word.EndsWith('.') || word.EndsWith('!') || word.EndsWith('?');

    private static string FormatSrtTimestamp(double seconds)
    {
        var safe = Math.Max(0.0, seconds);
        var ts = TimeSpan.FromSeconds(safe);
        var hours = (int)ts.TotalHours;
        return $"{hours:00}:{ts.Minutes:00}:{ts.Seconds:00},{ts.Milliseconds:000}";
    }
}
