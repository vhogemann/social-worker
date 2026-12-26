import React, { useEffect, useMemo, useRef, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import MenuItem from "@mui/material/MenuItem";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import { alpha } from "@mui/material/styles";
import AddRoundedIcon from "@mui/icons-material/AddRounded";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import ArrowForwardOutlinedIcon from "@mui/icons-material/ArrowForwardOutlined";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import PlayArrowRoundedIcon from "@mui/icons-material/PlayArrowRounded";
import RemoveRoundedIcon from "@mui/icons-material/RemoveRounded";
import SaveOutlinedIcon from "@mui/icons-material/SaveOutlined";
import TitleOutlinedIcon from "@mui/icons-material/TitleOutlined";
import UndoOutlinedIcon from "@mui/icons-material/UndoOutlined";
import type {
  OverlayLayout,
  OverlayTransition,
  TextOverlayPosition,
  TextOverlayPreset,
  VideoEdl,
  VideoEdlOverlay,
  VideoEdlTextOverlay,
  VideoSourceClipDto,
  VideoVisualAssetDto,
} from "../../api/videos";
import {
  addTextOverlayToEdl,
  buildTimelineSegments,
  extractSegmentWaveformPeaks,
  formatTimecode,
  getEditedDuration,
  getRulerTicks,
  layoutOverlayLanes,
  layoutTextOverlayLanes,
  removeOverlayFromEdl,
  removeSegmentFromEdl,
  removeTextOverlayFromEdl,
  reorderSegmentInEdl,
  splitSegmentAtTimelineTime,
  updateOverlayInEdl,
  updateSegmentInEdl,
  updateTextOverlayInEdl,
} from "./edlTimelineMath";

export interface EdlTimelineProps {
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  visualAssets: VideoVisualAssetDto[];
  waveformPeaks: number[];
  sourceDurationSeconds?: number | null;
  currentTime: number;
  dirty: boolean;
  saving: boolean;
  onSeekTimeline: (timelineSeconds: number) => void;
  onChangeEdl: (nextEdl: VideoEdl) => void;
  onSaveEdl: () => Promise<void>;
  onDiscardEdl: () => void;
}

type SelectionState =
  | { kind: "segment"; id: string }
  | { kind: "overlay"; id: string }
  | { kind: "text"; id: string }
  | null;

type DragMode = "move" | "resize-start" | "resize-end";

interface ActiveTrackDrag {
  targetKind: "overlay" | "text";
  targetId: string;
  mode: DragMode;
  startClientX: number;
  origStart: number;
  origEnd: number;
  moved: boolean;
}

const ZOOM_LEVELS = [1, 1.5, 2, 3, 5, 8];
const OVERLAY_LANE_HEIGHT = 38;
const OVERLAY_LANE_GAP = 4;
const SEGMENT_TRACK_HEIGHT = 56;
const RULER_HEIGHT = 28;
const TRACK_LABEL_WIDTH = 104;

const LAYOUT_COLORS: Record<string, string> = {
  fullscreen: "#6366f1",
  fullscreen_transparent: "#a855f7",
  split_top: "#0ea5e9",
  pip_top_right: "#10b981",
  pip_bottom_right: "#14b8a6",
  lower_third: "#f59e0b",
};

const CLIP_COLORS = ["#3b82f6", "#8b5cf6", "#06b6d4", "#ec4899", "#f97316", "#22c55e"];

const TEXT_PRESET_LABELS: Record<TextOverlayPreset, string> = {
  title: "Title",
  callout: "Callout",
  lower_third: "Lower Third",
  badge: "Badge",
};

const TEXT_POSITION_LABELS: Record<TextOverlayPosition, string> = {
  top: "Top Center",
  center: "Center",
  bottom: "Bottom Center",
  top_left: "Top Left",
  top_right: "Top Right",
  bottom_left: "Bottom Left",
  bottom_right: "Bottom Right",
};

const LAYOUT_LABELS: Record<OverlayLayout, string> = {
  fullscreen: "Fullscreen",
  fullscreen_transparent: "Full Frame (Transparent)",
  split_top: "Split Top",
  pip_top_right: "PiP Top Right",
  pip_bottom_right: "PiP Bottom Right",
  lower_third: "Lower Third",
};

export const EdlTimeline: React.FC<EdlTimelineProps> = ({
  edl,
  sourceClips,
  visualAssets,
  waveformPeaks,
  sourceDurationSeconds,
  currentTime,
  dirty,
  saving,
  onSeekTimeline,
  onChangeEdl,
  onSaveEdl,
  onDiscardEdl,
}) => {
  const viewportRef = useRef<HTMLDivElement>(null);
  const trackAreaRef = useRef<HTMLDivElement>(null);
  const activeDragRef = useRef<ActiveTrackDrag | null>(null);
  const suppressNextOverlayClickRef = useRef(false);

  const [viewportWidth, setViewportWidth] = useState(720);
  const [zoomIndex, setZoomIndex] = useState(0);
  const [selection, setSelection] = useState<SelectionState>(null);
  const [reorderWarning, setReorderWarning] = useState(false);

  useEffect(() => {
    if (!dirty) {
      setReorderWarning(false);
    }
  }, [dirty]);

  useEffect(() => {
    const el = viewportRef.current;
    if (!el || typeof ResizeObserver === "undefined") return;

    const updateWidth = () => {
      if (el.clientWidth > 0) {
        setViewportWidth(el.clientWidth);
      }
    };
    updateWidth();

    const observer = new ResizeObserver(updateWidth);
    observer.observe(el);
    return () => observer.disconnect();
  }, []);

  const totalDuration = useMemo(() => getEditedDuration(edl), [edl]);
  const zoomMultiplier = ZOOM_LEVELS[zoomIndex] ?? 1;
  const basePixelsPerSecond = totalDuration > 0 ? Math.max(8, viewportWidth / totalDuration) : 12;
  const pixelsPerSecond = basePixelsPerSecond * zoomMultiplier;
  const trackWidth = Math.max(viewportWidth, Math.ceil(totalDuration * pixelsPerSecond));

  const segmentBlocks = useMemo(() => buildTimelineSegments(edl), [edl]);
  const overlayLayout = useMemo(
    () => layoutOverlayLanes(edl?.overlays, totalDuration),
    [edl?.overlays, totalDuration]
  );
  const textOverlayLayout = useMemo(
    () => layoutTextOverlayLanes(edl?.textOverlays, totalDuration),
    [edl?.textOverlays, totalDuration]
  );
  const rulerTicks = useMemo(
    () => getRulerTicks(totalDuration, pixelsPerSecond),
    [totalDuration, pixelsPerSecond]
  );

  const assetById = useMemo(() => {
    const map = new Map<string, VideoVisualAssetDto>();
    for (const asset of visualAssets) {
      map.set(asset.id, asset);
    }
    return map;
  }, [visualAssets]);

  const clipMetaById = useMemo(() => {
    const map = new Map<string, { clip: VideoSourceClipDto; color: string }>();
    const ordered = [...(sourceClips ?? [])].sort((a, b) => a.clipIndex - b.clipIndex);
    ordered.forEach((clip, idx) => {
      map.set(clip.id, {
        clip,
        color: CLIP_COLORS[idx % CLIP_COLORS.length],
      });
    });
    return map;
  }, [sourceClips]);

  const isMultiClip = (sourceClips?.length ?? 0) > 1;
  const defaultClipId = sourceClips?.[0]?.id ?? null;

  const effectiveSelection = useMemo<SelectionState>(() => {
    if (!selection || !edl) return null;
    if (selection.kind === "segment") {
      return edl.segments.some((s) => s.id === selection.id) ? selection : null;
    }
    if (selection.kind === "text") {
      return (edl.textOverlays ?? []).some((t) => t.id === selection.id) ? selection : null;
    }
    return edl.overlays.some((o) => o.id === selection.id) ? selection : null;
  }, [selection, edl]);

  const selectedSegmentBlock = useMemo(
    () =>
      effectiveSelection?.kind === "segment"
        ? segmentBlocks.find((b) => b.segment.id === effectiveSelection.id) ?? null
        : null,
    [effectiveSelection, segmentBlocks]
  );

  const selectedOverlay = useMemo<VideoEdlOverlay | null>(
    () =>
      effectiveSelection?.kind === "overlay"
        ? edl?.overlays.find((o) => o.id === effectiveSelection.id) ?? null
        : null,
    [effectiveSelection, edl]
  );

  const selectedTextOverlay = useMemo<VideoEdlTextOverlay | null>(
    () =>
      effectiveSelection?.kind === "text"
        ? (edl?.textOverlays ?? []).find((t) => t.id === effectiveSelection.id) ?? null
        : null,
    [effectiveSelection, edl]
  );

  const overlayTrackHeight = Math.max(
    OVERLAY_LANE_HEIGHT + 12,
    Math.max(1, overlayLayout.laneCount) * OVERLAY_LANE_HEIGHT +
      Math.max(0, overlayLayout.laneCount - 1) * OVERLAY_LANE_GAP +
      12
  );

  const textTrackHeight = Math.max(
    OVERLAY_LANE_HEIGHT + 12,
    Math.max(1, textOverlayLayout.laneCount) * OVERLAY_LANE_HEIGHT +
      Math.max(0, textOverlayLayout.laneCount - 1) * OVERLAY_LANE_GAP +
      12
  );

  const seekFromClientX = (clientX: number) => {
    const area = trackAreaRef.current;
    if (!area || totalDuration <= 0 || pixelsPerSecond <= 0) return;
    const rect = area.getBoundingClientRect();
    const x = Math.max(0, Math.min(rect.width || trackWidth, clientX - rect.left));
    const targetSec = Math.round((x / pixelsPerSecond) * 10) / 10;
    onSeekTimeline(Math.max(0, Math.min(totalDuration, targetSec)));
  };

  useEffect(() => {
    if (!edl) return;

    const handleWindowPointerMove = (e: PointerEvent) => {
      const drag = activeDragRef.current;
      if (!drag) return;

      const dx = e.clientX - drag.startClientX;
      if (!drag.moved && Math.abs(dx) < 4) {
        return;
      }

      drag.moved = true;
      suppressNextOverlayClickRef.current = true;
      const deltaSec = dx / pixelsPerSecond;
      const duration = Math.max(0.2, drag.origEnd - drag.origStart);

      const applyRange = (nextStart: number, nextEnd: number) => {
        if (drag.targetKind === "text") {
          onChangeEdl(
            updateTextOverlayInEdl(edl, drag.targetId, {
              timelineStart: nextStart,
              timelineEnd: nextEnd,
            })
          );
        } else {
          onChangeEdl(
            updateOverlayInEdl(edl, drag.targetId, {
              timelineStart: nextStart,
              timelineEnd: nextEnd,
            })
          );
        }
      };

      if (drag.mode === "move") {
        const clampedStart = Math.max(0, Math.min(Math.max(0, totalDuration - duration), drag.origStart + deltaSec));
        const nextStart = Math.round(clampedStart * 10) / 10;
        const nextEnd = Math.round(Math.min(totalDuration, nextStart + duration) * 10) / 10;
        applyRange(nextStart, nextEnd);
      } else if (drag.mode === "resize-start") {
        const nextStart = Math.round(
          Math.max(0, Math.min(drag.origEnd - 0.2, drag.origStart + deltaSec)) * 10
        ) / 10;
        applyRange(nextStart, drag.origEnd);
      } else {
        const nextEnd = Math.round(
          Math.max(drag.origStart + 0.2, Math.min(totalDuration, drag.origEnd + deltaSec)) * 10
        ) / 10;
        applyRange(drag.origStart, nextEnd);
      }
    };

    const handleWindowPointerUp = () => {
      if (activeDragRef.current) {
        activeDragRef.current = null;
      }
    };

    window.addEventListener("pointermove", handleWindowPointerMove);
    window.addEventListener("pointerup", handleWindowPointerUp);
    window.addEventListener("pointercancel", handleWindowPointerUp);
    return () => {
      window.removeEventListener("pointermove", handleWindowPointerMove);
      window.removeEventListener("pointerup", handleWindowPointerUp);
      window.removeEventListener("pointercancel", handleWindowPointerUp);
    };
  }, [edl, pixelsPerSecond, totalDuration, onChangeEdl]);

  const startTrackDrag = (
    e: React.PointerEvent<HTMLElement>,
    targetKind: "overlay" | "text",
    targetId: string,
    origStart: number,
    origEnd: number,
    mode: DragMode
  ) => {
    if (e.button !== 0 || saving) return;
    e.stopPropagation();
    suppressNextOverlayClickRef.current = false;
    activeDragRef.current = {
      targetKind,
      targetId,
      mode,
      startClientX: e.clientX,
      origStart,
      origEnd,
      moved: false,
    };
  };

  const handleAddTextOverlay = () => {
    if (!edl || saving) return;
    const { edl: nextEdl, added } = addTextOverlayToEdl(edl, currentTime);
    setSelection({ kind: "text", id: added.id });
    onChangeEdl(nextEdl);
  };

  const playheadX =
    totalDuration > 0
      ? Math.max(0, Math.min(totalDuration, currentTime)) * pixelsPerSecond
      : 0;

  return (
    <Card variant="outlined" sx={{ borderRadius: 3 }} data-testid="edl-timeline">
      <CardContent sx={{ p: 2, "&:last-child": { pb: 2 } }}>
        <Stack
          direction={{ xs: "column", sm: "row" }}
          justifyContent="space-between"
          alignItems={{ xs: "flex-start", sm: "center" }}
          spacing={1}
          sx={{ mb: 1.5 }}
        >
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
              Timeline
            </Typography>
            <Chip size="small" label={`${segmentBlocks.length} cuts`} variant="outlined" />
            <Chip
              size="small"
              label={`${edl?.overlays.length ?? 0} overlays`}
              variant="outlined"
            />
            <Chip
              size="small"
              label={`${edl?.textOverlays?.length ?? 0} text`}
              variant="outlined"
            />
            {edl?.captions?.enabled && (
              <Chip size="small" label="Captions ON" color="primary" variant="outlined" />
            )}
            <Typography
              variant="caption"
              color="text.secondary"
              sx={{ fontFamily: "monospace", ml: 0.5 }}
            >
              {formatTimecode(currentTime)} / {formatTimecode(totalDuration)}
            </Typography>
          </Stack>

          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            {edl && (
              <Button
                size="small"
                variant="outlined"
                startIcon={<TitleOutlinedIcon />}
                disabled={saving || segmentBlocks.length === 0}
                onClick={handleAddTextOverlay}
                data-testid="timeline-add-text-btn"
              >
                Add Text
              </Button>
            )}
            <Stack
              direction="row"
              spacing={0.5}
              alignItems="center"
              sx={{
                px: 0.75,
                py: 0.25,
                borderRadius: 1.5,
                border: 1,
                borderColor: "divider",
              }}
            >
              <Button
                size="small"
                onClick={() => setZoomIndex(0)}
                disabled={zoomIndex === 0}
                data-testid="timeline-zoom-fit-btn"
                sx={{ minWidth: 36, px: 0.75, py: 0.25 }}
              >
                Fit
              </Button>
              <IconButton
                size="small"
                aria-label="Zoom out"
                disabled={zoomIndex <= 0}
                onClick={() => setZoomIndex((idx) => Math.max(0, idx - 1))}
                data-testid="timeline-zoom-out-btn"
              >
                <RemoveRoundedIcon fontSize="small" />
              </IconButton>
              <Typography variant="caption" sx={{ fontFamily: "monospace", minWidth: 28, textAlign: "center" }}>
                {zoomMultiplier}x
              </Typography>
              <IconButton
                size="small"
                aria-label="Zoom in"
                disabled={zoomIndex >= ZOOM_LEVELS.length - 1}
                onClick={() => setZoomIndex((idx) => Math.min(ZOOM_LEVELS.length - 1, idx + 1))}
                data-testid="timeline-zoom-in-btn"
              >
                <AddRoundedIcon fontSize="small" />
              </IconButton>
            </Stack>

            {dirty && edl && (
              <>
                <Button
                  size="small"
                  variant="outlined"
                  startIcon={<UndoOutlinedIcon />}
                  disabled={saving}
                  onClick={onDiscardEdl}
                  data-testid="timeline-discard-btn"
                >
                  Discard
                </Button>
                <Button
                  size="small"
                  variant="contained"
                  startIcon={<SaveOutlinedIcon />}
                  disabled={saving}
                  onClick={() => void onSaveEdl()}
                  data-testid="timeline-save-btn"
                >
                  {saving ? "Saving..." : "Save Timeline"}
                </Button>
              </>
            )}
          </Stack>
        </Stack>

        {!edl || segmentBlocks.length === 0 ? (
          <Box
            sx={{
              p: 3,
              borderRadius: 2,
              border: 1,
              borderStyle: "dashed",
              borderColor: "divider",
              textAlign: "center",
            }}
          >
            <Typography variant="body2" color="text.secondary">
              The interactive timeline will appear once the rough cut EDL is generated.
            </Typography>
          </Box>
        ) : (
          <Box
            sx={{
              display: "flex",
              border: 1,
              borderColor: "divider",
              borderRadius: 2,
              overflow: "hidden",
              bgcolor: (theme) =>
                theme.palette.mode === "dark" ? "rgba(15, 23, 42, 0.45)" : "rgba(248, 250, 252, 0.9)",
            }}
          >
            <Box
              sx={{
                width: TRACK_LABEL_WIDTH,
                flexShrink: 0,
                borderRight: 1,
                borderColor: "divider",
                bgcolor: "background.paper",
                userSelect: "none",
              }}
            >
              <Box
                sx={{
                  height: RULER_HEIGHT,
                  px: 1.25,
                  display: "flex",
                  alignItems: "center",
                  borderBottom: 1,
                  borderColor: "divider",
                }}
              >
                <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 600 }}>
                  Time
                </Typography>
              </Box>
              <Box
                sx={{
                  height: textTrackHeight,
                  px: 1.25,
                  display: "flex",
                  flexDirection: "column",
                  justifyContent: "center",
                  borderBottom: 1,
                  borderColor: "divider",
                }}
              >
                <Typography variant="caption" sx={{ fontWeight: 700, lineHeight: 1.2 }}>
                  Text
                </Typography>
                <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10 }}>
                  T1 · {edl.textOverlays?.length ?? 0}
                </Typography>
              </Box>
              <Box
                sx={{
                  height: overlayTrackHeight,
                  px: 1.25,
                  display: "flex",
                  flexDirection: "column",
                  justifyContent: "center",
                  borderBottom: 1,
                  borderColor: "divider",
                }}
              >
                <Typography variant="caption" sx={{ fontWeight: 700, lineHeight: 1.2 }}>
                  Overlays
                </Typography>
                <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10 }}>
                  V2 · {edl.overlays.length}
                </Typography>
              </Box>
              <Box
                sx={{
                  height: SEGMENT_TRACK_HEIGHT,
                  px: 1.25,
                  display: "flex",
                  flexDirection: "column",
                  justifyContent: "center",
                }}
              >
                <Typography variant="caption" sx={{ fontWeight: 700, lineHeight: 1.2 }}>
                  Video Cuts
                </Typography>
                <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10 }}>
                  V1 · {segmentBlocks.length}
                </Typography>
              </Box>
            </Box>

            <Box
              ref={viewportRef}
              sx={{
                flex: 1,
                minWidth: 0,
                overflowX: "auto",
                overflowY: "hidden",
              }}
            >
              <Box
                ref={trackAreaRef}
                sx={{
                  position: "relative",
                  width: trackWidth,
                  userSelect: "none",
                }}
              >
                <Box
                  data-testid="timeline-ruler"
                  onPointerDown={(e) => {
                    e.currentTarget.setPointerCapture?.(e.pointerId);
                    seekFromClientX(e.clientX);
                  }}
                  onPointerMove={(e) => {
                    if (e.buttons === 1) {
                      seekFromClientX(e.clientX);
                    }
                  }}
                  onClick={(e) => seekFromClientX(e.clientX)}
                  sx={{
                    position: "relative",
                    height: RULER_HEIGHT,
                    borderBottom: 1,
                    borderColor: "divider",
                    cursor: "pointer",
                    bgcolor: "background.paper",
                  }}
                >
                  {rulerTicks.map((tick, idx) => {
                    const left = tick.time * pixelsPerSecond;
                    return (
                      <Box
                        key={`${tick.time}-${idx}`}
                        sx={{
                          position: "absolute",
                          left,
                          top: tick.major ? 8 : 18,
                          bottom: 0,
                          borderLeft: 1,
                          borderColor: tick.major ? "text.secondary" : "divider",
                          pointerEvents: "none",
                        }}
                      >
                        {tick.major && (
                          <Typography
                            variant="caption"
                            color="text.secondary"
                            sx={{
                              position: "absolute",
                              top: -8,
                              left: 4,
                              fontSize: 10,
                              fontFamily: "monospace",
                              whiteSpace: "nowrap",
                            }}
                          >
                            {formatTimecode(tick.time)}
                          </Typography>
                        )}
                      </Box>
                    );
                  })}
                </Box>

                <Box
                  data-testid="timeline-text-track"
                  sx={{
                    position: "relative",
                    height: textTrackHeight,
                    borderBottom: 1,
                    borderColor: "divider",
                  }}
                >
                  {textOverlayLayout.blocks.length === 0 ? (
                    <Box
                      sx={{
                        height: "100%",
                        display: "flex",
                        alignItems: "center",
                        px: 2,
                      }}
                    >
                      <Typography variant="caption" color="text.secondary">
                        No text overlays yet. Click &quot;Add Text&quot; to place a title, callout, or lower third.
                      </Typography>
                    </Box>
                  ) : (
                    textOverlayLayout.blocks.map((block) => {
                      const { overlay, lane, start, end, duration } = block;
                      const isSelected =
                        effectiveSelection?.kind === "text" &&
                        effectiveSelection.id === overlay.id;
                      const accent = "#ec4899";
                      const left = start * pixelsPerSecond;
                      const width = Math.max(8, duration * pixelsPerSecond);
                      const top = 6 + lane * (OVERLAY_LANE_HEIGHT + OVERLAY_LANE_GAP);

                      return (
                        <Box
                          key={overlay.id}
                          data-testid={`timeline-text-${overlay.id}`}
                          title={`${overlay.text} (${formatTimecode(start)} - ${formatTimecode(end)})`}
                          onPointerDown={(e) =>
                            startTrackDrag(e, "text", overlay.id, overlay.timelineStart, overlay.timelineEnd, "move")
                          }
                          onClick={(e) => {
                            e.stopPropagation();
                            if (suppressNextOverlayClickRef.current) {
                              suppressNextOverlayClickRef.current = false;
                              return;
                            }
                            setSelection({ kind: "text", id: overlay.id });
                            onSeekTimeline(start);
                          }}
                          sx={{
                            position: "absolute",
                            left,
                            top,
                            width,
                            height: OVERLAY_LANE_HEIGHT,
                            borderRadius: 1.5,
                            border: 1.5,
                            borderColor: isSelected ? "warning.main" : accent,
                            bgcolor: alpha(accent, isSelected ? 0.28 : 0.16),
                            boxShadow: isSelected ? `0 0 0 2px ${alpha("#f59e0b", 0.35)}` : "none",
                            cursor: saving ? "default" : "grab",
                            display: "flex",
                            alignItems: "center",
                            overflow: "hidden",
                            px: 0.75,
                          }}
                        >
                          <Box
                            data-testid={`timeline-text-resize-start-${overlay.id}`}
                            onPointerDown={(e) =>
                              startTrackDrag(e, "text", overlay.id, overlay.timelineStart, overlay.timelineEnd, "resize-start")
                            }
                            onClick={(e) => e.stopPropagation()}
                            sx={{
                              position: "absolute",
                              left: 0,
                              top: 0,
                              bottom: 0,
                              width: 6,
                              cursor: "ew-resize",
                              zIndex: 2,
                            }}
                          />
                          <Box sx={{ minWidth: 0, flex: 1, pointerEvents: "none" }}>
                            <Typography variant="caption" sx={{ fontWeight: 700, display: "block", lineHeight: 1.2 }} noWrap>
                              {overlay.text}
                            </Typography>
                            {width >= 100 && (
                              <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10, display: "block", lineHeight: 1.1 }} noWrap>
                                {TEXT_PRESET_LABELS[overlay.preset] ?? overlay.preset} · {duration.toFixed(1)}s
                              </Typography>
                            )}
                          </Box>
                          <Box
                            data-testid={`timeline-text-resize-end-${overlay.id}`}
                            onPointerDown={(e) =>
                              startTrackDrag(e, "text", overlay.id, overlay.timelineStart, overlay.timelineEnd, "resize-end")
                            }
                            onClick={(e) => e.stopPropagation()}
                            sx={{
                              position: "absolute",
                              right: 0,
                              top: 0,
                              bottom: 0,
                              width: 6,
                              cursor: "ew-resize",
                              zIndex: 2,
                            }}
                          />
                        </Box>
                      );
                    })
                  )}
                </Box>

                <Box
                  data-testid="timeline-overlays-track"
                  sx={{
                    position: "relative",
                    height: overlayTrackHeight,
                    borderBottom: 1,
                    borderColor: "divider",
                  }}
                >
                  {overlayLayout.blocks.length === 0 ? (
                    <Box
                      sx={{
                        height: "100%",
                        display: "flex",
                        alignItems: "center",
                        px: 2,
                      }}
                    >
                      <Typography variant="caption" color="text.secondary">
                        No overlays yet. Ask the AI Producer to generate charts, diagrams, social cards, or code snippets.
                      </Typography>
                    </Box>
                  ) : (
                    overlayLayout.blocks.map((block) => {
                      const { overlay, lane, start, end, duration } = block;
                      const asset = overlay.mediaAssetId ? assetById.get(overlay.mediaAssetId) : undefined;
                      const accent = LAYOUT_COLORS[overlay.layout] ?? "#6366f1";
                      const isSelected =
                        effectiveSelection?.kind === "overlay" &&
                        effectiveSelection.id === overlay.id;
                      const left = start * pixelsPerSecond;
                      const width = Math.max(8, duration * pixelsPerSecond);
                      const top = 6 + lane * (OVERLAY_LANE_HEIGHT + OVERLAY_LANE_GAP);
                      const label = overlay.title || asset?.title || overlay.id;
                      const tooltip = `${label} · ${LAYOUT_LABELS[overlay.layout] ?? overlay.layout} (${formatTimecode(start)} - ${formatTimecode(end)}, ${overlay.transition})`;

                      return (
                        <Box
                          key={overlay.id}
                          data-testid={`timeline-overlay-${overlay.id}`}
                          title={tooltip}
                          onPointerDown={(e) =>
                            startTrackDrag(e, "overlay", overlay.id, overlay.timelineStart, overlay.timelineEnd, "move")
                          }
                          onClick={(e) => {
                            e.stopPropagation();
                            if (suppressNextOverlayClickRef.current) {
                              suppressNextOverlayClickRef.current = false;
                              return;
                            }
                            setSelection({ kind: "overlay", id: overlay.id });
                            onSeekTimeline(start);
                          }}
                          sx={{
                            position: "absolute",
                            left,
                            top,
                            width,
                            height: OVERLAY_LANE_HEIGHT,
                            borderRadius: 1.5,
                            border: 1.5,
                            borderColor: isSelected ? "warning.main" : accent,
                            bgcolor: alpha(accent, isSelected ? 0.28 : 0.16),
                            boxShadow: isSelected ? `0 0 0 2px ${alpha("#f59e0b", 0.35)}` : "none",
                            cursor: saving ? "default" : "grab",
                            display: "flex",
                            alignItems: "center",
                            overflow: "hidden",
                            px: 0.75,
                            gap: 0.75,
                            "&:hover": {
                              bgcolor: alpha(accent, 0.28),
                            },
                          }}
                        >
                          <Box
                            data-testid={`timeline-overlay-resize-start-${overlay.id}`}
                            onPointerDown={(e) =>
                              startTrackDrag(e, "overlay", overlay.id, overlay.timelineStart, overlay.timelineEnd, "resize-start")
                            }
                            onClick={(e) => e.stopPropagation()}
                            sx={{
                              position: "absolute",
                              left: 0,
                              top: 0,
                              bottom: 0,
                              width: 6,
                              cursor: "ew-resize",
                              zIndex: 2,
                            }}
                          />
                          {asset && width >= 64 && (
                            <Box
                              component="img"
                              src={asset.signedUrl}
                              alt={label}
                              sx={{
                                width: 24,
                                height: 24,
                                borderRadius: 0.75,
                                objectFit: "cover",
                                flexShrink: 0,
                                bgcolor: "#000",
                                pointerEvents: "none",
                              }}
                            />
                          )}
                          <Box sx={{ minWidth: 0, flex: 1, pointerEvents: "none" }}>
                            <Typography variant="caption" sx={{ fontWeight: 700, display: "block", lineHeight: 1.2 }} noWrap>
                              {label}
                            </Typography>
                            {width >= 110 && (
                              <Typography
                                variant="caption"
                                color="text.secondary"
                                sx={{ fontSize: 10, display: "block", lineHeight: 1.1 }}
                                noWrap
                              >
                                {LAYOUT_LABELS[overlay.layout] ?? overlay.layout} · {duration.toFixed(1)}s
                              </Typography>
                            )}
                          </Box>
                          <Box
                            data-testid={`timeline-overlay-resize-end-${overlay.id}`}
                            onPointerDown={(e) =>
                              startTrackDrag(e, "overlay", overlay.id, overlay.timelineStart, overlay.timelineEnd, "resize-end")
                            }
                            onClick={(e) => e.stopPropagation()}
                            sx={{
                              position: "absolute",
                              right: 0,
                              top: 0,
                              bottom: 0,
                              width: 6,
                              cursor: "ew-resize",
                              zIndex: 2,
                            }}
                          />
                        </Box>
                      );
                    })
                  )}
                </Box>

                <Box
                  data-testid="timeline-segments-track"
                  sx={{
                    position: "relative",
                    height: SEGMENT_TRACK_HEIGHT,
                  }}
                >
                  {segmentBlocks.map((block) => {
                    const { segment, index, timelineStart, duration } = block;
                    const left = timelineStart * pixelsPerSecond;
                    const width = Math.max(6, duration * pixelsPerSecond);
                    const isSelected =
                      effectiveSelection?.kind === "segment" &&
                      effectiveSelection.id === segment.id;
                    const segClipId = segment.clipId ?? defaultClipId;
                    const clipInfo = segClipId ? clipMetaById.get(segClipId) : undefined;
                    const segPeaks = clipInfo?.clip.waveformPeaks?.length
                      ? clipInfo.clip.waveformPeaks
                      : waveformPeaks;
                    const segSourceDuration = clipInfo?.clip.durationSeconds ?? sourceDurationSeconds;
                    const barCount = Math.min(80, Math.max(8, Math.floor(width / 5)));
                    const peaks =
                      segPeaks.length > 0 && segSourceDuration && segSourceDuration > 0
                        ? extractSegmentWaveformPeaks(
                            segPeaks,
                            segSourceDuration,
                            segment.sourceStart,
                            segment.sourceEnd,
                            barCount
                          )
                        : [];
                    const segLabel = segment.label || segment.id;
                    const clipPrefix = isMultiClip && clipInfo ? `[C${clipInfo.clip.clipIndex}] ` : "";
                    const tooltip = `${clipPrefix}${segLabel} (${formatTimecode(segment.sourceStart)} - ${formatTimecode(segment.sourceEnd)} source · ${duration.toFixed(1)}s)${segment.reason ? ` · ${segment.reason}` : ""}`;

                    return (
                      <Box
                        key={segment.id}
                        data-testid={`timeline-segment-${segment.id}`}
                        title={tooltip}
                        onClick={() => {
                          setSelection({ kind: "segment", id: segment.id });
                          onSeekTimeline(timelineStart);
                        }}
                        sx={{
                          position: "absolute",
                          left,
                          top: 6,
                          width,
                          height: SEGMENT_TRACK_HEIGHT - 12,
                          borderRadius: 1,
                          border: 1.5,
                          borderColor: isSelected
                            ? "primary.main"
                            : clipInfo
                              ? alpha(clipInfo.color, 0.7)
                              : "divider",
                          bgcolor: (theme) => {
                            if (isSelected) {
                              return alpha(clipInfo?.color ?? theme.palette.primary.main, 0.24);
                            }
                            const base =
                              clipInfo?.color ??
                              (index % 2 === 0
                                ? theme.palette.primary.main
                                : theme.palette.text.primary);
                            return alpha(base, theme.palette.mode === "dark" ? 0.16 : 0.1);
                          },
                          cursor: "pointer",
                          overflow: "hidden",
                          px: 0.75,
                          py: 0.5,
                          display: "flex",
                          flexDirection: "column",
                          justifyContent: "space-between",
                        }}
                      >
                        {peaks.length > 0 && (
                          <svg
                            width="100%"
                            height="100%"
                            viewBox={`0 0 ${peaks.length} 20`}
                            preserveAspectRatio="none"
                            style={{
                              position: "absolute",
                              inset: 0,
                              opacity: 0.28,
                              pointerEvents: "none",
                            }}
                          >
                            {peaks.map((peak, pIdx) => {
                              const barHeight = Math.max(1.5, peak * 18);
                              return (
                                <rect
                                  key={pIdx}
                                  x={pIdx + 0.15}
                                  y={20 - barHeight}
                                  width={0.7}
                                  height={barHeight}
                                  fill="currentColor"
                                />
                              );
                            })}
                          </svg>
                        )}
                        <Typography
                          variant="caption"
                          sx={{
                            position: "relative",
                            zIndex: 1,
                            fontWeight: 600,
                            fontSize: 11,
                            lineHeight: 1.15,
                          }}
                          noWrap
                        >
                          {clipPrefix}{segLabel}
                        </Typography>
                        {width >= 88 && (
                          <Typography
                            variant="caption"
                            color="text.secondary"
                            sx={{
                              position: "relative",
                              zIndex: 1,
                              fontSize: 10,
                              fontFamily: "monospace",
                              lineHeight: 1.1,
                            }}
                            noWrap
                          >
                            {duration.toFixed(1)}s ({formatTimecode(segment.sourceStart)}-{formatTimecode(segment.sourceEnd)})
                          </Typography>
                        )}
                      </Box>
                    );
                  })}
                </Box>

                <Box
                  data-testid="timeline-playhead"
                  sx={{
                    position: "absolute",
                    left: playheadX,
                    top: 0,
                    bottom: 0,
                    width: "2px",
                    bgcolor: "#ef4444",
                    pointerEvents: "none",
                    zIndex: 5,
                  }}
                >
                  <Box
                    sx={{
                      position: "absolute",
                      top: 0,
                      left: -5,
                      width: 0,
                      height: 0,
                      borderLeft: "6px solid transparent",
                      borderRight: "6px solid transparent",
                      borderTop: "8px solid #ef4444",
                    }}
                  />
                </Box>
              </Box>
            </Box>
          </Box>
        )}

        {edl && (selectedSegmentBlock || selectedOverlay || selectedTextOverlay) && (
          <Box
            data-testid="timeline-inspector"
            sx={{
              mt: 1.5,
              p: 1.5,
              borderRadius: 2,
              border: 1,
              borderColor: "divider",
              bgcolor: "action.hover",
            }}
          >
            {selectedSegmentBlock && (() => {
              const segClipId = selectedSegmentBlock.segment.clipId ?? defaultClipId;
              const segClipInfo = segClipId ? clipMetaById.get(segClipId) : undefined;
              const canSplitAtPlayhead =
                !saving &&
                currentTime > selectedSegmentBlock.timelineStart + 0.1 &&
                currentTime < selectedSegmentBlock.timelineEnd - 0.1;
              const segClipDuration = segClipInfo?.clip.durationSeconds ?? sourceDurationSeconds;
              const handleReorder = (direction: -1 | 1) => {
                const nextEdl = reorderSegmentInEdl(edl, selectedSegmentBlock.segment.id, direction);
                if (nextEdl === edl) return;
                const targetIdx = selectedSegmentBlock.index + direction;
                const minAffectedStart = Math.min(
                  selectedSegmentBlock.timelineStart,
                  segmentBlocks[targetIdx]?.timelineStart ?? selectedSegmentBlock.timelineStart
                );
                if (
                  edl.overlays.some((o) => o.timelineEnd > minAffectedStart + 0.05) ||
                  (edl.textOverlays ?? []).some((t) => t.timelineEnd > minAffectedStart + 0.05)
                ) {
                  setReorderWarning(true);
                }
                onChangeEdl(nextEdl);
              };

              return (
                <Stack spacing={1}>
                  <Stack
                    direction={{ xs: "column", sm: "row" }}
                    justifyContent="space-between"
                    alignItems={{ xs: "flex-start", sm: "center" }}
                    spacing={1.5}
                  >
                    <Box sx={{ minWidth: 0 }}>
                      <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                        {segClipInfo ? `Clip ${segClipInfo.clip.clipIndex} (${segClipInfo.clip.title}) · ` : ""}
                        Cut: {selectedSegmentBlock.segment.label || selectedSegmentBlock.segment.id}
                      </Typography>
                      <Typography variant="caption" color="text.secondary" sx={{ fontFamily: "monospace", display: "block" }}>
                        Output {formatTimecode(selectedSegmentBlock.timelineStart)} - {formatTimecode(selectedSegmentBlock.timelineEnd)} · Source {formatTimecode(selectedSegmentBlock.segment.sourceStart)} - {formatTimecode(selectedSegmentBlock.segment.sourceEnd)} ({selectedSegmentBlock.duration.toFixed(1)}s)
                      </Typography>
                      {selectedSegmentBlock.segment.reason && (
                        <Typography variant="caption" color="text.secondary">
                          {selectedSegmentBlock.segment.reason}
                        </Typography>
                      )}
                    </Box>

                    <Stack direction="row" spacing={1} flexWrap="wrap">
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<ContentCutOutlinedIcon />}
                        disabled={!canSplitAtPlayhead}
                        onClick={() => {
                          const splitResult = splitSegmentAtTimelineTime(
                            edl,
                            selectedSegmentBlock.segment.id,
                            currentTime
                          );
                          if (!splitResult) return;
                          setSelection({ kind: "segment", id: splitResult.rightId });
                          onChangeEdl(splitResult.edl);
                        }}
                        title={
                          canSplitAtPlayhead
                            ? "Split cut at current playhead position"
                            : "Move playhead inside this cut to split"
                        }
                        data-testid="timeline-split-segment-btn"
                      >
                        Split at Playhead
                      </Button>
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<ArrowBackOutlinedIcon />}
                        disabled={saving || selectedSegmentBlock.index <= 0}
                        onClick={() => handleReorder(-1)}
                        data-testid="timeline-move-segment-left-btn"
                      >
                        Move Earlier
                      </Button>
                      <Button
                        size="small"
                        variant="outlined"
                        endIcon={<ArrowForwardOutlinedIcon />}
                        disabled={saving || selectedSegmentBlock.index >= segmentBlocks.length - 1}
                        onClick={() => handleReorder(1)}
                        data-testid="timeline-move-segment-right-btn"
                      >
                        Move Later
                      </Button>
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<PlayArrowRoundedIcon />}
                        onClick={() => onSeekTimeline(selectedSegmentBlock.timelineStart)}
                      >
                        Jump to Start
                      </Button>
                      <Button
                        size="small"
                        variant="outlined"
                        color="error"
                        startIcon={<DeleteOutlineIcon />}
                        disabled={saving || edl.segments.length <= 1}
                        onClick={() => {
                          const segId = selectedSegmentBlock.segment.id;
                          setSelection(null);
                          onChangeEdl(removeSegmentFromEdl(edl, segId));
                        }}
                        data-testid="timeline-remove-segment-btn"
                      >
                        Remove Cut
                      </Button>
                    </Stack>
                  </Stack>

                  <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                    <TextField
                      size="small"
                      type="number"
                      label="Source Start (s)"
                      value={selectedSegmentBlock.segment.sourceStart}
                      disabled={saving}
                      inputProps={{
                        step: 0.1,
                        min: 0,
                        ...(segClipDuration ? { max: segClipDuration } : {}),
                        "data-testid": "timeline-segment-start-input",
                      }}
                      onChange={(e) => {
                        const val = Number.parseFloat(e.target.value);
                        if (Number.isFinite(val)) {
                          onChangeEdl(
                            updateSegmentInEdl(
                              edl,
                              selectedSegmentBlock.segment.id,
                              { sourceStart: val },
                              segClipDuration
                            )
                          );
                        }
                      }}
                      sx={{ width: 130 }}
                    />
                    <TextField
                      size="small"
                      type="number"
                      label="Source End (s)"
                      value={selectedSegmentBlock.segment.sourceEnd}
                      disabled={saving}
                      inputProps={{
                        step: 0.1,
                        min: 0.1,
                        ...(segClipDuration ? { max: segClipDuration } : {}),
                        "data-testid": "timeline-segment-end-input",
                      }}
                      onChange={(e) => {
                        const val = Number.parseFloat(e.target.value);
                        if (Number.isFinite(val)) {
                          onChangeEdl(
                            updateSegmentInEdl(
                              edl,
                              selectedSegmentBlock.segment.id,
                              { sourceEnd: val },
                              segClipDuration
                            )
                          );
                        }
                      }}
                      sx={{ width: 130 }}
                    />
                    <TextField
                      select
                      size="small"
                      label="Framing"
                      value={selectedSegmentBlock.segment.framingMode ?? ""}
                      disabled={saving}
                      onChange={(e) => {
                        const raw = e.target.value;
                        onChangeEdl(
                          updateSegmentInEdl(
                            edl,
                            selectedSegmentBlock.segment.id,
                            { framingMode: raw === "" ? null : (raw as "crop" | "blur_pad") },
                            segClipDuration
                          )
                        );
                      }}
                      inputProps={{ "data-testid": "timeline-segment-framing-select" }}
                      sx={{ minWidth: 150 }}
                    >
                      <MenuItem value="">Project Default</MenuItem>
                      <MenuItem value="crop">Crop</MenuItem>
                      <MenuItem value="blur_pad">Blur Pad</MenuItem>
                    </TextField>
                  </Stack>

                  {reorderWarning && (
                    <Alert
                      severity="warning"
                      onClose={() => setReorderWarning(false)}
                      data-testid="timeline-reorder-overlay-warning"
                    >
                      Overlay timestamps stay pinned to the output timeline. Check overlay placement in V2 after reordering cuts, or ask the AI Producer to realign overlays.
                    </Alert>
                  )}
                </Stack>
              );
            })()}

            {selectedOverlay && (() => {
              const asset = selectedOverlay.mediaAssetId
                ? assetById.get(selectedOverlay.mediaAssetId)
                : undefined;
              const title = selectedOverlay.title || asset?.title || selectedOverlay.id;

              return (
                <Stack
                  direction={{ xs: "column", md: "row" }}
                  justifyContent="space-between"
                  alignItems={{ xs: "stretch", md: "center" }}
                  spacing={1.5}
                  flexWrap="wrap"
                >
                  <Stack direction="row" spacing={1.25} alignItems="center" sx={{ minWidth: 0 }}>
                    {asset && (
                      <Box
                        component="img"
                        src={asset.signedUrl}
                        alt={title}
                        sx={{
                          width: 44,
                          height: 44,
                          borderRadius: 1,
                          objectFit: "contain",
                          bgcolor: "#000",
                          flexShrink: 0,
                        }}
                      />
                    )}
                    <Box sx={{ minWidth: 0 }}>
                      <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
                        Overlay: {title}
                      </Typography>
                      <Typography variant="caption" color="text.secondary">
                        {asset ? `${asset.kind} · ${asset.width}x${asset.height}` : selectedOverlay.kind || "Overlay"}
                      </Typography>
                    </Box>
                  </Stack>

                  <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                    <TextField
                      select
                      size="small"
                      label="Layout"
                      value={selectedOverlay.layout}
                      disabled={saving}
                      onChange={(e) =>
                        onChangeEdl(
                          updateOverlayInEdl(edl, selectedOverlay.id, {
                            layout: e.target.value as OverlayLayout,
                          })
                        )
                      }
                      inputProps={{ "data-testid": "timeline-overlay-layout-select" }}
                      sx={{ minWidth: 150 }}
                    >
                      {(Object.keys(LAYOUT_LABELS) as OverlayLayout[]).map((layoutKey) => (
                        <MenuItem key={layoutKey} value={layoutKey}>
                          {LAYOUT_LABELS[layoutKey]}
                        </MenuItem>
                      ))}
                    </TextField>

                    <TextField
                      size="small"
                      type="number"
                      label="Start (s)"
                      value={selectedOverlay.timelineStart}
                      disabled={saving}
                      inputProps={{ step: 0.1, min: 0, max: totalDuration, "data-testid": "timeline-overlay-start-input" }}
                      onChange={(e) => {
                        const val = Number.parseFloat(e.target.value);
                        if (Number.isFinite(val)) {
                          onChangeEdl(
                            updateOverlayInEdl(edl, selectedOverlay.id, {
                              timelineStart: val,
                            })
                          );
                        }
                      }}
                      sx={{ width: 96 }}
                    />

                    <TextField
                      size="small"
                      type="number"
                      label="End (s)"
                      value={selectedOverlay.timelineEnd}
                      disabled={saving}
                      inputProps={{ step: 0.1, min: 0.1, max: totalDuration, "data-testid": "timeline-overlay-end-input" }}
                      onChange={(e) => {
                        const val = Number.parseFloat(e.target.value);
                        if (Number.isFinite(val)) {
                          onChangeEdl(
                            updateOverlayInEdl(edl, selectedOverlay.id, {
                              timelineEnd: val,
                            })
                          );
                        }
                      }}
                      sx={{ width: 96 }}
                    />

                    <ToggleButtonGroup
                      size="small"
                      exclusive
                      value={selectedOverlay.transition}
                      disabled={saving}
                      onChange={(_, val: OverlayTransition | null) => {
                        if (!val) return;
                        onChangeEdl(
                          updateOverlayInEdl(edl, selectedOverlay.id, {
                            transition: val,
                            transitionDurationMs: val === "fade" ? Math.max(200, selectedOverlay.transitionDurationMs || 300) : 0,
                          })
                        );
                      }}
                    >
                      <ToggleButton value="fade">Fade</ToggleButton>
                      <ToggleButton value="none">Cut</ToggleButton>
                    </ToggleButtonGroup>

                    <Button
                      size="small"
                      variant="outlined"
                      startIcon={<PlayArrowRoundedIcon />}
                      onClick={() => onSeekTimeline(selectedOverlay.timelineStart)}
                    >
                      Jump to Start
                    </Button>

                    <Button
                      size="small"
                      variant="outlined"
                      color="error"
                      startIcon={<DeleteOutlineIcon />}
                      disabled={saving}
                      onClick={() => {
                        const overlayId = selectedOverlay.id;
                        setSelection(null);
                        onChangeEdl(removeOverlayFromEdl(edl, overlayId));
                      }}
                      data-testid="timeline-remove-overlay-btn"
                    >
                      Remove Overlay
                    </Button>
                  </Stack>
                </Stack>
              );
            })()}

            {selectedTextOverlay && (
              <Stack spacing={1.25}>
                <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                  <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                    Text Overlay: {selectedTextOverlay.id}
                  </Typography>
                  <Stack direction="row" spacing={1}>
                    <Button
                      size="small"
                      variant="outlined"
                      startIcon={<PlayArrowRoundedIcon />}
                      onClick={() => onSeekTimeline(selectedTextOverlay.timelineStart)}
                    >
                      Jump to Start
                    </Button>
                    <Button
                      size="small"
                      variant="outlined"
                      color="error"
                      startIcon={<DeleteOutlineIcon />}
                      disabled={saving}
                      onClick={() => {
                        const txtId = selectedTextOverlay.id;
                        setSelection(null);
                        onChangeEdl(removeTextOverlayFromEdl(edl, txtId));
                      }}
                      data-testid="timeline-remove-text-btn"
                    >
                      Remove Text
                    </Button>
                  </Stack>
                </Stack>

                <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                  <TextField
                    size="small"
                    label="Text"
                    value={selectedTextOverlay.text}
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(
                        updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                          text: e.target.value,
                        })
                      )
                    }
                    inputProps={{ "data-testid": "timeline-text-content-input" }}
                    sx={{ minWidth: 220, flex: 1 }}
                  />
                  <TextField
                    size="small"
                    label="Subtitle (optional)"
                    value={selectedTextOverlay.subtitle ?? ""}
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(
                        updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                          subtitle: e.target.value || null,
                        })
                      )
                    }
                    inputProps={{ "data-testid": "timeline-text-subtitle-input" }}
                    sx={{ minWidth: 180 }}
                  />
                  <TextField
                    select
                    size="small"
                    label="Preset"
                    value={selectedTextOverlay.preset}
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(
                        updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                          preset: e.target.value as TextOverlayPreset,
                        })
                      )
                    }
                    inputProps={{ "data-testid": "timeline-text-preset-select" }}
                    sx={{ minWidth: 130 }}
                  >
                    {(Object.keys(TEXT_PRESET_LABELS) as TextOverlayPreset[]).map((p) => (
                      <MenuItem key={p} value={p}>
                        {TEXT_PRESET_LABELS[p]}
                      </MenuItem>
                    ))}
                  </TextField>
                  <TextField
                    select
                    size="small"
                    label="Position"
                    value={selectedTextOverlay.position}
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(
                        updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                          position: e.target.value as TextOverlayPosition,
                        })
                      )
                    }
                    inputProps={{ "data-testid": "timeline-text-position-select" }}
                    sx={{ minWidth: 140 }}
                  >
                    {(Object.keys(TEXT_POSITION_LABELS) as TextOverlayPosition[]).map((p) => (
                      <MenuItem key={p} value={p}>
                        {TEXT_POSITION_LABELS[p]}
                      </MenuItem>
                    ))}
                  </TextField>
                </Stack>

                <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                  <TextField
                    size="small"
                    type="number"
                    label="Start (s)"
                    value={selectedTextOverlay.timelineStart}
                    disabled={saving}
                    inputProps={{ step: 0.1, min: 0, max: totalDuration }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) {
                        onChangeEdl(updateTextOverlayInEdl(edl, selectedTextOverlay.id, { timelineStart: val }));
                      }
                    }}
                    sx={{ width: 92 }}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="End (s)"
                    value={selectedTextOverlay.timelineEnd}
                    disabled={saving}
                    inputProps={{ step: 0.1, min: 0.2, max: totalDuration }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) {
                        onChangeEdl(updateTextOverlayInEdl(edl, selectedTextOverlay.id, { timelineEnd: val }));
                      }
                    }}
                    sx={{ width: 92 }}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="Scale"
                    value={selectedTextOverlay.fontScale}
                    disabled={saving}
                    inputProps={{ step: 0.1, min: 0.6, max: 2.0 }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) {
                        onChangeEdl(updateTextOverlayInEdl(edl, selectedTextOverlay.id, { fontScale: Math.max(0.6, Math.min(2.0, val)) }));
                      }
                    }}
                    sx={{ width: 84 }}
                  />
                  <TextField
                    size="small"
                    type="color"
                    label="Text"
                    value={selectedTextOverlay.color}
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(updateTextOverlayInEdl(edl, selectedTextOverlay.id, { color: e.target.value }))
                    }
                    sx={{ width: 76 }}
                  />
                  <TextField
                    size="small"
                    type="color"
                    label="Bg"
                    value={
                      selectedTextOverlay.backgroundColor &&
                      selectedTextOverlay.backgroundColor !== "transparent"
                        ? selectedTextOverlay.backgroundColor
                        : "#09090B"
                    }
                    disabled={saving}
                    onChange={(e) =>
                      onChangeEdl(updateTextOverlayInEdl(edl, selectedTextOverlay.id, { backgroundColor: e.target.value }))
                    }
                    sx={{ width: 76 }}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="Bg Opacity"
                    value={selectedTextOverlay.backgroundOpacity}
                    disabled={saving}
                    inputProps={{ step: 0.1, min: 0, max: 1 }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) {
                        onChangeEdl(
                          updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                            backgroundOpacity: Math.max(0, Math.min(1, val)),
                          })
                        );
                      }
                    }}
                    sx={{ width: 100 }}
                  />
                  <ToggleButtonGroup
                    size="small"
                    exclusive
                    value={selectedTextOverlay.transition}
                    disabled={saving}
                    onChange={(_, val: OverlayTransition | null) => {
                      if (!val) return;
                      onChangeEdl(
                        updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                          transition: val,
                          transitionDurationMs:
                            val === "fade" ? Math.max(200, selectedTextOverlay.transitionDurationMs || 250) : 0,
                        })
                      );
                    }}
                  >
                    <ToggleButton value="fade">Fade</ToggleButton>
                    <ToggleButton value="none">Cut</ToggleButton>
                  </ToggleButtonGroup>
                </Stack>
              </Stack>
            )}
          </Box>
        )}
      </CardContent>
    </Card>
  );
};
