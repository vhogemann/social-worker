import React, { useEffect, useMemo, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Checkbox from "@mui/material/Checkbox";
import Chip from "@mui/material/Chip";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import FormControl from "@mui/material/FormControl";
import FormControlLabel from "@mui/material/FormControlLabel";
import InputLabel from "@mui/material/InputLabel";
import MenuItem from "@mui/material/MenuItem";
import Select from "@mui/material/Select";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";
import type {
  CreateVideoVersionRequest,
  VideoAspectRatio,
  VideoEdl,
  VideoFramingMode,
  VideoVersionKind,
  VideoVersionSummaryDto,
} from "../../api/videos";
import { formatTimecode, getEditedDuration } from "./edlTimelineMath";

export type CreateVersionSourceMode = "full" | "range" | "segments";

export interface CreateVersionDialogProps {
  open: boolean;
  versions: VideoVersionSummaryDto[];
  defaultSourceVersion?: VideoVersionSummaryDto | null;
  sourceEdl: VideoEdl | null;
  playheadSeconds: number;
  creating?: boolean;
  onClose: () => void;
  onCreate: (request: CreateVideoVersionRequest) => Promise<void>;
}

const TARGET_PRESETS = [
  { label: "30s", seconds: 30 },
  { label: "45s", seconds: 45 },
  { label: "60s", seconds: 60 },
  { label: "90s", seconds: 90 },
  { label: "3m", seconds: 180 },
  { label: "10m", seconds: 600 },
];

export const CreateVersionDialog: React.FC<CreateVersionDialogProps> = ({
  open,
  versions,
  defaultSourceVersion,
  sourceEdl,
  playheadSeconds,
  creating = false,
  onClose,
  onCreate,
}) => {
  const muiTheme = useTheme();
  const isSmallScreen = useMediaQuery(muiTheme.breakpoints.down("sm"));
  const [title, setTitle] = useState("");
  const [kind, setKind] = useState<VideoVersionKind>("Short");
  const [sourceVersionId, setSourceVersionId] = useState<string>("");
  const [aspectRatio, setAspectRatio] = useState<VideoAspectRatio>("Portrait9x16");
  const [framingMode, setFramingMode] = useState<VideoFramingMode>("Crop");
  const [targetDurationSeconds, setTargetDurationSeconds] = useState<number>(45);
  const [goalPrompt, setGoalPrompt] = useState("");
  const [sourceMode, setSourceMode] = useState<CreateVersionSourceMode>("full");
  const [rangeStart, setRangeStart] = useState<number>(0);
  const [rangeEnd, setRangeEnd] = useState<number>(45);
  const [selectedSegmentIds, setSelectedSegmentIds] = useState<string[]>([]);
  const [includeOverlays, setIncludeOverlays] = useState(true);
  const [includeTextOverlays, setIncludeTextOverlays] = useState(true);
  const [enableWordHighlightCaptions, setEnableWordHighlightCaptions] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const editedDuration = useMemo(() => getEditedDuration(sourceEdl), [sourceEdl]);

  useEffect(() => {
    if (!open) return;
    const baseSource = defaultSourceVersion ?? versions.find((v) => v.isPrimary) ?? versions[0];
    const nextShortNum = versions.filter((v) => !v.isPrimary).length + 1;
    setTitle(`Short #${nextShortNum}`);
    setKind("Short");
    setSourceVersionId(baseSource?.id ?? "");
    setAspectRatio("Portrait9x16");
    setFramingMode(baseSource?.framingMode ?? "Crop");
    setTargetDurationSeconds(45);
    setGoalPrompt("");
    setSourceMode("full");

    const maxDur = Math.max(1, getEditedDuration(sourceEdl));
    const startDefault = Math.max(0, Math.round((playheadSeconds - 5) * 10) / 10);
    const endDefault = Math.min(maxDur, Math.round((startDefault + 45) * 10) / 10);
    setRangeStart(startDefault);
    setRangeEnd(endDefault > startDefault + 0.5 ? endDefault : maxDur);
    setSelectedSegmentIds((sourceEdl?.segments ?? []).map((s) => s.id));
    setIncludeOverlays(true);
    setIncludeTextOverlays(true);
    setEnableWordHighlightCaptions(true);
    setError(null);
  }, [open, defaultSourceVersion, versions, sourceEdl, playheadSeconds]);

  const handleKindChange = (nextKind: VideoVersionKind) => {
    setKind(nextKind);
    if (nextKind === "Short") {
      setAspectRatio("Portrait9x16");
      setTargetDurationSeconds(45);
      setEnableWordHighlightCaptions(true);
    } else if (nextKind === "Cutdown") {
      const src = versions.find((v) => v.id === sourceVersionId);
      setAspectRatio(src?.aspectRatio === "Portrait9x16" ? "Portrait9x16" : "Landscape16x9");
      setTargetDurationSeconds(180);
    }
  };

  const selectedSegmentsDuration = useMemo(() => {
    const segs = sourceEdl?.segments ?? [];
    const wanted = new Set(selectedSegmentIds);
    return segs
      .filter((s) => wanted.has(s.id))
      .reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0);
  }, [sourceEdl, selectedSegmentIds]);

  const handleToggleSegment = (segId: string) => {
    setSelectedSegmentIds((prev) =>
      prev.includes(segId) ? prev.filter((id) => id !== segId) : [...prev, segId]
    );
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!title.trim()) {
      setError("Version title is required.");
      return;
    }

    if (sourceMode === "range" && rangeEnd <= rangeStart + 0.2) {
      setError("Time range end must be greater than start.");
      return;
    }

    if (sourceMode === "segments" && selectedSegmentIds.length === 0) {
      setError("Select at least one segment.");
      return;
    }

    setError(null);
    const req: CreateVideoVersionRequest = {
      title: title.trim(),
      kind,
      sourceVersionId: sourceVersionId || null,
      aspectRatio,
      framingMode,
      targetDurationSeconds: Math.max(5, Math.min(14400, Math.round(targetDurationSeconds || 45))),
      goalPrompt: goalPrompt.trim() || null,
      includeOverlays,
      includeTextOverlays,
      enableWordHighlightCaptions,
      ...(sourceMode === "range"
        ? {
            sourceTimelineStart: Math.max(0, rangeStart),
            sourceTimelineEnd: rangeEnd,
          }
        : {}),
      ...(sourceMode === "segments"
        ? {
            segmentIds: selectedSegmentIds,
          }
        : {}),
    };

    try {
      await onCreate(req);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to create version.");
    }
  };

  const sourceSegments = sourceEdl?.segments ?? [];

  return (
    <Dialog
      open={open}
      onClose={creating ? undefined : onClose}
      maxWidth="sm"
      fullWidth
      fullScreen={isSmallScreen}
      data-testid="create-version-dialog"
    >
      <form onSubmit={handleSubmit}>
        <DialogTitle>New Render Version</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 0.5 }}>
            {error && <Alert severity="error">{error}</Alert>}

            <TextField
              size="small"
              label="Version Title"
              value={title}
              disabled={creating}
              onChange={(e) => setTitle(e.target.value)}
              inputProps={{ "data-testid": "create-version-title-input" }}
              fullWidth
            />

            <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Version Kind
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  disabled={creating}
                  value={kind}
                  onChange={(_, val: VideoVersionKind | null) => {
                    if (val) handleKindChange(val);
                  }}
                >
                  <ToggleButton value="Short" data-testid="create-version-kind-short">
                    Short
                  </ToggleButton>
                  <ToggleButton value="Cutdown" data-testid="create-version-kind-cutdown">
                    Cutdown
                  </ToggleButton>
                  <ToggleButton value="Custom" data-testid="create-version-kind-custom">
                    Custom
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>

              <FormControl size="small" sx={{ minWidth: 180 }}>
                <InputLabel id="create-version-source-label">Fork From</InputLabel>
                <Select
                  labelId="create-version-source-label"
                  label="Fork From"
                  value={sourceVersionId}
                  disabled={creating}
                  onChange={(e) => setSourceVersionId(e.target.value)}
                  data-testid="create-version-source-select"
                >
                  {versions.map((v) => (
                    <MenuItem key={v.id} value={v.id}>
                      {v.title} ({v.aspectRatio === "Portrait9x16" ? "9:16" : "16:9"})
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            </Stack>

            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Aspect Ratio
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  disabled={creating}
                  value={aspectRatio}
                  onChange={(_, val: VideoAspectRatio | null) => {
                    if (val) setAspectRatio(val);
                  }}
                >
                  <ToggleButton value="Portrait9x16" data-testid="create-version-aspect-9x16">
                    9:16 Vertical
                  </ToggleButton>
                  <ToggleButton value="Landscape16x9" data-testid="create-version-aspect-16x9">
                    16:9 Landscape
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>

              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Framing
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  disabled={creating}
                  value={framingMode}
                  onChange={(_, val: VideoFramingMode | null) => {
                    if (val) setFramingMode(val);
                  }}
                >
                  <ToggleButton value="Crop" data-testid="create-version-framing-crop">
                    Crop
                  </ToggleButton>
                  <ToggleButton value="BlurPad" data-testid="create-version-framing-blurpad">
                    Blur Pad
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>
            </Stack>

            <Box>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                <TextField
                  size="small"
                  type="number"
                  label="Target Duration (s)"
                  value={targetDurationSeconds}
                  disabled={creating}
                  inputProps={{ min: 5, max: 14400, step: 5, "data-testid": "create-version-duration-input" }}
                  onChange={(e) => setTargetDurationSeconds(Number.parseInt(e.target.value, 10) || 45)}
                  sx={{ width: 165 }}
                />
                {TARGET_PRESETS.map((p) => (
                  <Chip
                    key={p.seconds}
                    size="small"
                    label={p.label}
                    variant={targetDurationSeconds === p.seconds ? "filled" : "outlined"}
                    color={targetDurationSeconds === p.seconds ? "primary" : "default"}
                    clickable
                    disabled={creating}
                    onClick={() => setTargetDurationSeconds(p.seconds)}
                  />
                ))}
              </Stack>
            </Box>

            <Box>
              <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                Source Footage Selection
              </Typography>
              <ToggleButtonGroup
                size="small"
                exclusive
                fullWidth
                disabled={creating || !sourceEdl}
                value={sourceMode}
                onChange={(_, val: CreateVersionSourceMode | null) => {
                  if (val) setSourceMode(val);
                }}
              >
                <ToggleButton value="full" data-testid="create-version-mode-full">
                  Full Edit ({formatTimecode(editedDuration)})
                </ToggleButton>
                <ToggleButton value="range" data-testid="create-version-mode-range">
                  Time Range
                </ToggleButton>
                <ToggleButton value="segments" data-testid="create-version-mode-segments">
                  Select Segments ({sourceSegments.length})
                </ToggleButton>
              </ToggleButtonGroup>

              {sourceMode === "range" && (
                <Stack direction="row" spacing={1.5} sx={{ mt: 1.5 }} alignItems="center">
                  <TextField
                    size="small"
                    type="number"
                    label="Start (s)"
                    value={rangeStart}
                    disabled={creating}
                    inputProps={{ min: 0, max: editedDuration, step: 0.5, "data-testid": "create-version-range-start" }}
                    onChange={(e) => setRangeStart(Number.parseFloat(e.target.value) || 0)}
                    sx={{ width: 135 }}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="End (s)"
                    value={rangeEnd}
                    disabled={creating}
                    inputProps={{ min: 0.5, max: editedDuration, step: 0.5, "data-testid": "create-version-range-end" }}
                    onChange={(e) => setRangeEnd(Number.parseFloat(e.target.value) || 0)}
                    sx={{ width: 135 }}
                  />
                  <Typography variant="caption" color="text.secondary">
                    Slice: {formatTimecode(Math.max(0, rangeEnd - rangeStart))}
                  </Typography>
                </Stack>
              )}

              {sourceMode === "segments" && (
                <Box
                  sx={{
                    mt: 1.25,
                    maxHeight: 180,
                    overflowY: "auto",
                    border: 1,
                    borderColor: "divider",
                    borderRadius: 1.5,
                    p: 1,
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                    Selected: {selectedSegmentIds.length}/{sourceSegments.length} segments ({formatTimecode(selectedSegmentsDuration)})
                  </Typography>
                  <Stack spacing={0.25}>
                    {sourceSegments.map((seg) => {
                      const dur = Math.max(0, seg.sourceEnd - seg.sourceStart);
                      return (
                        <FormControlLabel
                          key={seg.id}
                          control={
                            <Checkbox
                              size="small"
                              checked={selectedSegmentIds.includes(seg.id)}
                              disabled={creating}
                              onChange={() => handleToggleSegment(seg.id)}
                            />
                          }
                          label={
                            <Typography variant="caption">
                              {seg.label || seg.id} · {formatTimecode(dur)}
                            </Typography>
                          }
                        />
                      );
                    })}
                  </Stack>
                </Box>
              )}
            </Box>

            <TextField
              size="small"
              label="Goal / Angle for this Version (optional)"
              value={goalPrompt}
              disabled={creating}
              onChange={(e) => setGoalPrompt(e.target.value)}
              placeholder="e.g. Fast-paced vertical hook highlighting the benchmark result"
              inputProps={{ "data-testid": "create-version-goal-input" }}
              fullWidth
            />

            <Stack spacing={0.25}>
              <FormControlLabel
                control={
                  <Switch
                    size="small"
                    checked={includeOverlays}
                    disabled={creating}
                    onChange={(e) => setIncludeOverlays(e.target.checked)}
                  />
                }
                label={
                  <Typography variant="caption">
                    Copy matching visual overlays (auto-adapts PiP cards to Split Top on 9:16)
                  </Typography>
                }
              />
              <FormControlLabel
                control={
                  <Switch
                    size="small"
                    checked={includeTextOverlays}
                    disabled={creating}
                    onChange={(e) => setIncludeTextOverlays(e.target.checked)}
                  />
                }
                label={<Typography variant="caption">Copy matching text overlays</Typography>}
              />
              <FormControlLabel
                control={
                  <Switch
                    size="small"
                    checked={enableWordHighlightCaptions}
                    disabled={creating}
                    onChange={(e) => setEnableWordHighlightCaptions(e.target.checked)}
                    inputProps={
                      {
                        "data-testid": "create-version-captions-switch",
                      } as React.InputHTMLAttributes<HTMLInputElement>
                    }
                  />
                }
                label={<Typography variant="caption">Enable word-highlight captions</Typography>}
              />
            </Stack>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ pb: "max(12px, env(safe-area-inset-bottom, 0px))", px: 2 }}>
          <Button onClick={onClose} disabled={creating}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={creating}
            data-testid="create-version-submit-btn"
          >
            {creating ? "Creating..." : "Create Version"}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
};
