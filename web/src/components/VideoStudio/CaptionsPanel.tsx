import React, { useMemo } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import FormControlLabel from "@mui/material/FormControlLabel";
import IconButton from "@mui/material/IconButton";
import Slider from "@mui/material/Slider";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import ClosedCaptionOutlinedIcon from "@mui/icons-material/ClosedCaptionOutlined";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import RestartAltIcon from "@mui/icons-material/RestartAlt";
import VisibilityOffOutlinedIcon from "@mui/icons-material/VisibilityOffOutlined";
import VisibilityOutlinedIcon from "@mui/icons-material/VisibilityOutlined";
import type {
  CaptionPosition,
  CaptionStyle,
  TranscriptDocumentDto,
  VideoEdl,
  VideoSourceClipDto,
} from "../../api/videos";
import { buildCaptionCues, DEFAULT_CAPTION_SETTINGS } from "./captionTimelineMath";
import {
  formatTimecode,
  setCaptionCueOverrideInEdl,
  updateCaptionsInEdl,
} from "./edlTimelineMath";

export interface CaptionsPanelProps {
  edl?: VideoEdl | null;
  sourceClips?: VideoSourceClipDto[] | null;
  transcript?: TranscriptDocumentDto | null;
  signedSubtitlesUrl?: string | null;
  saving?: boolean;
  onChangeEdl: (nextEdl: VideoEdl) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
}

export const CaptionsPanel: React.FC<CaptionsPanelProps> = ({
  edl,
  sourceClips,
  transcript,
  signedSubtitlesUrl,
  saving = false,
  onChangeEdl,
  onSeekTimeline,
}) => {
  const settings = edl?.captions ?? DEFAULT_CAPTION_SETTINGS;
  const cues = useMemo(
    () => buildCaptionCues(edl, sourceClips, transcript),
    [edl, sourceClips, transcript]
  );

  if (!edl) {
    return (
      <Typography variant="caption" color="text.secondary">
        Captions will become available once a rough cut EDL is generated.
      </Typography>
    );
  }

  return (
    <Stack spacing={2} data-testid="captions-panel">
      <Stack
        direction={{ xs: "column", sm: "row" }}
        justifyContent="space-between"
        alignItems={{ xs: "flex-start", sm: "center" }}
        spacing={1.5}
      >
        <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap">
          <FormControlLabel
            control={
              <Switch
                checked={settings.enabled}
                disabled={saving}
                onChange={(e) =>
                  onChangeEdl(updateCaptionsInEdl(edl, { enabled: e.target.checked }))
                }
                inputProps={{ "data-testid": "captions-enabled-switch" } as React.InputHTMLAttributes<HTMLInputElement>}
              />
            }
            label={
              <Stack direction="row" spacing={0.75} alignItems="center">
                <ClosedCaptionOutlinedIcon fontSize="small" />
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                  Burn-in Auto Captions
                </Typography>
              </Stack>
            }
          />
          <Chip size="small" label={`${cues.filter((c) => !c.isHidden).length} cues`} variant="outlined" />
        </Stack>

        {signedSubtitlesUrl && (
          <Button
            size="small"
            variant="outlined"
            startIcon={<DownloadOutlinedIcon />}
            component="a"
            href={signedSubtitlesUrl}
            download="subtitles.srt"
            data-testid="download-srt-btn"
          >
            Download .srt
          </Button>
        )}
      </Stack>

      <Stack direction={{ xs: "column", md: "row" }} spacing={2} flexWrap="wrap" alignItems={{ xs: "stretch", md: "center" }}>
        <Box>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
            Caption Style
          </Typography>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={settings.style}
            disabled={saving}
            onChange={(_, val: CaptionStyle | null) => {
              if (val) onChangeEdl(updateCaptionsInEdl(edl, { style: val }));
            }}
          >
            <ToggleButton value="word_highlight" data-testid="caption-style-word_highlight">
              Word Highlight
            </ToggleButton>
            <ToggleButton value="bold_outline" data-testid="caption-style-bold_outline">
              Bold Outline
            </ToggleButton>
            <ToggleButton value="clean_bar" data-testid="caption-style-clean_bar">
              Clean Bar
            </ToggleButton>
          </ToggleButtonGroup>
        </Box>

        <Box>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
            Position
          </Typography>
          <ToggleButtonGroup
            size="small"
            exclusive
            value={settings.position}
            disabled={saving}
            onChange={(_, val: CaptionPosition | null) => {
              if (val) onChangeEdl(updateCaptionsInEdl(edl, { position: val }));
            }}
          >
            <ToggleButton value="bottom" data-testid="caption-pos-bottom">Bottom</ToggleButton>
            <ToggleButton value="center" data-testid="caption-pos-center">Center</ToggleButton>
            <ToggleButton value="top" data-testid="caption-pos-top">Top</ToggleButton>
          </ToggleButtonGroup>
        </Box>

        <TextField
          size="small"
          type="number"
          label="Words / Cue"
          value={settings.maxWordsPerCue}
          disabled={saving}
          inputProps={{ min: 1, max: 10, step: 1, "data-testid": "caption-max-words-input" }}
          onChange={(e) => {
            const val = Number.parseInt(e.target.value, 10);
            if (Number.isFinite(val)) {
              onChangeEdl(updateCaptionsInEdl(edl, { maxWordsPerCue: Math.max(1, Math.min(10, val)) }));
            }
          }}
          sx={{ width: 110 }}
        />

        <Box sx={{ width: 150, px: 1 }}>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>
            Scale ({settings.fontScale.toFixed(1)}x)
          </Typography>
          <Slider
            size="small"
            min={0.7}
            max={1.8}
            step={0.1}
            value={settings.fontScale}
            disabled={saving}
            onChange={(_, val) => {
              if (typeof val === "number") {
                onChangeEdl(updateCaptionsInEdl(edl, { fontScale: val }));
              }
            }}
          />
        </Box>

        <FormControlLabel
          control={
            <Switch
              size="small"
              checked={settings.uppercase}
              disabled={saving}
              onChange={(e) =>
                onChangeEdl(updateCaptionsInEdl(edl, { uppercase: e.target.checked }))
              }
            />
          }
          label={<Typography variant="caption">ALL CAPS</Typography>}
        />

        <Stack direction="row" spacing={1} alignItems="center">
          <TextField
            size="small"
            type="color"
            label="Text"
            value={settings.primaryColor}
            disabled={saving}
            onChange={(e) =>
              onChangeEdl(updateCaptionsInEdl(edl, { primaryColor: e.target.value }))
            }
            sx={{ width: 76 }}
          />
          {settings.style === "word_highlight" && (
            <TextField
              size="small"
              type="color"
              label="Highlight"
              value={settings.highlightColor}
              disabled={saving}
              onChange={(e) =>
                onChangeEdl(updateCaptionsInEdl(edl, { highlightColor: e.target.value }))
              }
              sx={{ width: 84 }}
            />
          )}
        </Stack>
      </Stack>

      <Box>
        <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1 }}>
          Projected Timeline Cues (click timecode to jump, edit text inline to fix misheard words before rendering or .srt export)
        </Typography>

        {cues.length === 0 ? (
          <Typography variant="caption" color="text.secondary">
            No spoken caption cues found in active EDL segments yet.
          </Typography>
        ) : (
          <Stack spacing={0.75} sx={{ maxHeight: 320, overflowY: "auto" }} data-testid="captions-cue-list">
            {cues.map((cue) => (
              <Stack
                key={cue.index}
                direction={{ xs: "column", sm: "row" }}
                spacing={1}
                alignItems={{ xs: "stretch", sm: "center" }}
                sx={{
                  p: 1,
                  borderRadius: 1.5,
                  border: 1,
                  borderColor: "divider",
                  opacity: cue.isHidden ? 0.5 : 1,
                }}
              >
                <Button
                  size="small"
                  variant="text"
                  onClick={() => onSeekTimeline(cue.start)}
                  sx={{ fontFamily: "monospace", minWidth: 112, justifyContent: "flex-start" }}
                >
                  #{cue.index + 1} · {formatTimecode(cue.start)}
                </Button>

                <TextField
                  size="small"
                  fullWidth
                  value={cue.text}
                  disabled={saving}
                  onChange={(e) => {
                    onChangeEdl(
                      setCaptionCueOverrideInEdl(edl, cue.index, {
                        text: e.target.value,
                        hidden: cue.isHidden,
                      })
                    );
                  }}
                  inputProps={{ "data-testid": `caption-cue-input-${cue.index}` }}
                />

                <Stack direction="row" spacing={0.5} alignItems="center">
                  {cue.isOverridden && (
                    <IconButton
                      size="small"
                      aria-label={`Reset cue ${cue.index + 1}`}
                      title="Revert to transcript text"
                      disabled={saving}
                      onClick={() =>
                        onChangeEdl(
                          setCaptionCueOverrideInEdl(
                            edl,
                            cue.index,
                            cue.isHidden ? { hidden: true } : null
                          )
                        )
                      }
                      data-testid={`caption-cue-reset-${cue.index}`}
                    >
                      <RestartAltIcon fontSize="small" />
                    </IconButton>
                  )}

                  <IconButton
                    size="small"
                    aria-label={cue.isHidden ? `Show cue ${cue.index + 1}` : `Hide cue ${cue.index + 1}`}
                    title={cue.isHidden ? "Show caption cue" : "Hide caption cue"}
                    disabled={saving}
                    onClick={() =>
                      onChangeEdl(
                        setCaptionCueOverrideInEdl(edl, cue.index, {
                          text: cue.isOverridden ? cue.text : null,
                          hidden: !cue.isHidden,
                        })
                      )
                    }
                    data-testid={`caption-cue-hide-${cue.index}`}
                  >
                    {cue.isHidden ? <VisibilityOutlinedIcon fontSize="small" /> : <VisibilityOffOutlinedIcon fontSize="small" />}
                  </IconButton>
                </Stack>
              </Stack>
            ))}
          </Stack>
        )}
      </Box>
    </Stack>
  );
};
