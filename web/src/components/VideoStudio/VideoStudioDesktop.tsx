import React, { useEffect, useRef, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import Tooltip from "@mui/material/Tooltip";
import Typography from "@mui/material/Typography";
import ChevronLeftIcon from "@mui/icons-material/ChevronLeft";
import ChevronRightIcon from "@mui/icons-material/ChevronRight";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import { CaptionsPanel } from "./CaptionsPanel";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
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
  GENERATE_SHORTS_PROMPT,
  type VideoStudioController,
} from "./useVideoStudioController";

function isTypingOrDialogTarget(target: EventTarget | null): boolean {
  const el = (target as HTMLElement | null) ?? (document.activeElement as HTMLElement | null);
  if (!el) return false;
  const tag = el.tagName;
  if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || el.isContentEditable) {
    return true;
  }
  return Boolean(el.closest?.('[role="dialog"]'));
}

export interface VideoStudioDesktopProps {
  controller: VideoStudioController;
  onSwitchToMobile?: () => void;
}

export const VideoStudioDesktop: React.FC<VideoStudioDesktopProps> = ({
  controller,
  onSwitchToMobile,
}) => {
  const [rightTab, setRightTab] = useState<"ai" | "inspector">("ai");
  const prevSelectionRef = useRef<TimelineSelection>(controller.selection);
  const prevAiFocusSeqRef = useRef(controller.aiFocusSeq);

  const {
    detail,
    layout,
    edlHistory,
    effectiveEdl,
    selection,
    setSelection,
    savingEdl,
    error,
    setError,
    sourceClips,
    defaultClipId,
    activeVersion,
    isSecondaryVersion,
    versions,
    activeAspectRatio,
    activeFramingMode,
    activeTargetDuration,
    activeStatusLabel,
    activeDownloadName,
    activeRenderPercent,
    isActiveVersionRendering,
    pendingBatchCount,
    starterPrompts,
    emptyChatHint,
    currentTimelineTime,
    currentClipId,
    currentSourceTime,
    totalTranscriptLines,
    anyClipIngesting,
    ingestingClipMessage,
    failedClipId,
    canCreateVersions,
    canAddMedia,
    canRebuildBaseline,
    canRender,
    handleSaveTimelineEdl,
    handleSplitAtPlayhead,
    handleDeleteSelection,
  } = controller;

  useEffect(() => {
    const prev = prevSelectionRef.current;
    if (selection && (!prev || prev.kind !== selection.kind || prev.id !== selection.id)) {
      setRightTab("inspector");
      layout.setRightOpen(true);
    } else if (!selection && prev) {
      setRightTab("ai");
    }
    prevSelectionRef.current = selection;
  }, [selection, layout]);

  useEffect(() => {
    if (controller.aiFocusSeq !== prevAiFocusSeqRef.current) {
      prevAiFocusSeqRef.current = controller.aiFocusSeq;
      setRightTab("ai");
      layout.setRightOpen(true);
    }
  }, [controller.aiFocusSeq, layout]);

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
          setSelection(null);
        }
        return;
      }

      if (mod || e.altKey || !effectiveEdl || savingEdl) return;

      if (lower === "s") {
        if (handleSplitAtPlayhead()) {
          e.preventDefault();
        }
        return;
      }

      if ((e.key === "Delete" || e.key === "Backspace") && selection) {
        e.preventDefault();
        handleDeleteSelection();
      }
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, [
    edlHistory,
    savingEdl,
    effectiveEdl,
    selection,
    setSelection,
    handleSaveTimelineEdl,
    handleSplitAtPlayhead,
    handleDeleteSelection,
  ]);

  if (!detail) return null;
  const { project } = detail;

  const renderLeftDrawerContent = () => {
    switch (layout.leftTab) {
      case "transcript":
        return (
          <TranscriptPanel
            edl={effectiveEdl}
            sourceClips={sourceClips}
            transcript={detail.transcript}
            retakeClusters={detail.retakeClusters}
            speakerNames={detail.speakerNames}
            currentClipId={currentClipId}
            currentSourceTime={currentSourceTime}
            onSeekSource={controller.handleSeekFromTranscript}
            onUpdateSpeakerNames={controller.handleUpdateSpeakerNames}
          />
        );
      case "visuals":
        return (
          <StudioVisualsDrawer
            visualAssets={detail.visualAssets}
            edl={effectiveEdl}
            uploadingVisual={controller.uploadingVisual}
            busyAssetId={controller.busyAssetId}
            onTriggerUploadImage={() => controller.visualImageInputRef.current?.click()}
            onOpenLinkCardDialog={() => controller.setLinkCardDialogOpen(true)}
            onOpenMotionDialog={() => controller.setMotionDialogOpen(true)}
            onPlaceAtPlayhead={controller.handlePlaceVisualAtPlayhead}
            onSeekTimeline={controller.triggerSeekTimeline}
            onDeleteAsset={(assetId) => void controller.handleDeleteVisualAsset(assetId)}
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
            onSeekTimeline={controller.triggerSeekTimeline}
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
            editingClipId={controller.editingClipId}
            editingClipTitle={controller.editingClipTitle}
            onStartEditClip={(clipId, title) => {
              controller.setEditingClipId(clipId);
              controller.setEditingClipTitle(title);
            }}
            onChangeEditingTitle={controller.setEditingClipTitle}
            onSaveClipTitle={(clipId) => void controller.handleSaveClipTitle(clipId)}
            onCancelEditClip={() => controller.setEditingClipId(null)}
            onRetryClipIngest={(clipId) => void controller.handleRetryClipIngest(clipId)}
            onDeleteClip={(clipId) => void controller.handleDeleteClip(clipId)}
            onSeekTimeline={controller.triggerSeekTimeline}
            onTriggerAddClip={() => controller.addClipFileInputRef.current?.click()}
            onTriggerRecordClip={() => controller.addClipCameraInputRef.current?.click()}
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
            saving={controller.savingMetadata}
            regenerating={controller.regeneratingMetadata}
            onSave={controller.handleSaveMetadata}
            onRegenerate={controller.handleRegenerateMetadata}
          />
        );
      case "history":
        return (
          <StudioHistoryDrawer
            projectTitle={project.title}
            versions={versions}
            activeVersionId={activeVersion?.id}
            revisions={detail.revisions}
            busy={savingEdl || controller.renderingTrigger || controller.batchRendering || controller.creatingVersion}
            onSelectVersion={controller.handleSelectVersion}
            onRenderVersion={(vid) => void controller.handleRenderSpecificVersion(vid)}
            onBatchRender={() => void controller.handleBatchRender()}
            onCreateVersion={(src) => {
              controller.setCreateVersionSource(src ?? activeVersion);
              controller.setCreateVersionOpen(true);
            }}
            onGenerateShortsWithAi={() => void controller.sendChatMessage(GENERATE_SHORTS_PROMPT)}
            onDeleteVersion={(vid) => void controller.handleDeleteVersion(vid)}
            onRestoreRevision={(rev) => void controller.handleRestoreRevision(rev)}
          />
        );
      default:
        return null;
    }
  };

  return (
    <Box
      data-testid="video-studio-page"
      sx={{
        display: "flex",
        flexDirection: "column",
        height: "100%",
        width: "100%",
        minHeight: 0,
        overflow: "hidden",
        bgcolor: "background.default",
      }}
    >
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
        uploadingRaw={controller.uploadingRaw}
        uploadingLabel={controller.uploadingLabel}
        uploadPercent={controller.uploadProgress?.percent ?? null}
        anyClipIngesting={anyClipIngesting}
        ingestingClipMessage={ingestingClipMessage}
        isActiveVersionRendering={isActiveVersionRendering}
        activeRenderPercent={activeRenderPercent}
        failedClipId={failedClipId}
        savingEdl={savingEdl}
        sendingChat={controller.sendingChat}
        batchRendering={controller.batchRendering}
        pendingBatchCount={pendingBatchCount}
        rightOpen={layout.rightOpen}
        onBack={() => controller.navigate("/videos")}
        onOpenDetails={() => layout.openLeftTab("details")}
        onSelectVersion={controller.handleSelectVersion}
        onOpenNewVersion={() => {
          controller.setCreateVersionSource(activeVersion);
          controller.setCreateVersionOpen(true);
        }}
        onGenerateShortsAi={() => void controller.sendChatMessage(GENERATE_SHORTS_PROMPT)}
        onBatchRender={() => void controller.handleBatchRender()}
        onRetryFailedClip={(clipId) => void controller.handleRetryClipIngest(clipId)}
        onOpenMotionDialog={() => controller.setMotionDialogOpen(true)}
        onOpenLinkCardDialog={() => controller.setLinkCardDialogOpen(true)}
        onTriggerUploadImage={() => controller.visualImageInputRef.current?.click()}
        onTriggerAddClip={() => controller.addClipFileInputRef.current?.click()}
        onTriggerRecordClip={() => controller.addClipCameraInputRef.current?.click()}
        onRender={() => void controller.handleRender()}
        onOpenSettings={() => controller.setSettingsDialogOpen(true)}
        onRebuildBaseline={() => void controller.handleRebuildBaseline()}
        onToggleRightPane={() => layout.setRightOpen(!layout.rightOpen)}
        onSwitchToMobile={onSwitchToMobile}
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
            onClick={() => controller.uploadInputRef.current?.click()}
            disabled={controller.uploadingRaw}
          >
            {controller.uploadingRaw && controller.uploadProgress
              ? `Uploading ${controller.uploadProgress.percent}%`
              : "Upload Raw Video"}
          </Button>
        </Stack>
      )}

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
            seekSourceSeconds={controller.seekSource}
            seekTimelineSeconds={controller.seekTimeline}
            onTimelineTimeChange={controller.handleTimelineTimeChange}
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
                </Stack>

                <Box sx={{ flex: 1, minHeight: 0, overflow: "hidden" }}>
                  {rightTab === "ai" ? (
                    <StudioAiChatPane
                      messages={controller.messages}
                      questionBatches={controller.questionBatches}
                      streamingText={controller.streamingText}
                      activeTools={controller.activeTools}
                      sendingChat={controller.sendingChat}
                      chatInput={controller.chatInput}
                      emptyHint={emptyChatHint}
                      starterPrompts={starterPrompts}
                      onChatInputChange={controller.setChatInput}
                      onSendChat={controller.handleSendChat}
                      onSendPrompt={(prompt) => void controller.sendChatMessage(prompt)}
                      onAnswerQuestions={controller.handleAnswerQuestions}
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
                        reorderWarning={controller.reorderWarning}
                        onDismissReorderWarning={() => controller.setReorderWarning(false)}
                        onReorderAffectedOverlays={() => controller.setReorderWarning(true)}
                        onSelect={setSelection}
                        onSeekTimeline={controller.triggerSeekTimeline}
                        onChangeEdl={edlHistory.applyChange}
                      />
                    </Box>
                  )}
                </Box>
              </Box>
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
          onSelectionChange={setSelection}
          renderInlineInspector={false}
          canUndo={edlHistory.canUndo}
          canRedo={edlHistory.canRedo}
          onUndo={edlHistory.undo}
          onRedo={edlHistory.redo}
          onDropVisualAsset={controller.handleDropVisualAsset}
          onSeekTimeline={controller.triggerSeekTimeline}
          onChangeEdl={edlHistory.applyChange}
          onSaveEdl={handleSaveTimelineEdl}
          onDiscardEdl={edlHistory.discard}
        />
      </Box>
    </Box>
  );
};
