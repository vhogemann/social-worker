import React, { useEffect, useMemo, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Checkbox from "@mui/material/Checkbox";
import CircularProgress from "@mui/material/CircularProgress";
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
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";
import {
  createVideoMotionGraphicAsset,
  listMotionPresets,
  type MotionPresetDto,
  type OverlayLayout,
  type VideoVisualAssetDto,
} from "../../api/videos";

export interface AddMotionGraphicDialogProps {
  open: boolean;
  projectId: string;
  versionId?: string | null;
  hasEdl: boolean;
  onClose: () => void;
  onCreated: (
    asset: VideoVisualAssetDto,
    opts: { placeOnTimeline: boolean; layout: OverlayLayout }
  ) => void;
}

export const AddMotionGraphicDialog: React.FC<AddMotionGraphicDialogProps> = ({
  open,
  projectId,
  versionId,
  hasEdl,
  onClose,
  onCreated,
}) => {
  const muiTheme = useTheme();
  const isSmallScreen = useMediaQuery(muiTheme.breakpoints.down("sm"));
  const [presets, setPresets] = useState<MotionPresetDto[]>([]);
  const [loadingPresets, setLoadingPresets] = useState(false);
  const [selectedPresetId, setSelectedPresetId] = useState<string>("");
  const [fieldValues, setFieldValues] = useState<Record<string, string>>({});
  const [title, setTitle] = useState("");
  const [durationSeconds, setDurationSeconds] = useState(4.5);
  const [theme, setTheme] = useState<"dark" | "light">("dark");
  const [accentColor, setAccentColor] = useState("#38bdf8");
  const [placeOnTimeline, setPlaceOnTimeline] = useState(true);
  const [layout, setLayout] = useState<OverlayLayout>("fullscreen_transparent");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    setError(null);
    setPlaceOnTimeline(hasEdl);
    setLoadingPresets(true);
    listMotionPresets()
      .then((items) => {
        setPresets(items);
        if (items.length > 0 && !items.some((p) => p.id === selectedPresetId)) {
          setSelectedPresetId(items[0].id);
          setDurationSeconds(items[0].defaultDurationSeconds);
          setLayout(items[0].recommendedLayout || "fullscreen_transparent");
        }
      })
      .catch((err: unknown) => {
        setError(err instanceof Error ? err.message : "Failed loading motion presets.");
      })
      .finally(() => setLoadingPresets(false));
  }, [open, hasEdl]);

  const activePreset = useMemo(
    () => presets.find((p) => p.id === selectedPresetId) ?? null,
    [presets, selectedPresetId]
  );

  const handleSelectPreset = (presetId: string) => {
    setSelectedPresetId(presetId);
    setFieldValues({});
    const next = presets.find((p) => p.id === presetId);
    if (next) {
      setDurationSeconds(next.defaultDurationSeconds);
      setLayout(next.recommendedLayout || "fullscreen_transparent");
    }
    setError(null);
  };

  const buildPropsPayload = (): Record<string, unknown> => {
    if (!activePreset) return {};
    const payload: Record<string, unknown> = {};
    for (const field of activePreset.fields) {
      const raw = (fieldValues[field.name] ?? "").trim();
      if (!raw) {
        if (field.required) {
          throw new Error(`${field.label} is required.`);
        }
        continue;
      }

      if (field.type === "number") {
        const parsed = Number.parseFloat(raw);
        if (!Number.isFinite(parsed)) {
          throw new Error(`${field.label} must be a valid number.`);
        }
        payload[field.name] = parsed;
      } else if (field.type === "string_array") {
        const lines = raw
          .split("\n")
          .map((l) => l.trim())
          .filter(Boolean);
        if (lines.length > 0) {
          payload[field.name] = lines;
        }
      } else if (field.type === "bar_items") {
        const items = raw
          .split("\n")
          .map((l) => l.trim())
          .filter(Boolean)
          .map((line) => {
            const sep = line.includes(":") ? ":" : ",";
            const idx = line.lastIndexOf(sep);
            if (idx <= 0) {
              throw new Error(`Invalid bar item "${line}". Use "Label: value" per line.`);
            }
            const label = line.slice(0, idx).trim();
            const val = Number.parseFloat(line.slice(idx + 1).trim());
            if (!label || !Number.isFinite(val) || val < 0) {
              throw new Error(`Invalid bar item "${line}". Use "Label: value" with non-negative number.`);
            }
            return { label, value: val };
          });
        if (items.length < 2) {
          throw new Error("Provide at least 2 bar items (one per line, e.g. 'FFmpeg: 120').");
        }
        payload[field.name] = items;
      } else {
        payload[field.name] = raw;
      }
    }
    return payload;
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!activePreset) return;
    setError(null);
    let props: Record<string, unknown>;
    try {
      props = buildPropsPayload();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Invalid preset fields.");
      return;
    }

    setSubmitting(true);
    try {
      const asset = await createVideoMotionGraphicAsset(projectId, {
        presetId: activePreset.id,
        props,
        title: title.trim() || `${activePreset.name}`,
        durationSeconds: Math.max(1.0, Math.min(15.0, durationSeconds)),
        theme,
        accentColor: /^#[0-9a-fA-F]{6}$/.test(accentColor.trim()) ? accentColor.trim() : null,
        versionId: versionId ?? null,
      });
      onCreated(asset, { placeOnTimeline: placeOnTimeline && hasEdl, layout });
      onClose();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed generating motion graphic.");
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={submitting ? undefined : onClose}
      maxWidth="sm"
      fullWidth
      fullScreen={isSmallScreen}
      data-testid="add-motion-graphic-dialog"
    >
      <form onSubmit={handleSubmit}>
        <DialogTitle>Add Animated Motion Graphic</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 0.5 }}>
            {error && <Alert severity="error">{error}</Alert>}

            {loadingPresets ? (
              <Box sx={{ display: "flex", justifyContent: "center", py: 3 }}>
                <CircularProgress size={28} />
              </Box>
            ) : presets.length === 0 ? (
              <Alert severity="info">
                No motion presets are currently available. Ensure the `motion-engine` service is running.
              </Alert>
            ) : (
              <>
                <FormControl size="small" fullWidth>
                  <InputLabel id="motion-preset-select-label">Motion Preset</InputLabel>
                  <Select
                    labelId="motion-preset-select-label"
                    label="Motion Preset"
                    value={selectedPresetId}
                    disabled={submitting}
                    onChange={(e) => handleSelectPreset(e.target.value)}
                    data-testid="motion-preset-select"
                  >
                    {presets.map((preset) => (
                      <MenuItem key={preset.id} value={preset.id}>
                        {preset.name}
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>

                {activePreset && (
                  <Typography variant="caption" color="text.secondary">
                    {activePreset.description}
                  </Typography>
                )}

                {activePreset?.fields.map((field) => {
                  const isMultiline =
                    field.type === "textarea" ||
                    field.type === "string_array" ||
                    field.type === "bar_items";
                  const helper =
                    field.type === "bar_items"
                      ? "One item per line as Label: value (e.g. FFmpeg: 120)"
                      : field.type === "string_array"
                        ? "One bullet per line"
                        : field.description;

                  return (
                    <TextField
                      key={field.name}
                      size="small"
                      label={field.required ? `${field.label} *` : field.label}
                      type={field.type === "number" ? "number" : "text"}
                      value={fieldValues[field.name] ?? ""}
                      onChange={(e) =>
                        setFieldValues((prev) => ({
                          ...prev,
                          [field.name]: e.target.value,
                        }))
                      }
                      placeholder={
                        field.type === "bar_items"
                          ? "FFmpeg: 120\nBrowser: 24"
                          : field.placeholder
                      }
                      helperText={helper}
                      multiline={isMultiline}
                      minRows={isMultiline ? 3 : undefined}
                      disabled={submitting}
                      fullWidth
                      inputProps={{
                        "data-testid": `motion-field-${field.name}`,
                        ...(field.type === "number" ? { step: "any" } : {}),
                      }}
                    />
                  );
                })}

                <TextField
                  size="small"
                  label="Asset Title (optional)"
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                  disabled={submitting}
                  fullWidth
                  inputProps={{ "data-testid": "motion-title-input" }}
                />

                <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5} alignItems="center">
                  <TextField
                    size="small"
                    type="number"
                    label="Duration (s)"
                    value={durationSeconds}
                    onChange={(e) => setDurationSeconds(Number.parseFloat(e.target.value) || 4.5)}
                    inputProps={{ min: 1, max: 15, step: 0.5, "data-testid": "motion-duration-input" }}
                    disabled={submitting}
                    sx={{ width: 130 }}
                  />
                  <TextField
                    size="small"
                    label="Accent Hex"
                    value={accentColor}
                    onChange={(e) => setAccentColor(e.target.value)}
                    disabled={submitting}
                    sx={{ width: 130 }}
                    inputProps={{ "data-testid": "motion-accent-input" }}
                  />
                  <ToggleButtonGroup
                    size="small"
                    exclusive
                    value={theme}
                    disabled={submitting}
                    onChange={(_, val: "dark" | "light" | null) => {
                      if (val) setTheme(val);
                    }}
                  >
                    <ToggleButton value="dark">Dark</ToggleButton>
                    <ToggleButton value="light">Light</ToggleButton>
                  </ToggleButtonGroup>
                </Stack>

                {hasEdl && (
                  <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap">
                    <FormControlLabel
                      control={
                        <Checkbox
                          checked={placeOnTimeline}
                          disabled={submitting}
                          onChange={(e) => setPlaceOnTimeline(e.target.checked)}
                        />
                      }
                      label="Place at playhead"
                    />
                    <FormControl size="small" sx={{ minWidth: 200 }}>
                      <InputLabel id="motion-layout-label">Overlay Layout</InputLabel>
                      <Select
                        labelId="motion-layout-label"
                        label="Overlay Layout"
                        value={layout}
                        disabled={submitting || !placeOnTimeline}
                        onChange={(e) => setLayout(e.target.value as OverlayLayout)}
                      >
                        <MenuItem value="fullscreen_transparent">Full Frame (Transparent)</MenuItem>
                        <MenuItem value="split_top">Split Top</MenuItem>
                        <MenuItem value="lower_third">Lower Third</MenuItem>
                        <MenuItem value="fullscreen">Fullscreen (Dark Backdrop)</MenuItem>
                      </Select>
                    </FormControl>
                  </Stack>
                )}
              </>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ pb: "max(12px, env(safe-area-inset-bottom, 0px))", px: 2 }}>
          <Button onClick={onClose} disabled={submitting}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={submitting || loadingPresets || !activePreset}
            data-testid="motion-submit-btn"
          >
            {submitting ? "Rendering Overlay..." : "Generate Overlay"}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
};
