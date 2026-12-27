import { describe, it, expect, beforeEach } from "vitest";
import { renderHook, act } from "@testing-library/react";
import {
  LEFT_WIDTH_MAX,
  LEFT_WIDTH_MIN,
  RIGHT_WIDTH_MAX,
  RIGHT_WIDTH_MIN,
  STUDIO_LAYOUT_STORAGE_KEY,
  TIMELINE_HEIGHT_MAX,
  TIMELINE_HEIGHT_MIN,
  getDefaultStudioLayout,
  useStudioLayout,
} from "./useStudioLayout";

describe("useStudioLayout", () => {
  beforeEach(() => {
    window.localStorage.clear();
  });

  it("defaults left drawer open on >=1280px and collapsed below 1280px", () => {
    Object.defineProperty(window, "innerWidth", { value: 1440, writable: true, configurable: true });
    expect(getDefaultStudioLayout().leftTab).toBe("transcript");

    Object.defineProperty(window, "innerWidth", { value: 1024, writable: true, configurable: true });
    expect(getDefaultStudioLayout().leftTab).toBeNull();
  });

  it("toggles left tabs, clamps dimensions, and persists to localStorage", () => {
    Object.defineProperty(window, "innerWidth", { value: 1440, writable: true, configurable: true });
    const { result } = renderHook(() => useStudioLayout());

    expect(result.current.leftTab).toBe("transcript");

    act(() => {
      result.current.toggleLeftTab("transcript");
    });
    expect(result.current.leftTab).toBeNull();

    act(() => {
      result.current.toggleLeftTab("visuals");
      result.current.setLeftWidth(999);
      result.current.setRightWidth(50);
      result.current.setTimelineHeight(999);
      result.current.setRightOpen(false);
    });

    expect(result.current.leftTab).toBe("visuals");
    expect(result.current.leftWidth).toBe(LEFT_WIDTH_MAX);
    expect(result.current.rightWidth).toBe(RIGHT_WIDTH_MIN);
    expect(result.current.timelineHeight).toBe(TIMELINE_HEIGHT_MAX);
    expect(result.current.rightOpen).toBe(false);

    const saved = JSON.parse(window.localStorage.getItem(STUDIO_LAYOUT_STORAGE_KEY) || "{}");
    expect(saved.leftTab).toBe("visuals");
    expect(saved.rightOpen).toBe(false);

    act(() => {
      result.current.setLeftWidth(10);
      result.current.setRightWidth(999);
      result.current.setTimelineHeight(10);
    });
    expect(result.current.leftWidth).toBe(LEFT_WIDTH_MIN);
    expect(result.current.rightWidth).toBe(RIGHT_WIDTH_MAX);
    expect(result.current.timelineHeight).toBe(TIMELINE_HEIGHT_MIN);
  });
});
