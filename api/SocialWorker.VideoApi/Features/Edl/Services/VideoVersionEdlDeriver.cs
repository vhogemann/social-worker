using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Edl.Services;

public sealed record DeriveVersionEdlOptions(
    VideoAspectRatio AspectRatio,
    VideoFramingMode FramingMode,
    int TargetDurationSeconds,
    IReadOnlyList<string>? SegmentIds = null,
    double? SourceTimelineStart = null,
    double? SourceTimelineEnd = null,
    IReadOnlyList<VideoEdlSegment>? ExplicitSegments = null,
    bool IncludeOverlays = true,
    bool IncludeTextOverlays = true,
    bool EnableWordHighlightCaptions = false,
    IReadOnlyDictionary<Guid, VideoVisualAssetKind>? AssetKindsById = null);

public interface IVideoVersionEdlDeriver
{
    VideoEdl Derive(VideoEdl sourceEdl, DeriveVersionEdlOptions options);
}

public sealed class VideoVersionEdlDeriver : IVideoVersionEdlDeriver
{
    private const double MinSegmentDurationSeconds = 0.1;
    private const double MinOverlayDurationSeconds = 0.25;

    private sealed record TimelineSliceMap(double SourceTimelineStart, double SourceTimelineEnd, double TargetTimelineStart);

    public VideoEdl Derive(VideoEdl sourceEdl, DeriveVersionEdlOptions options)
    {
        ArgumentNullException.ThrowIfNull(sourceEdl);
        ArgumentNullException.ThrowIfNull(options);

        if (sourceEdl.Segments.Count == 0 && (options.ExplicitSegments is null || options.ExplicitSegments.Count == 0))
        {
            throw new ArgumentException("Source EDL has no segments to derive from.", nameof(sourceEdl));
        }

        var (segments, sliceMaps, segmentsChanged) = BuildSegmentsAndMaps(sourceEdl, options);
        if (segments.Count == 0)
        {
            throw new ArgumentException("Selected range or segment filter produced no valid segments.");
        }

        var targetAspectRatio = options.AspectRatio == VideoAspectRatio.Portrait9x16
            ? VideoAspectRatio.Portrait9x16
            : VideoAspectRatio.Landscape16x9;
        var aspectLabel = targetAspectRatio == VideoAspectRatio.Portrait9x16 ? "9:16" : "16:9";
        var framingLabel = options.FramingMode == VideoFramingMode.BlurPad ? "blur_pad" : "crop";
        var shouldPromotePip = string.Equals(sourceEdl.AspectRatio, "16:9", StringComparison.Ordinal)
            && targetAspectRatio == VideoAspectRatio.Portrait9x16;

        var derivedOverlays = options.IncludeOverlays
            ? DeriveOverlays(sourceEdl.Overlays, sliceMaps, shouldPromotePip, targetAspectRatio, options.AssetKindsById)
            : new List<VideoEdlOverlay>();

        var derivedTextOverlays = options.IncludeTextOverlays
            ? DeriveTextOverlays(sourceEdl.TextOverlays ?? [], sliceMaps)
            : new List<VideoEdlTextOverlay>();

        var baseCaptions = sourceEdl.Captions ?? new VideoEdlCaptionSettings();
        VideoEdlCaptionSettings derivedCaptions;
        if (options.EnableWordHighlightCaptions)
        {
            derivedCaptions = baseCaptions with
            {
                Enabled = true,
                Style = "word_highlight",
                Position = "bottom",
                MaxWordsPerCue = 3,
                CueOverrides = segmentsChanged ? [] : baseCaptions.CueOverrides.ToList()
            };
        }
        else
        {
            derivedCaptions = baseCaptions with
            {
                CueOverrides = segmentsChanged ? [] : baseCaptions.CueOverrides.ToList()
            };
        }

        return new VideoEdl
        {
            SchemaVersion = sourceEdl.SchemaVersion,
            AspectRatio = aspectLabel,
            FramingMode = framingLabel,
            TargetDurationSeconds = options.TargetDurationSeconds,
            Audio = sourceEdl.Audio with { },
            JumpCutSmoothing = sourceEdl.JumpCutSmoothing with { },
            Segments = segments,
            Overlays = derivedOverlays,
            TextOverlays = derivedTextOverlays,
            Captions = derivedCaptions
        };
    }

    private static (List<VideoEdlSegment> Segments, List<TimelineSliceMap> SliceMaps, bool SegmentsChanged) BuildSegmentsAndMaps(
        VideoEdl sourceEdl,
        DeriveVersionEdlOptions options)
    {
        var sourceSpans = BuildSourceTimelineSpans(sourceEdl.Segments);
        var defaultClipId = sourceEdl.Segments.FirstOrDefault(s => s.ClipId.HasValue)?.ClipId;

        if (options.ExplicitSegments is { Count: > 0 })
        {
            var result = new List<VideoEdlSegment>(options.ExplicitSegments.Count);
            var maps = new List<TimelineSliceMap>();
            double targetCursor = 0;

            for (var i = 0; i < options.ExplicitSegments.Count; i++)
            {
                var seg = options.ExplicitSegments[i];
                var dur = seg.SourceEnd - seg.SourceStart;
                if (dur < MinSegmentDurationSeconds)
                {
                    continue;
                }

                var normalizedSeg = seg with { Id = $"seg_{result.Count + 1:D2}" };
                result.Add(normalizedSeg);

                var segClipId = seg.ClipId ?? defaultClipId;
                foreach (var span in sourceSpans)
                {
                    var spanClipId = span.Segment.ClipId ?? defaultClipId;
                    if (segClipId != spanClipId)
                    {
                        continue;
                    }

                    var overlapSrcStart = Math.Max(seg.SourceStart, span.Segment.SourceStart);
                    var overlapSrcEnd = Math.Min(seg.SourceEnd, span.Segment.SourceEnd);
                    if (overlapSrcEnd - overlapSrcStart >= MinSegmentDurationSeconds)
                    {
                        var mappedSrcTimelineStart = span.TimelineStart + (overlapSrcStart - span.Segment.SourceStart);
                        var mappedSrcTimelineEnd = span.TimelineStart + (overlapSrcEnd - span.Segment.SourceStart);
                        var mappedTargetStart = targetCursor + (overlapSrcStart - seg.SourceStart);
                        maps.Add(new TimelineSliceMap(
                            Math.Round(mappedSrcTimelineStart, 3),
                            Math.Round(mappedSrcTimelineEnd, 3),
                            Math.Round(mappedTargetStart, 3)));
                    }
                }

                targetCursor += dur;
            }

            return (result, maps, true);
        }

        if (options.SegmentIds is { Count: > 0 })
        {
            var wanted = options.SegmentIds
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.Ordinal);

            var result = new List<VideoEdlSegment>();
            var maps = new List<TimelineSliceMap>();
            double targetCursor = 0;

            foreach (var span in sourceSpans)
            {
                if (!wanted.Contains(span.Segment.Id))
                {
                    continue;
                }

                var dur = span.TimelineEnd - span.TimelineStart;
                if (dur < MinSegmentDurationSeconds)
                {
                    continue;
                }

                result.Add(span.Segment with { Id = $"seg_{result.Count + 1:D2}" });
                maps.Add(new TimelineSliceMap(span.TimelineStart, span.TimelineEnd, Math.Round(targetCursor, 3)));
                targetCursor += dur;
            }

            return (result, maps, true);
        }

        if (options.SourceTimelineStart.HasValue || options.SourceTimelineEnd.HasValue)
        {
            var totalSourceDuration = sourceSpans.Count > 0 ? sourceSpans[^1].TimelineEnd : 0;
            var sliceStart = Math.Max(0, options.SourceTimelineStart ?? 0);
            var sliceEnd = Math.Min(totalSourceDuration, options.SourceTimelineEnd ?? totalSourceDuration);
            if (sliceEnd <= sliceStart + MinSegmentDurationSeconds)
            {
                throw new ArgumentException("Source timeline range is invalid or too short.");
            }

            var result = new List<VideoEdlSegment>();
            var maps = new List<TimelineSliceMap>();
            double targetCursor = 0;

            foreach (var span in sourceSpans)
            {
                var overlapStart = Math.Max(sliceStart, span.TimelineStart);
                var overlapEnd = Math.Min(sliceEnd, span.TimelineEnd);
                var overlapDur = overlapEnd - overlapStart;
                if (overlapDur < MinSegmentDurationSeconds)
                {
                    continue;
                }

                var trimLead = overlapStart - span.TimelineStart;
                var newSourceStart = Math.Round(span.Segment.SourceStart + trimLead, 3);
                var newSourceEnd = Math.Round(newSourceStart + overlapDur, 3);

                result.Add(span.Segment with
                {
                    Id = $"seg_{result.Count + 1:D2}",
                    SourceStart = newSourceStart,
                    SourceEnd = newSourceEnd
                });
                maps.Add(new TimelineSliceMap(
                    Math.Round(overlapStart, 3),
                    Math.Round(overlapEnd, 3),
                    Math.Round(targetCursor, 3)));
                targetCursor += overlapDur;
            }

            return (result, maps, true);
        }

        var cloned = sourceSpans
            .Select((span, idx) => span.Segment with { Id = $"seg_{idx + 1:D2}" })
            .ToList();
        var fullMaps = sourceSpans
            .Select(span => new TimelineSliceMap(span.TimelineStart, span.TimelineEnd, span.TimelineStart))
            .ToList();

        return (cloned, fullMaps, false);
    }

    private static List<VideoEdlOverlay> DeriveOverlays(
        IReadOnlyList<VideoEdlOverlay> overlays,
        IReadOnlyList<TimelineSliceMap> sliceMaps,
        bool shouldPromotePip,
        VideoAspectRatio targetAspectRatio,
        IReadOnlyDictionary<Guid, VideoVisualAssetKind>? assetKindsById)
    {
        var result = new List<VideoEdlOverlay>();
        foreach (var ov in overlays)
        {
            var mappedWindows = MapIntervalToTarget(ov.TimelineStart, ov.TimelineEnd, sliceMaps);
            if (mappedWindows.Count == 0)
            {
                continue;
            }

            var layout = ov.Layout;
            if (shouldPromotePip && (string.Equals(layout, "pip_top_right", StringComparison.Ordinal)
                || string.Equals(layout, "pip_bottom_right", StringComparison.Ordinal)))
            {
                VideoVisualAssetKind? assetKind = null;
                if (ov.MediaAssetId.HasValue && assetKindsById is not null
                    && assetKindsById.TryGetValue(ov.MediaAssetId.Value, out var foundKind))
                {
                    assetKind = foundKind;
                }

                if (VideoOverlayLayoutGuide.ShouldPromotePipToSplitTop(assetKind, ov.Kind, targetAspectRatio))
                {
                    layout = "split_top";
                }
            }

            foreach (var (start, end) in mappedWindows)
            {
                result.Add(ov with
                {
                    Id = $"ov_{result.Count + 1:D2}",
                    TimelineStart = start,
                    TimelineEnd = end,
                    Layout = layout
                });
            }
        }

        return result;
    }

    private static List<VideoEdlTextOverlay> DeriveTextOverlays(
        IReadOnlyList<VideoEdlTextOverlay> textOverlays,
        IReadOnlyList<TimelineSliceMap> sliceMaps)
    {
        var result = new List<VideoEdlTextOverlay>();
        foreach (var txt in textOverlays)
        {
            var mappedWindows = MapIntervalToTarget(txt.TimelineStart, txt.TimelineEnd, sliceMaps);
            foreach (var (start, end) in mappedWindows)
            {
                result.Add(txt with
                {
                    Id = $"txt_{result.Count + 1:D2}",
                    TimelineStart = start,
                    TimelineEnd = end
                });
            }
        }

        return result;
    }

    private static List<(double Start, double End)> MapIntervalToTarget(
        double itemStart,
        double itemEnd,
        IReadOnlyList<TimelineSliceMap> sliceMaps)
    {
        var raw = new List<(double Start, double End)>();
        foreach (var slice in sliceMaps)
        {
            var overlapStart = Math.Max(itemStart, slice.SourceTimelineStart);
            var overlapEnd = Math.Min(itemEnd, slice.SourceTimelineEnd);
            if (overlapEnd - overlapStart < MinOverlayDurationSeconds)
            {
                continue;
            }

            var mappedStart = Math.Round(slice.TargetTimelineStart + (overlapStart - slice.SourceTimelineStart), 3);
            var mappedEnd = Math.Round(slice.TargetTimelineStart + (overlapEnd - slice.SourceTimelineStart), 3);

            if (raw.Count > 0 && Math.Abs(raw[^1].End - mappedStart) <= 0.05)
            {
                raw[^1] = (raw[^1].Start, mappedEnd);
            }
            else
            {
                raw.Add((mappedStart, mappedEnd));
            }
        }

        return raw.Where(w => w.End - w.Start >= MinOverlayDurationSeconds).ToList();
    }

    private static List<(VideoEdlSegment Segment, double TimelineStart, double TimelineEnd)> BuildSourceTimelineSpans(
        IReadOnlyList<VideoEdlSegment> segments)
    {
        var spans = new List<(VideoEdlSegment, double, double)>(segments.Count);
        double cursor = 0;
        foreach (var seg in segments)
        {
            var dur = Math.Max(0, seg.SourceEnd - seg.SourceStart);
            var start = Math.Round(cursor, 3);
            cursor += dur;
            var end = Math.Round(cursor, 3);
            spans.Add((seg, start, end));
        }

        return spans;
    }
}
