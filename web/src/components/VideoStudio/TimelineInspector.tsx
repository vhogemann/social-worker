import React from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import MenuItem from "@mui/material/MenuItem";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import ArrowForwardOutlinedIcon from "@mui/icons-material/ArrowForwardOutlined";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import PlayArrowRoundedIcon from "@mui/icons-material/PlayArrowRounded";
import type {
  OverlayLayout,
  OverlayTransition,
  TextOverlayPosition,
  TextOverlayPreset,
  VideoEdl,
  VideoSourceClipDto,
  VideoVisualAssetDto,
} from "../../api/videos";
import {
  buildTimelineSegments,
  formatTimecode,
  getEditedDuration,
  removeOverlayFromEdl,
  removeSegmentFromEdl,
  removeTextOverlayFromEdl,
  reorderSegmentInEdl,
  splitSegmentAtTimelineTime,
  updateOverlayInEdl,
  updateSegmentInEdl,
  updateTextOverlayInEdl,
} from "./edlTimelineMath";

export type TimelineSelection =
  | { kind: "segment"; id: string }
  | { kind: "overlay"; id: string }
  | { kind: "text"; id: string }
  | null;

export const TEXT_PRESET_LABELS: Record<TextOverlayPreset, string> = {
  title: "Title",
  callout: "Callout",
  lower_third: "Lower Third",
  badge: "Badge",
};

export const TEXT_POSITION_LABELS: Record<TextOverlayPosition, string> = {
  top: "Top Center",
  center: "Center",
  bottom: "Bottom Center",
  top_left: "Top Left",
  top_right: "Top Right",
  bottom_left: "Bottom Left",
  bottom_right: "Bottom Right",
};

export const LAYOUT_LABELS: Record<OverlayLayout, string> = {
  fullscreen: "Fullscreen",
  fullscreen_transparent: "Full Frame (Transparent)",
  split_top: "Split Top",
  pip_top_right: "PiP Top Right",
  pip_bottom_right: "PiP Bottom Right",
  lower_third: "Lower Third",
};

const KEYBOARD_HINTS = [
  { key: "Space", desc: "Play / Pause" },
  { key: "S", desc: "Split cut at playhead" },
  { key: "Del", desc: "Remove selected item" },
  { key: "Ctrl+Z", desc: "Undo" },
  { key: "Ctrl+Shift+Z", desc: "Redo" },
  { key: "Ctrl+S", desc: "Save timeline" },
  { key: "Esc", desc: "Deselect" },
];

export interface TimelineInspectorProps {
  edl?: VideoEdl | null;
  selection: TimelineSelection;
  sourceClips?: VideoSourceClipDto[] | null;
  visualAssets: VideoVisualAssetDto[];
  sourceDurationSeconds?: number | null;
  currentTime: number;
  saving: boolean;
  reorderWarning?: boolean;
  compact?: boolean;
  onDismissReorderWarning?: () => void;
  onReorderAffectedOverlays?: () => void;
  onSelect: (selection: TimelineSelection) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
  onChangeEdl: (nextEdl: VideoEdl) => void;
}

export const TimelineInspector: React.FC<TimelineInspectorProps> = ({
  edl,
  selection,
  sourceClips,
  visualAssets,
  sourceDurationSeconds,
  currentTime,
  saving,
  reorderWarning = false,
  compact = false,
  onDismissReorderWarning,
  onReorderAffectedOverlays,
  onSelect,
  onSeekTimeline,
  onChangeEdl,
}) => {
  if (!edl || !selection) {
    return (
      <Stack spacing={2} sx={{ py: 1 }} data-testid="timeline-inspector-empty">
        <Typography variant="body2" color="text.secondary">
          Select a cut, overlay, or text item on the timeline to inspect and fine-tune its timing, layout, and styling.
        </Typography>
        <Divider />
        <Box>
          <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: "block", mb: 1 }}>
            Keyboard Shortcuts
          </Typography>
          <Stack spacing={0.75}>
            {KEYBOARD_HINTS.map((item) => (
              <Stack key={item.key} direction="row" justifyContent="space-between" alignItems="center">
                <Typography variant="caption" color="text.secondary">
                  {item.desc}
                </Typography>
                <Chip
                  size="small"
                  label={item.key}
                  variant="outlined"
                  sx={{ fontFamily: "monospace", fontSize: 10, height: 20 }}
                />
              </Stack>
            ))}
          </Stack>
        </Box>
      </Stack>
    );
  }

  const totalDuration = getEditedDuration(edl);
  const segmentBlocks = buildTimelineSegments(edl);
  const defaultClipId = sourceClips?.[0]?.id ?? null;

  const selectedSegmentBlock =
    selection.kind === "segment"
      ? segmentBlocks.find((b) => b.segment.id === selection.id) ?? null
      : null;
  const selectedOverlay =
    selection.kind === "overlay"
      ? edl.overlays.find((o) => o.id === selection.id) ?? null
      : null;
  const selectedTextOverlay =
    selection.kind === "text"
      ? (edl.textOverlays ?? []).find((t) => t.id === selection.id) ?? null
      : null;

  if (!selectedSegmentBlock && !selectedOverlay && !selectedTextOverlay) {
    return (
      <Typography variant="body2" color="text.secondary" data-testid="timeline-inspector-empty">
        Item is no longer on the timeline.
      </Typography>
    );
  }

  const wrapSx = compact
    ? { p: 0 }
    : {
        mt: 1.5,
        p: 1.5,
        borderRadius: 2,
        border: 1,
        borderColor: "divider",
        bgcolor: "action.hover",
      };

  return (
    <Box data-testid="timeline-inspector" sx={wrapSx}>
      {selectedSegmentBlock && (() => {
        const segClipId = selectedSegmentBlock.segment.clipId ?? defaultClipId;
        const segClip = segClipId
          ? (sourceClips ?? []).find((c) => c.id === segClipId)
          : undefined;
        const canSplitAtPlayhead =
          !saving &&
          currentTime > selectedSegmentBlock.timelineStart + 0.1 &&
          currentTime < selectedSegmentBlock.timelineEnd - 0.1;
        const segClipDuration = segClip?.durationSeconds ?? sourceDurationSeconds;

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
            onReorderAffectedOverlays?.();
          }
          onChangeEdl(nextEdl);
        };

        return (
          <Stack spacing={1.5}>
            <Box sx={{ minWidth: 0 }}>
              <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                {segClip ? `Clip ${segClip.clipIndex} (${segClip.title}) · ` : ""}
                Cut: {selectedSegmentBlock.segment.label || selectedSegmentBlock.segment.id}
              </Typography>
              <Typography variant="caption" color="text.secondary" sx={{ fontFamily: "monospace", display: "block" }}>
                Output {formatTimecode(selectedSegmentBlock.timelineStart)} - {formatTimecode(selectedSegmentBlock.timelineEnd)} · Source {formatTimecode(selectedSegmentBlock.segment.sourceStart)} - {formatTimecode(selectedSegmentBlock.segment.sourceEnd)} ({selectedSegmentBlock.duration.toFixed(1)}s)
              </Typography>
              {selectedSegmentBlock.segment.reason && (
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.25 }}>
                  {selectedSegmentBlock.segment.reason}
                </Typography>
              )}
            </Box>

            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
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
                  onSelect({ kind: "segment", id: splitResult.rightId });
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
                startIcon={<PlayArrowRoundedIcon />}
                onClick={() => onSeekTimeline(selectedSegmentBlock.timelineStart)}
              >
                Jump to Start
              </Button>
            </Stack>

            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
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
            </Stack>

            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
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
                sx={{ width: compact ? "calc(50% - 4px)" : 130 }}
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
                sx={{ width: compact ? "calc(50% - 4px)" : 130 }}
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
                sx={compact ? { width: "100%" } : { minWidth: 150 }}
              >
                <MenuItem value="">Project Default</MenuItem>
                <MenuItem value="crop">Crop</MenuItem>
                <MenuItem value="blur_pad">Blur Pad</MenuItem>
              </TextField>
            </Stack>

            {reorderWarning && (
              <Alert
                severity="warning"
                onClose={onDismissReorderWarning}
                data-testid="timeline-reorder-overlay-warning"
              >
                Overlay timestamps stay pinned to the output timeline. Check overlay placement in V2 after reordering cuts, or ask the AI Producer to realign overlays.
              </Alert>
            )}

            <Button
              size="small"
              variant="outlined"
              color="error"
              startIcon={<DeleteOutlineIcon />}
              disabled={saving || edl.segments.length <= 1}
              onClick={() => {
                const segId = selectedSegmentBlock.segment.id;
                onSelect(null);
                onChangeEdl(removeSegmentFromEdl(edl, segId));
              }}
              data-testid="timeline-remove-segment-btn"
              sx={compact ? { alignSelf: "flex-start" } : undefined}
            >
              Remove Cut
            </Button>
          </Stack>
        );
      })()}

      {selectedOverlay && (() => {
        const asset = selectedOverlay.mediaAssetId
          ? visualAssets.find((a) => a.id === selectedOverlay.mediaAssetId)
          : undefined;
        const title = selectedOverlay.title || asset?.title || selectedOverlay.id;
        const isVideoAsset =
          asset?.kind === "MotionGraphic" || Boolean(asset?.mimeType?.startsWith("video/"));
        const thumbSrc = asset
          ? isVideoAsset
            ? asset.posterSignedUrl ?? asset.signedUrl
            : asset.signedUrl
          : null;

        return (
          <Stack spacing={1.5}>
            <Stack direction="row" spacing={1.25} alignItems="center" sx={{ minWidth: 0 }}>
              {thumbSrc && (
                isVideoAsset && !asset?.posterSignedUrl ? (
                  <Box
                    component="video"
                    src={thumbSrc}
                    muted
                    playsInline
                    sx={{
                      width: 48,
                      height: 48,
                      borderRadius: 1,
                      objectFit: "contain",
                      bgcolor: "#000",
                      flexShrink: 0,
                    }}
                  />
                ) : (
                  <Box
                    component="img"
                    src={thumbSrc}
                    alt={title}
                    sx={{
                      width: 48,
                      height: 48,
                      borderRadius: 1,
                      objectFit: "contain",
                      bgcolor: "#000",
                      flexShrink: 0,
                    }}
                  />
                )
              )}
              <Box sx={{ minWidth: 0 }}>
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
                  Overlay: {title}
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  {asset
                    ? `${asset.kind}${asset.durationSeconds ? ` · ${asset.durationSeconds.toFixed(1)}s` : ""} · ${asset.width}x${asset.height}`
                    : selectedOverlay.kind || "Overlay"}
                </Typography>
              </Box>
            </Stack>

            <TextField
              select
              size="small"
              label="Layout"
              fullWidth={compact}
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
              sx={compact ? undefined : { minWidth: 150 }}
            >
              {(Object.keys(LAYOUT_LABELS) as OverlayLayout[]).map((layoutKey) => (
                <MenuItem key={layoutKey} value={layoutKey}>
                  {LAYOUT_LABELS[layoutKey]}
                </MenuItem>
              ))}
            </TextField>

            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
              <TextField
                size="small"
                type="number"
                label="Start (s)"
                value={selectedOverlay.timelineStart}
                disabled={saving}
                inputProps={{
                  step: 0.1,
                  min: 0,
                  max: totalDuration,
                  "data-testid": "timeline-overlay-start-input",
                }}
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
                sx={{ width: compact ? "calc(50% - 4px)" : 96 }}
              />

              <TextField
                size="small"
                type="number"
                label="End (s)"
                value={selectedOverlay.timelineEnd}
                disabled={saving}
                inputProps={{
                  step: 0.1,
                  min: 0.1,
                  max: totalDuration,
                  "data-testid": "timeline-overlay-end-input",
                }}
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
                sx={{ width: compact ? "calc(50% - 4px)" : 96 }}
              />
            </Stack>

            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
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
                      transitionDurationMs:
                        val === "fade"
                          ? Math.max(200, selectedOverlay.transitionDurationMs || 300)
                          : 0,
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
            </Stack>

            <Button
              size="small"
              variant="outlined"
              color="error"
              startIcon={<DeleteOutlineIcon />}
              disabled={saving}
              onClick={() => {
                const overlayId = selectedOverlay.id;
                onSelect(null);
                onChangeEdl(removeOverlayFromEdl(edl, overlayId));
              }}
              data-testid="timeline-remove-overlay-btn"
              sx={compact ? { alignSelf: "flex-start" } : undefined}
            >
              Remove Overlay
            </Button>
          </Stack>
        );
      })()}

      {selectedTextOverlay && (
        <Stack spacing={1.5}>
          <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
            <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
              Text Overlay: {selectedTextOverlay.id}
            </Typography>
            <Button
              size="small"
              variant="outlined"
              startIcon={<PlayArrowRoundedIcon />}
              onClick={() => onSeekTimeline(selectedTextOverlay.timelineStart)}
            >
              Jump to Start
            </Button>
          </Stack>

          <TextField
            size="small"
            fullWidth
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
          />
          <TextField
            size="small"
            fullWidth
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
          />

          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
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
              sx={{ width: compact ? "calc(50% - 4px)" : 130 }}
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
              sx={{ width: compact ? "calc(50% - 4px)" : 140 }}
            >
              {(Object.keys(TEXT_POSITION_LABELS) as TextOverlayPosition[]).map((p) => (
                <MenuItem key={p} value={p}>
                  {TEXT_POSITION_LABELS[p]}
                </MenuItem>
              ))}
            </TextField>
          </Stack>

          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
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
                  onChangeEdl(
                    updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                      timelineStart: val,
                    })
                  );
                }
              }}
              sx={{ width: compact ? "calc(33.3% - 6px)" : 92 }}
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
                  onChangeEdl(
                    updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                      timelineEnd: val,
                    })
                  );
                }
              }}
              sx={{ width: compact ? "calc(33.3% - 6px)" : 92 }}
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
                  onChangeEdl(
                    updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                      fontScale: Math.max(0.6, Math.min(2.0, val)),
                    })
                  );
                }
              }}
              sx={{ width: compact ? "calc(33.3% - 6px)" : 84 }}
            />
          </Stack>

          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
            <TextField
              size="small"
              type="color"
              label="Text"
              value={selectedTextOverlay.color}
              disabled={saving}
              onChange={(e) =>
                onChangeEdl(
                  updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                    color: e.target.value,
                  })
                )
              }
              sx={{ width: 72 }}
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
                onChangeEdl(
                  updateTextOverlayInEdl(edl, selectedTextOverlay.id, {
                    backgroundColor: e.target.value,
                  })
                )
              }
              sx={{ width: 72 }}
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
              sx={{ width: 96 }}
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
                      val === "fade"
                        ? Math.max(200, selectedTextOverlay.transitionDurationMs || 250)
                        : 0,
                  })
                );
              }}
            >
              <ToggleButton value="fade">Fade</ToggleButton>
              <ToggleButton value="none">Cut</ToggleButton>
            </ToggleButtonGroup>
          </Stack>

          <Button
            size="small"
            variant="outlined"
            color="error"
            startIcon={<DeleteOutlineIcon />}
            disabled={saving}
            onClick={() => {
              const txtId = selectedTextOverlay.id;
              onSelect(null);
              onChangeEdl(removeTextOverlayFromEdl(edl, txtId));
            }}
            data-testid="timeline-remove-text-btn"
            sx={compact ? { alignSelf: "flex-start" } : undefined}
          >
            Remove Text
          </Button>
        </Stack>
      )}
    </Box>
  );
};
