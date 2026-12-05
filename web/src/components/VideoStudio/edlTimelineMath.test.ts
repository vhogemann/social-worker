import { describe, it, expect } from "vitest";
import type { VideoEdl } from "../../api/videos";
import {
  buildTimelineSegments,
  extractSegmentWaveformPeaks,
  formatTimecode,
  getActiveOverlays,
  getEditedDuration,
  getRulerTicks,
  isSourceRangeInEdl,
  layoutOverlayLanes,
  mapSourceToTimeline,
  mapTimelineToSource,
  removeOverlayFromEdl,
  removeSegmentFromEdl,
  reorderSegmentInEdl,
  updateOverlayInEdl,
} from "./edlTimelineMath";

const sampleEdl: VideoEdl = {
  schemaVersion: 1,
  aspectRatio: "16:9",
  framingMode: "crop",
  targetDurationSeconds: 600,
  audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
  jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
  segments: [
    { id: "seg_01", sourceStart: 1.0, sourceEnd: 6.0, label: "Intro" },
    { id: "seg_02", sourceStart: 10.0, sourceEnd: 20.0, label: "Body" },
  ],
  overlays: [
    {
      id: "ov_01",
      mediaAssetId: "asset-1",
      title: "Chart",
      timelineStart: 3.0,
      timelineEnd: 9.0,
      layout: "fullscreen",
      transition: "fade",
      transitionDurationMs: 500,
    },
  ],
};

describe("edlTimelineMath", () => {
  it("computes edited duration across all segments", () => {
    expect(getEditedDuration(sampleEdl)).toBe(15);
    expect(getEditedDuration(null)).toBe(0);
  });

  it("maps timeline seconds to source seconds across cuts", () => {
    const first = mapTimelineToSource(sampleEdl, 2.5);
    expect(first?.segmentIndex).toBe(0);
    expect(first?.sourceTime).toBeCloseTo(3.5, 5);

    const second = mapTimelineToSource(sampleEdl, 7.0);
    expect(second?.segmentIndex).toBe(1);
    expect(second?.sourceTime).toBeCloseTo(12.0, 5);
  });

  it("maps source seconds back to timeline time and skips cut gaps", () => {
    expect(mapSourceToTimeline(sampleEdl, 4.0)).toBeCloseTo(3.0, 5);
    expect(mapSourceToTimeline(sampleEdl, 8.0)).toBeNull();
    expect(mapSourceToTimeline(sampleEdl, 15.0)).toBeCloseTo(10.0, 5);
  });

  it("computes overlay visibility and fade opacity", () => {
    expect(getActiveOverlays(sampleEdl, 2.5)).toHaveLength(0);
    const fadeIn = getActiveOverlays(sampleEdl, 3.25);
    expect(fadeIn).toHaveLength(1);
    expect(fadeIn[0].opacity).toBeCloseTo(0.5, 2);

    const mid = getActiveOverlays(sampleEdl, 6.0);
    expect(mid[0].opacity).toBe(1);

    const fadeOut = getActiveOverlays(sampleEdl, 8.75);
    expect(fadeOut[0].opacity).toBeCloseTo(0.5, 2);
  });

  it("formats timecodes cleanly", () => {
    expect(formatTimecode(65.4)).toBe("01:05.4");
    expect(formatTimecode(3661)).toBe("1:01:01");
  });

  it("clamps overlays when removing a segment", () => {
    const updated = removeSegmentFromEdl(sampleEdl, "seg_02");
    expect(updated.segments).toHaveLength(1);
    expect(getEditedDuration(updated)).toBe(5);
    expect(updated.overlays[0].timelineEnd).toBe(5);
  });

  it("builds cumulative timeline segments from EDL", () => {
    const blocks = buildTimelineSegments(sampleEdl);
    expect(blocks).toHaveLength(2);
    expect(blocks[0]).toMatchObject({ index: 0, timelineStart: 0, timelineEnd: 5, duration: 5 });
    expect(blocks[1]).toMatchObject({ index: 1, timelineStart: 5, timelineEnd: 15, duration: 10 });
  });

  it("packs non-overlapping overlays into shared lanes and overlapping ones into new lanes", () => {
    const result = layoutOverlayLanes(
      [
        {
          id: "ov_1",
          timelineStart: 0,
          timelineEnd: 4,
          layout: "fullscreen",
          transition: "none",
          transitionDurationMs: 0,
        },
        {
          id: "ov_2",
          timelineStart: 2,
          timelineEnd: 6,
          layout: "pip_top_right",
          transition: "fade",
          transitionDurationMs: 300,
        },
        {
          id: "ov_3",
          timelineStart: 4,
          timelineEnd: 12,
          layout: "lower_third",
          transition: "none",
          transitionDurationMs: 0,
        },
      ],
      10
    );

    expect(result.laneCount).toBe(2);
    const byId = new Map(result.blocks.map((b) => [b.overlay.id, b]));
    expect(byId.get("ov_1")?.lane).toBe(0);
    expect(byId.get("ov_2")?.lane).toBe(1);
    expect(byId.get("ov_3")?.lane).toBe(0);
    expect(byId.get("ov_3")?.end).toBe(10);
  });

  it("picks adaptive ruler ticks", () => {
    const dense = getRulerTicks(20, 45);
    const majorTimes = dense.filter((t) => t.major).map((t) => t.time);
    expect(majorTimes).toEqual([0, 2, 4, 6, 8, 10, 12, 14, 16, 18, 20]);
    expect(dense.some((t) => !t.major && t.time === 1)).toBe(true);

    const coarse = getRulerTicks(180, 3);
    const coarseMajor = coarse.filter((t) => t.major).map((t) => t.time);
    expect(coarseMajor).toEqual([0, 30, 60, 90, 120, 150, 180]);
  });

  it("slices and downsamples waveform peaks per source segment", () => {
    const peaks = [0.1, 0.2, 0.9, 0.4, 0.3, 0.8, 0.1, 0.2];
    const bars = extractSegmentWaveformPeaks(peaks, 8, 2, 6, 2);
    expect(bars).toEqual([0.9, 0.8]);
    expect(extractSegmentWaveformPeaks([], 10, 0, 5, 4)).toEqual([]);
  });

  it("updates and removes overlays with bounds clamping and detects kept source ranges", () => {
    const updated = updateOverlayInEdl(sampleEdl, "ov_01", {
      timelineStart: -2,
      timelineEnd: 25,
      layout: "split_top",
    });
    expect(updated.overlays[0].timelineStart).toBe(0);
    expect(updated.overlays[0].timelineEnd).toBe(15);
    expect(updated.overlays[0].layout).toBe("split_top");

    const removed = removeOverlayFromEdl(sampleEdl, "ov_01");
    expect(removed.overlays).toHaveLength(0);

    expect(isSourceRangeInEdl(sampleEdl, 2, 4)).toBe(true);
    expect(isSourceRangeInEdl(sampleEdl, 7, 9)).toBe(false);
    expect(isSourceRangeInEdl(sampleEdl, 11, 12)).toBe(true);
  });

  it("scopes source mappings and ranges by clipId and reorders segments cleanly", () => {
    const multiClipEdl: VideoEdl = {
      ...sampleEdl,
      segments: [
        { id: "seg_01", sourceStart: 0, sourceEnd: 5, label: "Main Intro" },
        { id: "seg_02", clipId: "clip-2", sourceStart: 1, sourceEnd: 6, label: "Addendum" },
        { id: "seg_03", clipId: "clip-1", sourceStart: 10, sourceEnd: 14, label: "Wrap" },
      ],
    };

    expect(mapSourceToTimeline(multiClipEdl, 3, "clip-1", "clip-1")).toBeCloseTo(3, 5);
    expect(mapSourceToTimeline(multiClipEdl, 3, "clip-2", "clip-1")).toBeCloseTo(7, 5);
    expect(mapSourceToTimeline(multiClipEdl, 12, "clip-2", "clip-1")).toBeNull();

    expect(isSourceRangeInEdl(multiClipEdl, 1.5, 3.0, "clip-2", "clip-1")).toBe(true);
    expect(isSourceRangeInEdl(multiClipEdl, 10.5, 11.5, "clip-2", "clip-1")).toBe(false);
    expect(isSourceRangeInEdl(multiClipEdl, 10.5, 11.5, "clip-1", "clip-1")).toBe(true);

    const movedEarlier = reorderSegmentInEdl(multiClipEdl, "seg_02", -1);
    expect(movedEarlier.segments.map((s) => s.id)).toEqual(["seg_02", "seg_01", "seg_03"]);

    const movedLater = reorderSegmentInEdl(movedEarlier, "seg_02", 1);
    expect(movedLater.segments.map((s) => s.id)).toEqual(["seg_01", "seg_02", "seg_03"]);

    expect(reorderSegmentInEdl(multiClipEdl, "seg_01", -1)).toBe(multiClipEdl);
  });
});
