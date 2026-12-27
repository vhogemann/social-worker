import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import CircularProgress from "@mui/material/CircularProgress";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import Tooltip from "@mui/material/Tooltip";
import Typography from "@mui/material/Typography";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";
import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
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
  type VideoProjectDetailDto,
  type VideoVersionSummaryDto,
  type VideoVisualAssetDto,
} from "../../api/videos";
import { AddLinkCardDialog } from "./AddLinkCardDialog";
import { AddMotionGraphicDialog } from "./AddMotionGraphicDialog";
import { CaptionsPanel } from "./CaptionsPanel";
import { CreateVersionDialog } from "./CreateVersionDialog";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
import { ProjectSettingsDialog, type ProjectSettingsSavePayload } from "./ProjectSettingsDialog";
import { StudioAiChatPane } from "./StudioAiChatPane";
import { StudioClipsDrawer } from "./StudioClipsDrawer";
import { StudioHistoryDrawer } from "./StudioHistoryDrawer";
import { StudioLeftRail } from "./StudioLeftRail";
import { StudioResizeHandle } from "./StudioResizeHandle";
import { StudioTopBar } from "./StudioTopBar";
import { StudioVisualsDrawer } from "./StudioVisualsDrawer";
import { TimelineInspector, type TimelineSelection } from "./TimelineInspector";
import { TranscriptPanel } from "./TranscriptPanel";
import { VideoMetadataPanel } from "./VideoMetadataPanel";
import {
  addOverlayToEdl,
  buildTimelineSegments,
  mapSourceToTimeline,
  mapTimelineToSource,
  removeOverlayFromEdl,
  removeSegmentFromEdl,
  removeTextOverlayFromEdl,
  splitSegmentAtTimelineTime,
} from "./edlTimelineMath";
import { uploadVideoResumable, type UploadProgressInfo } from "./ResumableVideoUploader";
import { useEdlHistory } from "./useEdlHistory";
import { useStudioLayout } from "./useStudioLayout";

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

function isTypingOrDialogTarget(target: EventTarget | null): boolean {
  const el = (target as HTMLElement | null) ?? (document.activeElement as HTMLElement | null);
  if (!el) return false;
  const tag = el.tagName;
  if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || el.isContentEditable) {
    return true;
  }
  return Boolean(el.closest?.('[role="dialog"]'));
}

export const VideoStudioPage: React.FC = () => {
  const { id } = useParams<{ id: string }>();
  const navigate = useNavigate();
  const theme = useTheme();
  const isCompactViewport = useMediaQuery(theme.breakpoints.down("md"));
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedVersionId = searchParams.get("version");

  const uploadInputRef = useRef<HTMLInputElement>(null);
  const addClipFileInputRef = useRef<HTMLInputElement>(null);
  const addClipCameraInputRef = useRef<HTMLInputElement>(null);
  const visualImageInputRef = useRef<HTMLInputElement>(null);
  const edlDirtyRef = useRef(false);

  const layout = useStudioLayout();
  const edlHistory = useEdlHistory(null);

  const [detail, setDetail] = useState<VideoProjectDetailDto | null>(null);
  const [messages, setMessages] = useState<VideoAgentMessage[]>([]);
  const [questionBatches, setQuestionBatches] = useState<VideoAgentQuestionBatch[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [rightTab, setRightTab] = useState<"ai" | "inspector">("ai");
  const [selection, setSelection] = useState<TimelineSelection>(null);
  const [reorderWarning, setReorderWarning] = useState(false);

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
    edlDirtyRef.current = edlHistory.dirty;
  }, [edlHistory.dirty]);

  useEffect(() => {
    if (!edlHistory.dirty) {
      setReorderWarning(false);
    }
  }, [edlHistory.dirty]);

  const handleSelectionChange = useCallback(
    (next: TimelineSelection) => {
      setSelection((prev) => {
        if (next && (!prev || prev.kind !== next.kind || prev.id !== next.id)) {
          setRightTab("inspector");
          layout.setRightOpen(true);
        } else if (!next && prev) {
          setRightTab("ai");
        }
        return next;
      });
    },
    [layout]
  );

  const versions = useMemo(() => detail?.versions ?? [], [detail?.versions]);
  const activeVersion = useMemo(() => {
    if (versions.length === 0) return null;
    const targetId = detail?.activeVersionId ?? requestedVersionId;
    return versions.find((v) => v.id === targetId) ?? versions.find((v) => v.isPrimary) ?? versions[0];
  }, [versions, detail?.activeVersionId, requestedVersionId]);
  const isSecondaryVersion = Boolean(activeVersion && !activeVersion.isPrimary);

  const resetEdlHistory = edlHistory.reset;

  const loadAll = useCallback(
    async (opts?: { preserveDirtyEdl?: boolean; versionId?: string | null }) => {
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
          resetEdlHistory(projectData.currentEdl ?? null);
        }
        setMessages(historyData.messages);
        setQuestionBatches(historyData.questionBatches);
        setError(null);
      } catch (err: unknown) {
        setError(err instanceof Error ? err.message : "Failed to load Video Studio.");
      } finally {
        setLoading(false);
      }
    },
    [id, requestedVersionId, resetEdlHistory]
  );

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

  const effectiveEdl = edlHistory.edl ?? detail?.currentEdl ?? null;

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
    setRightTab("ai");
    layout.setRightOpen(true);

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
    if (!id || !edlHistory.edl) return;
    setSavingEdl(true);
    try {
      if (isSecondaryVersion && activeVersion) {
        await updateVersionEdl(id, activeVersion.id, edlHistory.edl, "Manual timeline edit");
      } else {
        await updateVideoEdl(id, edlHistory.edl, "Manual timeline edit");
      }
      resetEdlHistory(edlHistory.edl);
      await loadAll();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to save EDL.");
    } finally {
      setSavingEdl(false);
    }
  }, [id, edlHistory.edl, isSecondaryVersion, activeVersion, resetEdlHistory, loadAll]);

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      const lower = e.key.toLowerCase();
      const mod = e.ctrlKey || e.metaKey;

      if (mod && lower === "s") {
        if (!edlHistory.dirty || savingEdl || !edlHistory.edl) return;
        e.preventDefault();
        void handleSaveTimelineEdl();
        return;
      }

      if (isTypingOrDialogTarget(e.target)) return;

      if (mod && lower === "z" && !e.shiftKey) {
        if (!edlHistory.canUndo || savingEdl) return;
        e.preventDefault();
        edlHistory.undo();
        return;
      }

      if ((mod && lower === "z" && e.shiftKey) || (mod && lower === "y")) {
        if (!edlHistory.canRedo || savingEdl) return;
        e.preventDefault();
        edlHistory.redo();
        return;
      }

      if (e.key === "Escape") {
        if (selection) {
          e.preventDefault();
          handleSelectionChange(null);
        }
        return;
      }

      if (mod || e.altKey || !effectiveEdl || savingEdl) return;

      if (lower === "s") {
        const blocks = buildTimelineSegments(effectiveEdl);
        const selectedMatch =
          selection?.kind === "segment"
            ? blocks.find((b) => b.segment.id === selection.id)
            : null;
        const targetBlock =
          selectedMatch &&
          currentTimelineTime > selectedMatch.timelineStart + 0.1 &&
          currentTimelineTime < selectedMatch.timelineEnd - 0.1
            ? selectedMatch
            : blocks.find(
                (b) =>
                  currentTimelineTime > b.timelineStart + 0.1 &&
                  currentTimelineTime < b.timelineEnd - 0.1
              );
        if (!targetBlock) return;
        const splitResult = splitSegmentAtTimelineTime(
          effectiveEdl,
          targetBlock.segment.id,
          currentTimelineTime
        );
        if (!splitResult) return;
        e.preventDefault();
        edlHistory.applyChange(splitResult.edl);
        handleSelectionChange({ kind: "segment", id: splitResult.rightId });
        return;
      }

      if ((e.key === "Delete" || e.key === "Backspace") && selection) {
        e.preventDefault();
        if (selection.kind === "overlay") {
          edlHistory.applyChange(removeOverlayFromEdl(effectiveEdl, selection.id));
          handleSelectionChange(null);
        } else if (selection.kind === "text") {
          edlHistory.applyChange(removeTextOverlayFromEdl(effectiveEdl, selection.id));
          handleSelectionChange(null);
        } else if (selection.kind === "segment" && effectiveEdl.segments.length > 1) {
          edlHistory.applyChange(removeSegmentFromEdl(effectiveEdl, selection.id));
          handleSelectionChange(null);
        }
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [
    edlHistory,
    savingEdl,
    effectiveEdl,
    selection,
    currentTimelineTime,
    handleSaveTimelineEdl,
    handleSelectionChange,
  ]);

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
      if (edlHistory.dirty && edlHistory.edl) {
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(id, activeVersion.id, edlHistory.edl, "Auto-saved before render");
        } else {
          await updateVideoEdl(id, edlHistory.edl, "Auto-saved before render");
        }
        resetEdlHistory(edlHistory.edl);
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
      if (activeVersion?.id === versionId && edlHistory.dirty && edlHistory.edl) {
        if (isSecondaryVersion) {
          await updateVersionEdl(id, versionId, edlHistory.edl, "Auto-saved before render");
        } else {
          await updateVideoEdl(id, edlHistory.edl, "Auto-saved before render");
        }
        resetEdlHistory(edlHistory.edl);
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
      if (edlHistory.dirty && edlHistory.edl) {
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(id, activeVersion.id, edlHistory.edl, "Auto-saved before batch render");
        } else {
          await updateVideoEdl(id, edlHistory.edl, "Auto-saved before batch render");
        }
        resetEdlHistory(edlHistory.edl);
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
    if (
      edlHistory.dirty &&
      !window.confirm("You have unsaved timeline changes on this version. Discard changes and switch version?")
    ) {
      return;
    }

    edlHistory.discard();
    setSelection(null);
    setRightTab("ai");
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
      edlHistory.discard();
      setSelection(null);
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

      const edlBase = effectiveEdl;
      if (edlBase && payload.edlPatch) {
        const merged = { ...edlBase, ...payload.edlPatch };
        if (isSecondaryVersion && activeVersion) {
          await updateVersionEdl(id, activeVersion.id, merged, "Updated version & output settings");
        } else {
          await updateVideoEdl(id, merged, "Updated project & output settings");
        }
        resetEdlHistory(merged);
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
      const asset =
        isSecondaryVersion && activeVersion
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
      layout.openLeftTab("visuals");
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

  const handleDropVisualAsset = (assetId: string, timelineSeconds: number) => {
    if (!effectiveEdl || !detail) return;
    const asset = detail.visualAssets.find((a) => a.id === assetId);
    if (!asset) return;
    const { edl: nextEdl, added } = addOverlayToEdl(effectiveEdl, asset, timelineSeconds);
    edlHistory.applyChange(nextEdl);
    handleSelectionChange({ kind: "overlay", id: added.id });
  };

  const handlePlaceVisualAtPlayhead = (asset: VideoVisualAssetDto) => {
    if (!effectiveEdl) return;
    const { edl: nextEdl, added } = addOverlayToEdl(effectiveEdl, asset, currentTimelineTime);
    edlHistory.applyChange(nextEdl);
    handleSelectionChange({ kind: "overlay", id: added.id });
  };

  if (loading) {
    return (
      <Box sx={{ display: "flex", alignItems: "center", justifyContent: "center", height: "100%", py: 8 }}>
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
  const ingestingClipMessage = sourceClips.find((c) => c.status === "Ingesting")?.statusMessage;
  const failedClipId = sourceClips.find((c) => c.status === "Failed")?.id ?? null;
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
  const canCreateVersions = Boolean(detail.currentEdl || versions.some((v) => v.currentEdlRevision > 0));
  const canAddMedia =
    !uploadingRaw && project.status !== "Uploading" && project.status !== "Rendering";
  const canRebuildBaseline =
    !savingEdl &&
    Boolean(project.sourceDurationSeconds) &&
    project.status !== "Uploading" &&
    project.status !== "Ingesting" &&
    !isActiveVersionRendering;
  const canRender =
    Boolean(detail.currentEdl) &&
    project.status !== "Uploading" &&
    project.status !== "Ingesting" &&
    !isActiveVersionRendering &&
    !renderingTrigger;

  const emptyChatHint =
    isSecondaryVersion && activeVersion
      ? `Editing "${activeVersion.title}" (${activeAspectRatio === "Portrait9x16" ? "9:16" : "16:9"}, target ${activeTargetDuration}s).`
      : `Ask the producer to trim to ${Math.round(activeTargetDuration / 60)} minutes, add charts, motion graphics, or inspect retake clusters.`;

  const renderLeftDrawerContent = () => {
    switch (layout.leftTab) {
      case "transcript":
        return (
          <TranscriptPanel
            edl={effectiveEdl}
            sourceClips={sourceClips}
            transcript={detail.transcript}
            retakeClusters={detail.retakeClusters}
            currentClipId={currentClipId}
            currentSourceTime={currentSourceTime}
            onSeekSource={handleSeekFromTranscript}
          />
        );
      case "visuals":
        return (
          <StudioVisualsDrawer
            visualAssets={detail.visualAssets}
            edl={effectiveEdl}
            uploadingVisual={uploadingVisual}
            busyAssetId={busyAssetId}
            onTriggerUploadImage={() => visualImageInputRef.current?.click()}
            onOpenLinkCardDialog={() => setLinkCardDialogOpen(true)}
            onOpenMotionDialog={() => setMotionDialogOpen(true)}
            onPlaceAtPlayhead={handlePlaceVisualAtPlayhead}
            onSeekTimeline={triggerSeekTimeline}
            onDeleteAsset={(assetId) => void handleDeleteVisualAsset(assetId)}
          />
        );
      case "captions":
        return (
          <CaptionsPanel
            edl={effectiveEdl}
            sourceClips={sourceClips}
            transcript={detail.transcript}
            signedSubtitlesUrl={detail.signedSubtitlesUrl}
            saving={savingEdl}
            onChangeEdl={edlHistory.applyChange}
            onSeekTimeline={triggerSeekTimeline}
          />
        );
      case "clips":
        return (
          <StudioClipsDrawer
            sourceClips={sourceClips}
            edl={effectiveEdl}
            defaultClipId={defaultClipId}
            savingEdl={savingEdl}
            canAddMedia={canAddMedia}
            editingClipId={editingClipId}
            editingClipTitle={editingClipTitle}
            onStartEditClip={(clipId, title) => {
              setEditingClipId(clipId);
              setEditingClipTitle(title);
            }}
            onChangeEditingTitle={setEditingClipTitle}
            onSaveClipTitle={(clipId) => void handleSaveClipTitle(clipId)}
            onCancelEditClip={() => setEditingClipId(null)}
            onRetryClipIngest={(clipId) => void handleRetryClipIngest(clipId)}
            onDeleteClip={(clipId) => void handleDeleteClip(clipId)}
            onSeekTimeline={triggerSeekTimeline}
            onTriggerAddClip={() => addClipFileInputRef.current?.click()}
            onTriggerRecordClip={() => addClipCameraInputRef.current?.click()}
          />
        );
      case "details":
        return (
          <VideoMetadataPanel
            compact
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
        );
      case "history":
        return (
          <StudioHistoryDrawer
            projectTitle={project.title}
            versions={versions}
            activeVersionId={activeVersion?.id}
            revisions={detail.revisions}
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
            onRestoreRevision={(rev) => void handleRestoreRevision(rev)}
          />
        );
      default:
        return null;
    }
  };

  const rightPaneContent = (
    <Box
      data-testid="studio-right-pane"
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        minHeight: 0,
        bgcolor: "background.paper",
        overflow: "hidden",
      }}
    >
      <Stack
        direction="row"
        alignItems="center"
        justifyContent="space-between"
        sx={{ borderBottom: 1, borderColor: "divider", flexShrink: 0, pr: 0.5 }}
      >
        <Tabs
          value={rightTab}
          onChange={(_, v: "ai" | "inspector") => setRightTab(v)}
          sx={{ minHeight: 40, flex: 1 }}
        >
          <Tab
            value="ai"
            label="AI Producer"
            data-testid="studio-right-tab-ai"
            sx={{ minHeight: 40, py: 0.75, fontSize: 12, textTransform: "none" }}
          />
          <Tab
            value="inspector"
            label={selection ? "Inspector •" : "Inspector"}
            data-testid="studio-right-tab-inspector"
            sx={{ minHeight: 40, py: 0.75, fontSize: 12, textTransform: "none" }}
          />
        </Tabs>
        {!isCompactViewport && (
          <Tooltip title="Collapse right pane">
            <IconButton
              size="small"
              aria-label="Collapse right pane"
              onClick={() => layout.setRightOpen(false)}
              data-testid="studio-right-collapse-btn"
            >
              <ChevronRightIcon fontSize="small" />
            </IconButton>
          </Tooltip>
        )}
      </Stack>

      <Box sx={{ flex: 1, minHeight: 0, overflow: "hidden" }}>
        {rightTab === "ai" ? (
          <StudioAiChatPane
            messages={messages}
            questionBatches={questionBatches}
            streamingText={streamingText}
            activeTools={activeTools}
            sendingChat={sendingChat}
            chatInput={chatInput}
            emptyHint={emptyChatHint}
            starterPrompts={starterPrompts}
            onChatInputChange={setChatInput}
            onSendChat={handleSendChat}
            onSendPrompt={(prompt) => void sendChatMessage(prompt)}
            onAnswerQuestions={handleAnswerQuestions}
          />
        ) : (
          <Box className="studio-scroll" sx={{ height: "100%", overflowY: "auto", p: 1.5 }}>
            <TimelineInspector
              compact
              edl={effectiveEdl}
              selection={selection}
              sourceClips={sourceClips}
              visualAssets={detail.visualAssets}
              sourceDurationSeconds={project.sourceDurationSeconds}
              currentTime={currentTimelineTime}
              saving={savingEdl}
              reorderWarning={reorderWarning}
              onDismissReorderWarning={() => setReorderWarning(false)}
              onReorderAffectedOverlays={() => setReorderWarning(true)}
              onSelect={handleSelectionChange}
              onSeekTimeline={triggerSeekTimeline}
              onChangeEdl={edlHistory.applyChange}
            />
          </Box>
        )}
      </Box>
    </Box>
  );

  return (
    <Box
      data-testid="video-studio-page"
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        width: "100%",
        minHeight: 0,
        overflow: isCompactViewport ? "auto" : "hidden",
        bgcolor: "background.default",
      }}
    >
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
      <input
        ref={visualImageInputRef}
        type="file"
        accept="image/png,image/jpeg,image/webp,image/gif"
        className="hidden"
        onChange={handleUploadVisualImage}
        data-testid="upload-visual-image-input"
      />
      <input
        ref={uploadInputRef}
        type="file"
        accept="video/*"
        className="hidden"
        onChange={handleUploadRaw}
      />

      <StudioTopBar
        project={project}
        versions={versions}
        activeVersion={activeVersion}
        activeAspectRatio={activeAspectRatio}
        activeStatusLabel={activeStatusLabel}
        activeDownloadName={activeDownloadName}
        signedOutputUrl={detail.signedOutputUrl}
        signedSubtitlesUrl={detail.signedSubtitlesUrl}
        edlDirty={edlHistory.dirty}
        canRender={canRender}
        canCreateVersions={canCreateVersions}
        canRebuildBaseline={canRebuildBaseline}
        uploadingRaw={uploadingRaw}
        uploadingLabel={uploadingLabel}
        uploadPercent={uploadProgress?.percent ?? null}
        anyClipIngesting={anyClipIngesting}
        ingestingClipMessage={ingestingClipMessage}
        isActiveVersionRendering={isActiveVersionRendering}
        activeRenderPercent={activeRenderPercent}
        failedClipId={failedClipId}
        savingEdl={savingEdl}
        sendingChat={sendingChat}
        batchRendering={batchRendering}
        pendingBatchCount={pendingBatchCount}
        rightOpen={layout.rightOpen}
        onBack={() => navigate("/videos")}
        onOpenDetails={() => layout.openLeftTab("details")}
        onSelectVersion={handleSelectVersion}
        onOpenNewVersion={() => {
          setCreateVersionSource(activeVersion);
          setCreateVersionOpen(true);
        }}
        onGenerateShortsAi={() => void sendChatMessage(GENERATE_SHORTS_PROMPT)}
        onBatchRender={() => void handleBatchRender()}
        onRetryFailedClip={(clipId) => void handleRetryClipIngest(clipId)}
        onOpenMotionDialog={() => setMotionDialogOpen(true)}
        onOpenLinkCardDialog={() => setLinkCardDialogOpen(true)}
        onTriggerUploadImage={() => visualImageInputRef.current?.click()}
        onTriggerAddClip={() => addClipFileInputRef.current?.click()}
        onTriggerRecordClip={() => addClipCameraInputRef.current?.click()}
        onRender={() => void handleRender()}
        onOpenSettings={() => setSettingsDialogOpen(true)}
        onRebuildBaseline={() => void handleRebuildBaseline()}
        onToggleRightPane={() => layout.setRightOpen(!layout.rightOpen)}
      />

      {error && (
        <Alert severity="error" onClose={() => setError(null)} sx={{ borderRadius: 0, py: 0.5, flexShrink: 0 }}>
          {error}
        </Alert>
      )}

      {project.status === "Uploading" && (
        <Stack
          direction={{ xs: "column", sm: "row" }}
          justifyContent="space-between"
          alignItems="center"
          spacing={1}
          sx={{
            px: 2,
            py: 1,
            flexShrink: 0,
            bgcolor: "action.hover",
            borderBottom: 1,
            borderColor: "divider",
          }}
        >
          <Typography variant="caption" color="text.secondary">
            Source video pending — upload your raw recording to generate the proxy preview, silence cuts, and transcript.
          </Typography>
          <Button
            size="small"
            variant="contained"
            startIcon={<UploadFileOutlinedIcon fontSize="small" />}
            onClick={() => uploadInputRef.current?.click()}
            disabled={uploadingRaw}
          >
            {uploadingRaw && uploadProgress ? `Uploading ${uploadProgress.percent}%` : "Upload Raw Video"}
          </Button>
        </Stack>
      )}

      {isCompactViewport ? (
        <Stack spacing={1.5} sx={{ p: 1.5 }}>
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
          <EdlTimeline
            edl={effectiveEdl}
            sourceClips={sourceClips}
            visualAssets={detail.visualAssets}
            waveformPeaks={detail.waveformPeaks}
            sourceDurationSeconds={project.sourceDurationSeconds}
            currentTime={currentTimelineTime}
            dirty={edlHistory.dirty}
            saving={savingEdl}
            selection={selection}
            onSelectionChange={handleSelectionChange}
            renderInlineInspector={false}
            canUndo={edlHistory.canUndo}
            canRedo={edlHistory.canRedo}
            onUndo={edlHistory.undo}
            onRedo={edlHistory.redo}
            onDropVisualAsset={handleDropVisualAsset}
            onSeekTimeline={triggerSeekTimeline}
            onChangeEdl={edlHistory.applyChange}
            onSaveEdl={handleSaveTimelineEdl}
            onDiscardEdl={edlHistory.discard}
          />
          <Box sx={{ height: 420, border: 1, borderColor: "divider", borderRadius: 2, overflow: "hidden" }}>
            {rightPaneContent}
          </Box>
          <Box sx={{ border: 1, borderColor: "divider", borderRadius: 2, overflow: "hidden", minHeight: 320 }}>
            <StudioLeftRail
              activeTab={layout.leftTab ?? "transcript"}
              onToggleTab={layout.toggleLeftTab}
              drawerWidth={Math.max(240, layout.leftWidth)}
              onCloseDrawer={layout.closeLeftDrawer}
            >
              {renderLeftDrawerContent()}
            </StudioLeftRail>
          </Box>
        </Stack>
      ) : (
        <>
          <Box
            sx={{
              flex: 1,
              minHeight: 0,
              display: "flex",
              overflow: "hidden",
              position: "relative",
            }}
          >
            <StudioLeftRail
              activeTab={layout.leftTab}
              onToggleTab={layout.toggleLeftTab}
              drawerWidth={layout.leftWidth}
              onCloseDrawer={layout.closeLeftDrawer}
            >
              {renderLeftDrawerContent()}
            </StudioLeftRail>

            {layout.leftTab && (
              <StudioResizeHandle
                orientation="vertical"
                ariaLabel="Resize left drawer"
                testId="studio-resize-left"
                onResize={(dx) => layout.setLeftWidth(layout.leftWidth + dx)}
              />
            )}

            <Box
              sx={{
                flex: 1,
                minWidth: 0,
                minHeight: 0,
                position: "relative",
                overflow: "hidden",
              }}
            >
              <EdlPreviewPlayer
                key={activeVersion?.id ?? project.id}
                studioMode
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

              {!layout.rightOpen && (
                <Tooltip title="Open AI Producer / Inspector">
                  <IconButton
                    size="small"
                    aria-label="Open right pane"
                    onClick={() => layout.setRightOpen(true)}
                    data-testid="studio-right-expand-btn"
                    sx={{
                      position: "absolute",
                      top: 10,
                      right: 10,
                      bgcolor: "background.paper",
                      border: 1,
                      borderColor: "divider",
                      "&:hover": { bgcolor: "action.hover" },
                    }}
                  >
                    <ChevronLeftIcon fontSize="small" />
                  </IconButton>
                </Tooltip>
              )}
            </Box>

            {layout.rightOpen && (
              <>
                <StudioResizeHandle
                  orientation="vertical"
                  ariaLabel="Resize right pane"
                  testId="studio-resize-right"
                  onResize={(dx) => layout.setRightWidth(layout.rightWidth - dx)}
                />
                <Box sx={{ width: layout.rightWidth, height: "100%", minHeight: 0, flexShrink: 0 }}>
                  {rightPaneContent}
                </Box>
              </>
            )}
          </Box>

          <StudioResizeHandle
            orientation="horizontal"
            ariaLabel="Resize timeline height"
            testId="studio-resize-timeline"
            onResize={(dy) => layout.setTimelineHeight(layout.timelineHeight - dy)}
          />

          <Box sx={{ height: layout.timelineHeight, flexShrink: 0, overflow: "hidden" }}>
            <EdlTimeline
              docked
              edl={effectiveEdl}
              sourceClips={sourceClips}
              visualAssets={detail.visualAssets}
              waveformPeaks={detail.waveformPeaks}
              sourceDurationSeconds={project.sourceDurationSeconds}
              currentTime={currentTimelineTime}
              dirty={edlHistory.dirty}
              saving={savingEdl}
              selection={selection}
              onSelectionChange={handleSelectionChange}
              renderInlineInspector={false}
              canUndo={edlHistory.canUndo}
              canRedo={edlHistory.canRedo}
              onUndo={edlHistory.undo}
              onRedo={edlHistory.redo}
              onDropVisualAsset={handleDropVisualAsset}
              onSeekTimeline={triggerSeekTimeline}
              onChangeEdl={edlHistory.applyChange}
              onSaveEdl={handleSaveTimelineEdl}
              onDiscardEdl={edlHistory.discard}
            />
          </Box>
        </>
      )}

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
            const { edl: nextEdl, added } = addOverlayToEdl(
              effectiveEdl,
              asset,
              currentTimelineTime,
              targetLayout
            );
            edlHistory.applyChange(nextEdl);
            handleSelectionChange({ kind: "overlay", id: added.id });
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
            const { edl: nextEdl, added } = addOverlayToEdl(
              effectiveEdl,
              asset,
              currentTimelineTime,
              opts.layout
            );
            edlHistory.applyChange(nextEdl);
            handleSelectionChange({ kind: "overlay", id: added.id });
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
