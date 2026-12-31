import React, { useMemo, useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import InputAdornment from "@mui/material/InputAdornment";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import SearchOutlinedIcon from "@mui/icons-material/SearchOutlined";
import { alpha } from "@mui/material/styles";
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
  speakerNames?: Record<string, string> | null;
  currentClipId?: string | null;
  currentSourceTime?: number | null;
  onSeekSource: (sourceTimeSeconds: number, clipId?: string | null) => void;
  onUpdateSpeakerNames?: (speakerNames: Record<string, string>) => Promise<void>;
  onCutSourceRange?: (start: number, end: number, clipId?: string | null) => void;
}

type TranscriptFilter = "all" | "kept" | "cut";

const SPEAKER_COLORS = [
  "#38bdf8",
  "#a855f7",
  "#22c55e",
  "#f59e0b",
  "#f43f5e",
  "#14b8a6",
  "#6366f1",
  "#ec4899",
];

export function resolveSpeakerLabel(
  speakerId: string,
  speakerNames?: Record<string, string> | null
): string {
  const trimmed = speakerId.trim();
  const custom = speakerNames?.[trimmed];
  if (custom && custom.trim()) {
    return custom.trim();
  }
  const match = /^SPEAKER_(\d+)$/i.exec(trimmed);
  if (match) {
    return `Speaker ${Number.parseInt(match[1], 10) + 1}`;
  }
  return trimmed;
}

function getSpeakerColor(speakerId: string, allSpeakers: string[]): string {
  const idx = allSpeakers.indexOf(speakerId);
  if (idx >= 0) {
    return SPEAKER_COLORS[idx % SPEAKER_COLORS.length];
  }
  let hash = 0;
  for (let i = 0; i < speakerId.length; i++) {
    hash = (hash * 31 + speakerId.charCodeAt(i)) >>> 0;
  }
  return SPEAKER_COLORS[hash % SPEAKER_COLORS.length];
}

export const TranscriptPanel: React.FC<TranscriptPanelProps> = ({
  edl,
  sourceClips,
  transcript,
  retakeClusters,
  speakerNames,
  currentClipId,
  currentSourceTime,
  onSeekSource,
  onUpdateSpeakerNames,
  onCutSourceRange,
}) => {
  const [query, setQuery] = useState("");
  const [filter, setFilter] = useState<TranscriptFilter>("all");
  const [selectedSpeaker, setSelectedSpeaker] = useState<string>("all");
  const [editingSpeakers, setEditingSpeakers] = useState(false);
  const [draftNames, setDraftNames] = useState<Record<string, string>>({});
  const [savingSpeakers, setSavingSpeakers] = useState(false);

  const defaultClipId = sourceClips?.[0]?.id ?? null;
  const clipGroups =
    sourceClips && sourceClips.length > 0
      ? [...sourceClips].sort((a, b) => a.clipIndex - b.clipIndex)
      : null;

  const hasMultiClipTranscripts = Boolean(
    clipGroups && clipGroups.some((c) => (c.transcript?.segments.length ?? 0) > 0)
  );

  const detectedSpeakers = useMemo(() => {
    const ordered: string[] = [];
    const add = (id?: string | null) => {
      if (id && id.trim() && !ordered.includes(id.trim())) {
        ordered.push(id.trim());
      }
    };
    if (hasMultiClipTranscripts && clipGroups) {
      for (const clip of clipGroups) {
        for (const sp of clip.transcript?.speakers ?? []) {
          add(sp);
        }
        for (const seg of clip.transcript?.segments ?? []) {
          add(seg.speaker);
        }
      }
    } else if (transcript) {
      for (const sp of transcript.speakers ?? []) {
        add(sp);
      }
      for (const seg of transcript.segments) {
        add(seg.speaker);
      }
    }
    return ordered;
  }, [hasMultiClipTranscripts, clipGroups, transcript]);

  const queryLower = query.trim().toLowerCase();
  const isFiltered = queryLower.length > 0 || filter !== "all" || selectedSpeaker !== "all";

  const matchesFilter = (text: string, isKeptInEdl: boolean, speaker?: string | null): boolean => {
    if (filter === "kept" && !isKeptInEdl) return false;
    if (filter === "cut" && isKeptInEdl) return false;
    if (selectedSpeaker !== "all" && speaker !== selectedSpeaker) return false;
    if (queryLower) {
      const label = speaker ? resolveSpeakerLabel(speaker, speakerNames).toLowerCase() : "";
      if (!text.toLowerCase().includes(queryLower) && !label.includes(queryLower)) {
        return false;
      }
    }
    return true;
  };

  const matchCount = useMemo(() => {
    if (hasMultiClipTranscripts && clipGroups) {
      let count = 0;
      for (const clip of clipGroups) {
        for (const seg of clip.transcript?.segments ?? []) {
          const isKeptInEdl =
            !edl || isSourceRangeInEdl(edl, seg.start, seg.end, clip.id, defaultClipId);
          if (matchesFilter(seg.text, isKeptInEdl, seg.speaker)) {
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
      if (matchesFilter(seg.text, isKeptInEdl, seg.speaker)) {
        count++;
      }
    }
    return count;
  }, [hasMultiClipTranscripts, clipGroups, transcript, edl, defaultClipId, queryLower, filter, selectedSpeaker, speakerNames]);

  const handleOpenRename = () => {
    const initial: Record<string, string> = {};
    for (const sp of detectedSpeakers) {
      initial[sp] = speakerNames?.[sp] ?? "";
    }
    setDraftNames(initial);
    setEditingSpeakers(true);
  };

  const handleSaveSpeakers = async () => {
    if (!onUpdateSpeakerNames) return;
    setSavingSpeakers(true);
    try {
      const cleaned: Record<string, string> = {};
      for (const [k, v] of Object.entries(draftNames)) {
        if (v.trim()) {
          cleaned[k] = v.trim();
        }
      }
      await onUpdateSpeakerNames(cleaned);
      setEditingSpeakers(false);
    } finally {
      setSavingSpeakers(false);
    }
  };

  const toolbar = (
    <Stack spacing={1} sx={{ mb: 1.5 }}>
      <Stack
        direction={{ xs: "column", sm: "row" }}
        spacing={1}
        alignItems={{ xs: "stretch", sm: "center" }}
        justifyContent="space-between"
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
          sx={{ minWidth: 180, flex: 1, maxWidth: { sm: 340 } }}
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

      {detectedSpeakers.length > 0 && (
        <Stack spacing={0.75}>
          <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap>
            <Chip
              size="small"
              label="All Speakers"
              clickable
              variant={selectedSpeaker === "all" ? "filled" : "outlined"}
              color={selectedSpeaker === "all" ? "primary" : "default"}
              onClick={() => setSelectedSpeaker("all")}
              data-testid="transcript-speaker-filter-all"
              sx={{ height: 22, fontSize: 11 }}
            />
            {detectedSpeakers.map((sp) => {
              const color = getSpeakerColor(sp, detectedSpeakers);
              const label = resolveSpeakerLabel(sp, speakerNames);
              const active = selectedSpeaker === sp;
              return (
                <Chip
                  key={sp}
                  size="small"
                  label={label}
                  clickable
                  onClick={() => setSelectedSpeaker(active ? "all" : sp)}
                  data-testid={`transcript-speaker-filter-${sp}`}
                  sx={{
                    height: 22,
                    fontSize: 11,
                    borderColor: color,
                    borderWidth: 1,
                    borderStyle: "solid",
                    bgcolor: active ? alpha(color, 0.28) : alpha(color, 0.08),
                    color: "text.primary",
                    fontWeight: active ? 700 : 500,
                  }}
                />
              );
            })}
            {onUpdateSpeakerNames && !editingSpeakers && (
              <Button
                size="small"
                variant="text"
                startIcon={<EditOutlinedIcon fontSize="inherit" />}
                onClick={handleOpenRename}
                data-testid="transcript-rename-speakers-btn"
                sx={{ minHeight: 22, px: 0.75, py: 0, fontSize: 11, textTransform: "none" }}
              >
                Rename
              </Button>
            )}
          </Stack>

          {editingSpeakers && (
            <Stack
              spacing={0.75}
              sx={{
                p: 1,
                borderRadius: 1.5,
                border: 1,
                borderColor: "divider",
                bgcolor: "action.hover",
              }}
              data-testid="transcript-speaker-rename-form"
            >
              {detectedSpeakers.map((sp) => {
                const color = getSpeakerColor(sp, detectedSpeakers);
                const fallbackLabel = resolveSpeakerLabel(sp, null);
                return (
                  <Stack key={sp} direction="row" spacing={0.75} alignItems="center">
                    <Box
                      sx={{
                        width: 10,
                        height: 10,
                        borderRadius: "50%",
                        bgcolor: color,
                        flexShrink: 0,
                      }}
                    />
                    <TextField
                      size="small"
                      fullWidth
                      label={fallbackLabel}
                      placeholder={fallbackLabel}
                      value={draftNames[sp] ?? ""}
                      disabled={savingSpeakers}
                      onChange={(e) =>
                        setDraftNames((prev) => ({ ...prev, [sp]: e.target.value }))
                      }
                      inputProps={{ maxLength: 80, "data-testid": `speaker-name-input-${sp}` }}
                    />
                  </Stack>
                );
              })}
              <Stack direction="row" spacing={0.75} justifyContent="flex-end">
                <Button
                  size="small"
                  variant="text"
                  disabled={savingSpeakers}
                  onClick={() => setEditingSpeakers(false)}
                >
                  Cancel
                </Button>
                <Button
                  size="small"
                  variant="contained"
                  disabled={savingSpeakers}
                  onClick={() => void handleSaveSpeakers()}
                  data-testid="speaker-names-save-btn"
                >
                  {savingSpeakers ? "Saving..." : "Save Names"}
                </Button>
              </Stack>
            </Stack>
          )}
        </Stack>
      )}
    </Stack>
  );

  const renderSpeakerChip = (speaker: string | null | undefined, testId: string) => {
    if (!speaker) return null;
    const color = getSpeakerColor(speaker, detectedSpeakers);
    const label = resolveSpeakerLabel(speaker, speakerNames);
    return (
      <Chip
        size="small"
        label={label}
        data-testid={testId}
        sx={{
          height: 18,
          fontSize: 10,
          fontWeight: 600,
          bgcolor: alpha(color, 0.16),
          border: `1px solid ${alpha(color, 0.55)}`,
          color: "text.primary",
        }}
      />
    );
  };

  if (hasMultiClipTranscripts && clipGroups) {
    return (
      <Box data-testid="transcript-panel">
        {toolbar}
        {matchCount === 0 && isFiltered ? (
          <Typography variant="caption" color="text.secondary">
            No transcript lines match the current filter.
          </Typography>
        ) : (
          <Stack spacing={2}>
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
                return matchesFilter(seg.text, isKeptInEdl, seg.speaker);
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
                            <Stack direction="row" spacing={0.75} alignItems="center" justifyContent="space-between" sx={{ mb: 0.25 }}>
                              <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                                <Typography variant="caption" color="primary" sx={{ fontFamily: "monospace" }}>
                                  {formatTimecode(seg.start)}
                                </Typography>
                                {renderSpeakerChip(seg.speaker, `transcript-segment-speaker-${clip.clipIndex}-${seg.id}`)}
                                {isDroppedRetake && (
                                  <Chip size="small" label="Earlier Retake" color="warning" variant="outlined" />
                                )}
                                {!isKeptInEdl && !isDroppedRetake && (
                                  <Chip size="small" label="Cut" variant="outlined" />
                                )}
                              </Stack>
                              {onCutSourceRange && isKeptInEdl && (
                                <Button
                                  size="small"
                                  color="inherit"
                                  aria-label={`Cut line ${clip.clipIndex}-${seg.id} from edit`}
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    onCutSourceRange(seg.start, seg.end, clip.id);
                                  }}
                                  data-testid={`transcript-cut-line-${clip.clipIndex}-${seg.id}`}
                                  sx={{ minWidth: 44, minHeight: 32, p: 0.5, color: "text.secondary", flexShrink: 0 }}
                                >
                                  <ContentCutOutlinedIcon fontSize="small" />
                                </Button>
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
    return matchesFilter(seg.text, isKeptInEdl, seg.speaker);
  });

  return (
    <Box data-testid="transcript-panel">
      {toolbar}
      {visibleSegments.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No transcript lines match the current filter.
        </Typography>
      ) : (
        <Stack spacing={0.75}>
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
                <Stack direction="row" spacing={0.75} alignItems="center" justifyContent="space-between" sx={{ mb: 0.25 }}>
                  <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Typography variant="caption" color="primary" sx={{ fontFamily: "monospace" }}>
                      {formatTimecode(seg.start)}
                    </Typography>
                    {renderSpeakerChip(seg.speaker, `transcript-segment-speaker-${seg.id}`)}
                    {isDroppedRetake && (
                      <Chip size="small" label="Earlier Retake" color="warning" variant="outlined" />
                    )}
                    {!isKeptInEdl && !isDroppedRetake && (
                      <Chip size="small" label="Cut" variant="outlined" />
                    )}
                  </Stack>
                  {onCutSourceRange && isKeptInEdl && (
                    <Button
                      size="small"
                      color="inherit"
                      aria-label={`Cut line ${seg.id} from edit`}
                      onClick={(e) => {
                        e.stopPropagation();
                        onCutSourceRange(seg.start, seg.end);
                      }}
                      data-testid={`transcript-cut-line-${seg.id}`}
                      sx={{ minWidth: 44, minHeight: 32, p: 0.5, color: "text.secondary", flexShrink: 0 }}
                    >
                      <ContentCutOutlinedIcon fontSize="small" />
                    </Button>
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
