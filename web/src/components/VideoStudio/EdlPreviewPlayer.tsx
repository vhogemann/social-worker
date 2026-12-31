import React, { useEffect, useMemo, useRef, useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import Slider from "@mui/material/Slider";
import Stack from "@mui/material/Stack";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import PlayArrowRoundedIcon from "@mui/icons-material/PlayArrowRounded";
import PauseRoundedIcon from "@mui/icons-material/PauseRounded";
import VolumeOffOutlinedIcon from "@mui/icons-material/VolumeOffOutlined";
import VolumeUpOutlinedIcon from "@mui/icons-material/VolumeUpOutlined";
import type {
  TextOverlayPosition,
  TextOverlayPreset,
  TranscriptDocumentDto,
  VideoAspectRatio,
  VideoEdl,
  VideoFramingMode,
  VideoSourceClipDto,
  VideoVisualAssetDto,
} from "../../api/videos";
import {
  buildCaptionCues,
  getActiveCaptionCue,
  getActiveTextOverlays,
} from "./captionTimelineMath";
import {
  buildTimelineSegments,
  formatTimecode,
  getActiveOverlays,
  getEditedDuration,
  mapSourceToTimeline,
  mapTimelineToSource,
} from "./edlTimelineMath";
import { getCanvasContainerSx, getOverlayRenderSpec, type OverlayAspectRatio } from "./overlayLayout";

function hexToRgba(hex: string | null | undefined, opacity: number): string | undefined {
  if (!hex || hex.toLowerCase() === "transparent" || opacity <= 0.01) {
    return undefined;
  }
  const clean = hex.trim();
  if (!/^#[0-9a-fA-F]{6}$/.test(clean)) {
    return `rgba(9, 9, 11, ${opacity})`;
  }
  const r = Number.parseInt(clean.slice(1, 3), 16);
  const g = Number.parseInt(clean.slice(3, 5), 16);
  const b = Number.parseInt(clean.slice(5, 7), 16);
  return `rgba(${r}, ${g}, ${b}, ${opacity})`;
}

function getTextOverlayPositionSx(position: TextOverlayPosition): React.CSSProperties {
  const base: React.CSSProperties = {
    position: "absolute",
    zIndex: 8,
    pointerEvents: "none",
    maxWidth: "88%",
  };

  switch (position) {
    case "top_left":
      return { ...base, top: "6%", left: "5%", textAlign: "left" };
    case "top_right":
      return { ...base, top: "6%", right: "5%", textAlign: "right" };
    case "bottom_left":
      return { ...base, bottom: "12%", left: "5%", textAlign: "left" };
    case "bottom_right":
      return { ...base, bottom: "12%", right: "5%", textAlign: "right" };
    case "bottom":
      return { ...base, bottom: "12%", left: "50%", transform: "translateX(-50%)", textAlign: "center" };
    case "center":
      return { ...base, top: "50%", left: "50%", transform: "translate(-50%, -50%)", textAlign: "center" };
    case "top":
    default:
      return { ...base, top: "6%", left: "50%", transform: "translateX(-50%)", textAlign: "center" };
  }
}

function getPresetBaseFontSize(preset: TextOverlayPreset): string {
  switch (preset) {
    case "title":
      return "1.45rem";
    case "badge":
      return "0.82rem";
    case "lower_third":
      return "0.95rem";
    case "callout":
    default:
      return "1.05rem";
  }
}

export interface EdlPreviewPlayerProps {
  signedProxyUrl?: string | null;
  signedOutputUrl?: string | null;
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  transcript?: TranscriptDocumentDto | null;
  projectAspectRatio?: VideoAspectRatio;
  projectFramingMode?: VideoFramingMode;
  visualAssets: VideoVisualAssetDto[];
  targetDurationSeconds: number;
  seekSourceSeconds?: { time: number; clipId?: string | null; seq: number } | null;
  seekTimelineSeconds?: { time: number; seq: number } | null;
  onTimelineTimeChange?: (timelineTimeSeconds: number) => void;
  studioMode?: boolean;
  mobileMode?: boolean;
  compactMobile?: boolean;
}

const PLAYBACK_SPEEDS = [1, 1.25, 1.5, 2] as const;

export const EdlPreviewPlayer: React.FC<EdlPreviewPlayerProps> = ({
  signedProxyUrl,
  signedOutputUrl,
  edl,
  sourceClips,
  transcript,
  projectAspectRatio,
  projectFramingMode,
  visualAssets,
  targetDurationSeconds,
  seekSourceSeconds,
  seekTimelineSeconds,
  onTimelineTimeChange,
  studioMode = false,
  mobileMode = false,
  compactMobile = false,
}) => {
  const outputVideoRef = useRef<HTMLVideoElement>(null);
  const clipVideoRefs = useRef<Map<string, HTMLVideoElement>>(new Map());
  const activeSegIndexRef = useRef<number>(0);
  const lastReportedTimeRef = useRef<number>(0);
  const preseekedSegmentRef = useRef<number>(-1);

  const [mode, setMode] = useState<"edl" | "output">(signedOutputUrl ? "output" : "edl");
  const [playing, setPlaying] = useState(false);
  const [timelineTime, setTimelineTime] = useState(0);
  const [outputDuration, setOutputDuration] = useState(0);
  const [activeSegIndex, setActiveSegIndex] = useState(0);
  const [playbackRate, setPlaybackRate] = useState<(typeof PLAYBACK_SPEEDS)[number]>(1);
  const [muted, setMuted] = useState(false);

  const togglePlayRef = useRef<() => void>(() => {});
  const seekRelativeRef = useRef<(deltaSeconds: number) => void>(() => {});
  const overlayVideoRefs = useRef<Map<string, HTMLVideoElement>>(new Map());

  useEffect(() => {
    if (!signedOutputUrl && mode === "output") {
      setMode("edl");
    }
  }, [signedOutputUrl, mode]);

  const edlDuration = useMemo(() => getEditedDuration(edl), [edl]);
  const totalDuration = mode === "output" ? outputDuration || edlDuration : edlDuration;
  const timelineBlocks = useMemo(() => buildTimelineSegments(edl), [edl]);
  const defaultClipId = sourceClips?.[0]?.id ?? null;

  useEffect(() => {
    if (outputVideoRef.current) {
      outputVideoRef.current.playbackRate = playbackRate;
      outputVideoRef.current.muted = muted;
    }
    clipVideoRefs.current.forEach((el) => {
      el.playbackRate = playbackRate;
      el.muted = muted;
    });
  }, [playbackRate, muted, mode, timelineBlocks.length]);

  const proxyEntries = useMemo(() => {
    const entries: { key: string; url: string }[] = [];
    const seen = new Set<string>();
    for (const clip of sourceClips ?? []) {
      if (clip.signedProxyUrl && !seen.has(clip.id)) {
        seen.add(clip.id);
        entries.push({ key: clip.id, url: clip.signedProxyUrl });
      }
    }
    if (entries.length === 0 && signedProxyUrl) {
      entries.push({ key: "__default__", url: signedProxyUrl });
    }
    return entries;
  }, [sourceClips, signedProxyUrl]);

  const resolveVideoKeyForSegment = (segIndex: number): string | null => {
    if (proxyEntries.length === 0) return null;
    const seg = edl?.segments[segIndex];
    const requestedKey = seg?.clipId ?? defaultClipId ?? "__default__";
    if (proxyEntries.some((e) => e.key === requestedKey)) {
      return requestedKey;
    }
    return proxyEntries[0].key;
  };

  const getVideoElementForSegment = (segIndex: number): HTMLVideoElement | null => {
    if (mode === "output") {
      return outputVideoRef.current;
    }
    const key = resolveVideoKeyForSegment(segIndex);
    if (!key) return null;
    return clipVideoRefs.current.get(key) ?? null;
  };

  const pauseOtherClips = (keepKey: string | null) => {
    clipVideoRefs.current.forEach((el, key) => {
      if (key !== keepKey && !el.paused) {
        el.pause();
      }
    });
  };

  const assetById = useMemo(() => {
    const map = new Map<string, VideoVisualAssetDto>();
    for (const a of visualAssets) {
      map.set(a.id, a);
    }
    return map;
  }, [visualAssets]);

  const activeOverlays = useMemo(() => {
    if (mode !== "edl") return [];
    return getActiveOverlays(edl, timelineTime);
  }, [mode, edl, timelineTime]);

  useEffect(() => {
    if (mode !== "edl") return;
    for (const { overlay } of activeOverlays) {
      const el = overlayVideoRefs.current.get(overlay.id);
      if (!el) continue;
      el.playbackRate = playbackRate;
      const desiredTime = Math.max(0, timelineTime - overlay.timelineStart);
      if (Math.abs(el.currentTime - desiredTime) > (playing ? 0.25 : 0.05)) {
        try {
          el.currentTime = desiredTime;
        } catch {
        }
      }
      if (playing && el.paused) {
        void el.play().catch(() => undefined);
      } else if (!playing && !el.paused) {
        el.pause();
      }
    }
  }, [mode, activeOverlays, timelineTime, playing, playbackRate]);

  const activeTextOverlays = useMemo(() => {
    if (mode !== "edl") return [];
    return getActiveTextOverlays(edl, timelineTime);
  }, [mode, edl, timelineTime]);

  const captionCues = useMemo(
    () => buildCaptionCues(edl, sourceClips, transcript),
    [edl, sourceClips, transcript]
  );

  const activeCaption = useMemo(() => {
    if (mode !== "edl" || !edl?.captions?.enabled) return null;
    return getActiveCaptionCue(captionCues, timelineTime);
  }, [mode, edl?.captions?.enabled, captionCues, timelineTime]);

  useEffect(() => {
    if (!seekSourceSeconds || mode !== "edl" || !edl) return;
    const mapped = mapSourceToTimeline(edl, seekSourceSeconds.time, seekSourceSeconds.clipId, defaultClipId);
    if (mapped !== null) {
      const target = mapTimelineToSource(edl, mapped);
      if (target) {
        activeSegIndexRef.current = target.segmentIndex;
        setActiveSegIndex(target.segmentIndex);
        preseekedSegmentRef.current = -1;
        const activeKey = resolveVideoKeyForSegment(target.segmentIndex);
        pauseOtherClips(activeKey);
        const v = getVideoElementForSegment(target.segmentIndex);
        if (v) {
          v.currentTime = target.sourceTime;
        }
        lastReportedTimeRef.current = target.clampedTimelineTime;
        setTimelineTime(target.clampedTimelineTime);
      }
    } else {
      const targetClipIdx = seekSourceSeconds.clipId
        ? edl.segments.findIndex((s) => s.clipId === seekSourceSeconds.clipId)
        : 0;
      const v = getVideoElementForSegment(Math.max(0, targetClipIdx));
      if (v) {
        v.currentTime = seekSourceSeconds.time;
      }
    }
  }, [seekSourceSeconds, mode, edl]);

  useEffect(() => {
    if (!seekTimelineSeconds) return;
    const clamped = Math.max(0, Math.min(seekTimelineSeconds.time, Math.max(0, totalDuration)));

    if (mode === "output") {
      const v = outputVideoRef.current;
      if (v) {
        v.currentTime = clamped;
      }
      lastReportedTimeRef.current = clamped;
      setTimelineTime(clamped);
      return;
    }

    if (edl && edl.segments.length > 0) {
      const target = mapTimelineToSource(edl, clamped);
      if (target) {
        activeSegIndexRef.current = target.segmentIndex;
        setActiveSegIndex(target.segmentIndex);
        preseekedSegmentRef.current = -1;
        const activeKey = resolveVideoKeyForSegment(target.segmentIndex);
        pauseOtherClips(activeKey);
        const v = getVideoElementForSegment(target.segmentIndex);
        if (v) {
          v.currentTime = target.sourceTime;
        }
        lastReportedTimeRef.current = target.clampedTimelineTime;
        setTimelineTime(target.clampedTimelineTime);
        return;
      }
    }

    lastReportedTimeRef.current = clamped;
    setTimelineTime(clamped);
  }, [seekTimelineSeconds, mode, edl, totalDuration]);

  useEffect(() => {
    onTimelineTimeChange?.(timelineTime);
  }, [timelineTime, onTimelineTimeChange]);

  useEffect(() => {
    if (!playing || mode !== "edl" || !edl || edl.segments.length === 0) {
      return;
    }

    let rafId = 0;

    const tick = () => {
      const segs = edl.segments;
      let idx = activeSegIndexRef.current;
      if (idx < 0 || idx >= segs.length) {
        idx = 0;
        activeSegIndexRef.current = 0;
        setActiveSegIndex(0);
      }

      const currentSeg = segs[idx];
      const currentKey = resolveVideoKeyForSegment(idx);
      const v = currentKey ? clipVideoRefs.current.get(currentKey) : undefined;
      if (!v) {
        setPlaying(false);
        return;
      }

      const srcTime = v.currentTime;

      if (idx + 1 < segs.length && currentSeg.sourceEnd - srcTime <= 0.5 && preseekedSegmentRef.current !== idx + 1) {
        const nextKey = resolveVideoKeyForSegment(idx + 1);
        if (nextKey && nextKey !== currentKey) {
          const nextEl = clipVideoRefs.current.get(nextKey);
          if (nextEl) {
            nextEl.currentTime = segs[idx + 1].sourceStart;
          }
        }
        preseekedSegmentRef.current = idx + 1;
      }

      if (srcTime < currentSeg.sourceStart - 0.15) {
        v.currentTime = currentSeg.sourceStart;
      } else if (srcTime >= currentSeg.sourceEnd - 0.03) {
        if (idx + 1 < segs.length) {
          const nextIdx = idx + 1;
          const nextSeg = segs[nextIdx];
          const nextKey = resolveVideoKeyForSegment(nextIdx);
          activeSegIndexRef.current = nextIdx;
          setActiveSegIndex(nextIdx);
          preseekedSegmentRef.current = -1;

          if (nextKey && nextKey !== currentKey) {
            v.pause();
            const nextEl = clipVideoRefs.current.get(nextKey);
            if (nextEl) {
              nextEl.playbackRate = playbackRate;
              nextEl.muted = muted;
              nextEl.currentTime = nextSeg.sourceStart;
              void nextEl.play().catch(() => undefined);
            }
          } else {
            v.currentTime = nextSeg.sourceStart;
          }

          const segOffset = timelineBlocks[nextIdx]?.timelineStart ?? 0;
          lastReportedTimeRef.current = segOffset;
          setTimelineTime(segOffset);
          rafId = requestAnimationFrame(tick);
          return;
        } else {
          v.pause();
          setPlaying(false);
          lastReportedTimeRef.current = edlDuration;
          setTimelineTime(edlDuration);
          return;
        }
      }

      const segBaseTimeline = timelineBlocks[idx]?.timelineStart ?? 0;
      const clampedInSeg = Math.max(0, Math.min(v.currentTime - currentSeg.sourceStart, currentSeg.sourceEnd - currentSeg.sourceStart));
      const virtualPos = segBaseTimeline + clampedInSeg;
      if (Math.abs(virtualPos - lastReportedTimeRef.current) >= 0.04) {
        lastReportedTimeRef.current = virtualPos;
        setTimelineTime(virtualPos);
      }

      rafId = requestAnimationFrame(tick);
    };

    rafId = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(rafId);
  }, [playing, mode, edl, edlDuration, timelineBlocks, proxyEntries]);

  const handleTogglePlay = async () => {
    if (mode === "output") {
      const v = outputVideoRef.current;
      if (!v) return;
      if (playing) {
        v.pause();
        setPlaying(false);
      } else {
        await v.play().catch(() => undefined);
        setPlaying(true);
      }
      return;
    }

    if (playing) {
      pauseOtherClips(null);
      setPlaying(false);
      return;
    }

    let targetIdx = activeSegIndexRef.current;
    if (edl && edl.segments.length > 0) {
      const restartFromStart = timelineTime >= edlDuration - 0.05;
      const mapped = mapTimelineToSource(edl, restartFromStart ? 0 : timelineTime);
      if (mapped) {
        targetIdx = mapped.segmentIndex;
        activeSegIndexRef.current = mapped.segmentIndex;
        setActiveSegIndex(mapped.segmentIndex);
        const targetEl = getVideoElementForSegment(mapped.segmentIndex);
        if (targetEl) {
          targetEl.currentTime = mapped.sourceTime;
        }
        if (restartFromStart) {
          lastReportedTimeRef.current = 0;
          setTimelineTime(0);
        }
      }
    }

    const activeEl = getVideoElementForSegment(targetIdx);
    if (!activeEl) return;
    activeEl.playbackRate = playbackRate;
    activeEl.muted = muted;
    pauseOtherClips(resolveVideoKeyForSegment(targetIdx));
    await activeEl.play().catch(() => undefined);
    setPlaying(true);
  };

  const seekToTime = (rawTargetSec: number) => {
    const targetSec = Math.max(0, Math.min(rawTargetSec, Math.max(0, totalDuration)));
    lastReportedTimeRef.current = targetSec;
    setTimelineTime(targetSec);

    if (mode === "output") {
      if (outputVideoRef.current) {
        outputVideoRef.current.currentTime = targetSec;
      }
      return;
    }

    if (edl) {
      const mapped = mapTimelineToSource(edl, targetSec);
      if (mapped) {
        activeSegIndexRef.current = mapped.segmentIndex;
        setActiveSegIndex(mapped.segmentIndex);
        preseekedSegmentRef.current = -1;
        const activeKey = resolveVideoKeyForSegment(mapped.segmentIndex);
        pauseOtherClips(playing ? activeKey : null);
        const activeEl = getVideoElementForSegment(mapped.segmentIndex);
        if (activeEl) {
          activeEl.currentTime = mapped.sourceTime;
          if (playing && activeEl.paused) {
            void activeEl.play().catch(() => undefined);
          }
        }
      }
    }
  };

  const handleScrub = (_: Event, value: number | number[]) => {
    const targetSec = Array.isArray(value) ? value[0] : value;
    seekToTime(targetSec);
  };

  const hasEdlVideo = proxyEntries.length > 0;
  const hasAnyVideo = mode === "output" ? Boolean(signedOutputUrl) : hasEdlVideo;

  togglePlayRef.current = () => {
    if (!hasAnyVideo) return;
    void handleTogglePlay();
  };
  seekRelativeRef.current = (deltaSeconds: number) => {
    if (!hasAnyVideo || totalDuration <= 0) return;
    seekToTime(timelineTime + deltaSeconds);
  };

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.ctrlKey || e.metaKey || e.altKey) return;
      const target = e.target as HTMLElement | null;
      const activeEl = document.activeElement as HTMLElement | null;
      const checkEl = target ?? activeEl;
      if (checkEl) {
        const tag = checkEl.tagName;
        if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || checkEl.isContentEditable) {
          return;
        }
        if (checkEl.closest?.('[role="dialog"]')) {
          return;
        }
      }

      if (e.code === "Space" || e.key === " ") {
        e.preventDefault();
        togglePlayRef.current();
      } else if (e.key === "ArrowLeft") {
        e.preventDefault();
        seekRelativeRef.current(e.shiftKey ? -5 : -1);
      } else if (e.key === "ArrowRight") {
        e.preventDefault();
        seekRelativeRef.current(e.shiftKey ? 5 : 1);
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, []);
  const activeClipKey = resolveVideoKeyForSegment(activeSegIndex);
  const isPortrait = edl ? edl.aspectRatio === "9:16" : projectAspectRatio === "Portrait9x16";
  const aspectRatio: OverlayAspectRatio = isPortrait ? "9:16" : "16:9";
  const baseFramingMode = edl?.framingMode ?? (projectFramingMode === "BlurPad" ? "blur_pad" : "crop");
  const activeFramingMode = (mode === "edl" ? edl?.segments[activeSegIndex]?.framingMode : null) ?? baseFramingMode;
  const targetDelta = Math.round(edlDuration - targetDurationSeconds);

  return (
    <Box
      sx={
        studioMode
          ? {
              height: "100%",
              minHeight: 0,
              display: "flex",
              flexDirection: "column",
              overflow: "hidden",
              bgcolor: "#09090b",
            }
          : {
              borderRadius: 3,
              border: 1,
              borderColor: "divider",
              overflow: "hidden",
              bgcolor: "background.paper",
            }
      }
      data-testid="edl-preview-player"
    >
      <Box
        data-testid="preview-stage"
        onClick={mobileMode && hasAnyVideo ? handleTogglePlay : undefined}
        sx={
          studioMode
            ? {
                flex: 1,
                minHeight: 0,
                width: "100%",
                p: mobileMode ? (compactMobile ? 0.5 : 0.75) : 1.5,
                bgcolor: "#09090b",
                containerType: "size",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                overflow: "hidden",
                position: "relative",
                cursor: mobileMode && hasAnyVideo ? "pointer" : undefined,
              }
            : {
                width: "100%",
                bgcolor: "#05070a",
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                overflow: "hidden",
              }
        }
      >
        <Box
          data-testid="preview-video-canvas"
          data-aspect-ratio={aspectRatio}
          sx={getCanvasContainerSx(isPortrait, studioMode)}
        >
          {mode === "output" ? (
            signedOutputUrl ? (
              <video
                ref={outputVideoRef}
                src={signedOutputUrl}
                playsInline
                preload="metadata"
                onEnded={() => setPlaying(false)}
                onTimeUpdate={() => {
                  if (mode === "output" && outputVideoRef.current) {
                    setTimelineTime(outputVideoRef.current.currentTime);
                  }
                }}
                onLoadedMetadata={() => {
                  if (mode === "output" && outputVideoRef.current) {
                    setOutputDuration(outputVideoRef.current.duration || 0);
                  }
                }}
                className={activeFramingMode === "crop" ? "w-full h-full object-cover" : "w-full h-full object-contain"}
              />
            ) : (
              <Typography variant="body2" color="text.secondary" sx={{ px: 2, textAlign: "center" }}>
                Final rendered video will appear here once render finishes.
              </Typography>
            )
          ) : hasEdlVideo ? (
            proxyEntries.map((entry) => {
              const isVisible = entry.key === activeClipKey;
              return (
                <video
                  key={entry.key}
                  ref={(el) => {
                    if (el) {
                      clipVideoRefs.current.set(entry.key, el);
                    } else {
                      clipVideoRefs.current.delete(entry.key);
                    }
                  }}
                  src={entry.url}
                  playsInline
                  preload="metadata"
                  onEnded={() => setPlaying(false)}
                  className={activeFramingMode === "crop" ? "w-full h-full object-cover" : "w-full h-full object-contain"}
                  style={
                    isVisible
                      ? undefined
                      : {
                          position: "absolute",
                          inset: 0,
                          visibility: "hidden",
                          pointerEvents: "none",
                        }
                  }
                />
              );
            })
          ) : (
            <Typography variant="body2" color="text.secondary" sx={{ px: 2, textAlign: "center" }}>
              Streaming proxy will appear here once ingest completes.
            </Typography>
          )}

          {activeOverlays.map(({ overlay, opacity }) => {
            const asset = overlay.mediaAssetId ? assetById.get(overlay.mediaAssetId) : undefined;
            if (!asset) return null;
            const url = asset.signedUrl;
            const isVideoAsset =
              asset.kind === "MotionGraphic" || Boolean(asset.mimeType?.startsWith("video/"));
            const spec = getOverlayRenderSpec(overlay.layout, aspectRatio);
            if (isVideoAsset) {
              const videoElement = (
                <video
                  ref={(el) => {
                    if (el) {
                      overlayVideoRefs.current.set(overlay.id, el);
                    } else {
                      overlayVideoRefs.current.delete(overlay.id);
                    }
                  }}
                  data-testid={`preview-overlay-video-${overlay.id}`}
                  src={url}
                  muted
                  playsInline
                  preload="auto"
                  style={
                    spec.kind === "backdrop"
                      ? spec.imageStyle
                      : { ...spec.imageStyle, opacity }
                  }
                />
              );

              if (spec.kind === "backdrop") {
                return (
                  <div
                    key={overlay.id}
                    style={{
                      ...spec.containerStyle,
                      opacity,
                    }}
                  >
                    {videoElement}
                  </div>
                );
              }

              return <React.Fragment key={overlay.id}>{videoElement}</React.Fragment>;
            }

            if (spec.kind === "backdrop") {
              return (
                <div
                  key={overlay.id}
                  style={{
                    ...spec.containerStyle,
                    opacity,
                  }}
                >
                  <img
                    data-testid={`preview-overlay-${overlay.id}`}
                    src={url}
                    alt={overlay.title ?? "Visual overlay"}
                    style={spec.imageStyle}
                  />
                </div>
              );
            }

            return (
              <img
                key={overlay.id}
                data-testid={`preview-overlay-${overlay.id}`}
                src={url}
                alt={overlay.title ?? "Visual overlay"}
                style={{
                  ...spec.imageStyle,
                  opacity,
                }}
              />
            );
          })}

          {activeTextOverlays.map(({ overlay, opacity }) => {
            const bgColor = hexToRgba(overlay.backgroundColor, overlay.backgroundOpacity);
            return (
              <div
                key={overlay.id}
                data-testid={`preview-text-overlay-${overlay.id}`}
                style={{
                  ...getTextOverlayPositionSx(overlay.position),
                  opacity,
                  color: overlay.color,
                  backgroundColor: bgColor,
                  padding: bgColor ? "6px 12px" : "2px 4px",
                  borderRadius: 8,
                  fontWeight: 700,
                  fontSize: `calc(${getPresetBaseFontSize(overlay.preset)} * ${overlay.fontScale})`,
                  lineHeight: 1.2,
                  textShadow: bgColor ? "none" : "0 2px 8px rgba(0, 0, 0, 0.9)",
                }}
              >
                <div>{overlay.text}</div>
                {overlay.subtitle && (
                  <div style={{ fontSize: "0.66em", fontWeight: 500, opacity: 0.92, marginTop: 2 }}>
                    {overlay.subtitle}
                  </div>
                )}
              </div>
            );
          })}

          {activeCaption && (() => {
            const cap = edl?.captions;
            if (!cap) return null;
            const posStyle: React.CSSProperties =
              cap.position === "top"
                ? { top: "7%" }
                : cap.position === "center"
                  ? { top: "50%", transform: "translate(-50%, -50%)" }
                  : { bottom: aspectRatio === "9:16" ? "13%" : "8%" };
            const isCleanBar = cap.style === "clean_bar";
            const words = activeCaption.cue.words;

            return (
              <div
                data-testid="preview-caption"
                style={{
                  position: "absolute",
                  left: "50%",
                  transform: posStyle.transform ?? "translateX(-50%)",
                  ...posStyle,
                  zIndex: 9,
                  pointerEvents: "none",
                  width: "86%",
                  textAlign: "center",
                  fontWeight: 800,
                  fontSize: `calc(${aspectRatio === "9:16" ? "1.1rem" : "1.15rem"} * ${cap.fontScale})`,
                  lineHeight: 1.25,
                }}
              >
                <span
                  style={{
                    display: "inline-block",
                    padding: isCleanBar ? "4px 10px" : "0px",
                    borderRadius: isCleanBar ? 8 : 0,
                    backgroundColor: isCleanBar ? "rgba(9, 9, 11, 0.78)" : "transparent",
                    textShadow: isCleanBar
                      ? "none"
                      : "0 2px 6px rgba(0,0,0,0.95), -1px -1px 0 #000, 1px -1px 0 #000, -1px 1px 0 #000, 1px 1px 0 #000",
                    color: cap.primaryColor,
                  }}
                >
                  {words.length > 0 && cap.style === "word_highlight"
                    ? words.map((w, idx) => {
                        const displayWord = cap.uppercase ? w.word.toUpperCase() : w.word;
                        const isActive = idx === activeCaption.activeWordIndex;
                        return (
                          <span
                            key={`${w.word}-${idx}`}
                            style={{
                              color: isActive ? cap.highlightColor : cap.primaryColor,
                              display: "inline-block",
                              transform: isActive ? "scale(1.06)" : "none",
                              marginRight: idx < words.length - 1 ? "0.28em" : 0,
                            }}
                          >
                            {displayWord}
                          </span>
                        );
                      })
                    : cap.uppercase
                      ? activeCaption.cue.text.toUpperCase()
                      : activeCaption.cue.text}
                </span>
              </div>
            );
          })()}

          {mobileMode && hasAnyVideo && !playing && (
            <Box
              data-testid="mobile-preview-play-indicator"
              sx={{
                position: "absolute",
                inset: 0,
                zIndex: 12,
                display: "flex",
                alignItems: "center",
                justifyContent: "center",
                pointerEvents: "none",
              }}
            >
              <Box
                sx={{
                  width: 48,
                  height: 48,
                  borderRadius: "50%",
                  bgcolor: "rgba(9, 9, 11, 0.58)",
                  color: "#fff",
                  display: "flex",
                  alignItems: "center",
                  justifyContent: "center",
                  border: "1px solid rgba(255, 255, 255, 0.25)",
                }}
              >
                <PlayArrowRoundedIcon fontSize="large" />
              </Box>
            </Box>
          )}
        </Box>
      </Box>

      <Box
        sx={
          studioMode
            ? {
                px: mobileMode ? 0.75 : 1.5,
                py: mobileMode ? 0.25 : 0.75,
                flexShrink: 0,
                bgcolor: "background.paper",
                borderTop: 1,
                borderColor: "divider",
              }
            : { p: 1.5 }
        }
      >
        <Stack direction="row" spacing={mobileMode ? 0.5 : 1.25} alignItems="center">
          <IconButton
            size={studioMode && !mobileMode ? "small" : "medium"}
            onClick={handleTogglePlay}
            disabled={!hasAnyVideo}
            color="primary"
            aria-label={playing ? "Pause" : "Play"}
            data-testid="preview-play-btn"
            sx={mobileMode ? { minWidth: 44, minHeight: 44 } : undefined}
          >
            {playing ? <PauseRoundedIcon /> : <PlayArrowRoundedIcon />}
          </IconButton>

          <Slider
            size="small"
            min={0}
            max={Math.max(0.1, totalDuration)}
            step={0.1}
            value={Math.min(timelineTime, Math.max(0.1, totalDuration))}
            onChange={handleScrub}
            disabled={!hasAnyVideo || totalDuration <= 0}
            aria-label="Timeline position"
            sx={{ flex: 1, minWidth: 48 }}
          />

          <Typography
            variant="caption"
            sx={{ fontFamily: "monospace", whiteSpace: "nowrap", fontSize: mobileMode ? 11 : undefined }}
          >
            {formatTimecode(timelineTime)} / {formatTimecode(totalDuration)}
          </Typography>

          <Button
            size="small"
            variant="outlined"
            disabled={!hasAnyVideo}
            onClick={() => {
              const idx = PLAYBACK_SPEEDS.indexOf(playbackRate);
              setPlaybackRate(PLAYBACK_SPEEDS[(idx + 1) % PLAYBACK_SPEEDS.length]);
            }}
            data-testid="preview-speed-btn"
            sx={{
              minWidth: mobileMode ? 44 : 46,
              minHeight: mobileMode ? 36 : undefined,
              px: mobileMode ? 0.5 : 0.75,
              fontFamily: "monospace",
              fontSize: mobileMode ? 11 : undefined,
            }}
          >
            {playbackRate}x
          </Button>

          <IconButton
            size="small"
            onClick={() => setMuted((prev) => !prev)}
            disabled={!hasAnyVideo}
            aria-label={muted ? "Unmute" : "Mute"}
            data-testid="preview-mute-btn"
            sx={mobileMode ? { minWidth: 44, minHeight: 44 } : undefined}
          >
            {muted ? <VolumeOffOutlinedIcon fontSize="small" /> : <VolumeUpOutlinedIcon fontSize="small" />}
          </IconButton>

          {studioMode && !mobileMode && (
            <Chip
              size="small"
              label={`${formatTimecode(targetDurationSeconds)} (${targetDelta >= 0 ? "+" : ""}${targetDelta}s)`}
              variant="outlined"
              sx={{ display: { xs: "none", lg: "inline-flex" } }}
            />
          )}

          {studioMode && signedOutputUrl && (
            <ToggleButtonGroup
              size="small"
              exclusive
              value={mode}
              onChange={(_, val) => {
                if (!val) return;
                outputVideoRef.current?.pause();
                pauseOtherClips(null);
                setPlaying(false);
                lastReportedTimeRef.current = 0;
                setTimelineTime(0);
                setMode(val);
              }}
            >
              <ToggleButton value="edl" sx={{ py: 0.25, px: mobileMode ? 0.75 : 1, fontSize: mobileMode ? 11 : 12 }}>
                EDL
              </ToggleButton>
              <ToggleButton value="output" sx={{ py: 0.25, px: mobileMode ? 0.75 : 1, fontSize: mobileMode ? 11 : 12 }}>
                {mobileMode ? "Out" : "Output"}
              </ToggleButton>
            </ToggleButtonGroup>
          )}
        </Stack>

        {!studioMode && (
          <Stack
            direction="row"
            justifyContent="space-between"
            alignItems="center"
            flexWrap="wrap"
            gap={1}
            sx={{ mt: 1 }}
          >
            <Stack direction="row" spacing={1} alignItems="center">
              <Chip
                size="small"
                label={`Target: ${formatTimecode(targetDurationSeconds)} (${targetDelta >= 0 ? "+" : ""}${targetDelta}s)`}
                variant="outlined"
              />
              {edl && (
                <Chip
                  size="small"
                  label={`${edl.segments.length} cuts · ${edl.overlays.length} overlays${(edl.textOverlays?.length ?? 0) > 0 ? ` · ${edl.textOverlays!.length} text` : ""}${edl.captions?.enabled ? " · Captions ON" : ""}`}
                  variant="outlined"
                />
              )}
            </Stack>

            {signedOutputUrl && (
              <ToggleButtonGroup
                size="small"
                exclusive
                value={mode}
                onChange={(_, val) => {
                  if (!val) return;
                  outputVideoRef.current?.pause();
                  pauseOtherClips(null);
                  setPlaying(false);
                  lastReportedTimeRef.current = 0;
                  setTimelineTime(0);
                  setMode(val);
                }}
              >
                <ToggleButton value="edl">EDL Preview</ToggleButton>
                <ToggleButton value="output">Final Render</ToggleButton>
              </ToggleButtonGroup>
            )}
          </Stack>
        )}
      </Box>
    </Box>
  );
};
