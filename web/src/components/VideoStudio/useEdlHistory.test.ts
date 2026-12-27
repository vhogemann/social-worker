import { describe, it, expect } from "vitest";
import { renderHook, act } from "@testing-library/react";
import type { VideoEdl } from "../../api/videos";
import { useEdlHistory } from "./useEdlHistory";

function makeEdl(endSec: number): VideoEdl {
  return {
    schemaVersion: 1,
    aspectRatio: "16:9",
    framingMode: "crop",
    targetDurationSeconds: 60,
    audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
    jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.05 },
    segments: [{ id: "seg_1", sourceStart: 0, sourceEnd: endSec }],
    overlays: [],
    textOverlays: [],
  };
}

describe("useEdlHistory", () => {
  it("supports applyChange, undo, redo, discard, and reset", () => {
    const initial = makeEdl(10);
    const { result } = renderHook(() => useEdlHistory(initial));

    expect(result.current.dirty).toBe(false);
    expect(result.current.canUndo).toBe(false);
    expect(result.current.canRedo).toBe(false);

    const v2 = makeEdl(12);
    const v3 = makeEdl(15);

    act(() => {
      result.current.applyChange(v2);
    });
    expect(result.current.dirty).toBe(true);
    expect(result.current.canUndo).toBe(true);
    expect(result.current.edl?.segments[0].sourceEnd).toBe(12);

    act(() => {
      result.current.applyChange(v3);
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(15);

    act(() => {
      result.current.undo();
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(12);
    expect(result.current.canRedo).toBe(true);

    act(() => {
      result.current.undo();
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(10);
    expect(result.current.dirty).toBe(false);
    expect(result.current.canUndo).toBe(false);

    act(() => {
      result.current.redo();
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(12);
    expect(result.current.dirty).toBe(true);

    act(() => {
      result.current.discard();
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(10);
    expect(result.current.dirty).toBe(false);
    expect(result.current.canUndo).toBe(false);
    expect(result.current.canRedo).toBe(false);

    const v4 = makeEdl(20);
    act(() => {
      result.current.applyChange(makeEdl(18));
      result.current.reset(v4);
    });
    expect(result.current.edl?.segments[0].sourceEnd).toBe(20);
    expect(result.current.dirty).toBe(false);
    expect(result.current.canUndo).toBe(false);
  });

  it("caps undo history at 50 entries", () => {
    const { result } = renderHook(() => useEdlHistory(makeEdl(1)));

    act(() => {
      for (let i = 2; i <= 60; i++) {
        result.current.applyChange(makeEdl(i));
      }
    });

    let steps = 0;
    while (result.current.canUndo) {
      act(() => {
        result.current.undo();
      });
      steps++;
    }

    expect(steps).toBe(50);
    expect(result.current.edl?.segments[0].sourceEnd).toBe(10);
  });
});
