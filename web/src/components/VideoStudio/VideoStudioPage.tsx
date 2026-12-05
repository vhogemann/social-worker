import React, { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import CircularProgress from "@mui/material/CircularProgress";
import IconButton from "@mui/material/IconButton";
import LinearProgress from "@mui/material/LinearProgress";
import Stack from "@mui/material/Stack";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import AddPhotoAlternateOutlinedIcon from "@mui/icons-material/AddPhotoAlternateOutlined";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import LinkOutlinedIcon from "@mui/icons-material/LinkOutlined";
import MovieFilterOutlinedIcon from "@mui/icons-material/MovieFilterOutlined";
import ReplayOutlinedIcon from "@mui/icons-material/ReplayOutlined";
import RestoreOutlinedIcon from "@mui/icons-material/RestoreOutlined";
import SendRoundedIcon from "@mui/icons-material/SendRounded";
import TuneOutlinedIcon from "@mui/icons-material/TuneOutlined";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import {
  answerVideoQuestions,
  deleteVideoClip,
  deleteVideoVisualAsset,
  getVideoChatHistory,
  getVideoProject,
  rebuildVideoBaselineEdl,
  renameVideoClip,
  restoreVideoEdlRevision,
  retryVideoClipIngest,
  streamVideoChat,
  triggerVideoRender,
  updateVideoEdl,
  updateVideoProject,
  uploadVideoVisualAsset,
  type LinkCardLayout,
  type VideoAgentMessage,
  type VideoAgentQuestionAnswer,
  type VideoAgentQuestionBatch,
  type VideoEdl,
  type VideoProjectDetailDto,
  type VideoVisualAssetDto,
} from "../../api/videos";
import { AddLinkCardDialog } from "./AddLinkCardDialog";
import { AgentQuestionCards } from "./AgentQuestionCards";
import { CaptionsPanel } from "./CaptionsPanel";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
import { ProjectSettingsDialog, type ProjectSettingsSavePayload } from "./ProjectSettingsDialog";
import { TranscriptPanel } from "./TranscriptPanel";
import {
  addOverlayToEdl,
  formatTimecode,
  mapSourceToTimeline,
  mapTimelineToSource,
} from "./edlTimelineMath";
import { uploadVideoResumable, type UploadProgressInfo } from "./ResumableVideoUploader";

const STARTER_CHAT_PROMPTS = [
  "Tighten pacing to target duration",
  "Enable word-highlight captions",
  "Suggest visual overlays & link cards",
];

export const VideoStudioPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const uploadInputRef = useRef<HTMLInputElement>(null);
  const addClipFileInputRef = useRef<HTMLInputElement>(null);
  const addClipCameraInputRef = useRef<HTMLInputElement>(null);
  const visualImageInputRef = useRef<HTMLInputElement>(null);
  const edlDirtyRef = useRef(false);

  const [detail, setDetail] = useState<VideoProjectDetailDto | null>(null);
  const [messages, setMessages] = useState<VideoAgentMessage[]>([]);
  const [questionBatches, setQuestionBatches] = useState<VideoAgentQuestionBatch[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [activeTab, setActiveTab] = useState(0);
  const [draftEdl, setDraftEdl] = useState<VideoEdl | null>(null);
  const [edlDirty, setEdlDirty] = useState(false);
  const [currentTimelineTime, setCurrentTimelineTime] = useState(0);
  const [chatInput, setChatInput] = useState("");
  const [streamingText, setStreamingText] = useState("");
  const [activeTools, setActiveTools] = useState<string[]>([]);
  const [sendingChat, setSendingChat] = useState(false);
  const [savingEdl, setSavingEdl] = useState(false);
  const [renderingTrigger, setRenderingTrigger] = useState(false);
  const [uploadProgress, setUploadProgress] = useState<UploadProgressInfo | null>(null);
  const [uploadingRaw, setUploadingRaw] = useState(false);
  const [uploadingLabel, setUploadingLabel] = useState<string | null>(null);
  const [uploadingVisual, setUploadingVisual] = useState(false);
  const [busyAssetId, setBusyAssetId] = useState<string | null>(null);
  const [editingClipId, setEditingClipId] = useState<string | null>(null);
  const [editingClipTitle, setEditingClipTitle] = useState("");
  const [linkCardDialogOpen, setLinkCardDialogOpen] = useState(false);
  const [settingsDialogOpen, setSettingsDialogOpen] = useState(false);
  const [savingSettings, setSavingSettings] = useState(false);
  const [seekSource, setSeekSource] = useState<{ time: number; clipId?: string | null; seq: number } | null>(null);
  const [seekTimeline, setSeekTimeline] = useState<{ time: number; seq: number } | null>(null);

  useEffect(() => {
    edlDirtyRef.current = edlDirty;
  }, [edlDirty]);

  const loadAll = useCallback(async (opts?: { preserveDirtyEdl?: boolean }) => {
    if (!id) return;
    try {
      const [projectData, historyData] = await Promise.all([
        getVideoProject(id),
        getVideoChatHistory(id),
      ]);
      setDetail(projectData);
      if (!(opts?.preserveDirtyEdl && edlDirtyRef.current)) {
        setDraftEdl(projectData.currentEdl ?? null);
        setEdlDirty(false);
      }
      setMessages(historyData.messages);
      setQuestionBatches(historyData.questionBatches);
      setError(null);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to load Video Studio.");
    } finally {
      setLoading(false);
    }
  }, [id]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  useEffect(() => {
    if (!detail) return;
    const status = detail.project.status;
    const anyClipBusy = (detail.sourceClips ?? []).some(
      (c) => c.status === "Uploading" || c.status === "Ingesting"
    );
    if (status !== "Ingesting" && status !== "Rendering" && !anyClipBusy) return;

    const timer = setInterval(() => {
      void loadAll({ preserveDirtyEdl: true });
    }, 3000);
    return () => clearInterval(timer);
  }, [detail, loadAll]);

  const runStreamTurn = async (fn: (cb: {
    onTextDelta: (d: string) => void;
    onToolCall: (id: string, name: string) => void;
    onToolResult: () => void;
    onDone: () => void;
  }) => Promise<void>) => {
    setSendingChat(true);
    setStreamingText("");
    setActiveTools([]);
    setError(null);

    try {
      await fn({
        onTextDelta: (delta) => setStreamingText((prev) => prev + delta),
        onToolCall: (_, toolName) =>
          setActiveTools((prev) => (prev.includes(toolName) ? prev : [...prev, toolName])),
        onToolResult: () => undefined,
        onDone: () => undefined,
      });
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "AI producer request failed.");
    } finally {
      setStreamingText("");
      setActiveTools([]);
      setSendingChat(false);
    }
  };

  const sendChatMessage = async (text: string) => {
    if (!id || !text.trim() || sendingChat) return;
    const trimmed = text.trim();
    setMessages((prev) => [
      ...prev,
      { id: `local_${Date.now()}`, role: "user", content: trimmed, createdAt: new Date().toISOString() },
    ]);

    await runStreamTurn((cb) => streamVideoChat(id, trimmed, cb));
  };

  const handleSendChat = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!chatInput.trim() || sendingChat) return;
    const text = chatInput.trim();
    setChatInput("");
    await sendChatMessage(text);
  };

  const handleAnswerQuestions = async (
    batchId: string,
    answers: VideoAgentQuestionAnswer[]
  ) => {
    if (!id || sendingChat) return;
    await runStreamTurn((cb) => answerVideoQuestions(id, batchId, answers, cb));
  };

  const handleSaveTimelineEdl = useCallback(async () => {
    if (!id || !draftEdl) return;
    setSavingEdl(true);
    try {
      await updateVideoEdl(id, draftEdl, "Manual timeline edit");
      setEdlDirty(false);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to save EDL.");
    } finally {
      setSavingEdl(false);
    }
  }, [id, draftEdl, loadAll]);

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "s") {
        if (!edlDirty || savingEdl || !draftEdl) return;
        e.preventDefault();
        void handleSaveTimelineEdl();
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [edlDirty, savingEdl, draftEdl, handleSaveTimelineEdl]);

  const handleTimelineTimeChange = useCallback((time: number) => {
    setCurrentTimelineTime(time);
  }, []);

  const handleRestoreRevision = async (revNumber: number) => {
    if (!id) return;
    setSavingEdl(true);
    try {
      await restoreVideoEdlRevision(id, revNumber);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to restore revision.");
    } finally {
      setSavingEdl(false);
    }
  };

  const handleRebuildBaseline = async () => {
    if (!id || savingEdl) return;
    setSavingEdl(true);
    setError(null);
    try {
      await rebuildVideoBaselineEdl(id);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to rebuild rough cut.");
    } finally {
      setSavingEdl(false);
    }
  };

  const handleRender = async () => {
    if (!id || renderingTrigger) return;
    setRenderingTrigger(true);
    setError(null);
    try {
      if (edlDirty && draftEdl) {
        await updateVideoEdl(id, draftEdl, "Auto-saved before render");
        setEdlDirty(false);
      }
      await triggerVideoRender(id);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to start render.");
    } finally {
      setRenderingTrigger(false);
    }
  };

  const handleSaveSettings = async (payload: ProjectSettingsSavePayload) => {
    if (!id) return;
    setSavingSettings(true);
    setError(null);
    try {
      await updateVideoProject(id, payload.projectPatch);
      const edlBase = draftEdl ?? detail?.currentEdl ?? null;
      if (edlBase && payload.edlPatch) {
        await updateVideoEdl(
          id,
          { ...edlBase, ...payload.edlPatch },
          "Updated project & output settings"
        );
        setEdlDirty(false);
      }
      setSettingsDialogOpen(false);
      await loadAll();
    } finally {
      setSavingSettings(false);
    }
  };

  const handleUploadVisualImage = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !id) return;
    setUploadingVisual(true);
    setError(null);
    try {
      const asset = await uploadVideoVisualAsset(id, file);
      setDetail((prev) =>
        prev
          ? {
              ...prev,
              visualAssets: [...prev.visualAssets, asset],
            }
          : prev
      );
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to upload image asset.");
    } finally {
      setUploadingVisual(false);
      e.target.value = "";
    }
  };

  const handleDeleteVisualAsset = async (assetId: string) => {
    if (!id) return;
    setBusyAssetId(assetId);
    setError(null);
    try {
      await deleteVideoVisualAsset(id, assetId);
      setDetail((prev) =>
        prev
          ? {
              ...prev,
              visualAssets: prev.visualAssets.filter((a) => a.id !== assetId),
            }
          : prev
      );
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to delete visual asset.");
    } finally {
      setBusyAssetId(null);
    }
  };

  const handleRetryClipIngest = async (clipId: string) => {
    if (!id) return;
    setSavingEdl(true);
    setError(null);
    try {
      await retryVideoClipIngest(id, clipId);
      await loadAll({ preserveDirtyEdl: true });
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to retry clip ingest.");
    } finally {
      setSavingEdl(false);
    }
  };

  const handleUploadRaw = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !id) return;
    setUploadingRaw(true);
    setUploadingLabel(file.name);
    setError(null);
    try {
      await uploadVideoResumable({
        projectId: id,
        file,
        onProgress: setUploadProgress,
      });
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Upload failed.");
    } finally {
      setUploadingRaw(false);
      setUploadingLabel(null);
      e.target.value = "";
    }
  };

  const handleAddClips = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const files = Array.from(e.target.files ?? []);
    if (files.length === 0 || !id) return;
    setUploadingRaw(true);
    setError(null);
    try {
      for (let i = 0; i < files.length; i++) {
        const file = files[i];
        setUploadingLabel(files.length > 1 ? `${i + 1}/${files.length}: ${file.name}` : file.name);
        setUploadProgress(null);
        await uploadVideoResumable({
          projectId: id,
          file,
          onProgress: setUploadProgress,
        });
      }
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Clip upload failed.");
    } finally {
      setUploadingRaw(false);
      setUploadingLabel(null);
      setUploadProgress(null);
      e.target.value = "";
    }
  };

  const handleSaveClipTitle = async (clipId: string) => {
    if (!id || !editingClipTitle.trim()) return;
    setSavingEdl(true);
    try {
      await renameVideoClip(id, clipId, editingClipTitle.trim());
      setEditingClipId(null);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to rename clip.");
    } finally {
      setSavingEdl(false);
    }
  };

  const handleDeleteClip = async (clipId: string) => {
    if (!id) return;
    setSavingEdl(true);
    setError(null);
    try {
      await deleteVideoClip(id, clipId);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to delete clip.");
    } finally {
      setSavingEdl(false);
    }
  };

  if (loading) {
    return (
      <Box sx={{ display: "flex", justifyContent: "center", py: 8 }}>
        <CircularProgress />
      </Box>
    );
  }

  if (!detail) {
    return (
      <Box sx={{ p: 3 }}>
        <Alert severity="error">{error || "Video project not found."}</Alert>
      </Box>
    );
  }

  const { project } = detail;
  const sourceClips = detail.sourceClips ?? [];
  const defaultClipId = sourceClips[0]?.id ?? null;
  const effectiveEdl = draftEdl ?? detail.currentEdl ?? null;
  const currentSourceMapping = mapTimelineToSource(effectiveEdl, currentTimelineTime);
  const currentSourceTime = currentSourceMapping?.sourceTime ?? null;
  const currentClipId = currentSourceMapping?.clipId ?? defaultClipId;
  const totalTranscriptLines =
    sourceClips.length > 0
      ? sourceClips.reduce((sum, clip) => sum + (clip.transcript?.segments.length ?? 0), 0)
      : detail.transcript?.segments.length ?? 0;

  const triggerSeekTimeline = (time: number) => {
    setSeekTimeline((prev) => ({ time, seq: (prev?.seq ?? 0) + 1 }));
  };
  const handleSeekFromTranscript = (sourceTime: number, clipId?: string | null) => {
    const mapped = mapSourceToTimeline(effectiveEdl, sourceTime, clipId, defaultClipId);
    if (mapped !== null) {
      triggerSeekTimeline(mapped);
    } else {
      setSeekSource((prev) => ({ time: sourceTime, clipId, seq: (prev?.seq ?? 0) + 1 }));
    }
  };

  const anyClipIngesting = sourceClips.some((c) => c.status === "Uploading" || c.status === "Ingesting");

  const canRender =
    Boolean(detail.currentEdl) &&
    project.status !== "Uploading" &&
    project.status !== "Ingesting" &&
    project.status !== "Rendering" &&
    !renderingTrigger;

  return (
    <Box sx={{ maxWidth: 1360, mx: "auto", p: { xs: 2, md: 3 } }} data-testid="video-studio-page">
      <Stack
        direction={{ xs: "column", sm: "row" }}
        justifyContent="space-between"
        alignItems={{ xs: "stretch", sm: "center" }}
        spacing={1.5}
        sx={{ mb: 2 }}
      >
        <div>
          <Button
            startIcon={<ArrowBackOutlinedIcon />}
            size="small"
            onClick={() => navigate("/videos")}
            sx={{ mb: 0.5 }}
          >
            Videos
          </Button>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
            <Typography variant="h5" sx={{ fontWeight: 700 }}>
              {project.title}
            </Typography>
            <Chip label={project.status} size="small" color="primary" />
            <Chip
              label={
                project.aspectRatio === "Auto"
                  ? "Auto"
                  : project.aspectRatio === "Portrait9x16"
                    ? "9:16"
                    : "16:9"
              }
              size="small"
              variant="outlined"
            />
          </Stack>
        </div>

        <Stack direction="row" spacing={1.5} flexWrap="wrap">
          <input
            ref={addClipFileInputRef}
            type="file"
            accept="video/*"
            multiple
            className="hidden"
            onChange={handleAddClips}
            data-testid="add-clip-file-input"
          />
          <input
            ref={addClipCameraInputRef}
            type="file"
            accept="video/*"
            capture="user"
            className="hidden"
            onChange={handleAddClips}
            data-testid="add-clip-camera-input"
          />
          <Button
            variant="outlined"
            startIcon={<AddOutlinedIcon />}
            disabled={uploadingRaw || project.status === "Uploading" || project.status === "Rendering"}
            onClick={() => addClipFileInputRef.current?.click()}
            data-testid="add-clip-btn"
          >
            Add Clip
          </Button>
          <Button
            variant="outlined"
            startIcon={<VideocamOutlinedIcon />}
            disabled={uploadingRaw || project.status === "Uploading" || project.status === "Rendering"}
            onClick={() => addClipCameraInputRef.current?.click()}
            data-testid="record-clip-btn"
          >
            Record Clip
          </Button>
          {detail.signedOutputUrl && (
            <Button
              variant="outlined"
              startIcon={<DownloadOutlinedIcon />}
              component="a"
              href={detail.signedOutputUrl}
              download={`${project.title}.mp4`}
            >
              Download Final MP4
            </Button>
          )}
          {detail.signedSubtitlesUrl && (
            <Button
              variant="outlined"
              startIcon={<DownloadOutlinedIcon />}
              component="a"
              href={detail.signedSubtitlesUrl}
              download={`${project.title}.srt`}
              data-testid="header-download-srt-btn"
            >
              Download SRT
            </Button>
          )}
          <Button
            variant="outlined"
            startIcon={<TuneOutlinedIcon />}
            onClick={() => setSettingsDialogOpen(true)}
            data-testid="open-project-settings-btn"
          >
            Settings
          </Button>
          <Button
            variant="outlined"
            startIcon={<ContentCutOutlinedIcon />}
            disabled={
              savingEdl ||
              !project.sourceDurationSeconds ||
              project.status === "Uploading" ||
              project.status === "Ingesting" ||
              project.status === "Rendering"
            }
            onClick={handleRebuildBaseline}
            data-testid="rebuild-baseline-btn"
          >
            {savingEdl ? "Rebuilding..." : "Rebuild Rough Cut"}
          </Button>
          <Button
            variant="contained"
            startIcon={<MovieFilterOutlinedIcon />}
            disabled={!canRender}
            onClick={handleRender}
            data-testid="render-final-video-btn"
          >
            {project.status === "Rendering"
              ? `Rendering (${project.renderProgressPercent}%)`
              : edlDirty
                ? "Save & Render"
                : "Render Final Video"}
          </Button>
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      {project.status === "Failed" && (
        <Alert
          severity="error"
          sx={{ mb: 2 }}
          data-testid="project-failed-alert"
          action={
            (() => {
              const failedClip = sourceClips.find((c) => c.status === "Failed");
              return failedClip ? (
                <Button
                  size="small"
                  color="inherit"
                  onClick={() => void handleRetryClipIngest(failedClip.id)}
                  data-testid="project-failed-retry-btn"
                >
                  Retry Ingest
                </Button>
              ) : undefined;
            })()
          }
        >
          {project.errorMessage || "Video processing failed."}
        </Alert>
      )}

      {(uploadingRaw || project.status === "Ingesting" || project.status === "Rendering" || anyClipIngesting) && (
        <Box sx={{ mb: 2 }}>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
            {uploadingRaw
              ? `Uploading ${uploadingLabel || "clip"}${uploadProgress ? ` (${uploadProgress.percent}%)` : "..."}`
              : anyClipIngesting && project.status === "ReadyForReview"
                ? `Ingesting additional clip (${sourceClips.find((c) => c.status === "Ingesting")?.statusMessage || "Analyzing & transcribing"})...`
                : project.statusMessage || project.status}
          </Typography>
          <LinearProgress
            variant={
              uploadingRaw && uploadProgress
                ? "determinate"
                : project.status === "Rendering"
                  ? "determinate"
                  : "indeterminate"
            }
            value={uploadingRaw && uploadProgress ? uploadProgress.percent : project.renderProgressPercent}
          />
        </Box>
      )}

      {project.status === "Uploading" && (
        <Card variant="outlined" sx={{ mb: 2, borderRadius: 2.5 }}>
          <CardContent>
            <Stack direction={{ xs: "column", sm: "row" }} justifyContent="space-between" alignItems="center" gap={2}>
              <div>
                <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
                  Source Video Pending
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  Upload your raw recording to generate the proxy preview, silence cuts, and transcript.
                </Typography>
              </div>
              <input
                ref={uploadInputRef}
                type="file"
                accept="video/*"
                className="hidden"
                onChange={handleUploadRaw}
              />
              <Button
                variant="contained"
                startIcon={<UploadFileOutlinedIcon />}
                onClick={() => uploadInputRef.current?.click()}
                disabled={uploadingRaw}
              >
                {uploadingRaw && uploadProgress
                  ? `Uploading ${uploadProgress.percent}%`
                  : "Upload Raw Video"}
              </Button>
            </Stack>
          </CardContent>
        </Card>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-7 flex flex-col gap-4">
          <EdlPreviewPlayer
            signedProxyUrl={detail.signedProxyUrl}
            signedOutputUrl={detail.signedOutputUrl}
            edl={effectiveEdl}
            sourceClips={sourceClips}
            transcript={detail.transcript}
            projectAspectRatio={project.aspectRatio}
            projectFramingMode={project.framingMode}
            visualAssets={detail.visualAssets}
            targetDurationSeconds={project.targetDurationSeconds}
            seekSourceSeconds={seekSource}
            seekTimelineSeconds={seekTimeline}
            onTimelineTimeChange={handleTimelineTimeChange}
          />
        </div>

        <div className="lg:col-span-5 flex flex-col">
          <Card variant="outlined" sx={{ borderRadius: 3, display: "flex", flexDirection: "column", height: "100%" }}>
            <CardContent sx={{ display: "flex", flexDirection: "column", gap: 1.5, flex: 1 }}>
              <Typography variant="subtitle1" sx={{ fontWeight: 700 }}>
                AI Video Producer
              </Typography>

              <AgentQuestionCards
                batches={questionBatches}
                submitting={sendingChat}
                onSubmitBatch={handleAnswerQuestions}
              />

              <Box
                sx={{
                  flex: 1,
                  minHeight: 280,
                  maxHeight: 520,
                  overflowY: "auto",
                  display: "flex",
                  flexDirection: "column",
                  gap: 1.5,
                  pr: 0.5,
                }}
              >
                {messages.length === 0 && !streamingText && (
                  <Stack spacing={1.25}>
                    <Typography variant="body2" color="text.secondary">
                      Ask the producer to trim to {Math.round(project.targetDurationSeconds / 60)} minutes, add charts, or inspect retake clusters.
                    </Typography>
                    <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                      {STARTER_CHAT_PROMPTS.map((prompt) => (
                        <Chip
                          key={prompt}
                          size="small"
                          label={prompt}
                          variant="outlined"
                          clickable
                          disabled={sendingChat}
                          onClick={() => void sendChatMessage(prompt)}
                          data-testid={`starter-chat-chip-${prompt.slice(0, 12).toLowerCase().replace(/[^a-z0-9]+/g, "-")}`}
                        />
                      ))}
                    </Stack>
                  </Stack>
                )}

                {messages.map((m) => (
                  <Box
                    key={m.id}
                    sx={{
                      alignSelf: m.role === "user" ? "flex-end" : "flex-start",
                      maxWidth: "88%",
                      p: 1.5,
                      borderRadius: 2,
                      bgcolor: m.role === "user" ? "primary.main" : "action.hover",
                      color: m.role === "user" ? "primary.contrastText" : "text.primary",
                      whiteSpace: "pre-wrap",
                    }}
                  >
                    <Typography variant="body2">{m.content}</Typography>
                  </Box>
                ))}

                {activeTools.length > 0 && (
                  <Stack direction="row" spacing={0.5} flexWrap="wrap">
                    {activeTools.map((t) => (
                      <Chip key={t} size="small" label={`Running ${t}...`} color="info" variant="outlined" />
                    ))}
                  </Stack>
                )}

                {streamingText && (
                  <Box
                    sx={{
                      alignSelf: "flex-start",
                      maxWidth: "88%",
                      p: 1.5,
                      borderRadius: 2,
                      bgcolor: "action.hover",
                      whiteSpace: "pre-wrap",
                    }}
                  >
                    <Typography variant="body2">{streamingText}</Typography>
                  </Box>
                )}
              </Box>

              <form onSubmit={handleSendChat}>
                <Stack direction="row" spacing={1}>
                  <TextField
                    size="small"
                    fullWidth
                    placeholder="Tell the AI Producer what to cut or visualize..."
                    value={chatInput}
                    onChange={(e) => setChatInput(e.target.value)}
                    disabled={sendingChat}
                    inputProps={{ "data-testid": "video-chat-input" }}
                  />
                  <Button
                    type="submit"
                    variant="contained"
                    disabled={sendingChat || !chatInput.trim()}
                    aria-label="Send message"
                    data-testid="video-chat-send-btn"
                  >
                    <SendRoundedIcon fontSize="small" />
                  </Button>
                </Stack>
              </form>
            </CardContent>
          </Card>
        </div>
      </div>

      <Box sx={{ mt: 2 }}>
        <EdlTimeline
          edl={effectiveEdl}
          sourceClips={sourceClips}
          visualAssets={detail.visualAssets}
          waveformPeaks={detail.waveformPeaks}
          sourceDurationSeconds={project.sourceDurationSeconds}
          currentTime={currentTimelineTime}
          dirty={edlDirty}
          saving={savingEdl}
          onSeekTimeline={triggerSeekTimeline}
          onChangeEdl={(nextEdl) => {
            setDraftEdl(nextEdl);
            setEdlDirty(true);
          }}
          onSaveEdl={handleSaveTimelineEdl}
          onDiscardEdl={() => {
            setDraftEdl(detail.currentEdl ?? null);
            setEdlDirty(false);
          }}
        />
      </Box>

      <Card variant="outlined" sx={{ borderRadius: 3, mt: 2 }}>
        <Tabs
          value={activeTab}
          onChange={(_, v) => setActiveTab(v)}
          variant="scrollable"
          scrollButtons="auto"
        >
          <Tab label={`Transcript (${totalTranscriptLines})`} />
          <Tab
            label={`Captions${effectiveEdl?.captions?.enabled ? " (ON)" : ""}`}
            data-testid="studio-tab-captions"
          />
          <Tab label={`Visuals (${detail.visualAssets.length})`} />
          <Tab label={`Clips (${sourceClips.length})`} />
          <Tab label={`Revisions (${detail.revisions.length})`} />
        </Tabs>

        <CardContent>
          {activeTab === 0 && (
            <TranscriptPanel
              edl={effectiveEdl}
              sourceClips={sourceClips}
              transcript={detail.transcript}
              retakeClusters={detail.retakeClusters}
              currentClipId={currentClipId}
              currentSourceTime={currentSourceTime}
              onSeekSource={handleSeekFromTranscript}
            />
          )}

          {activeTab === 1 && (
            <CaptionsPanel
              edl={effectiveEdl}
              sourceClips={sourceClips}
              transcript={detail.transcript}
              signedSubtitlesUrl={detail.signedSubtitlesUrl}
              saving={savingEdl}
              onChangeEdl={(nextEdl) => {
                setDraftEdl(nextEdl);
                setEdlDirty(true);
              }}
              onSeekTimeline={triggerSeekTimeline}
            />
          )}

          {activeTab === 2 && (
            <Stack spacing={2}>
              <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                <Typography variant="caption" color="text.secondary">
                  Generate charts, diagrams, code snippets, upload screenshots, or create URL news link cards.
                </Typography>
                <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap">
                  <input
                    ref={visualImageInputRef}
                    type="file"
                    accept="image/png,image/jpeg,image/webp,image/gif"
                    className="hidden"
                    onChange={handleUploadVisualImage}
                    data-testid="upload-visual-image-input"
                  />
                  <Button
                    size="small"
                    variant="outlined"
                    startIcon={<AddPhotoAlternateOutlinedIcon />}
                    disabled={uploadingVisual}
                    onClick={() => visualImageInputRef.current?.click()}
                    data-testid="upload-visual-image-btn"
                  >
                    {uploadingVisual ? "Uploading..." : "Upload Image"}
                  </Button>
                  <Button
                    size="small"
                    variant="outlined"
                    startIcon={<LinkOutlinedIcon />}
                    onClick={() => setLinkCardDialogOpen(true)}
                    data-testid="add-link-card-btn"
                  >
                    Add Link Card
                  </Button>
                </Stack>
              </Stack>

              {detail.visualAssets.length === 0 ? (
                <Typography variant="caption" color="text.secondary">
                  No visual assets created yet.
                </Typography>
              ) : (
                <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3">
                  {detail.visualAssets.map((asset) => {
                    const refOverlay = effectiveEdl?.overlays.find(
                      (o) => o.mediaAssetId === asset.id
                    );
                    const isDeletingAsset = busyAssetId === asset.id;
                    return (
                      <Card key={asset.id} variant="outlined" sx={{ borderRadius: 2 }}>
                        <img
                          src={asset.signedUrl}
                          alt={asset.title}
                          className="w-full h-36 object-contain bg-black"
                        />
                        <CardContent sx={{ p: 1.5 }}>
                          <Stack direction="row" spacing={0.75} alignItems="center" justifyContent="space-between" sx={{ mb: 0.75 }}>
                            <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap">
                              <Chip size="small" label={asset.kind} />
                              <Typography variant="caption" color="text.secondary">
                                {asset.width}x{asset.height}
                              </Typography>
                              {refOverlay ? (
                                <Chip
                                  size="small"
                                  color="primary"
                                  variant="outlined"
                                  label={`On Timeline (${formatTimecode(refOverlay.timelineStart)})`}
                                  onClick={() => triggerSeekTimeline(refOverlay.timelineStart)}
                                />
                              ) : (
                                effectiveEdl && (
                                  <Button
                                    size="small"
                                    variant="text"
                                    onClick={() => {
                                      const { edl: nextEdl } = addOverlayToEdl(
                                        effectiveEdl,
                                        asset,
                                        currentTimelineTime
                                      );
                                      setDraftEdl(nextEdl);
                                      setEdlDirty(true);
                                    }}
                                  >
                                    Place at Playhead
                                  </Button>
                                )
                              )}
                            </Stack>
                            <IconButton
                              size="small"
                              color="error"
                              aria-label={`Delete ${asset.title}`}
                              disabled={Boolean(refOverlay) || isDeletingAsset}
                              title={
                                refOverlay
                                  ? "Remove this asset from the timeline before deleting"
                                  : "Delete unused asset"
                              }
                              onClick={() => void handleDeleteVisualAsset(asset.id)}
                              data-testid={`delete-visual-asset-btn-${asset.id}`}
                            >
                              <DeleteOutlineIcon fontSize="small" />
                            </IconButton>
                          </Stack>
                          <Typography variant="body2" sx={{ fontWeight: 600 }} noWrap>
                            {asset.title}
                          </Typography>
                        </CardContent>
                      </Card>
                    );
                  })}
                </div>
              )}
            </Stack>
          )}

          {activeTab === 3 && (
            sourceClips.length === 0 ? (
              <Typography variant="caption" color="text.secondary">
                No source clips uploaded yet.
              </Typography>
            ) : (
              <Stack spacing={1.25} data-testid="source-clips-list">
                {sourceClips.map((clip) => {
                  const firstClipSegIndex = effectiveEdl?.segments.findIndex(
                    (s) => (s.clipId ?? defaultClipId) === clip.id
                  ) ?? -1;
                  const isUsedInEdl = firstClipSegIndex >= 0;
                  const firstClipTimelineStart = isUsedInEdl
                    ? effectiveEdl!.segments
                        .slice(0, firstClipSegIndex)
                        .reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0)
                    : 0;
                  const isEditing = editingClipId === clip.id;

                  return (
                    <Stack
                      key={clip.id}
                      data-testid={`source-clip-row-${clip.id}`}
                      direction={{ xs: "column", sm: "row" }}
                      justifyContent="space-between"
                      alignItems={{ xs: "flex-start", sm: "center" }}
                      spacing={1.25}
                      sx={{
                        p: 1.5,
                        borderRadius: 2,
                        border: 1,
                        borderColor: "divider",
                      }}
                    >
                      <Box sx={{ minWidth: 0, flex: 1 }}>
                        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ mb: 0.5 }}>
                          <Chip size="small" label={`Clip ${clip.clipIndex}`} color="primary" variant="outlined" />
                          <Chip
                            size="small"
                            label={clip.status}
                            color={clip.status === "Ready" ? "success" : clip.status === "Failed" ? "error" : "info"}
                          />
                          {clip.durationSeconds && (
                            <Typography variant="caption" color="text.secondary" sx={{ fontFamily: "monospace" }}>
                              {formatTimecode(clip.durationSeconds)}
                            </Typography>
                          )}
                          {clip.width && clip.height && (
                            <Typography variant="caption" color="text.secondary">
                              {clip.width}x{clip.height}
                            </Typography>
                          )}
                        </Stack>

                        {isEditing ? (
                          <Stack direction="row" spacing={0.5} alignItems="center" sx={{ maxWidth: 360 }}>
                            <TextField
                              size="small"
                              fullWidth
                              value={editingClipTitle}
                              onChange={(e) => setEditingClipTitle(e.target.value)}
                              disabled={savingEdl}
                            />
                            <IconButton
                              size="small"
                              color="primary"
                              aria-label="Save clip title"
                              disabled={savingEdl || !editingClipTitle.trim()}
                              onClick={() => void handleSaveClipTitle(clip.id)}
                            >
                              <CheckIcon fontSize="small" />
                            </IconButton>
                            <IconButton
                              size="small"
                              aria-label="Cancel rename"
                              onClick={() => setEditingClipId(null)}
                            >
                              <CloseIcon fontSize="small" />
                            </IconButton>
                          </Stack>
                        ) : (
                          <Stack direction="row" spacing={0.5} alignItems="center">
                            <Typography variant="body2" sx={{ fontWeight: 600 }} noWrap>
                              {clip.title}
                            </Typography>
                            <IconButton
                              size="small"
                              aria-label={`Rename ${clip.title}`}
                              onClick={() => {
                                setEditingClipId(clip.id);
                                setEditingClipTitle(clip.title);
                              }}
                            >
                              <EditOutlinedIcon fontSize="inherit" />
                            </IconButton>
                          </Stack>
                        )}

                        {clip.errorMessage && (
                          <Typography variant="caption" color="error" sx={{ display: "block" }}>
                            {clip.errorMessage}
                          </Typography>
                        )}
                      </Box>

                      <Stack direction="row" spacing={1}>
                        {clip.status === "Failed" && (
                          <Button
                            size="small"
                            variant="outlined"
                            color="warning"
                            startIcon={<ReplayOutlinedIcon />}
                            disabled={savingEdl}
                            onClick={() => void handleRetryClipIngest(clip.id)}
                            data-testid={`retry-clip-ingest-btn-${clip.id}`}
                          >
                            Retry Ingest
                          </Button>
                        )}
                        {isUsedInEdl && (
                          <Button
                            size="small"
                            variant="outlined"
                            onClick={() => triggerSeekTimeline(firstClipTimelineStart)}
                          >
                            Jump to Clip
                          </Button>
                        )}
                        <Button
                          size="small"
                          variant="outlined"
                          color="error"
                          startIcon={<DeleteOutlineIcon />}
                          disabled={savingEdl || isUsedInEdl}
                          onClick={() => void handleDeleteClip(clip.id)}
                          title={isUsedInEdl ? "Remove this clip's cuts from the timeline before deleting" : "Delete unreferenced clip"}
                          data-testid={`delete-clip-btn-${clip.id}`}
                        >
                          Delete
                        </Button>
                      </Stack>
                    </Stack>
                  );
                })}
              </Stack>
            )
          )}

          {activeTab === 4 && (
            detail.revisions.length === 0 ? (
              <Typography variant="caption" color="text.secondary">
                No revisions saved yet.
              </Typography>
            ) : (
              <Stack spacing={1}>
                {detail.revisions.map((rev) => (
                  <Stack
                    key={rev.id}
                    direction="row"
                    justifyContent="space-between"
                    alignItems="center"
                    sx={{
                      p: 1.25,
                      borderRadius: 1.5,
                      border: 1,
                      borderColor: "divider",
                    }}
                  >
                    <div>
                      <Typography variant="caption" sx={{ fontWeight: 700 }}>
                        Rev {rev.revisionNumber} · {rev.author} ({formatTimecode(rev.estimatedDurationSeconds)})
                      </Typography>
                      {rev.summary && (
                        <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>
                          {rev.summary}
                        </Typography>
                      )}
                    </div>
                    <Button
                      size="small"
                      startIcon={<RestoreOutlinedIcon />}
                      disabled={savingEdl}
                      onClick={() => handleRestoreRevision(rev.revisionNumber)}
                    >
                      Restore
                    </Button>
                  </Stack>
                ))}
              </Stack>
            )
          )}
        </CardContent>
      </Card>

      <AddLinkCardDialog
        open={linkCardDialogOpen}
        projectId={project.id}
        hasEdl={Boolean(effectiveEdl)}
        onClose={() => setLinkCardDialogOpen(false)}
        onCreated={(asset: VideoVisualAssetDto, opts: { placeOnTimeline: boolean; layout: LinkCardLayout }) => {
          setDetail((prev) =>
            prev
              ? {
                  ...prev,
                  visualAssets: [...prev.visualAssets, asset],
                }
              : prev
          );
          if (opts.placeOnTimeline && effectiveEdl) {
            const targetLayout = opts.layout === "compact" ? "lower_third" : "split_top";
            const { edl: nextEdl } = addOverlayToEdl(
              effectiveEdl,
              asset,
              currentTimelineTime,
              targetLayout
            );
            setDraftEdl(nextEdl);
            setEdlDirty(true);
          }
        }}
      />

      <ProjectSettingsDialog
        open={settingsDialogOpen}
        project={project}
        edl={effectiveEdl}
        saving={savingSettings}
        onClose={() => setSettingsDialogOpen(false)}
        onSave={handleSaveSettings}
      />
    </Box>
  );
};
