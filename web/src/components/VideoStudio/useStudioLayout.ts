import { useCallback, useEffect, useState } from "react";

export type StudioLeftTab =
  | "transcript"
  | "visuals"
  | "captions"
  | "clips"
  | "details"
  | "history";

export interface StudioLayoutState {
  leftTab: StudioLeftTab | null;
  leftWidth: number;
  rightOpen: boolean;
  rightWidth: number;
  timelineHeight: number;
}

export const STUDIO_LAYOUT_STORAGE_KEY = "social-worker-video-studio-layout-v1";

export const LEFT_WIDTH_MIN = 240;
export const LEFT_WIDTH_MAX = 480;
export const LEFT_WIDTH_DEFAULT = 320;

export const RIGHT_WIDTH_MIN = 280;
export const RIGHT_WIDTH_MAX = 520;
export const RIGHT_WIDTH_DEFAULT = 360;

export const TIMELINE_HEIGHT_MIN = 160;
export const TIMELINE_HEIGHT_MAX = 420;
export const TIMELINE_HEIGHT_DEFAULT = 220;

const VALID_LEFT_TABS = new Set<StudioLeftTab>([
  "transcript",
  "visuals",
  "captions",
  "clips",
  "details",
  "history",
]);

function clamp(value: number, min: number, max: number): number {
  if (!Number.isFinite(value)) return min;
  return Math.max(min, Math.min(max, Math.round(value)));
}

export function getDefaultStudioLayout(): StudioLayoutState {
  const wide = typeof window === "undefined" || window.innerWidth >= 1280;
  return {
    leftTab: wide ? "transcript" : null,
    leftWidth: LEFT_WIDTH_DEFAULT,
    rightOpen: true,
    rightWidth: RIGHT_WIDTH_DEFAULT,
    timelineHeight: TIMELINE_HEIGHT_DEFAULT,
  };
}

function loadStudioLayout(): StudioLayoutState {
  const defaults = getDefaultStudioLayout();
  if (typeof window === "undefined") return defaults;
  try {
    const raw = window.localStorage.getItem(STUDIO_LAYOUT_STORAGE_KEY);
    if (!raw) return defaults;
    const parsed = JSON.parse(raw) as Partial<StudioLayoutState>;
    const leftTab =
      parsed.leftTab === null
        ? null
        : typeof parsed.leftTab === "string" && VALID_LEFT_TABS.has(parsed.leftTab as StudioLeftTab)
          ? (parsed.leftTab as StudioLeftTab)
          : defaults.leftTab;
    return {
      leftTab,
      leftWidth:
        typeof parsed.leftWidth === "number"
          ? clamp(parsed.leftWidth, LEFT_WIDTH_MIN, LEFT_WIDTH_MAX)
          : defaults.leftWidth,
      rightOpen: typeof parsed.rightOpen === "boolean" ? parsed.rightOpen : defaults.rightOpen,
      rightWidth:
        typeof parsed.rightWidth === "number"
          ? clamp(parsed.rightWidth, RIGHT_WIDTH_MIN, RIGHT_WIDTH_MAX)
          : defaults.rightWidth,
      timelineHeight:
        typeof parsed.timelineHeight === "number"
          ? clamp(parsed.timelineHeight, TIMELINE_HEIGHT_MIN, TIMELINE_HEIGHT_MAX)
          : defaults.timelineHeight,
    };
  } catch {
    return defaults;
  }
}

export function useStudioLayout() {
  const [layout, setLayout] = useState<StudioLayoutState>(() => loadStudioLayout());

  useEffect(() => {
    try {
      window.localStorage.setItem(STUDIO_LAYOUT_STORAGE_KEY, JSON.stringify(layout));
    } catch {
    }
  }, [layout]);

  const toggleLeftTab = useCallback((tab: StudioLeftTab) => {
    setLayout((prev) => ({
      ...prev,
      leftTab: prev.leftTab === tab ? null : tab,
    }));
  }, []);

  const openLeftTab = useCallback((tab: StudioLeftTab) => {
    setLayout((prev) => (prev.leftTab === tab ? prev : { ...prev, leftTab: tab }));
  }, []);

  const closeLeftDrawer = useCallback(() => {
    setLayout((prev) => (prev.leftTab === null ? prev : { ...prev, leftTab: null }));
  }, []);

  const setLeftWidth = useCallback((width: number) => {
    setLayout((prev) => ({
      ...prev,
      leftWidth: clamp(width, LEFT_WIDTH_MIN, LEFT_WIDTH_MAX),
    }));
  }, []);

  const setRightOpen = useCallback((open: boolean) => {
    setLayout((prev) => (prev.rightOpen === open ? prev : { ...prev, rightOpen: open }));
  }, []);

  const setRightWidth = useCallback((width: number) => {
    setLayout((prev) => ({
      ...prev,
      rightWidth: clamp(width, RIGHT_WIDTH_MIN, RIGHT_WIDTH_MAX),
    }));
  }, []);

  const setTimelineHeight = useCallback((height: number) => {
    setLayout((prev) => ({
      ...prev,
      timelineHeight: clamp(height, TIMELINE_HEIGHT_MIN, TIMELINE_HEIGHT_MAX),
    }));
  }, []);

  const resetLayout = useCallback(() => {
    setLayout(getDefaultStudioLayout());
  }, []);

  return {
    ...layout,
    toggleLeftTab,
    openLeftTab,
    closeLeftDrawer,
    setLeftWidth,
    setRightOpen,
    setRightWidth,
    setTimelineHeight,
    resetLayout,
  };
}
