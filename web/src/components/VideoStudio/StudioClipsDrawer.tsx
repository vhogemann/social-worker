import React from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import ReplayOutlinedIcon from "@mui/icons-material/ReplayOutlined";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import type { VideoEdl, VideoSourceClipDto } from "../../api/videos";
import { formatTimecode } from "./edlTimelineMath";

export interface StudioClipsDrawerProps {
  sourceClips: VideoSourceClipDto[];
  edl?: VideoEdl | null;
  defaultClipId: string | null;
  savingEdl: boolean;
  canAddMedia: boolean;
  editingClipId: string | null;
  editingClipTitle: string;
  onStartEditClip: (clipId: string, title: string) => void;
  onChangeEditingTitle: (title: string) => void;
  onSaveClipTitle: (clipId: string) => void;
  onCancelEditClip: () => void;
  onRetryClipIngest: (clipId: string) => void;
  onDeleteClip: (clipId: string) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
  onTriggerAddClip: () => void;
  onTriggerRecordClip: () => void;
}

export const StudioClipsDrawer: React.FC<StudioClipsDrawerProps> = ({
  sourceClips,
  edl,
  defaultClipId,
  savingEdl,
  canAddMedia,
  editingClipId,
  editingClipTitle,
  onStartEditClip,
  onChangeEditingTitle,
  onSaveClipTitle,
  onCancelEditClip,
  onRetryClipIngest,
  onDeleteClip,
  onSeekTimeline,
  onTriggerAddClip,
  onTriggerRecordClip,
}) => {
  return (
    <Stack spacing={1.5}>
      <Stack direction="row" spacing={0.75}>
        <Button
          size="small"
          variant="outlined"
          fullWidth
          startIcon={<AddOutlinedIcon fontSize="small" />}
          disabled={!canAddMedia}
          onClick={onTriggerAddClip}
          sx={{ textTransform: "none" }}
        >
          Add Clip
        </Button>
        <Button
          size="small"
          variant="outlined"
          fullWidth
          startIcon={<VideocamOutlinedIcon fontSize="small" />}
          disabled={!canAddMedia}
          onClick={onTriggerRecordClip}
          sx={{ textTransform: "none" }}
        >
          Record
        </Button>
      </Stack>

      {sourceClips.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No source clips uploaded yet.
        </Typography>
      ) : (
        <Stack spacing={1} data-testid="source-clips-list">
          {sourceClips.map((clip) => {
            const firstClipSegIndex =
              edl?.segments.findIndex((s) => (s.clipId ?? defaultClipId) === clip.id) ?? -1;
            const isUsedInEdl = firstClipSegIndex >= 0;
            const firstClipTimelineStart = isUsedInEdl
              ? edl!.segments
                  .slice(0, firstClipSegIndex)
                  .reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0)
              : 0;
            const isEditing = editingClipId === clip.id;

            return (
              <Box
                key={clip.id}
                data-testid={`source-clip-row-${clip.id}`}
                sx={{
                  p: 1.25,
                  borderRadius: 1.5,
                  border: 1,
                  borderColor: "divider",
                }}
              >
                <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 0.5 }}>
                  <Chip size="small" label={`C${clip.clipIndex}`} color="primary" variant="outlined" sx={{ height: 20, fontSize: 10 }} />
                  <Chip
                    size="small"
                    label={clip.status}
                    color={clip.status === "Ready" ? "success" : clip.status === "Failed" ? "error" : "info"}
                    sx={{ height: 20, fontSize: 10 }}
                  />
                  {clip.durationSeconds && (
                    <Typography variant="caption" color="text.secondary" sx={{ fontFamily: "monospace", fontSize: 10 }}>
                      {formatTimecode(clip.durationSeconds)}
                    </Typography>
                  )}
                </Stack>

                {isEditing ? (
                  <Stack direction="row" spacing={0.5} alignItems="center">
                    <TextField
                      size="small"
                      fullWidth
                      value={editingClipTitle}
                      onChange={(e) => onChangeEditingTitle(e.target.value)}
                      disabled={savingEdl}
                    />
                    <IconButton
                      size="small"
                      color="primary"
                      aria-label="Save clip title"
                      disabled={savingEdl || !editingClipTitle.trim()}
                      onClick={() => onSaveClipTitle(clip.id)}
                    >
                      <CheckIcon fontSize="small" />
                    </IconButton>
                    <IconButton size="small" aria-label="Cancel rename" onClick={onCancelEditClip}>
                      <CloseIcon fontSize="small" />
                    </IconButton>
                  </Stack>
                ) : (
                  <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="space-between">
                    <Typography variant="body2" sx={{ fontWeight: 600, minWidth: 0 }} noWrap>
                      {clip.title}
                    </Typography>
                    <IconButton
                      size="small"
                      aria-label={`Rename ${clip.title}`}
                      onClick={() => onStartEditClip(clip.id, clip.title)}
                    >
                      <EditOutlinedIcon fontSize="inherit" />
                    </IconButton>
                  </Stack>
                )}

                {clip.errorMessage && (
                  <Typography variant="caption" color="error" sx={{ display: "block", mt: 0.25 }}>
                    {clip.errorMessage}
                  </Typography>
                )}

                <Stack direction="row" spacing={0.75} sx={{ mt: 0.75 }} flexWrap="wrap" useFlexGap>
                  {clip.status === "Failed" && (
                    <Button
                      size="small"
                      variant="outlined"
                      color="warning"
                      startIcon={<ReplayOutlinedIcon fontSize="small" />}
                      disabled={savingEdl}
                      onClick={() => onRetryClipIngest(clip.id)}
                      data-testid={`retry-clip-ingest-btn-${clip.id}`}
                    >
                      Retry Ingest
                    </Button>
                  )}
                  {isUsedInEdl && (
                    <Button
                      size="small"
                      variant="text"
                      onClick={() => onSeekTimeline(firstClipTimelineStart)}
                    >
                      Jump
                    </Button>
                  )}
                  <Button
                    size="small"
                    variant="text"
                    color="error"
                    startIcon={<DeleteOutlineIcon fontSize="small" />}
                    disabled={savingEdl || isUsedInEdl}
                    onClick={() => onDeleteClip(clip.id)}
                    title={
                      isUsedInEdl
                        ? "Remove this clip's cuts from the timeline before deleting"
                        : "Delete unreferenced clip"
                    }
                    data-testid={`delete-clip-btn-${clip.id}`}
                  >
                    Delete
                  </Button>
                </Stack>
              </Box>
            );
          })}
        </Stack>
      )}
    </Stack>
  );
};
