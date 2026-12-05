import React, { useMemo, useState } from "react";
import Box from "@mui/material/Box";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import InputAdornment from "@mui/material/InputAdornment";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import SearchOutlinedIcon from "@mui/icons-material/SearchOutlined";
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

type TranscriptFilter = "all" | "kept" | "cut";

export const TranscriptPanel: React.FC<TranscriptPanelProps> = ({
  edl,
  sourceClips,
  transcript,
  retakeClusters,
  currentClipId,
  currentSourceTime,
  onSeekSource,
}) => {
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<TranscriptFilter>("all");

  const defaultClipId = sourceClips?.[0]?.id ?? null;
  const clipGroups =
    sourceClips && sourceClips.length > 0
      ? [...sourceClips].sort((a, b) => a.clipIndex - b.clipIndex)
      : null;

  const queryLower = query.trim().toLowerCase();
  const isFiltered = queryLower.length > 0 || filter !== "all";

  const matchesFilter = (text: string, isKeptInEdl: boolean): boolean => {
    if (filter === "kept" && !isKeptInEdl) return false;
    if (filter === "cut" && isKeptInEdl) return false;
    if (queryLower && !text.toLowerCase().includes(queryLower)) return false;
    return true;
  };

  const hasMultiClipTranscripts = Boolean(
    clipGroups && clipGroups.some((c) => (c.transcript?.segments.length ?? 0) > 0)
  );

  const matchCount = useMemo(() => {
    if (hasMultiClipTranscripts && clipGroups) {
      let count = 0;
      for (const clip of clipGroups) {
        for (const seg of clip.transcript?.segments ?? []) {
          const isKeptInEdl =
            !edl || isSourceRangeInEdl(edl, seg.start, seg.end, clip.id, defaultClipId);
          if (matchesFilter(seg.text, isKeptInEdl)) {
            count++;
          }
        }
      }
      return count;
    }

    if (!transcript?.segments.length) return 0;
    let count = 0;
    for (const seg of transcript.segments) {
      const isKeptInEdl = !edl || isSourceRangeInEdl(edl, seg.start, seg.end);
      if (matchesFilter(seg.text, isKeptInEdl)) {
        count++;
      }
    }
    return count;
  }, [hasMultiClipTranscripts, clipGroups, transcript, edl, defaultClipId, queryLower, filter]);

  const toolbar = (
    <Stack
      direction={{ xs: "column", sm: "row" }}
      spacing={1}
      alignItems={{ xs: "stretch", sm: "center" }}
      justifyContent="space-between"
      sx={{ mb: 1.5 }}
    >
      <TextField
        size="small"
        placeholder="Search transcript..."
        value={query}
        onChange={(e) => setQuery(e.target.value)}
        InputProps={{
          startAdornment: (
            <InputAdornment position="start">
              <SearchOutlinedIcon fontSize="small" />
            </InputAdornment>
          ),
        }}
        inputProps={{ "data-testid": "transcript-search-input" }}
        sx={{ minWidth: 220, flex: 1, maxWidth: { sm: 340 } }}
      />

      <Stack direction="row" spacing={1} alignItems="center">
        {isFiltered && (
          <Chip size="small" label={`${matchCount} matches`} variant="outlined" />
        )}
        <ToggleButtonGroup
          size="small"
          exclusive
          value={filter}
          onChange={(_, val: TranscriptFilter | null) => {
            if (val) setFilter(val);
          }}
        >
          <ToggleButton value="all" data-testid="transcript-filter-all">
            All
          </ToggleButton>
          <ToggleButton value="kept" data-testid="transcript-filter-kept">
            Kept Only
          </ToggleButton>
          <ToggleButton value="cut" data-testid="transcript-filter-cut">
            Cut Only
          </ToggleButton>
        </ToggleButtonGroup>
      </Stack>
    </Stack>
  );

  if (hasMultiClipTranscripts && clipGroups) {
    return (
      <Box data-testid="transcript-panel">
        {toolbar}
        {matchCount === 0 && isFiltered ? (
          <Typography variant="caption" color="text.secondary">
            No transcript lines match the current filter.
          </Typography>
        ) : (
          <Stack spacing={2} sx={{ maxHeight: 400, overflowY: "auto" }}>
            {clipGroups.map((clip, groupIdx) => {
              const clipTranscript = clip.transcript;
              const clipRetakes = new Set<number>();
              for (const cluster of clip.retakeClusters ?? []) {
                for (const id of cluster.droppedSegmentIds) {
                  clipRetakes.add(id);
                }
              }

              const visibleSegments = (clipTranscript?.segments ?? []).filter((seg) => {
                const isKeptInEdl =
                  !edl ||
                  isSourceRangeInEdl(edl, seg.start, seg.end, clip.id, defaultClipId);
                return matchesFilter(seg.text, isKeptInEdl);
              });

              if (isFiltered && visibleSegments.length === 0) {
                return null;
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
                      {visibleSegments.map((seg) => {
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
        )}
      </Box>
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

  const visibleSegments = transcript.segments.filter((seg) => {
    const isKeptInEdl = !edl || isSourceRangeInEdl(edl, seg.start, seg.end);
    return matchesFilter(seg.text, isKeptInEdl);
  });

  return (
    <Box data-testid="transcript-panel">
      {toolbar}
      {visibleSegments.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No transcript lines match the current filter.
        </Typography>
      ) : (
        <Stack spacing={0.75} sx={{ maxHeight: 360, overflowY: "auto" }}>
          {visibleSegments.map((seg) => {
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
      )}
    </Box>
  );
};
