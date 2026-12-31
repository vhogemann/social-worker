import React, { useEffect, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import Divider from "@mui/material/Divider";
import FormControlLabel from "@mui/material/FormControlLabel";
import Stack from "@mui/material/Stack";
import Switch from "@mui/material/Switch";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";
import type {
  UpdateVideoProjectRequest,
  UpdateVideoVersionRequest,
  VideoAspectRatio,
  VideoEdl,
  VideoFramingMode,
  VideoProjectSummaryDto,
  VideoVersionSummaryDto,
} from "../../api/videos";

export interface ProjectSettingsSavePayload {
  projectPatch?: UpdateVideoProjectRequest;
  versionPatch?: UpdateVideoVersionRequest;
  edlPatch?: Partial<
    Pick<
      VideoEdl,
      "aspectRatio" | "framingMode" | "targetDurationSeconds" | "audio" | "jumpCutSmoothing"
    >
  >;
}

export interface ProjectSettingsDialogProps {
  open: boolean;
  project: VideoProjectSummaryDto;
  activeVersion?: VideoVersionSummaryDto | null;
  edl: VideoEdl | null;
  saving?: boolean;
  onClose: () => void;
  onSave: (payload: ProjectSettingsSavePayload) => Promise<void>;
}

export const ProjectSettingsDialog: React.FC<ProjectSettingsDialogProps> = ({
  open,
  project,
  activeVersion,
  edl,
  saving = false,
  onClose,
  onSave,
}) => {
  const muiTheme = useTheme();
  const isSmallScreen = useMediaQuery(muiTheme.breakpoints.down("sm"));
  const isEditingSecondaryVersion = Boolean(activeVersion && !activeVersion.isPrimary);
  const initialTitle = isEditingSecondaryVersion ? activeVersion!.title : project.title;
  const initialDescription = isEditingSecondaryVersion
    ? (activeVersion!.description ?? "")
    : (project.description ?? "");
  const initialGoal = isEditingSecondaryVersion
    ? (activeVersion!.goalPrompt ?? "")
    : (project.goalPrompt ?? "");
  const initialTargetDuration = isEditingSecondaryVersion
    ? activeVersion!.targetDurationSeconds
    : project.targetDurationSeconds;
  const rawAspect = isEditingSecondaryVersion ? activeVersion!.aspectRatio : project.aspectRatio;
  const initialFraming = isEditingSecondaryVersion ? activeVersion!.framingMode : project.framingMode;

  const [title, setTitle] = useState(initialTitle);
  const [description, setDescription] = useState(initialDescription);
  const [goalPrompt, setGoalPrompt] = useState(initialGoal);
  const [targetDurationSeconds, setTargetDurationSeconds] = useState(initialTargetDuration);
  const [aspectRatio, setAspectRatio] = useState<VideoAspectRatio>(
    rawAspect === "Auto"
      ? edl?.aspectRatio === "9:16"
        ? "Portrait9x16"
        : "Landscape16x9"
      : rawAspect
  );
  const [framingMode, setFramingMode] = useState<VideoFramingMode>(initialFraming);

  const [normalizeLoudness, setNormalizeLoudness] = useState(edl?.audio.normalizeLoudness ?? true);
  const [targetLufs, setTargetLufs] = useState(edl?.audio.targetLufs ?? -14);
  const [crossfadeMs, setCrossfadeMs] = useState(edl?.audio.crossfadeMs ?? 30);

  const [jumpCutEnabled, setJumpCutEnabled] = useState(edl?.jumpCutSmoothing.enabled ?? false);
  const [zoomFactor, setZoomFactor] = useState(edl?.jumpCutSmoothing.alternatingZoomFactor ?? 1.08);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    const secondary = Boolean(activeVersion && !activeVersion.isPrimary);
    const nextAspect = secondary ? activeVersion!.aspectRatio : project.aspectRatio;
    setTitle(secondary ? activeVersion!.title : project.title);
    setDescription(secondary ? (activeVersion!.description ?? "") : (project.description ?? ""));
    setGoalPrompt(secondary ? (activeVersion!.goalPrompt ?? "") : (project.goalPrompt ?? ""));
    setTargetDurationSeconds(secondary ? activeVersion!.targetDurationSeconds : project.targetDurationSeconds);
    setAspectRatio(
      nextAspect === "Auto"
        ? edl?.aspectRatio === "9:16"
          ? "Portrait9x16"
          : "Landscape16x9"
        : nextAspect
    );
    setFramingMode(secondary ? activeVersion!.framingMode : project.framingMode);
    setNormalizeLoudness(edl?.audio.normalizeLoudness ?? true);
    setTargetLufs(edl?.audio.targetLufs ?? -14);
    setCrossfadeMs(edl?.audio.crossfadeMs ?? 30);
    setJumpCutEnabled(edl?.jumpCutSmoothing.enabled ?? false);
    setZoomFactor(edl?.jumpCutSmoothing.alternatingZoomFactor ?? 1.08);
    setError(null);
  }, [open, project, activeVersion, edl]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!title.trim()) {
      setError(isEditingSecondaryVersion ? "Version title is required." : "Project title is required.");
      return;
    }

    setError(null);
    const clampedTargetDuration = Math.max(5, Math.min(14400, Math.round(targetDurationSeconds || 600)));
    const clampedLufs = Math.max(-30, Math.min(-5, targetLufs));
    const clampedCrossfade = Math.max(0, Math.min(200, Math.round(crossfadeMs)));
    const clampedZoom = Math.max(1.0, Math.min(1.25, zoomFactor));

    const payload: ProjectSettingsSavePayload = {
      ...(isEditingSecondaryVersion
        ? {
            versionPatch: {
              title: title.trim(),
              description: description.trim(),
              goalPrompt: goalPrompt.trim(),
              aspectRatio,
              framingMode,
              targetDurationSeconds: clampedTargetDuration,
            },
          }
        : {
            projectPatch: {
              title: title.trim(),
              description: description.trim(),
              goalPrompt: goalPrompt.trim(),
              aspectRatio,
              framingMode,
              targetDurationSeconds: clampedTargetDuration,
            },
          }),
      ...(edl
        ? {
            edlPatch: {
              aspectRatio: aspectRatio === "Portrait9x16" ? "9:16" : "16:9",
              framingMode: framingMode === "BlurPad" ? "blur_pad" : "crop",
              targetDurationSeconds: clampedTargetDuration,
              audio: {
                normalizeLoudness,
                targetLufs: clampedLufs,
                crossfadeMs: clampedCrossfade,
              },
              jumpCutSmoothing: {
                enabled: jumpCutEnabled,
                alternatingZoomFactor: clampedZoom,
              },
            },
          }
        : {}),
    };

    try {
      await onSave(payload);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed saving settings.");
    }
  };

  return (
    <Dialog
      open={open}
      onClose={saving ? undefined : onClose}
      maxWidth="sm"
      fullWidth
      fullScreen={isSmallScreen}
      data-testid="project-settings-dialog"
    >
      <form onSubmit={handleSubmit}>
        <DialogTitle>
          {isEditingSecondaryVersion ? "Version & Output Settings" : "Project & Output Settings"}
        </DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 0.5 }}>
            {error && <Alert severity="error">{error}</Alert>}

            <TextField
              size="small"
              label={isEditingSecondaryVersion ? "Version Title" : "Project Title"}
              value={title}
              disabled={saving}
              onChange={(e) => setTitle(e.target.value)}
              inputProps={{ "data-testid": "settings-title-input" }}
              fullWidth
            />

            <TextField
              size="small"
              label="Description"
              value={description}
              disabled={saving}
              onChange={(e) => setDescription(e.target.value)}
              multiline
              minRows={3}
              inputProps={{ maxLength: 5000, "data-testid": "settings-description-input" }}
              fullWidth
            />

            <TextField
              size="small"
              label="Editing Goal / Instructions"
              value={goalPrompt}
              disabled={saving}
              onChange={(e) => setGoalPrompt(e.target.value)}
              multiline
              minRows={2}
              inputProps={{ "data-testid": "settings-goal-input" }}
              fullWidth
            />

            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Aspect Ratio
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  disabled={saving}
                  value={aspectRatio}
                  onChange={(_, val: VideoAspectRatio | null) => {
                    if (val) setAspectRatio(val);
                  }}
                >
                  <ToggleButton value="Landscape16x9" data-testid="settings-aspect-16x9">
                    16:9
                  </ToggleButton>
                  <ToggleButton value="Portrait9x16" data-testid="settings-aspect-9x16">
                    9:16
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>

              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Default Framing
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  disabled={saving}
                  value={framingMode}
                  onChange={(_, val: VideoFramingMode | null) => {
                    if (val) setFramingMode(val);
                  }}
                >
                  <ToggleButton value="Crop" data-testid="settings-framing-crop">
                    Crop
                  </ToggleButton>
                  <ToggleButton value="BlurPad" data-testid="settings-framing-blurpad">
                    Blur Pad
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>
            </Stack>

            <TextField
              size="small"
              type="number"
              label="Target Duration (seconds)"
              value={targetDurationSeconds}
              disabled={saving}
              inputProps={{ min: 5, max: 14400, step: 5, "data-testid": "settings-duration-input" }}
              onChange={(e) => setTargetDurationSeconds(Number.parseInt(e.target.value, 10) || 600)}
              sx={{ width: 210 }}
            />

            {edl && (
              <>
                <Divider />
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                  Audio &amp; Jump-Cut Smoothing
                </Typography>

                <FormControlLabel
                  control={
                    <Switch
                      checked={normalizeLoudness}
                      disabled={saving}
                      onChange={(e) => setNormalizeLoudness(e.target.checked)}
                      inputProps={
                        {
                          "data-testid": "settings-audio-norm-switch",
                        } as React.InputHTMLAttributes<HTMLInputElement>
                      }
                    />
                  }
                  label={<Typography variant="body2">Normalize loudness across cuts &amp; clips</Typography>}
                />

                <Stack direction="row" spacing={1.5} flexWrap="wrap">
                  <TextField
                    size="small"
                    type="number"
                    label="Target LUFS"
                    value={targetLufs}
                    disabled={saving || !normalizeLoudness}
                    inputProps={{ min: -30, max: -5, step: 1, "data-testid": "settings-audio-lufs-input" }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) setTargetLufs(val);
                    }}
                    sx={{ width: 130 }}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="Crossfade (ms)"
                    value={crossfadeMs}
                    disabled={saving}
                    inputProps={{ min: 0, max: 200, step: 5, "data-testid": "settings-audio-crossfade-input" }}
                    onChange={(e) => {
                      const val = Number.parseInt(e.target.value, 10);
                      if (Number.isFinite(val)) setCrossfadeMs(val);
                    }}
                    sx={{ width: 140 }}
                  />
                </Stack>

                <Stack direction="row" spacing={1.5} alignItems="center" flexWrap="wrap">
                  <FormControlLabel
                    control={
                      <Switch
                        checked={jumpCutEnabled}
                        disabled={saving}
                        onChange={(e) => setJumpCutEnabled(e.target.checked)}
                        inputProps={
                          {
                            "data-testid": "settings-jumpcut-switch",
                          } as React.InputHTMLAttributes<HTMLInputElement>
                        }
                      />
                    }
                    label={<Typography variant="body2">Alternating zoom smoothing on jump cuts</Typography>}
                  />
                  <TextField
                    size="small"
                    type="number"
                    label="Zoom Factor"
                    value={zoomFactor}
                    disabled={saving || !jumpCutEnabled}
                    inputProps={{ min: 1.0, max: 1.25, step: 0.02, "data-testid": "settings-jumpcut-zoom-input" }}
                    onChange={(e) => {
                      const val = Number.parseFloat(e.target.value);
                      if (Number.isFinite(val)) setZoomFactor(val);
                    }}
                    sx={{ width: 130 }}
                  />
                </Stack>
              </>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ pb: "max(12px, env(safe-area-inset-bottom, 0px))", px: 2 }}>
          <Button onClick={onClose} disabled={saving}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={saving}
            data-testid="settings-save-btn"
          >
            {saving ? "Saving..." : "Save Settings"}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
};
