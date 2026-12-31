import React, { useEffect, useMemo, useRef, useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import { alpha } from "@mui/material/styles";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import RedoOutlinedIcon from "@mui/icons-material/RedoOutlined";
import TitleOutlinedIcon from "@mui/icons-material/TitleOutlined";
import UndoOutlinedIcon from "@mui/icons-material/UndoOutlined";
import type {
  VideoEdl,
  VideoSourceClipDto,
  VideoVisualAssetDto,
} from "../../../api/videos";
import {
  buildTimelineSegments,
  extractSegmentWaveformPeaks,
  formatTimecode,
  getEditedDuration,
  getRulerTicks,
  layoutOverlayLanes,
  layoutTextOverlayLanes,
} from "../edlTimelineMath";
import { LAYOUT_LABELS, type TimelineSelection } from "../TimelineInspector";

export interface MobileTouchTimelineProps {
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  visualAssets: VideoVisualAssetDto[];
  waveformPeaks: number[];
  sourceDurationSeconds?: number | null;
  currentTime: number;
  saving: boolean;
  selection: TimelineSelection;
  canUndo: boolean;
  canRedo: boolean;
  onUndo: () => void;
  onRedo: () => void;
  onSplit: () => void;
  onAddText: () => void;
  onOpenQuickAdd: () => void;
  onSelect: (selection: TimelineSelection) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
}

const ZOOM_MULTIPLIERS = [1, 2, 4] as const;
const BASE_PIXELS_PER_SECOND = 48;
const SEGMENT_HEIGHT = 64;
const OVERLAY_HEIGHT = 40;
const TEXT_HEIGHT = 36;
const RULER_HEIGHT = 24;

const CLIP_COLORS = ["#3b82f6", "#8b5cf6", "#06b6d4", "#ec4899", "#f97316", "#22c55e"];
const LAYOUT_COLORS: Record<string, string> = {
  fullscreen: "#6366f1",
  fullscreen_transparent: "#a855f7",
  split_top: "#0ea5e9",
  pip_top_right: "#10b981",
  pip_bottom_right: "#14b8a6",
  lower_third: "#f59e0b",
};

export const MobileTouchTimeline: React.FC<MobileTouchTimelineProps> = ({
  edl,
  sourceClips,
  visualAssets,
  waveformPeaks,
  sourceDurationSeconds,
  currentTime,
  saving,
  selection,
  canUndo,
  canRedo,
  onUndo,
  onRedo,
  onSplit,
  onAddText,
  onOpenQuickAdd,
  onSelect,
  onSeekTimeline,
}) => {
  const scrollRef = useRef<HTMLDivElement>(null);
  const isTouchingRef = useRef(false);
  const isProgrammaticScrollRef = useRef(false);
  const releaseTimerRef = useRef<number | null>(null);
  const [zoomIndex, setZoomIndex] = useState(0);

  const zoomMultiplier = ZOOM_MULTIPLIERS[zoomIndex] ?? 1;
  const pixelsPerSecond = BASE_PIXELS_PER_SECOND * zoomMultiplier;
  const totalDuration = useMemo(() => getEditedDuration(edl), [edl]);
  const trackWidth = Math.max(120, Math.ceil(totalDuration * pixelsPerSecond));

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
      map.set(clip.id, { clip, color: CLIP_COLORS[idx % CLIP_COLORS.length] });
    });
    return map;
  }, [sourceClips]);

  const defaultClipId = sourceClips?.[0]?.id ?? null;

  const canSplitAtPlayhead = useMemo(() => {
    return segmentBlocks.some(
      (b) => currentTime > b.timelineStart + 0.1 && currentTime < b.timelineEnd - 0.1
    );
  }, [segmentBlocks, currentTime]);

  useEffect(() => {
    return () => {
      if (releaseTimerRef.current !== null) {
        window.clearTimeout(releaseTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    const el = scrollRef.current;
    if (!el || isTouchingRef.current || totalDuration <= 0) return;
    const targetLeft = Math.max(0, Math.min(trackWidth, currentTime * pixelsPerSecond));
    if (Math.abs(el.scrollLeft - targetLeft) < 1.5) return;
    isProgrammaticScrollRef.current = true;
    el.scrollLeft = targetLeft;
    if (releaseTimerRef.current !== null) {
      window.clearTimeout(releaseTimerRef.current);
    }
    releaseTimerRef.current = window.setTimeout(() => {
      isProgrammaticScrollRef.current = false;
    }, 60);
  }, [currentTime, pixelsPerSecond, totalDuration, trackWidth]);

  const handleScroll = () => {
    const el = scrollRef.current;
    if (!el || isProgrammaticScrollRef.current || totalDuration <= 0) return;
    const nextTime = Math.max(0, Math.min(totalDuration, el.scrollLeft / pixelsPerSecond));
    onSeekTimeline(Math.round(nextTime * 100) / 100);
  };

  return (
    <Box
      data-testid="mobile-touch-timeline-shell"
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        minHeight: 0,
        bgcolor: "background.default",
      }}
    >
      <Stack
        direction="row"
        spacing={0.5}
        alignItems="center"
        sx={{
          minHeight: 48,
          px: 0.75,
          py: 0.5,
          flexShrink: 0,
          overflowX: "auto",
          bgcolor: "background.paper",
          borderBottom: 1,
          borderColor: "divider",
          scrollbarWidth: "none",
          "&::-webkit-scrollbar": { display: "none" },
        }}
      >
        <IconButton
          aria-label="Undo"
          disabled={saving || !canUndo}
          onClick={onUndo}
          data-testid="mobile-timeline-undo-btn"
          sx={{ minWidth: 44, minHeight: 44, flexShrink: 0 }}
        >
          <UndoOutlinedIcon fontSize="small" />
        </IconButton>

        <IconButton
          aria-label="Redo"
          disabled={saving || !canRedo}
          onClick={onRedo}
          data-testid="mobile-timeline-redo-btn"
          sx={{ minWidth: 44, minHeight: 44, flexShrink: 0 }}
        >
          <RedoOutlinedIcon fontSize="small" />
        </IconButton>

        <Button
          size="small"
          variant="outlined"
          startIcon={<ContentCutOutlinedIcon fontSize="small" />}
          disabled={saving || !edl || !canSplitAtPlayhead}
          onClick={onSplit}
          data-testid="mobile-timeline-split-btn"
          sx={{ minHeight: 40, minWidth: 44, px: 1.25, flexShrink: 0, textTransform: "none", whiteSpace: "nowrap" }}
        >
          Split
        </Button>

        <Button
          size="small"
          variant="outlined"
          startIcon={<TitleOutlinedIcon fontSize="small" />}
          disabled={saving || !edl || segmentBlocks.length === 0}
          onClick={onAddText}
          data-testid="mobile-timeline-add-text-btn"
          sx={{ minHeight: 40, minWidth: 44, px: 1.25, flexShrink: 0, textTransform: "none", whiteSpace: "nowrap" }}
        >
          Text
        </Button>

        <Button
          size="small"
          variant="outlined"
          startIcon={<AddOutlinedIcon fontSize="small" />}
          disabled={saving}
          onClick={onOpenQuickAdd}
          data-testid="mobile-timeline-add-overlay-btn"
          sx={{ minHeight: 40, minWidth: 44, px: 1.25, flexShrink: 0, textTransform: "none", whiteSpace: "nowrap" }}
        >
          Overlay
        </Button>

        <Box sx={{ flex: 1, minWidth: 4 }} />

        <Button
          size="small"
          variant="text"
          onClick={() => setZoomIndex((idx) => (idx + 1) % ZOOM_MULTIPLIERS.length)}
          data-testid="mobile-timeline-zoom-btn"
          sx={{
            minHeight: 40,
            minWidth: 44,
            px: 1,
            flexShrink: 0,
            fontFamily: "monospace",
            fontWeight: 700,
          }}
        >
          {zoomMultiplier}x
        </Button>
      </Stack>

      {!edl || segmentBlocks.length === 0 ? (
        <Box
          sx={{
            flex: 1,
            display: "flex",
            alignItems: "center",
            justifyContent: "center",
            p: 3,
            textAlign: "center",
          }}
        >
          <Typography variant="body2" color="text.secondary">
            The touch timeline will appear once the rough cut EDL is generated.
          </Typography>
        </Box>
      ) : (
        <Box sx={{ position: "relative", flex: 1, minHeight: 0, overflow: "hidden" }}>
          <Box
            sx={{
              position: "absolute",
              top: 0,
              bottom: 0,
              left: "50%",
              transform: "translateX(-50%)",
              zIndex: 10,
              pointerEvents: "none",
              display: "flex",
              flexDirection: "column",
              alignItems: "center",
            }}
          >
            <Box
              sx={{
                px: 0.75,
                py: 0.125,
                borderRadius: 1,
                bgcolor: "error.main",
                color: "#fff",
                fontFamily: "monospace",
                fontSize: 10,
                fontWeight: 700,
                lineHeight: 1.4,
              }}
            >
              {formatTimecode(currentTime)}
            </Box>
            <Box sx={{ width: 2, flex: 1, bgcolor: "error.main" }} />
          </Box>

          <Box
            ref={scrollRef}
            className="mobile-timeline-strip"
            role="region"
            aria-label="Touch timeline"
            tabIndex={0}
            data-testid="mobile-touch-timeline"
            onScroll={handleScroll}
            onPointerDown={() => {
              isTouchingRef.current = true;
            }}
            onPointerUp={() => {
              isTouchingRef.current = false;
            }}
            onPointerCancel={() => {
              isTouchingRef.current = false;
            }}
            onTouchStart={() => {
              isTouchingRef.current = true;
            }}
            onTouchEnd={() => {
              isTouchingRef.current = false;
            }}
            sx={{
              height: "100%",
              width: "100%",
              overflowX: "auto",
              overflowY: "auto",
              position: "relative",
              py: 1,
            }}
          >
            <Box
              sx={{
                display: "inline-flex",
                flexDirection: "column",
                minWidth: "100%",
                pl: "50%",
                pr: "50%",
                boxSizing: "content-box",
              }}
            >
              <Box sx={{ width: trackWidth, position: "relative" }}>
                <Box
                  sx={{
                    height: RULER_HEIGHT,
                    position: "relative",
                    borderBottom: 1,
                    borderColor: "divider",
                    mb: 0.75,
                  }}
                >
                  {rulerTicks.map((tick) => (
                    <Box
                      key={tick.time}
                      sx={{
                        position: "absolute",
                        left: tick.time * pixelsPerSecond,
                        bottom: 0,
                        height: tick.major ? 14 : 7,
                        borderLeft: 1,
                        borderColor: tick.major ? "text.secondary" : "divider",
                      }}
                    >
                      {tick.major && (
                        <Typography
                          variant="caption"
                          color="text.secondary"
                          sx={{
                            position: "absolute",
                            left: 3,
                            top: -4,
                            fontSize: 10,
                            fontFamily: "monospace",
                            whiteSpace: "nowrap",
                          }}
                        >
                          {formatTimecode(tick.time)}
                        </Typography>
                      )}
                    </Box>
                  ))}
                </Box>

                <Box sx={{ position: "relative", height: SEGMENT_HEIGHT, mb: 0.75 }}>
                  {segmentBlocks.map((block) => {
                    const clipId = block.segment.clipId ?? defaultClipId;
                    const clipMeta = clipId ? clipMetaById.get(clipId) : undefined;
                    const baseColor = clipMeta?.color ?? "#3b82f6";
                    const isSelected =
                      selection?.kind === "segment" && selection.id === block.segment.id;
                    const left = block.timelineStart * pixelsPerSecond;
                    const width = Math.max(44, block.duration * pixelsPerSecond - 2);
                    const clipPeaks = clipMeta?.clip.waveformPeaks ?? waveformPeaks;
                    const clipDuration = clipMeta?.clip.durationSeconds ?? sourceDurationSeconds ?? 0;
                    const segPeaks = extractSegmentWaveformPeaks(
                      clipPeaks,
                      clipDuration,
                      block.segment.sourceStart,
                      block.segment.sourceEnd,
                      Math.min(48, Math.max(10, Math.floor(width / 5)))
                    );

                    return (
                      <Box
                        key={block.segment.id}
                        role="button"
                        tabIndex={0}
                        aria-label={`Select segment ${block.segment.label || block.segment.id}`}
                        data-testid={`mobile-segment-${block.segment.id}`}
                        onClick={() =>
                          onSelect(isSelected ? null : { kind: "segment", id: block.segment.id })
                        }
                        onKeyDown={(e) => {
                          if (e.key === "Enter" || e.key === " ") {
                            e.preventDefault();
                            onSelect(isSelected ? null : { kind: "segment", id: block.segment.id });
                          }
                        }}
                        sx={{
                          position: "absolute",
                          top: 0,
                          left,
                          width,
                          height: SEGMENT_HEIGHT,
                          borderRadius: 1.5,
                          overflow: "hidden",
                          cursor: "pointer",
                          bgcolor: alpha(baseColor, isSelected ? 0.34 : 0.2),
                          border: 2,
                          borderColor: isSelected ? "primary.light" : alpha(baseColor, 0.75),
                          px: 0.75,
                          py: 0.5,
                          display: "flex",
                          flexDirection: "column",
                          justifyContent: "space-between",
                        }}
                      >
                        <Stack direction="row" justifyContent="space-between" spacing={0.5} sx={{ minWidth: 0 }}>
                          <Typography variant="caption" sx={{ fontWeight: 700, fontSize: 11 }} noWrap>
                            {block.segment.label || `Cut ${block.index + 1}`}
                          </Typography>
                          <Typography
                            variant="caption"
                            color="text.secondary"
                            sx={{ fontFamily: "monospace", fontSize: 10, flexShrink: 0 }}
                          >
                            {block.duration.toFixed(1)}s
                          </Typography>
                        </Stack>

                        {segPeaks.length > 0 && (
                          <svg
                            width="100%"
                            height="24"
                            viewBox={`0 0 ${segPeaks.length * 4} 24`}
                            preserveAspectRatio="none"
                            style={{ display: "block", opacity: 0.75 }}
                          >
                            {segPeaks.map((peak, i) => {
                              const barH = Math.max(2, Math.round(peak * 22));
                              return (
                                <rect
                                  key={i}
                                  x={i * 4}
                                  y={(24 - barH) / 2}
                                  width={2.5}
                                  height={barH}
                                  rx={1}
                                  fill={baseColor}
                                />
                              );
                            })}
                          </svg>
                        )}
                      </Box>
                    );
                  })}
                </Box>

                {overlayLayout.blocks.length > 0 && (
                  <Box
                    sx={{
                      position: "relative",
                      height: Math.max(OVERLAY_HEIGHT, overlayLayout.laneCount * (OVERLAY_HEIGHT + 4)),
                      mb: 0.75,
                    }}
                  >
                    {overlayLayout.blocks.map((block) => {
                      const asset = block.overlay.mediaAssetId
                        ? assetById.get(block.overlay.mediaAssetId)
                        : undefined;
                      const color = LAYOUT_COLORS[block.overlay.layout] ?? "#6366f1";
                      const isSelected =
                        selection?.kind === "overlay" && selection.id === block.overlay.id;
                      return (
                        <Box
                          key={block.overlay.id}
                          role="button"
                          tabIndex={0}
                          aria-label={`Select overlay ${asset?.title || block.overlay.title || block.overlay.id}`}
                          data-testid={`mobile-overlay-${block.overlay.id}`}
                          onClick={() =>
                            onSelect(isSelected ? null : { kind: "overlay", id: block.overlay.id })
                          }
                          sx={{
                            position: "absolute",
                            top: block.lane * (OVERLAY_HEIGHT + 4),
                            left: block.start * pixelsPerSecond,
                            width: Math.max(44, block.duration * pixelsPerSecond - 2),
                            height: OVERLAY_HEIGHT,
                            borderRadius: 1.25,
                            px: 0.75,
                            display: "flex",
                            alignItems: "center",
                            cursor: "pointer",
                            bgcolor: alpha(color, isSelected ? 0.42 : 0.24),
                            border: 2,
                            borderColor: isSelected ? "#fff" : alpha(color, 0.85),
                          }}
                        >
                          <Typography variant="caption" sx={{ fontWeight: 600, fontSize: 10 }} noWrap>
                            {asset?.title || block.overlay.title || LAYOUT_LABELS[block.overlay.layout]}
                          </Typography>
                        </Box>
                      );
                    })}
                  </Box>
                )}

                {textOverlayLayout.blocks.length > 0 && (
                  <Box
                    sx={{
                      position: "relative",
                      height: Math.max(TEXT_HEIGHT, textOverlayLayout.laneCount * (TEXT_HEIGHT + 4)),
                    }}
                  >
                    {textOverlayLayout.blocks.map((block) => {
                      const isSelected =
                        selection?.kind === "text" && selection.id === block.overlay.id;
                      return (
                        <Box
                          key={block.overlay.id}
                          role="button"
                          tabIndex={0}
                          aria-label={`Select text ${block.overlay.text}`}
                          data-testid={`mobile-text-${block.overlay.id}`}
                          onClick={() =>
                            onSelect(isSelected ? null : { kind: "text", id: block.overlay.id })
                          }
                          sx={{
                            position: "absolute",
                            top: block.lane * (TEXT_HEIGHT + 4),
                            left: block.start * pixelsPerSecond,
                            width: Math.max(44, block.duration * pixelsPerSecond - 2),
                            height: TEXT_HEIGHT,
                            borderRadius: 1.25,
                            px: 0.75,
                            display: "flex",
                            alignItems: "center",
                            cursor: "pointer",
                            bgcolor: alpha("#a855f7", isSelected ? 0.42 : 0.24),
                            border: 2,
                            borderColor: isSelected ? "#fff" : alpha("#a855f7", 0.85),
                          }}
                        >
                          <Typography variant="caption" sx={{ fontWeight: 600, fontSize: 10 }} noWrap>
                            T · {block.overlay.text}
                          </Typography>
                        </Box>
                      );
                    })}
                  </Box>
                )}
              </Box>
            </Box>
          </Box>
        </Box>
      )}
    </Box>
  );
};
