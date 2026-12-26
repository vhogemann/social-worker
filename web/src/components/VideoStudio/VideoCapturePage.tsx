import React, { useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import LinearProgress from "@mui/material/LinearProgress";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import Alert from "@mui/material/Alert";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import CloseIcon from "@mui/icons-material/Close";
import IconButton from "@mui/material/IconButton";
import {
  createVideoProject,
  type VideoAspectRatio,
  type VideoFramingMode,
} from "../../api/videos";
import {
  uploadVideoResumable,
  type UploadProgressInfo,
} from "./ResumableVideoUploader";

const QUICK_DURATIONS = [
  { label: "1 min", seconds: 60 },
  { label: "3 min", seconds: 180 },
  { label: "5 min", seconds: 300 },
  { label: "10 min", seconds: 600 },
  { label: "15 min", seconds: 900 },
];

export const VideoCapturePage: React.FC = () => {
  const navigate = useNavigate();
  const cameraInputRef = useRef<HTMLInputElement>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const abortRef = useRef<AbortController | null>(null);

  const [title, setTitle] = useState("");
  const [description, setDescription] = useState("");
  const [goalPrompt, setGoalPrompt] = useState("");
  const [aspectRatio, setAspectRatio] = useState<VideoAspectRatio>("Auto");
  const [detectedSourceDims, setDetectedSourceDims] = useState<{ width: number; height: number } | null>(null);
  const [framingMode, setFramingMode] = useState<VideoFramingMode>("Crop");
  const [targetDurationSeconds, setTargetDurationSeconds] = useState(600);
  const [tagsText, setTagsText] = useState("");
  const [selectedFiles, setSelectedFiles] = useState<File[]>([]);
  const [uploading, setUploading] = useState(false);
  const [uploadingClipIndex, setUploadingClipIndex] = useState(0);
  const [progress, setProgress] = useState<UploadProgressInfo | null>(null);
  const [error, setError] = useState<string | null>(null);

  const probeFirstFileDimensions = (file: File) => {
    if (typeof URL !== "undefined" && typeof URL.createObjectURL === "function") {
      const objectUrl = URL.createObjectURL(file);
      const probe = document.createElement("video");
      probe.preload = "metadata";
      probe.onloadedmetadata = () => {
        if (probe.videoWidth > 0 && probe.videoHeight > 0) {
          setDetectedSourceDims({ width: probe.videoWidth, height: probe.videoHeight });
        }
        URL.revokeObjectURL(objectUrl);
      };
      probe.onerror = () => {
        URL.revokeObjectURL(objectUrl);
      };
      probe.src = objectUrl;
    }
  };

  const handleFileChosen = (e: React.ChangeEvent<HTMLInputElement>) => {
    const picked = Array.from(e.target.files ?? []);
    if (picked.length === 0) return;

    setSelectedFiles((prev) => {
      const next = [...prev, ...picked];
      if (prev.length === 0) {
        setDetectedSourceDims(null);
        probeFirstFileDimensions(picked[0]);
      }
      return next;
    });
    setError(null);
    e.target.value = "";
  };

  const handleRemoveFile = (index: number) => {
    setSelectedFiles((prev) => {
      const next = prev.filter((_, idx) => idx !== index);
      if (next.length === 0) {
        setDetectedSourceDims(null);
      } else if (index === 0) {
        setDetectedSourceDims(null);
        probeFirstFileDimensions(next[0]);
      }
      return next;
    });
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    setError(null);

    const normalizedTitle = title.trim();

    const tags = tagsText
      .split(",")
      .map((t) => t.trim())
      .filter(Boolean);

    const controller = new AbortController();
    abortRef.current = controller;
    setUploading(true);
    setUploadingClipIndex(0);

    try {
      const project = await createVideoProject({
        title: normalizedTitle,
        description: description.trim() || null,
        goalPrompt: goalPrompt.trim() || null,
        aspectRatio,
        framingMode,
        targetDurationSeconds,
        tags,
      });

      for (let i = 0; i < selectedFiles.length; i++) {
        setUploadingClipIndex(i);
        setProgress(null);
        await uploadVideoResumable({
          projectId: project.id,
          file: selectedFiles[i],
          signal: controller.signal,
          onProgress: setProgress,
        });
      }

      navigate(`/videos/${project.id}`);
    } catch (err: unknown) {
      if (err instanceof Error && err.name === "AbortError") {
        setError("Upload paused. You can resume cleanly anytime.");
      } else {
        setError(err instanceof Error ? err.message : "Failed creating video project.");
      }
    } finally {
      setUploading(false);
      abortRef.current = null;
    }
  };

  return (
    <Box
      sx={{
        maxWidth: 760,
        mx: "auto",
        p: { xs: 2, md: 3 },
        pb: { xs: 10, md: 4 },
      }}
    >
      <Button
        startIcon={<ArrowBackOutlinedIcon />}
        onClick={() => navigate("/videos")}
        size="small"
        sx={{ mb: 2 }}
      >
        Back to Videos
      </Button>

      <Typography variant="h5" sx={{ fontWeight: 700, mb: 0.5 }}>
        New Video Project
      </Typography>
      <Typography variant="body2" color="text.secondary" sx={{ mb: 3 }}>
        Record directly from your phone camera or pick a raw video file for AI editing.
      </Typography>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      <Card variant="outlined" sx={{ borderRadius: 3 }}>
        <CardContent sx={{ p: { xs: 2, sm: 3 } }}>
          <form onSubmit={handleSubmit}>
            <Stack spacing={2.5}>
              <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
                <input
                  ref={cameraInputRef}
                  type="file"
                  accept="video/*"
                  capture="user"
                  onChange={handleFileChosen}
                  className="hidden"
                  data-testid="camera-capture-input"
                />
                <input
                  ref={fileInputRef}
                  type="file"
                  accept="video/*"
                  multiple
                  onChange={handleFileChosen}
                  className="hidden"
                  data-testid="video-file-input"
                />
                <Button
                  type="button"
                  variant="outlined"
                  size="large"
                  fullWidth
                  startIcon={<VideocamOutlinedIcon />}
                  onClick={() => cameraInputRef.current?.click()}
                  disabled={uploading}
                  sx={{ py: 1.5 }}
                >
                  Record Camera
                </Button>
                <Button
                  type="button"
                  variant="outlined"
                  size="large"
                  fullWidth
                  startIcon={<UploadFileOutlinedIcon />}
                  onClick={() => fileInputRef.current?.click()}
                  disabled={uploading}
                  sx={{ py: 1.5 }}
                >
                  Choose Video Clips
                </Button>
              </Stack>

              {selectedFiles.length > 0 && (
                <Stack spacing={1}>
                  {selectedFiles.map((file, idx) => (
                    <Box
                      key={`${file.name}-${file.lastModified}-${idx}`}
                      sx={{
                        p: 1.25,
                        borderRadius: 2,
                        border: 1,
                        borderColor: "primary.main",
                        bgcolor: "action.hover",
                        display: "flex",
                        alignItems: "center",
                        justifyContent: "space-between",
                        gap: 1,
                      }}
                    >
                      <Box sx={{ minWidth: 0 }}>
                        <Typography variant="body2" sx={{ fontWeight: 600 }} noWrap>
                          Clip {idx + 1}: {file.name}
                        </Typography>
                        <Typography variant="caption" color="text.secondary">
                          {(file.size / (1024 * 1024)).toFixed(1)} MB
                        </Typography>
                      </Box>
                      <IconButton
                        size="small"
                        aria-label={`Remove ${file.name}`}
                        disabled={uploading}
                        onClick={() => handleRemoveFile(idx)}
                      >
                        <CloseIcon fontSize="small" />
                      </IconButton>
                    </Box>
                  ))}
                </Stack>
              )}

              <TextField
                label="Project Title (optional)"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
                placeholder="Leave blank to auto-generate from transcript"
                helperText="Leave blank to automatically generate a title after transcription."
                fullWidth
                disabled={uploading}
                inputProps={{ "data-testid": "video-title-input" }}
              />

              <TextField
                label="Description (optional)"
                value={description}
                onChange={(e) => setDescription(e.target.value)}
                placeholder="Leave blank to auto-generate a publish-ready description after transcription"
                multiline
                minRows={2}
                fullWidth
                disabled={uploading}
                inputProps={{ "data-testid": "video-description-input" }}
              />

              <TextField
                label="Editing Goal / Instructions"
                value={goalPrompt}
                onChange={(e) => setGoalPrompt(e.target.value)}
                placeholder="e.g. Trim repeated takes, tighten to 10 minutes, add Nvidia stock chart at market section."
                multiline
                minRows={2}
                fullWidth
                disabled={uploading}
              />

              <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
                <Box sx={{ flex: 1 }}>
                  <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.75 }}>
                    Aspect Ratio
                  </Typography>
                  <ToggleButtonGroup
                    exclusive
                    fullWidth
                    size="small"
                    value={aspectRatio}
                    onChange={(_, val) => {
                      if (val) setAspectRatio(val);
                    }}
                    disabled={uploading}
                    aria-label="Aspect Ratio"
                  >
                    <ToggleButton value="Auto" data-testid="aspect-auto-btn">Auto</ToggleButton>
                    <ToggleButton value="Landscape16x9" data-testid="aspect-16x9-btn">16:9</ToggleButton>
                    <ToggleButton value="Portrait9x16" data-testid="aspect-9x16-btn">9:16</ToggleButton>
                  </ToggleButtonGroup>
                  {aspectRatio === "Auto" && (
                    <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.5 }}>
                      {detectedSourceDims
                        ? `Auto-detected: ${detectedSourceDims.height > detectedSourceDims.width ? "9:16 Vertical" : "16:9 Landscape"} (${detectedSourceDims.width}x${detectedSourceDims.height})`
                        : "Matches your uploaded video's orientation automatically."}
                    </Typography>
                  )}
                </Box>

                <Box sx={{ flex: 1 }}>
                  <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.75 }}>
                    Framing Mode
                  </Typography>
                  <ToggleButtonGroup
                    exclusive
                    fullWidth
                    size="small"
                    value={framingMode}
                    onChange={(_, val) => {
                      if (val) setFramingMode(val);
                    }}
                    disabled={uploading}
                  >
                    <ToggleButton value="Crop">Crop</ToggleButton>
                    <ToggleButton value="BlurPad">Blur Pad</ToggleButton>
                  </ToggleButtonGroup>
                </Box>
              </Stack>

              <Box>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.75 }}>
                  Target Duration
                </Typography>
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mb: 1.5 }}>
                  {QUICK_DURATIONS.map((preset) => (
                    <Chip
                      key={preset.seconds}
                      label={preset.label}
                      clickable
                      color={targetDurationSeconds === preset.seconds ? "primary" : "default"}
                      variant={targetDurationSeconds === preset.seconds ? "filled" : "outlined"}
                      onClick={() => setTargetDurationSeconds(preset.seconds)}
                      disabled={uploading}
                    />
                  ))}
                </Stack>
                <TextField
                  type="number"
                  label="Custom Target (seconds)"
                  size="small"
                  value={targetDurationSeconds}
                  onChange={(e) =>
                    setTargetDurationSeconds(Math.max(5, Number(e.target.value) || 600))
                  }
                  inputProps={{ min: 5, max: 14400 }}
                  disabled={uploading}
                />
              </Box>

              <TextField
                label="Tags (comma-separated, used for workflow matching)"
                value={tagsText}
                onChange={(e) => setTagsText(e.target.value)}
                placeholder="ai, product, launch"
                fullWidth
                disabled={uploading}
              />

              {uploading && progress && (
                <Box>
                  <Stack direction="row" justifyContent="space-between" sx={{ mb: 0.5 }}>
                    <Typography variant="caption">
                      Clip {uploadingClipIndex + 1}/{Math.max(1, selectedFiles.length)} · Uploading chunks ({progress.uploadedChunks}/{progress.totalChunks})
                    </Typography>
                    <Typography variant="caption">{progress.percent}%</Typography>
                  </Stack>
                  <LinearProgress variant="determinate" value={progress.percent} />
                </Box>
              )}

              <Stack direction="row" spacing={1.5}>
                <Button
                  type="submit"
                  variant="contained"
                  size="large"
                  fullWidth
                  disabled={uploading}
                  data-testid="create-video-submit-btn"
                >
                  {uploading
                    ? "Uploading..."
                    : selectedFiles.length > 0
                      ? selectedFiles.length > 1
                        ? `Upload & Analyze ${selectedFiles.length} Clips`
                        : "Upload & Analyze Video"
                      : "Create Video Project"}
                </Button>
                {uploading && (
                  <Button
                    type="button"
                    variant="outlined"
                    color="warning"
                    onClick={() => abortRef.current?.abort()}
                  >
                    Pause
                  </Button>
                )}
              </Stack>
            </Stack>
          </form>
        </CardContent>
      </Card>
    </Box>
  );
};
