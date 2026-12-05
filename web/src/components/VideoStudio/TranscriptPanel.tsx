import React from "react";
import Box from "@mui/material/Box";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import type {
  RetakeClusterHint,
  TranscriptDocumentDto,
  VideoEdl,
  VideoSourceClipDto,
} from "../../api/videos";
import { formatTimecode, isSourceRangeInEdl } from "./edlTimelineMath";

export interface TranscriptPanelProps {
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  transcript?: TranscriptDocumentDto | null;
  retakeClusters: RetakeClusterHint[];
  currentClipId?: string | null;
  currentSourceTime?: number | null;
  onSeekSource: (sourceTimeSeconds: number, clipId?: string | null) => void;
}

export const TranscriptPanel: React.FC<TranscriptPanelProps> = ({
  edl,
  sourceClips,
  transcript,
  retakeClusters,
  currentClipId,
  currentSourceTime,
  onSeekSource,
}) => {
  const defaultClipId = sourceClips?.[0]?.id ?? null;
  const clipGroups =
    sourceClips && sourceClips.length > 0
      ? [...sourceClips].sort((a, b) => a.clipIndex - b.clipIndex)
      : null;

  if (clipGroups && clipGroups.some((c) => (c.transcript?.segments.length ?? 0) > 0)) {
    return (
      <Stack spacing={2} sx={{ maxHeight: 400, overflowY: "auto" }} data-testid="transcript-panel">
        {clipGroups.map((clip, groupIdx) => {
          const clipTranscript = clip.transcript;
          const clipRetakes = new Set<number>();
          for (const cluster of clip.retakeClusters ?? []) {
            for (const id of cluster.droppedSegmentIds) {
              clipRetakes.add(id);
            }
          }

          return (
            <Box key={clip.id} data-testid={`transcript-clip-group-${clip.id}`}>
              {groupIdx > 0 && <Divider sx={{ mb: 1.5 }} />}
              <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
                <Chip size="small" label={`Clip ${clip.clipIndex}`} color="primary" variant="outlined" />
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
                  {clip.title}
                </Typography>
              </Stack>

              {!clipTranscript || clipTranscript.segments.length === 0 ? (
                <Typography variant="caption" color="text.secondary">
                  {clip.status === "Ready"
                    ? "No spoken lines detected in this clip."
                    : `Clip status: ${clip.statusMessage || clip.status}`}
                </Typography>
              ) : (
                <Stack spacing={0.75}>
                  {clipTranscript.segments.map((seg) => {
                    const isDroppedRetake = clipRetakes.has(seg.id);
                    const isKeptInEdl =
                      !edl ||
                      isSourceRangeInEdl(edl, seg.start, seg.end, clip.id, defaultClipId);
                    const clipActive = !currentClipId || currentClipId === clip.id;
                    const isCurrent =
                      clipActive &&
                      typeof currentSourceTime === "number" &&
                      currentSourceTime >= seg.start &&
                      currentSourceTime <= seg.end;

                    return (
                      <Box
                        key={`${clip.id}-${seg.id}`}
                        data-testid={`transcript-line-${clip.clipIndex}-${seg.id}`}
                        onClick={() => onSeekSource(seg.start, clip.id)}
                        sx={{
                          p: 1,
                          borderRadius: 1.5,
                          border: 1,
                          borderColor: isCurrent ? "primary.main" : "transparent",
                          bgcolor: isCurrent ? "action.selected" : "transparent",
                          cursor: "pointer",
                          opacity: isDroppedRetake || !isKeptInEdl ? 0.55 : 1,
                          "&:hover": { bgcolor: "action.hover" },
                        }}
                      >
                        <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 0.25 }}>
                          <Typography variant="caption" color="primary" sx={{ fontFamily: "monospace" }}>
                            {formatTimecode(seg.start)}
                          </Typography>
                          {isDroppedRetake && (
                            <Chip size="small" label="Earlier Retake" color="warning" variant="outlined" />
                          )}
                          {!isKeptInEdl && !isDroppedRetake && (
                            <Chip size="small" label="Cut" variant="outlined" />
                          )}
                        </Stack>
                        <Typography variant="body2">{seg.text}</Typography>
                      </Box>
                    );
                  })}
                </Stack>
              )}
            </Box>
          );
        })}
      </Stack>
    );
  }

  const retakeSegmentIds = new Set<number>();
  for (const cluster of retakeClusters) {
    for (const id of cluster.droppedSegmentIds) {
      retakeSegmentIds.add(id);
    }
  }

  if (!transcript || transcript.segments.length === 0) {
    return (
      <Typography variant="caption" color="text.secondary" data-testid="transcript-panel">
        Transcript will appear after audio transcription finishes.
      </Typography>
    );
  }

  return (
    <Stack spacing={0.75} sx={{ maxHeight: 360, overflowY: "auto" }} data-testid="transcript-panel">
      {transcript.segments.map((seg) => {
        const isDroppedRetake = retakeSegmentIds.has(seg.id);
        const isKeptInEdl = !edl || isSourceRangeInEdl(edl, seg.start, seg.end);
        const isCurrent =
          typeof currentSourceTime === "number" &&
          currentSourceTime >= seg.start &&
          currentSourceTime <= seg.end;

        return (
          <Box
            key={seg.id}
            data-testid={`transcript-line-${seg.id}`}
            onClick={() => onSeekSource(seg.start)}
            sx={{
              p: 1,
              borderRadius: 1.5,
              border: 1,
              borderColor: isCurrent ? "primary.main" : "transparent",
              bgcolor: isCurrent ? "action.selected" : "transparent",
              cursor: "pointer",
              opacity: isDroppedRetake || !isKeptInEdl ? 0.55 : 1,
              "&:hover": { bgcolor: "action.hover" },
            }}
          >
            <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 0.25 }}>
              <Typography variant="caption" color="primary" sx={{ fontFamily: "monospace" }}>
                {formatTimecode(seg.start)}
              </Typography>
              {isDroppedRetake && (
                <Chip size="small" label="Earlier Retake" color="warning" variant="outlined" />
              )}
              {!isKeptInEdl && !isDroppedRetake && (
                <Chip size="small" label="Cut" variant="outlined" />
              )}
            </Stack>
            <Typography variant="body2">{seg.text}</Typography>
          </Box>
        );
      })}
    </Stack>
  );
};
