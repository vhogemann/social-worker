import React from "react";
import ButtonBase from "@mui/material/ButtonBase";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import ArrowBackIosNewOutlinedIcon from "@mui/icons-material/ArrowBackIosNewOutlined";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import ArrowForwardOutlinedIcon from "@mui/icons-material/ArrowForwardOutlined";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import MyLocationOutlinedIcon from "@mui/icons-material/MyLocationOutlined";
import TuneOutlinedIcon from "@mui/icons-material/TuneOutlined";
import type { VideoEdl } from "../../../api/videos";
import {
  getEditedDuration,
  reorderSegmentInEdl,
  updateOverlayInEdl,
  updateTextOverlayInEdl,
} from "../edlTimelineMath";
import type { TimelineSelection } from "../TimelineInspector";

export interface MobileSelectionActionBarProps {
  edl: VideoEdl;
  selection: Exclude<TimelineSelection, null>;
  currentTime: number;
  saving: boolean;
  onDone: () => void;
  onSplit: () => void;
  onOpenInspector: () => void;
  onDelete: () => void;
  onChangeEdl: (nextEdl: VideoEdl) => void;
}

const ActionItem: React.FC<{
  icon: React.ReactElement;
  label: string;
  onClick: () => void;
  disabled?: boolean;
  danger?: boolean;
  testId?: string;
}> = ({ icon, label, onClick, disabled, danger, testId }) => (
  <ButtonBase
    onClick={onClick}
    disabled={disabled}
    data-testid={testId}
    sx={{
      flex: 1,
      minWidth: 50,
      minHeight: 48,
      py: 0.75,
      px: 0.5,
      borderRadius: 1.5,
      display: "flex",
      flexDirection: "column",
      alignItems: "center",
      justifyContent: "center",
      gap: 0.25,
      color: danger ? "error.main" : disabled ? "text.disabled" : "text.primary",
      opacity: disabled ? 0.45 : 1,
    }}
  >
    {icon}
    <Typography variant="caption" sx={{ fontSize: 10, fontWeight: 600, lineHeight: 1.1 }} noWrap>
      {label}
    </Typography>
  </ButtonBase>
);

export const MobileSelectionActionBar: React.FC<MobileSelectionActionBarProps> = ({
  edl,
  selection,
  currentTime,
  saving,
  onDone,
  onSplit,
  onOpenInspector,
  onDelete,
  onChangeEdl,
}) => {
  const segIndex =
    selection.kind === "segment" ? edl.segments.findIndex((s) => s.id === selection.id) : -1;

  const handleMoveToPlayhead = () => {
    const totalDuration = getEditedDuration(edl);
    if (selection.kind === "overlay") {
      const ov = edl.overlays.find((o) => o.id === selection.id);
      if (!ov) return;
      const dur = Math.max(0.2, ov.timelineEnd - ov.timelineStart);
      const nextStart = Math.max(0, Math.min(currentTime, Math.max(0, totalDuration - dur)));
      onChangeEdl(
        updateOverlayInEdl(edl, ov.id, {
          timelineStart: nextStart,
          timelineEnd: nextStart + dur,
        })
      );
    } else if (selection.kind === "text") {
      const tx = (edl.textOverlays ?? []).find((t) => t.id === selection.id);
      if (!tx) return;
      const dur = Math.max(0.2, tx.timelineEnd - tx.timelineStart);
      const nextStart = Math.max(0, Math.min(currentTime, Math.max(0, totalDuration - dur)));
      onChangeEdl(
        updateTextOverlayInEdl(edl, tx.id, {
          timelineStart: nextStart,
          timelineEnd: nextStart + dur,
        })
      );
    }
  };

  return (
    <Stack
      direction="row"
      alignItems="center"
      spacing={0.25}
      data-testid="mobile-selection-bar"
      sx={{
        minHeight: 58,
        flexShrink: 0,
        px: 0.5,
        pt: 0.5,
        pb: "max(6px, env(safe-area-inset-bottom, 0px))",
        pl: "max(4px, env(safe-area-inset-left, 0px))",
        pr: "max(4px, env(safe-area-inset-right, 0px))",
        bgcolor: "background.paper",
        borderTop: 1,
        borderColor: "divider",
      }}
    >
      <ActionItem
        icon={<ArrowBackIosNewOutlinedIcon fontSize="small" />}
        label="Done"
        onClick={onDone}
        testId="mobile-selection-done-btn"
      />

      {selection.kind === "segment" && (
        <>
          <ActionItem
            icon={<ContentCutOutlinedIcon fontSize="small" />}
            label="Split"
            disabled={saving}
            onClick={onSplit}
            testId="mobile-selection-split-btn"
          />
          <ActionItem
            icon={<TuneOutlinedIcon fontSize="small" />}
            label="Trim"
            disabled={saving}
            onClick={onOpenInspector}
            testId="mobile-selection-inspector-btn"
          />
          <ActionItem
            icon={<ArrowBackOutlinedIcon fontSize="small" />}
            label="Left"
            disabled={saving || segIndex <= 0}
            onClick={() => {
              onChangeEdl(reorderSegmentInEdl(edl, selection.id, -1));
            }}
            testId="mobile-selection-left-btn"
          />
          <ActionItem
            icon={<ArrowForwardOutlinedIcon fontSize="small" />}
            label="Right"
            disabled={saving || segIndex < 0 || segIndex >= edl.segments.length - 1}
            onClick={() => {
              onChangeEdl(reorderSegmentInEdl(edl, selection.id, 1));
            }}
            testId="mobile-selection-right-btn"
          />
          <ActionItem
            icon={<DeleteOutlineIcon fontSize="small" />}
            label="Delete"
            danger
            disabled={saving || edl.segments.length <= 1}
            onClick={onDelete}
            testId="mobile-selection-delete-btn"
          />
        </>
      )}

      {(selection.kind === "overlay" || selection.kind === "text") && (
        <>
          <ActionItem
            icon={<TuneOutlinedIcon fontSize="small" />}
            label="Edit"
            disabled={saving}
            onClick={onOpenInspector}
            testId="mobile-selection-inspector-btn"
          />
          <ActionItem
            icon={<MyLocationOutlinedIcon fontSize="small" />}
            label="To Playhead"
            disabled={saving}
            onClick={handleMoveToPlayhead}
            testId="mobile-selection-move-playhead-btn"
          />
          <ActionItem
            icon={<DeleteOutlineIcon fontSize="small" />}
            label="Delete"
            danger
            disabled={saving}
            onClick={onDelete}
            testId="mobile-selection-delete-btn"
          />
        </>
      )}
    </Stack>
  );
};
