import { useCallback, useEffect, useState } from "react";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";

export type StudioViewportPreference = "auto" | "mobile" | "desktop";

export const STUDIO_VIEWPORT_MODE_KEY = "social-worker-video-studio-mode-v1";

function loadPreference(): StudioViewportPreference {
  if (typeof window === "undefined") return "auto";
  try {
    const raw = window.localStorage.getItem(STUDIO_VIEWPORT_MODE_KEY);
    if (raw === "mobile" || raw === "desktop" || raw === "auto") {
      return raw;
    }
  } catch {
    return "auto";
  }
  return "auto";
}

export function useStudioViewportMode() {
  const theme = useTheme();
  const isCompactViewport = useMediaQuery(theme.breakpoints.down("md"));
  const [preference, setPreferenceState] = useState<StudioViewportPreference>(() => loadPreference());

  useEffect(() => {
    try {
      window.localStorage.setItem(STUDIO_VIEWPORT_MODE_KEY, preference);
    } catch {
    }
  }, [preference]);

  const setPreference = useCallback((next: StudioViewportPreference) => {
    setPreferenceState(next);
  }, []);

  const isMobileMode =
    preference === "mobile" ? true : preference === "desktop" ? false : isCompactViewport;

  return {
    preference,
    isMobileMode,
    isCompactViewport,
    setPreference,
  };
}
