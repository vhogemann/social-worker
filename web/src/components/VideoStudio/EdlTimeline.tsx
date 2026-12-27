import React, { useEffect, useMemo, useRef, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { alpha } from "@mui/material/styles";
import AddRoundedIcon from "@mui/icons-material/AddRounded";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import RedoOutlinedIcon from "@mui/icons-material/RedoOutlined";
import RemoveRoundedIcon from "@mui/icons-material/RemoveRounded";
import SaveOutlinedIcon from "@mui/icons-material/SaveOutlined";
import TitleOutlinedIcon from "@mui/icons-material/TitleOutlined";
import UndoOutlinedIcon from "@mui/icons-material/UndoOutlined";
import type {
  VideoEdl,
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
  splitSegmentAtTimelineTime,
  updateOverlayInEdl,
  updateTextOverlayInEdl,
} from "./edlTimelineMath";
import {
  LAYOUT_LABELS,
  TEXT_PRESET_LABELS,
  TimelineInspector,
  type TimelineSelection,
} from "./TimelineInspector";

export const VISUAL_ASSET_DRAG_MIME = "application/x-sw-visual-asset";

export interface EdlTimelineProps {
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  visualAssets: VideoVisualAssetDto[];
  waveformPeaks: number[];
  sourceDurationSeconds?: number | null;
  currentTime: number;
  dirty: boolean;
  saving: boolean;
  selection?: TimelineSelection;
  onSelectionChange?: (selection: TimelineSelection) => void;
  renderInlineInspector?: boolean;
  docked?: boolean;
  canUndo?: boolean;
  canRedo?: boolean;
  onUndo?: () => void;
  onRedo?: () => void;
  onDropVisualAsset?: (assetId: string, timelineSeconds: number) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
  onChangeEdl: (nextEdl: VideoEdl) => void;
  onSaveEdl: () => Promise<void>;
  onDiscardEdl: () => void;
}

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

export const EdlTimeline: React.FC<EdlTimelineProps> = ({
  edl,
  sourceClips,
  visualAssets,
  waveformPeaks,
  sourceDurationSeconds,
  currentTime,
  dirty,
  saving,
  selection: controlledSelection,
  onSelectionChange,
  renderInlineInspector,
  docked = false,
  canUndo = false,
  canRedo = false,
  onUndo,
  onRedo,
  onDropVisualAsset,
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
  const [uncontrolledSelection, setUncontrolledSelection] = useState<TimelineSelection>(null);
  const [reorderWarning, setReorderWarning] = useState(false);
  const [overlayDropActive, setOverlayDropActive] = useState(false);

  const isSelectionControlled = onSelectionChange !== undefined;
  const shouldRenderInlineInspector = renderInlineInspector ?? !isSelectionControlled;
  const selection = isSelectionControlled ? (controlledSelection ?? null) : uncontrolledSelection;

  const setSelection = (next: TimelineSelection) => {
    if (isSelectionControlled) {
      onSelectionChange(next);
    } else {
      setUncontrolledSelection(next);
    }
  };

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

  const effectiveSelection = useMemo<TimelineSelection>(() => {
    if (!selection || !edl) return null;
    if (selection.kind === "segment") {
      return edl.segments.some((s) => s.id === selection.id) ? selection : null;
    }
    if (selection.kind === "text") {
      return (edl.textOverlays ?? []).some((t) => t.id === selection.id) ? selection : null;
    }
    return edl.overlays.some((o) => o.id === selection.id) ? selection : null;
  }, [selection, edl]);

  const activeSegmentForSplit = useMemo(() => {
    if (effectiveSelection?.kind === "segment") {
      const match = segmentBlocks.find((b) => b.segment.id === effectiveSelection.id);
      if (match && currentTime > match.timelineStart + 0.1 && currentTime < match.timelineEnd - 0.1) {
        return match;
      }
    }
    return (
      segmentBlocks.find(
        (b) => currentTime > b.timelineStart + 0.1 && currentTime < b.timelineEnd - 0.1
      ) ?? null
    );
  }, [effectiveSelection, segmentBlocks, currentTime]);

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

  const handleToolbarSplit = () => {
    if (!edl || saving || !activeSegmentForSplit) return;
    const splitResult = splitSegmentAtTimelineTime(
      edl,
      activeSegmentForSplit.segment.id,
      currentTime
    );
    if (!splitResult) return;
    setSelection({ kind: "segment", id: splitResult.rightId });
    onChangeEdl(splitResult.edl);
  };

  const getTimelineSecondsFromClientX = (clientX: number): number => {
    const area = trackAreaRef.current;
    if (!area || totalDuration <= 0 || pixelsPerSecond <= 0 || !Number.isFinite(clientX)) return 0;
    const rect = area.getBoundingClientRect();
    const x = Math.max(0, Math.min(rect.width || trackWidth, clientX - rect.left));
    const targetSec = Math.round((x / pixelsPerSecond) * 10) / 10;
    return Math.max(0, Math.min(totalDuration, targetSec));
  };

  const playheadX =
    totalDuration > 0
      ? Math.max(0, Math.min(totalDuration, currentTime)) * pixelsPerSecond
      : 0;

  return (
    <Card
      variant="outlined"
      sx={
        docked
          ? {
              height: "100%",
              display: "flex",
              flexDirection: "column",
              borderRadius: 0,
              border: 0,
              overflow: "hidden",
            }
          : { borderRadius: 3 }
      }
      data-testid="edl-timeline"
    >
      <CardContent
        sx={
          docked
            ? {
                p: 1,
                "&:last-child": { pb: 1 },
                flex: 1,
                minHeight: 0,
                display: "flex",
                flexDirection: "column",
                overflow: "hidden",
              }
            : { p: 2, "&:last-child": { pb: 2 } }
        }
      >
        <Stack
          direction={{ xs: "column", sm: "row" }}
          justifyContent="space-between"
          alignItems={{ xs: "flex-start", sm: "center" }}
          spacing={1}
          sx={{ mb: docked ? 0.75 : 1.5, flexShrink: 0 }}
        >
          <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap">
            <Typography variant={docked ? "caption" : "subtitle1"} sx={{ fontWeight: 700, textTransform: docked ? "uppercase" : "none", letterSpacing: docked ? 0.6 : 0 }}>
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

          <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap">
            {onUndo && (
              <IconButton
                size="small"
                aria-label="Undo"
                disabled={saving || !canUndo}
                onClick={onUndo}
                data-testid="timeline-undo-btn"
              >
                <UndoOutlinedIcon fontSize="small" />
              </IconButton>
            )}
            {onRedo && (
              <IconButton
                size="small"
                aria-label="Redo"
                disabled={saving || !canRedo}
                onClick={onRedo}
                data-testid="timeline-redo-btn"
              >
                <RedoOutlinedIcon fontSize="small" />
              </IconButton>
            )}
            {edl && (
              <Button
                size="small"
                variant="outlined"
                startIcon={<ContentCutOutlinedIcon />}
                disabled={saving || !activeSegmentForSplit}
                onClick={handleToolbarSplit}
                data-testid="timeline-toolbar-split-btn"
                title={activeSegmentForSplit ? "Split cut at playhead (S)" : "Move playhead inside a cut to split"}
              >
                Split
              </Button>
            )}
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
            className={docked ? "studio-scroll" : undefined}
            sx={{
              display: "flex",
              flex: docked ? 1 : undefined,
              minHeight: docked ? 0 : undefined,
              border: 1,
              borderColor: "divider",
              borderRadius: 2,
              overflowX: "hidden",
              overflowY: docked ? "auto" : "hidden",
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
                  onClick={() => setSelection(null)}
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
                  onClick={() => setSelection(null)}
                  onDragOver={(e) => {
                    if (!onDropVisualAsset) return;
                    if (e.dataTransfer.types.includes(VISUAL_ASSET_DRAG_MIME)) {
                      e.preventDefault();
                      e.dataTransfer.dropEffect = "copy";
                      if (!overlayDropActive) setOverlayDropActive(true);
                    }
                  }}
                  onDragLeave={() => {
                    if (overlayDropActive) setOverlayDropActive(false);
                  }}
                  onDrop={(e) => {
                    setOverlayDropActive(false);
                    if (!onDropVisualAsset) return;
                    const assetId = e.dataTransfer.getData(VISUAL_ASSET_DRAG_MIME);
                    if (!assetId) return;
                    e.preventDefault();
                    e.stopPropagation();
                    onDropVisualAsset(assetId, getTimelineSecondsFromClientX(e.clientX));
                  }}
                  sx={{
                    position: "relative",
                    height: overlayTrackHeight,
                    borderBottom: 1,
                    borderColor: overlayDropActive ? "primary.main" : "divider",
                    bgcolor: (theme) =>
                      overlayDropActive ? alpha(theme.palette.primary.main, 0.1) : "transparent",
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
                          {asset && width >= 64 && (() => {
                            const isMotion =
                              asset.kind === "MotionGraphic" ||
                              Boolean(asset.mimeType?.startsWith("video/"));
                            const thumbSrc = isMotion
                              ? asset.posterSignedUrl ?? asset.signedUrl
                              : asset.signedUrl;
                            return isMotion && !asset.posterSignedUrl ? (
                              <Box
                                component="video"
                                src={thumbSrc}
                                muted
                                playsInline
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
                            ) : (
                              <Box
                                component="img"
                                src={thumbSrc}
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
                            );
                          })()}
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
                  onClick={() => setSelection(null)}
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
                        onClick={(e) => {
                          e.stopPropagation();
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

        {shouldRenderInlineInspector && edl && effectiveSelection && (
          <TimelineInspector
            edl={edl}
            selection={effectiveSelection}
            sourceClips={sourceClips}
            visualAssets={visualAssets}
            sourceDurationSeconds={sourceDurationSeconds}
            currentTime={currentTime}
            saving={saving}
            reorderWarning={reorderWarning}
            onDismissReorderWarning={() => setReorderWarning(false)}
            onReorderAffectedOverlays={() => setReorderWarning(true)}
            onSelect={setSelection}
            onSeekTimeline={onSeekTimeline}
            onChangeEdl={onChangeEdl}
          />
        )}
      </CardContent>
    </Card>
  );
};
