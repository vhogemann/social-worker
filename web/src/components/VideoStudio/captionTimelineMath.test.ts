import { describe, it, expect } from "vitest";
import type { VideoEdl, VideoSourceClipDto } from "../../api/videos";
import {
  buildCaptionCues,
  DEFAULT_CAPTION_SETTINGS,
  getActiveCaptionCue,
  getActiveTextOverlays,
} from "./captionTimelineMath";

const sampleClips: VideoSourceClipDto[] = [
  {
    id: "clip-1",
    clipIndex: 1,
    title: "Intro",
    status: "Ready",
    durationSeconds: 10,
    silenceIntervals: [],
    waveformPeaks: [],
    retakeClusters: [],
    transcript: {
      transcript: "Linux runs smoothly",
      segments: [
        {
          id: 1,
          start: 1.0,
          end: 4.0,
          text: "Linux runs smoothly",
          words: [
            { word: "Linux", start: 1.0, end: 1.5, probability: 0.99 },
            { word: "runs", start: 1.6, end: 2.1, probability: 0.99 },
            { word: "smoothly", start: 2.2, end: 3.2, probability: 0.99 },
          ],
        },
      ],
    },
    createdAt: "2026-01-01T00:00:00Z",
  },
];

describe("captionTimelineMath", () => {
  it("projects EDL captions with overrides and detects active highlighted word", () => {
    const edl: VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", clipId: "clip-1", sourceStart: 0.5, sourceEnd: 4.5 }],
      overlays: [],
      captions: {
        ...DEFAULT_CAPTION_SETTINGS,
        enabled: true,
        cueOverrides: [{ index: 0, text: "Arch runs fast!", hidden: false }],
      },
    };

    const cues = buildCaptionCues(edl, sampleClips);
    expect(cues).toHaveLength(1);
    expect(cues[0].text).toBe("Arch runs fast!");
    expect(cues[0].isOverridden).toBe(true);
    expect(cues[0].start).toBeCloseTo(0.5, 3);

    const active = getActiveCaptionCue(cues, 1.3);
    expect(active).not.toBeNull();
    expect(active?.activeWordIndex).toBe(1);
    expect(getActiveCaptionCue(cues, 3.8)).toBeNull();
  });

  it("computes active text overlays with fade transitions", () => {
    const edl: VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "16:9",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10 }],
      overlays: [],
      textOverlays: [
        {
          id: "txt_01",
          text: "MacBook Air Demo",
          timelineStart: 1.0,
          timelineEnd: 5.0,
          preset: "callout",
          position: "top",
          fontScale: 1.0,
          color: "#FFFFFF",
          backgroundColor: "#09090B",
          backgroundOpacity: 0.8,
          transition: "fade",
          transitionDurationMs: 500,
        },
      ],
    };

    expect(getActiveTextOverlays(edl, 0.5)).toHaveLength(0);
    const fadeIn = getActiveTextOverlays(edl, 1.25);
    expect(fadeIn).toHaveLength(1);
    expect(fadeIn[0].opacity).toBeCloseTo(0.5, 2);
    expect(getActiveTextOverlays(edl, 3.0)[0].opacity).toBe(1);
  });
});
