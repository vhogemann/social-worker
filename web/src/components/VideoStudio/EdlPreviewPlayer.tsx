import React, { useEffect, useMemo, useRef, useState } from "react";
import Box from "@mui/material/Box";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import Slider from "@mui/material/Slider";
import Stack from "@mui/material/Stack";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import PlayArrowRoundedIcon from "@mui/icons-material/PlayArrowRounded";
import PauseRoundedIcon from "@mui/icons-material/PauseRounded";
import type {
  VideoAspectRatio,
  VideoEdl,
  VideoFramingMode,
  VideoSourceClipDto,
  VideoVisualAssetDto,
} from "../../api/videos";
import {
  buildTimelineSegments,
  formatTimecode,
  getActiveOverlays,
  getEditedDuration,
  mapSourceToTimeline,
  mapTimelineToSource,
} from "./edlTimelineMath";
import { getCanvasContainerSx, getOverlayRenderSpec, type OverlayAspectRatio } from "./overlayLayout";

export interface EdlPreviewPlayerProps {
  signedProxyUrl?: string | null;
  signedOutputUrl?: string | null;
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  projectAspectRatio?: VideoAspectRatio;
  projectFramingMode?: VideoFramingMode;
  visualAssets: VideoVisualAssetDto[];
  targetDurationSeconds: number;
  seekSourceSeconds?: { time: number; clipId?: string | null; seq: number } | null;
  seekTimelineSeconds?: { time: number; seq: number } | null;
  onTimelineTimeChange?: (timelineTimeSeconds: number) => void;
}

export const EdlPreviewPlayer: React.FC<EdlPreviewPlayerProps> = ({
  signedProxyUrl,
  signedOutputUrl,
  edl,
  sourceClips,
  projectAspectRatio,
  projectFramingMode,
  visualAssets,
  targetDurationSeconds,
  seekSourceSeconds,
  seekTimelineSeconds,
  onTimelineTimeChange,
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

  useEffect(() => {
    if (!signedOutputUrl && mode === "output") {
      setMode("edl");
    }
  }, [signedOutputUrl, mode]);

  const edlDuration = useMemo(() => getEditedDuration(edl), [edl]);
  const totalDuration = mode === "output" ? outputDuration || edlDuration : edlDuration;
  const timelineBlocks = useMemo(() => buildTimelineSegments(edl), [edl]);
  const defaultClipId = sourceClips?.[0]?.id ?? null;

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

  const assetUrlById = useMemo(() => {
    const map = new Map<string, string>();
    for (const a of visualAssets) {
      map.set(a.id, a.signedUrl);
    }
    return map;
  }, [visualAssets]);

  const activeOverlays = useMemo(() => {
    if (mode !== "edl") return [];
    return getActiveOverlays(edl, timelineTime);
  }, [mode, edl, timelineTime]);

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
    pauseOtherClips(resolveVideoKeyForSegment(targetIdx));
    await activeEl.play().catch(() => undefined);
    setPlaying(true);
  };

  const handleScrub = (_: Event, value: number | number[]) => {
    const targetSec = Array.isArray(value) ? value[0] : value;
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

  const hasEdlVideo = proxyEntries.length > 0;
  const hasAnyVideo = mode === "output" ? Boolean(signedOutputUrl) : hasEdlVideo;
  const activeClipKey = resolveVideoKeyForSegment(activeSegIndex);
  const isPortrait = edl ? edl.aspectRatio === "9:16" : projectAspectRatio === "Portrait9x16";
  const aspectRatio: OverlayAspectRatio = isPortrait ? "9:16" : "16:9";
  const baseFramingMode = edl?.framingMode ?? (projectFramingMode === "BlurPad" ? "blur_pad" : "crop");
  const activeFramingMode = (mode === "edl" ? edl?.segments[activeSegIndex]?.framingMode : null) ?? baseFramingMode;
  const targetDelta = Math.round(edlDuration - targetDurationSeconds);

  return (
    <Box
      sx={{
        borderRadius: 3,
        border: 1,
        borderColor: "divider",
        overflow: "hidden",
        bgcolor: "background.paper",
      }}
      data-testid="edl-preview-player"
    >
      <Box
        data-testid="preview-stage"
        sx={{
          width: "100%",
          bgcolor: "#05070a",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          overflow: "hidden",
        }}
      >
        <Box
          data-testid="preview-video-canvas"
          data-aspect-ratio={aspectRatio}
          sx={getCanvasContainerSx(isPortrait)}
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
            const url = overlay.mediaAssetId ? assetUrlById.get(overlay.mediaAssetId) : undefined;
            if (!url) return null;
            const spec = getOverlayRenderSpec(overlay.layout, aspectRatio);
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
        </Box>
      </Box>

      <Box sx={{ p: 1.5 }}>
        <Stack direction="row" spacing={1.5} alignItems="center">
          <IconButton
            onClick={handleTogglePlay}
            disabled={!hasAnyVideo}
            color="primary"
            aria-label={playing ? "Pause" : "Play"}
            data-testid="preview-play-btn"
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
          />

          <Typography variant="caption" sx={{ fontFamily: "monospace", whiteSpace: "nowrap" }}>
            {formatTimecode(timelineTime)} / {formatTimecode(totalDuration)}
          </Typography>
        </Stack>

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
                label={`${edl.segments.length} cuts · ${edl.overlays.length} overlays`}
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
      </Box>
    </Box>
  );
};
