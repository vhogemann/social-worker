import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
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
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import LinkOutlinedIcon from "@mui/icons-material/LinkOutlined";
import MovieFilterOutlinedIcon from "@mui/icons-material/MovieFilterOutlined";
import QueuePlayNextOutlinedIcon from "@mui/icons-material/QueuePlayNextOutlined";
import ReplayOutlinedIcon from "@mui/icons-material/ReplayOutlined";
import RestoreOutlinedIcon from "@mui/icons-material/RestoreOutlined";
import SendRoundedIcon from "@mui/icons-material/SendRounded";
import TuneOutlinedIcon from "@mui/icons-material/TuneOutlined";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import {
  answerVersionQuestions,
  answerVideoQuestions,
  createVideoVersion,
  deleteVideoClip,
  deleteVideoVersion,
  deleteVideoVisualAsset,
  getVersionChatHistory,
  getVideoChatHistory,
  getVideoProject,
  rebuildVersionBaselineEdl,
  rebuildVideoBaselineEdl,
  regenerateVersionMetadata,
  regenerateVideoMetadata,
  renameVideoClip,
  restoreVersionEdlRevision,
  restoreVideoEdlRevision,
  retryVideoClipIngest,
  streamVersionChat,
  streamVideoChat,
  triggerBatchVideoRender,
  triggerVersionRender,
  triggerVideoRender,
  updateVersionEdl,
  updateVideoEdl,
  updateVideoProject,
  updateVideoVersion,
  uploadVideoVisualAsset,
  type CreateVideoVersionRequest,
  type LinkCardLayout,
  type RegenerateVideoMetadataRequest,
  type VideoAgentMessage,
  type VideoAgentQuestionAnswer,
  type VideoAgentQuestionBatch,
  type VideoEdl,
  type VideoProjectDetailDto,
  type VideoVersionSummaryDto,
  type VideoVisualAssetDto,
} from "../../api/videos";
import { AddLinkCardDialog } from "./AddLinkCardDialog";
import { AddMotionGraphicDialog } from "./AddMotionGraphicDialog";
import { AgentQuestionCards } from "./AgentQuestionCards";
import { CaptionsPanel } from "./CaptionsPanel";
import { CreateVersionDialog } from "./CreateVersionDialog";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
import { ProjectSettingsDialog, type ProjectSettingsSavePayload } from "./ProjectSettingsDialog";
import { TranscriptPanel } from "./TranscriptPanel";
import { VersionsPanel } from "./VersionsPanel";
import { VideoMetadataPanel } from "./VideoMetadataPanel";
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

const SHORT_STARTER_CHAT_PROMPTS = [
  "Tighten the opening 3s hook",
  "Style word-highlight captions",
  "Add a bold title badge at the top",
];

const GENERATE_SHORTS_PROMPT =
  "Analyze this edit and transcript, and pitch 3 to 5 strong self-contained 25-55s vertical 9:16 Short ideas (hook, topic, and timestamp range) using ask_user_questions so I can pick which ones to spin off as new versions.";

export const VideoStudioPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedVersionId = searchParams.get("version");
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
  const [batchRendering, setBatchRendering] = useState(false);
  const [uploadProgress, setUploadProgress] = useState<UploadProgressInfo | null>(null);
  const [uploadingRaw, setUploadingRaw] = useState(false);
  const [uploadingLabel, setUploadingLabel] = useState<string | null>(null);
  const [uploadingVisual, setUploadingVisual] = useState(false);
  const [busyAssetId, setBusyAssetId] = useState<string | null>(null);
  const [editingClipId, setEditingClipId] = useState<string | null>(null);
  const [editingClipTitle, setEditingClipTitle] = useState("");
  const [linkCardDialogOpen, setLinkCardDialogOpen] = useState(false);
  const [motionDialogOpen, setMotionDialogOpen] = useState(false);
  const [settingsDialogOpen, setSettingsDialogOpen] = useState(false);
  const [savingSettings, setSavingSettings] = useState(false);
  const [savingMetadata, setSavingMetadata] = useState(false);
  const [regeneratingMetadata, setRegeneratingMetadata] = useState(false);
  const [createVersionOpen, setCreateVersionOpen] = useState(false);
  const [createVersionSource, setCreateVersionSource] = useState<VideoVersionSummaryDto | null>(null);
  const [creatingVersion, setCreatingVersion] = useState(false);
  const [seekSource, setSeekSource] = useState<{ time: number; clipId?: string | null; seq: number } | null>(null);
  const [seekTimeline, setSeekTimeline] = useState<{ time: number; seq: number } | null>(null);

  useEffect(() => {
    edlDirtyRef.current = edlDirty;
  }, [edlDirty]);

  const versions = useMemo(() => detail?.versions ?? [], [detail?.versions]);
  const activeVersion = useMemo(() => {
    if (versions.length === 0) return null;
    const targetId = detail?.activeVersionId ?? requestedVersionId;
    return versions.find((v) => v.id === targetId) ?? versions.find((v) => v.isPrimary) ?? versions[0];
  }, [versions, detail?.activeVersionId, requestedVersionId]);
  const isSecondaryVersion = Boolean(activeVersion && !activeVersion.isPrimary);

  const loadAll = useCallback(async (opts?: { preserveDirtyEdl?: boolean; versionId?: string | null }) => {
    if (!id) return;
    const targetVersionId = opts?.versionId !== undefined ? opts.versionId : requestedVersionId;
    try {
      const projectData = targetVersionId
        ? await getVideoProject(id, targetVersionId)
        : await getVideoProject(id);
      const resolvedVer = (projectData.versions ?? []).find(
        (v) => v.id === (projectData.activeVersionId ?? targetVersionId)
      );
      const historyData =
        resolvedVer && !resolvedVer.isPrimary
          ? await getVersionChatHistory(id, resolvedVer.id)
          : await getVideoChatHistory(id);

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
  }, [id, requestedVersionId]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  useEffect(() => {
    if (!detail) return;
    const status = detail.project.status;
    const anyClipBusy = (detail.sourceClips ?? []).some(
      (c) => c.status === "Uploading" || c.status === "Ingesting"
    );
    const anyVersionRendering = (detail.versions ?? []).some(
      (v) => v.status === "Rendering"
    );
    if (status !== "Ingesting" && status !== "Rendering" && !anyClipBusy && !anyVersionRendering) return;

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

    if (isSecondaryVersion && activeVersion) {
      await runStreamTurn((cb) => streamVersionChat(id, activeVersion.id, trimmed, cb));
    } else {
      await runStreamTurn((cb) => streamVideoChat(id, trimmed, cb));
    }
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
    if (isSecondaryVersion && activeVersion) {
      await runStreamTurn((cb) => answerVersionQuestions(id, activeVersion.id, batchId, answers, cb));
    } else {
      await runStreamTurn((cb) => answerVideoQuestions(id, batchId, answers, cb));
    }
  };

  const handleSaveTimelineEdl = useCallback(async () => {
    if (!id || !draftEdl) return;
    setSavingEdl(true);
    try {
      if (isSecondaryVersion && activeVersion) {
        await updateVersionEdl(id, activeVersion.id, draftEdl, "Manual timeline edit");
      } else {
        await updateVideoEdl(id, draftEdl, "Manual timeline edit");
      }
      setEdlDirty(false);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to save EDL.");
    } finally {
      setSavingEdl(false);
    }
  }, [id, draftEdl, isSecondaryVersion, activeVersion, loadAll]);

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
      if (isSecondaryVersion && activeVersion) {
        await restoreVersionEdlRevision(id, activeVersion.id, revNumber);
      } else {
        await restoreVideoEdlRevision(id, revNumber);
      }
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
      if (isSecondaryVersion && activeVersion) {
        await rebuildVersionBaselineEdl(id, activeVersion.id);
      } else {
        await rebuildVideoBaselineEdl(id);
      }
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
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(id, activeVersion.id, draftEdl, "Auto-saved before render");
        } else {
          await updateVideoEdl(id, draftEdl, "Auto-saved before render");
        }
        setEdlDirty(false);
      }
      if (isSecondaryVersion && activeVersion) {
        await triggerVersionRender(id, activeVersion.id);
      } else {
        await triggerVideoRender(id);
      }
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to start render.");
    } finally {
      setRenderingTrigger(false);
    }
  };

  const handleRenderSpecificVersion = async (versionId: string) => {
    if (!id || renderingTrigger) return;
    setRenderingTrigger(true);
    setError(null);
    try {
      if (activeVersion?.id === versionId && edlDirty && draftEdl) {
        if (isSecondaryVersion) {
          await updateVersionEdl(id, versionId, draftEdl, "Auto-saved before render");
        } else {
          await updateVideoEdl(id, draftEdl, "Auto-saved before render");
        }
        setEdlDirty(false);
      }
      await triggerVersionRender(id, versionId);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to start version render.");
    } finally {
      setRenderingTrigger(false);
    }
  };

  const handleBatchRender = async () => {
    if (!id || batchRendering) return;
    setBatchRendering(true);
    setError(null);
    try {
      if (edlDirty && draftEdl) {
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(id, activeVersion.id, draftEdl, "Auto-saved before batch render");
        } else {
          await updateVideoEdl(id, draftEdl, "Auto-saved before batch render");
        }
        setEdlDirty(false);
      }
      await triggerBatchVideoRender(id, { includeUpToDate: false });
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to start batch render.");
    } finally {
      setBatchRendering(false);
    }
  };

  const handleSelectVersion = (targetVersionId: string) => {
    if (activeVersion?.id === targetVersionId) return;
    if (edlDirty && !window.confirm("You have unsaved timeline changes on this version. Discard changes and switch version?")) {
      return;
    }

    setEdlDirty(false);
    setCurrentTimelineTime(0);
    const target = versions.find((v) => v.id === targetVersionId);
    if (target?.isPrimary) {
      const next = new URLSearchParams(searchParams);
      next.delete("version");
      setSearchParams(next);
    } else {
      setSearchParams({ version: targetVersionId });
    }
  };

  const handleCreateVersion = async (req: CreateVideoVersionRequest) => {
    if (!id) return;
    setCreatingVersion(true);
    setError(null);
    try {
      const created = await createVideoVersion(id, req);
      setCreateVersionOpen(false);
      setCreateVersionSource(null);
      setEdlDirty(false);
      setCurrentTimelineTime(0);
      setSearchParams({ version: created.id });
      await loadAll({ versionId: created.id });
    } finally {
      setCreatingVersion(false);
    }
  };

  const handleDeleteVersion = async (versionId: string) => {
    if (!id) return;
    const target = versions.find((v) => v.id === versionId);
    if (target && !window.confirm(`Delete version "${target.title}" and its rendered output?`)) {
      return;
    }

    setSavingEdl(true);
    setError(null);
    try {
      await deleteVideoVersion(id, versionId);
      if (activeVersion?.id === versionId) {
        const next = new URLSearchParams(searchParams);
        next.delete("version");
        setSearchParams(next);
        await loadAll({ versionId: null });
      } else {
        await loadAll();
      }
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to delete version.");
    } finally {
      setSavingEdl(false);
    }
  };

  const handleSaveSettings = async (payload: ProjectSettingsSavePayload) => {
    if (!id) return;
    setSavingSettings(true);
    setError(null);
    try {
      if (isSecondaryVersion && activeVersion && payload.versionPatch) {
        await updateVideoVersion(id, activeVersion.id, payload.versionPatch);
      } else if (payload.projectPatch) {
        await updateVideoProject(id, payload.projectPatch);
      }

      const edlBase = draftEdl ?? detail?.currentEdl ?? null;
      if (edlBase && payload.edlPatch) {
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(
            id,
            activeVersion.id,
            { ...edlBase, ...payload.edlPatch },
            "Updated version & output settings"
          );
        } else {
          await updateVideoEdl(
            id,
            { ...edlBase, ...payload.edlPatch },
            "Updated project & output settings"
          );
        }
        setEdlDirty(false);
      }
      setSettingsDialogOpen(false);
      await loadAll();
    } finally {
      setSavingSettings(false);
    }
  };

  const handleSaveMetadata = async (patch: { title: string; description: string }) => {
    if (!id) return;
    setSavingMetadata(true);
    setError(null);
    try {
      if (isSecondaryVersion && activeVersion) {
        await updateVideoVersion(id, activeVersion.id, {
          title: patch.title,
          description: patch.description,
        });
      } else {
        await updateVideoProject(id, {
          title: patch.title,
          description: patch.description,
        });
      }
      await loadAll({ preserveDirtyEdl: true });
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed saving title and description.");
      throw err;
    } finally {
      setSavingMetadata(false);
    }
  };

  const handleRegenerateMetadata = async (req?: RegenerateVideoMetadataRequest) => {
    if (!id) return;
    setRegeneratingMetadata(true);
    setError(null);
    try {
      if (isSecondaryVersion && activeVersion) {
        await regenerateVersionMetadata(id, activeVersion.id, req);
      } else {
        await regenerateVideoMetadata(id, req);
      }
      await loadAll({ preserveDirtyEdl: true });
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed generating title and description.");
    } finally {
      setRegeneratingMetadata(false);
    }
  };

  const handleUploadVisualImage = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file || !id) return;
    setUploadingVisual(true);
    setError(null);
    try {
      const asset = isSecondaryVersion && activeVersion
        ? await uploadVideoVisualAsset(id, file, undefined, activeVersion.id)
        : await uploadVideoVisualAsset(id, file);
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
  const activeAspectRatio = activeVersion?.aspectRatio ?? project.aspectRatio;
  const activeFramingMode = activeVersion?.framingMode ?? project.framingMode;
  const activeTargetDuration = activeVersion?.targetDurationSeconds ?? project.targetDurationSeconds;
  const activeStatusLabel = activeVersion ? activeVersion.status : project.status;
  const isActiveVersionRendering = activeVersion ? activeVersion.status === "Rendering" : project.status === "Rendering";
  const activeRenderPercent = activeVersion ? activeVersion.renderProgressPercent : project.renderProgressPercent;
  const pendingBatchCount = versions.filter(
    (v) => v.status !== "Rendering" && (v.status !== "Rendered" || v.needsReRender)
  ).length;
  const starterPrompts = activeVersion?.kind === "Short" ? SHORT_STARTER_CHAT_PROMPTS : STARTER_CHAT_PROMPTS;
  const activeDownloadName =
    activeVersion && !activeVersion.isPrimary
      ? `${project.title} - ${activeVersion.title}`
      : project.title;

  const canRender =
    Boolean(detail.currentEdl) &&
    project.status !== "Uploading" &&
    project.status !== "Ingesting" &&
    !isActiveVersionRendering &&
    !renderingTrigger;

  return (
    <Box sx={{ maxWidth: 1360, mx: "auto", p: { xs: 2, md: 3 } }} data-testid="video-studio-page">
      <Stack
        direction={{ xs: "column", sm: "row" }}
        justifyContent="space-between"
        alignItems={{ xs: "stretch", sm: "center" }}
        spacing={1.5}
        sx={{ mb: 1.5 }}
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
            <Chip label={activeStatusLabel} size="small" color="primary" />
            <Chip
              label={
                activeAspectRatio === "Auto"
                  ? "Auto"
                  : activeAspectRatio === "Portrait9x16"
                    ? "9:16"
                    : "16:9"
              }
              size="small"
              variant="outlined"
            />
            {activeVersion?.needsReRender && (
              <Chip label="Needs re-render" size="small" color="warning" variant="outlined" />
            )}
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
              download={`${activeDownloadName}.mp4`}
              data-testid="header-download-mp4-btn"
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
              download={`${activeDownloadName}.srt`}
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
              isActiveVersionRendering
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
            {isActiveVersionRendering
              ? `Rendering (${activeRenderPercent}%)`
              : edlDirty
                ? "Save & Render"
                : "Render Final Video"}
          </Button>
        </Stack>
      </Stack>

      {Boolean(detail.currentEdl || versions.length > 0) && (
        <Card variant="outlined" sx={{ mb: 2, borderRadius: 2.5 }} data-testid="version-switcher-bar">
          <CardContent sx={{ py: 1.25, "&:last-child": { pb: 1.25 } }}>
            <Stack
              direction={{ xs: "column", md: "row" }}
              justifyContent="space-between"
              alignItems={{ xs: "stretch", md: "center" }}
              spacing={1}
            >
              <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, mr: 0.5 }}>
                  Versions:
                </Typography>
                {versions.map((ver) => {
                  const isActive = ver.id === activeVersion?.id;
                  const ratioLabel = ver.aspectRatio === "Portrait9x16" ? "9:16" : "16:9";
                  const suffix =
                    ver.status === "Rendering"
                      ? ` · ${ver.renderProgressPercent}%`
                      : ver.needsReRender
                        ? " · Stale"
                        : ver.status === "Rendered"
                          ? " · Ready"
                          : "";
                  return (
                    <Chip
                      key={ver.id}
                      size="small"
                      clickable
                      label={`${ver.title} (${ratioLabel}${suffix})`}
                      color={isActive ? "primary" : ver.status === "Rendered" && !ver.needsReRender ? "success" : "default"}
                      variant={isActive ? "filled" : "outlined"}
                      onClick={() => handleSelectVersion(ver.id)}
                      data-testid={`version-chip-${ver.id}`}
                    />
                  );
                })}
              </Stack>

              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                <Button
                  size="small"
                  variant="outlined"
                  startIcon={<AddOutlinedIcon />}
                  disabled={!detail.currentEdl && versions.every((v) => v.currentEdlRevision === 0)}
                  onClick={() => {
                    setCreateVersionSource(activeVersion);
                    setCreateVersionOpen(true);
                  }}
                  data-testid="new-version-btn"
                >
                  New Version
                </Button>
                <Button
                  size="small"
                  variant="outlined"
                  startIcon={<AutoAwesomeOutlinedIcon />}
                  disabled={sendingChat || (!detail.currentEdl && versions.every((v) => v.currentEdlRevision === 0))}
                  onClick={() => void sendChatMessage(GENERATE_SHORTS_PROMPT)}
                  data-testid="generate-shorts-ai-btn"
                >
                  Generate Shorts (AI)
                </Button>
                {versions.length > 1 && (
                  <Button
                    size="small"
                    variant="contained"
                    startIcon={<QueuePlayNextOutlinedIcon />}
                    disabled={batchRendering || pendingBatchCount === 0}
                    onClick={() => void handleBatchRender()}
                    data-testid="render-all-versions-btn"
                  >
                    {batchRendering
                      ? "Queueing..."
                      : pendingBatchCount > 0
                        ? `Render All (${pendingBatchCount})`
                        : "All Rendered"}
                  </Button>
                )}
              </Stack>
            </Stack>
          </CardContent>
        </Card>
      )}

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

      {(uploadingRaw || project.status === "Ingesting" || isActiveVersionRendering || anyClipIngesting) && (
        <Box sx={{ mb: 2 }}>
          <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
            {uploadingRaw
              ? `Uploading ${uploadingLabel || "clip"}${uploadProgress ? ` (${uploadProgress.percent}%)` : "..."}`
              : anyClipIngesting && project.status === "ReadyForReview"
                ? `Ingesting additional clip (${sourceClips.find((c) => c.status === "Ingesting")?.statusMessage || "Analyzing & transcribing"})...`
                : activeVersion?.statusMessage || project.statusMessage || activeStatusLabel}
          </Typography>
          <LinearProgress
            variant={
              uploadingRaw && uploadProgress
                ? "determinate"
                : isActiveVersionRendering
                  ? "determinate"
                  : "indeterminate"
            }
            value={uploadingRaw && uploadProgress ? uploadProgress.percent : activeRenderPercent}
          />
        </Box>
      )}

      <VideoMetadataPanel
        title={isSecondaryVersion && activeVersion ? activeVersion.title : project.title}
        description={isSecondaryVersion && activeVersion ? activeVersion.description : project.description}
        versionLabel={
          isSecondaryVersion && activeVersion
            ? `${activeVersion.kind} · ${activeVersion.title}`
            : activeVersion?.title ?? "Main Edit"
        }
        isIngesting={project.status === "Ingesting" || anyClipIngesting}
        canGenerate={totalTranscriptLines > 0 && project.status !== "Uploading" && project.status !== "Ingesting"}
        saving={savingMetadata}
        regenerating={regeneratingMetadata}
        onSave={handleSaveMetadata}
        onRegenerate={handleRegenerateMetadata}
      />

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
            key={activeVersion?.id ?? project.id}
            signedProxyUrl={detail.signedProxyUrl}
            signedOutputUrl={detail.signedOutputUrl}
            edl={effectiveEdl}
            sourceClips={sourceClips}
            transcript={detail.transcript}
            projectAspectRatio={activeAspectRatio}
            projectFramingMode={activeFramingMode}
            visualAssets={detail.visualAssets}
            targetDurationSeconds={activeTargetDuration}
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
                      {isSecondaryVersion && activeVersion
                        ? `Editing "${activeVersion.title}" (${activeAspectRatio === "Portrait9x16" ? "9:16" : "16:9"}, target ${activeTargetDuration}s).`
                        : `Ask the producer to trim to ${Math.round(activeTargetDuration / 60)} minutes, add charts, or inspect retake clusters.`}
                    </Typography>
                    <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                      {starterPrompts.map((prompt) => (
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
          <Tab label={`Versions (${versions.length || 1})`} data-testid="studio-tab-versions" />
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
                  <Button
                    size="small"
                    variant="outlined"
                    startIcon={<AutoAwesomeOutlinedIcon />}
                    onClick={() => setMotionDialogOpen(true)}
                    data-testid="add-motion-graphic-btn"
                  >
                    Add Motion Graphic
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
                    const isMotion = asset.kind === "MotionGraphic" || Boolean(asset.mimeType?.startsWith("video/"));
                    const previewSrc = isMotion ? (asset.posterSignedUrl ?? asset.signedUrl) : asset.signedUrl;
                    return (
                      <Card key={asset.id} variant="outlined" sx={{ borderRadius: 2 }}>
                        {isMotion && !asset.posterSignedUrl ? (
                          <video
                            src={asset.signedUrl}
                            muted
                            loop
                            playsInline
                            className="w-full h-36 object-contain bg-black"
                          />
                        ) : (
                          <img
                            src={previewSrc}
                            alt={asset.title}
                            className="w-full h-36 object-contain bg-black"
                          />
                        )}
                        <CardContent sx={{ p: 1.5 }}>
                          <Stack direction="row" spacing={0.75} alignItems="center" justifyContent="space-between" sx={{ mb: 0.75 }}>
                            <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap">
                              <Chip size="small" label={isMotion ? "Motion" : asset.kind} color={isMotion ? "secondary" : "default"} />
                              {isMotion && asset.durationSeconds && (
                                <Typography variant="caption" color="text.secondary">
                                  {asset.durationSeconds.toFixed(1)}s WebM
                                </Typography>
                              )}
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

          {activeTab === 5 && (
            <VersionsPanel
              projectTitle={project.title}
              versions={versions}
              activeVersionId={activeVersion?.id}
              busy={savingEdl || renderingTrigger || batchRendering || creatingVersion}
              onSelectVersion={handleSelectVersion}
              onRenderVersion={(vid) => void handleRenderSpecificVersion(vid)}
              onBatchRender={() => void handleBatchRender()}
              onCreateVersion={(src) => {
                setCreateVersionSource(src ?? activeVersion);
                setCreateVersionOpen(true);
              }}
              onGenerateShortsWithAi={() => void sendChatMessage(GENERATE_SHORTS_PROMPT)}
              onDeleteVersion={(vid) => void handleDeleteVersion(vid)}
            />
          )}
        </CardContent>
      </Card>

      <AddLinkCardDialog
        open={linkCardDialogOpen}
        projectId={project.id}
        versionId={isSecondaryVersion ? activeVersion?.id : null}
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

      <AddMotionGraphicDialog
        open={motionDialogOpen}
        projectId={project.id}
        versionId={isSecondaryVersion ? activeVersion?.id : null}
        hasEdl={Boolean(effectiveEdl)}
        onClose={() => setMotionDialogOpen(false)}
        onCreated={(asset, opts) => {
          setDetail((prev) =>
            prev
              ? {
                  ...prev,
                  visualAssets: [...prev.visualAssets, asset],
                }
              : prev
          );
          if (opts.placeOnTimeline && effectiveEdl) {
            const { edl: nextEdl } = addOverlayToEdl(
              effectiveEdl,
              asset,
              currentTimelineTime,
              opts.layout
            );
            setDraftEdl(nextEdl);
            setEdlDirty(true);
          }
        }}
      />

      <ProjectSettingsDialog
        open={settingsDialogOpen}
        project={project}
        activeVersion={activeVersion}
        edl={effectiveEdl}
        saving={savingSettings}
        onClose={() => setSettingsDialogOpen(false)}
        onSave={handleSaveSettings}
      />

      <CreateVersionDialog
        open={createVersionOpen}
        versions={versions}
        defaultSourceVersion={createVersionSource ?? activeVersion}
        sourceEdl={effectiveEdl}
        playheadSeconds={currentTimelineTime}
        creating={creatingVersion}
        onClose={() => {
          setCreateVersionOpen(false);
          setCreateVersionSource(null);
        }}
        onCreate={handleCreateVersion}
      />
    </Box>
  );
};
