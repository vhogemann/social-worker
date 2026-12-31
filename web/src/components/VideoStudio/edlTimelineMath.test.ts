import { describe, it, expect } from "vitest";
import type { VideoEdl } from "../../api/videos";
import {
  addOverlayToEdl,
  addTextOverlayToEdl,
  buildTimelineSegments,
  cutSourceRangeFromEdl,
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
  removeTextOverlayFromEdl,
  reorderSegmentInEdl,
  setCaptionCueOverrideInEdl,
  splitSegmentAtTimelineTime,
  updateCaptionsInEdl,
  updateOverlayInEdl,
  updateSegmentInEdl,
  updateTextOverlayInEdl,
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

  it("adds, updates, removes text overlays and updates caption settings + cue overrides", () => {
    const addedRes = addTextOverlayToEdl(sampleEdl, 2.0, "callout");
    expect(addedRes.added.id).toBe("txt_01");
    expect(addedRes.edl.textOverlays).toHaveLength(1);

    const updatedText = updateTextOverlayInEdl(addedRes.edl, "txt_01", {
      text: "Important Point",
      timelineStart: -1,
      timelineEnd: 30,
    });
    expect(updatedText.textOverlays?.[0].text).toBe("Important Point");
    expect(updatedText.textOverlays?.[0].timelineStart).toBe(0);
    expect(updatedText.textOverlays?.[0].timelineEnd).toBe(15);

    const removedText = removeTextOverlayFromEdl(updatedText, "txt_01");
    expect(removedText.textOverlays).toHaveLength(0);

    const withCaptions = updateCaptionsInEdl(sampleEdl, {
      enabled: true,
      style: "bold_outline",
      uppercase: true,
    });
    expect(withCaptions.captions?.enabled).toBe(true);
    expect(withCaptions.captions?.style).toBe("bold_outline");

    const withOverride = setCaptionCueOverrideInEdl(withCaptions, 0, {
      text: "Custom fixed caption",
      hidden: false,
    });
    expect(withOverride.captions?.cueOverrides).toHaveLength(1);
    expect(withOverride.captions?.cueOverrides[0].text).toBe("Custom fixed caption");

    const clearedOverride = setCaptionCueOverrideInEdl(withOverride, 0, null);
    expect(clearedOverride.captions?.cueOverrides).toHaveLength(0);
  });

  it("adds overlays, splits cuts at playhead, and updates segment trim + framing safely", () => {
    const { edl: withOv, added } = addOverlayToEdl(
      sampleEdl,
      { id: "asset-link", kind: "LinkCard", title: "News Card", width: 1200, height: 350 },
      12.5
    );
    expect(added.id).toBe("ov_02");
    expect(added.layout).toBe("lower_third");
    expect(added.timelineStart).toBe(12.5);
    expect(added.timelineEnd).toBe(15);

    expect(splitSegmentAtTimelineTime(withOv, "seg_01", 0.05)).toBeNull();
    const splitRes = splitSegmentAtTimelineTime(withOv, "seg_01", 2.5);
    expect(splitRes).not.toBeNull();
    expect(splitRes!.leftId).toBe("seg_01");
    expect(splitRes!.rightId).toBe("seg_03");
    expect(splitRes!.edl.segments.map((s) => s.id)).toEqual(["seg_01", "seg_03", "seg_02"]);
    expect(splitRes!.edl.segments[0].sourceEnd).toBeCloseTo(3.5, 2);
    expect(splitRes!.edl.segments[1].sourceStart).toBeCloseTo(3.5, 2);
    expect(splitRes!.edl.segments[1].sourceEnd).toBeCloseTo(6.0, 2);

    const updated = updateSegmentInEdl(
      splitRes!.edl,
      "seg_02",
      { sourceEnd: 14.0, framingMode: "blur_pad" },
      30
    );
    const updatedSeg = updated.segments.find((s) => s.id === "seg_02");
    expect(updatedSeg?.sourceEnd).toBe(14.0);
    expect(updatedSeg?.framingMode).toBe("blur_pad");
    expect(getEditedDuration(updated)).toBeCloseTo(9.0, 2);
    expect(updated.overlays.map((o) => o.id)).toEqual(["ov_01"]);
  });

  it("cuts source ranges cleanly from the EDL with middle split, head/tail trims, clip isolation, and last-segment guard", () => {
    const midCut = cutSourceRangeFromEdl(sampleEdl, 2.5, 4.0);
    expect(midCut).not.toBeNull();
    expect(midCut!.segments).toEqual([
      expect.objectContaining({ id: "seg_01", sourceStart: 1.0, sourceEnd: 2.5 }),
      expect.objectContaining({ id: "seg_03", sourceStart: 4.0, sourceEnd: 6.0 }),
      expect.objectContaining({ id: "seg_02", sourceStart: 10.0, sourceEnd: 20.0 }),
    ]);

    const headCut = cutSourceRangeFromEdl(sampleEdl, 0.5, 2.5);
    expect(headCut).not.toBeNull();
    expect(headCut!.segments[0]).toMatchObject({ id: "seg_01", sourceStart: 2.5, sourceEnd: 6.0 });

    const tailCut = cutSourceRangeFromEdl(sampleEdl, 16.0, 21.0);
    expect(tailCut).not.toBeNull();
    expect(tailCut!.segments[1]).toMatchObject({ id: "seg_02", sourceStart: 10.0, sourceEnd: 16.0 });
    expect(tailCut!.overlays[0].timelineEnd).toBeLessThanOrEqual(getEditedDuration(tailCut));

    const multiClipEdl: VideoEdl = {
      ...sampleEdl,
      segments: [
        { id: "seg_01", clipId: "clip-a", sourceStart: 0, sourceEnd: 10 },
        { id: "seg_02", clipId: "clip-b", sourceStart: 0, sourceEnd: 10 },
      ],
    };
    const clipCut = cutSourceRangeFromEdl(multiClipEdl, 0, 10, "clip-b", "clip-a");
    expect(clipCut).not.toBeNull();
    expect(clipCut!.segments.map((s) => s.id)).toEqual(["seg_01"]);

    const singleSeg: VideoEdl = {
      ...sampleEdl,
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 5 }],
    };
    expect(cutSourceRangeFromEdl(singleSeg, 0, 5)).toBeNull();
    expect(cutSourceRangeFromEdl(sampleEdl, 30, 35)).toBeNull();
    expect(cutSourceRangeFromEdl(sampleEdl, 4, 4.01)).toBeNull();
  });
});
