import React, { useEffect, useRef, useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import IconButton from "@mui/material/IconButton";
import List from "@mui/material/List";
import ListItemButton from "@mui/material/ListItemButton";
import ListItemIcon from "@mui/material/ListItemIcon";
import ListItemText from "@mui/material/ListItemText";
import Stack from "@mui/material/Stack";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import AddPhotoAlternateOutlinedIcon from "@mui/icons-material/AddPhotoAlternateOutlined";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import CheckIcon from "@mui/icons-material/Check";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DarkModeOutlinedIcon from "@mui/icons-material/DarkModeOutlined";
import DesktopWindowsOutlinedIcon from "@mui/icons-material/DesktopWindowsOutlined";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import ExpandLessIcon from "@mui/icons-material/ExpandLess";
import ExpandMoreIcon from "@mui/icons-material/ExpandMore";
import LightModeOutlinedIcon from "@mui/icons-material/LightModeOutlined";
import LinkOutlinedIcon from "@mui/icons-material/LinkOutlined";
import MovieFilterOutlinedIcon from "@mui/icons-material/MovieFilterOutlined";
import QueuePlayNextOutlinedIcon from "@mui/icons-material/QueuePlayNextOutlined";
import TitleOutlinedIcon from "@mui/icons-material/TitleOutlined";
import TuneOutlinedIcon from "@mui/icons-material/TuneOutlined";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import { useColorMode } from "../../../theme/ColorModeContext";
import { CaptionsPanel } from "../CaptionsPanel";
import { EdlPreviewPlayer } from "../EdlPreviewPlayer";
import { StudioAiChatPane } from "../StudioAiChatPane";
import { StudioClipsDrawer } from "../StudioClipsDrawer";
import { StudioHistoryDrawer } from "../StudioHistoryDrawer";
import { StudioVisualsDrawer } from "../StudioVisualsDrawer";
import { TimelineInspector } from "../TimelineInspector";
import { TranscriptPanel } from "../TranscriptPanel";
import { VideoMetadataPanel } from "../VideoMetadataPanel";
import {
  GENERATE_SHORTS_PROMPT,
  type VideoStudioController,
} from "../useVideoStudioController";
import { MobileBottomDock, type MobileStudioTab } from "./MobileBottomDock";
import { MobileBottomSheet } from "./MobileBottomSheet";
import { MobileSelectionActionBar } from "./MobileSelectionActionBar";
import { MobileTopBar } from "./MobileTopBar";
import { MobileTouchTimeline } from "./MobileTouchTimeline";

export interface VideoStudioMobileProps {
  controller: VideoStudioController;
  onSwitchToDesktop: () => void;
}

export const VideoStudioMobile: React.FC<VideoStudioMobileProps> = ({
  controller,
  onSwitchToDesktop,
}) => {
  const { mode, toggleColorMode } = useColorMode();
  const [activeTab, setActiveTab] = useState<MobileStudioTab>("timeline");
  const [overlaysSubTab, setOverlaysSubTab] = useState<"visuals" | "captions">("visuals");
  const [moreSubTab, setMoreSubTab] = useState<"clips" | "details" | "versions">("clips");
  const [compactPreview, setCompactPreview] = useState(false);

  const [inspectorSheetOpen, setInspectorSheetOpen] = useState(false);
  const [versionsSheetOpen, setVersionsSheetOpen] = useState(false);
  const [quickAddSheetOpen, setQuickAddSheetOpen] = useState(false);
  const [moreSheetOpen, setMoreSheetOpen] = useState(false);

  const prevAiFocusSeqRef = useRef(controller.aiFocusSeq);

  useEffect(() => {
    if (controller.aiFocusSeq !== prevAiFocusSeqRef.current) {
      prevAiFocusSeqRef.current = controller.aiFocusSeq;
      setActiveTab("ai");
      setCompactPreview(true);
    }
  }, [controller.aiFocusSeq]);

  useEffect(() => {
    if (!controller.selection && inspectorSheetOpen) {
      setInspectorSheetOpen(false);
    }
  }, [controller.selection, inspectorSheetOpen]);

  const {
    detail,
    edlHistory,
    effectiveEdl,
    selection,
    setSelection,
    sourceClips,
    defaultClipId,
    versions,
    activeVersion,
    isSecondaryVersion,
    activeAspectRatio,
    activeFramingMode,
    activeTargetDuration,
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
    failedClipId,
    canCreateVersions,
    canAddMedia,
    canRebuildBaseline,
    canRender,
    savingEdl,
  } = controller;

  if (!detail) return null;
  const { project } = detail;

  const handleChangeTab = (next: MobileStudioTab) => {
    setActiveTab(next);
    if (next === "ai") {
      setCompactPreview(true);
    } else if (next === "timeline") {
      setCompactPreview(false);
    }
  };

  return (
    <Box
      data-testid="video-studio-mobile"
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
      <MobileTopBar
        project={project}
        activeVersion={activeVersion}
        activeAspectRatio={activeAspectRatio}
        signedOutputUrl={detail.signedOutputUrl}
        edlDirty={edlHistory.dirty}
        savingEdl={savingEdl}
        canRender={canRender}
        uploadingRaw={controller.uploadingRaw}
        uploadPercent={controller.uploadProgress?.percent ?? null}
        anyClipIngesting={anyClipIngesting}
        isActiveVersionRendering={isActiveVersionRendering}
        activeRenderPercent={activeRenderPercent}
        failedClipId={failedClipId}
        error={controller.error}
        onDismissError={() => controller.setError(null)}
        onBack={() => controller.navigate("/videos")}
        onOpenVersions={() => setVersionsSheetOpen(true)}
        onSaveEdl={() => void controller.handleSaveTimelineEdl()}
        onRender={() => void controller.handleRender()}
        onOpenExport={() => setMoreSheetOpen(true)}
        onOpenMore={() => setMoreSheetOpen(true)}
        onRetryFailedClip={(clipId) => void controller.handleRetryClipIngest(clipId)}
      />

      {project.status === "Uploading" && (
        <Stack
          direction="row"
          justifyContent="space-between"
          alignItems="center"
          spacing={1}
          sx={{
            px: 1.5,
            py: 0.75,
            flexShrink: 0,
            bgcolor: "action.hover",
            borderBottom: 1,
            borderColor: "divider",
          }}
        >
          <Typography variant="caption" color="text.secondary" sx={{ minWidth: 0 }} noWrap>
            Upload raw video to begin editing.
          </Typography>
          <Button
            size="small"
            variant="contained"
            startIcon={<UploadFileOutlinedIcon fontSize="small" />}
            onClick={() => controller.uploadInputRef.current?.click()}
            disabled={controller.uploadingRaw}
            sx={{ minHeight: 36, flexShrink: 0, textTransform: "none" }}
          >
            {controller.uploadingRaw && controller.uploadProgress
              ? `${controller.uploadProgress.percent}%`
              : "Upload"}
          </Button>
        </Stack>
      )}

      <Box
        data-testid="mobile-preview-stage"
        sx={{
          height: compactPreview ? "22dvh" : "36dvh",
          minHeight: compactPreview ? 136 : 196,
          maxHeight: compactPreview ? 190 : 320,
          flexShrink: 0,
          position: "relative",
          borderBottom: 1,
          borderColor: "divider",
          overflow: "hidden",
          transition: "height 160ms ease, min-height 160ms ease, max-height 160ms ease",
        }}
      >
        <EdlPreviewPlayer
          key={activeVersion?.id ?? project.id}
          studioMode
          mobileMode
          compactMobile={compactPreview}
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

        <IconButton
          size="small"
          aria-label={compactPreview ? "Expand preview" : "Compact preview"}
          data-testid="mobile-preview-compact-btn"
          onClick={() => setCompactPreview((prev) => !prev)}
          sx={{
            position: "absolute",
            top: 6,
            right: 6,
            zIndex: 14,
            minWidth: 36,
            minHeight: 36,
            bgcolor: "rgba(9, 9, 11, 0.58)",
            color: "#fff",
            "&:hover": { bgcolor: "rgba(9, 9, 11, 0.78)" },
          }}
        >
          {compactPreview ? <ExpandMoreIcon fontSize="small" /> : <ExpandLessIcon fontSize="small" />}
        </IconButton>
      </Box>

      <Box
        sx={{
          flex: 1,
          minHeight: 0,
          overflow: "hidden",
          display: "flex",
          flexDirection: "column",
        }}
      >
        {activeTab === "timeline" && (
          <MobileTouchTimeline
            edl={effectiveEdl}
            sourceClips={sourceClips}
            visualAssets={detail.visualAssets}
            waveformPeaks={detail.waveformPeaks}
            sourceDurationSeconds={project.sourceDurationSeconds}
            currentTime={currentTimelineTime}
            saving={savingEdl}
            selection={selection}
            canUndo={edlHistory.canUndo}
            canRedo={edlHistory.canRedo}
            onUndo={edlHistory.undo}
            onRedo={edlHistory.redo}
            onSplit={() => {
              controller.handleSplitAtPlayhead();
            }}
            onAddText={controller.handleAddTextAtPlayhead}
            onOpenQuickAdd={() => setQuickAddSheetOpen(true)}
            onSelect={setSelection}
            onSeekTimeline={controller.triggerSeekTimeline}
          />
        )}

        {activeTab === "transcript" && (
          <Box
            className="studio-scroll"
            data-testid="mobile-transcript-pane"
            sx={{
              flex: 1,
              minHeight: 0,
              overflowY: "auto",
              p: 1.5,
              scrollPaddingBottom: "24px",
            }}
          >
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
              onCutSourceRange={controller.handleCutTranscriptRange}
            />
          </Box>
        )}

        {activeTab === "ai" && (
          <Box
            data-testid="mobile-ai-pane"
            onFocus={() => setCompactPreview(true)}
            sx={{ flex: 1, minHeight: 0, overflow: "hidden" }}
          >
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
          </Box>
        )}

        {activeTab === "overlays" && (
          <Box
            data-testid="mobile-overlays-pane"
            sx={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", overflow: "hidden" }}
          >
            <Box
              sx={{
                px: 1.5,
                py: 0.75,
                borderBottom: 1,
                borderColor: "divider",
                bgcolor: "background.paper",
                flexShrink: 0,
              }}
            >
              <ToggleButtonGroup
                fullWidth
                size="small"
                exclusive
                value={overlaysSubTab}
                onChange={(_, val: "visuals" | "captions" | null) => {
                  if (val) setOverlaysSubTab(val);
                }}
              >
                <ToggleButton value="visuals" data-testid="mobile-overlays-subtab-visuals" sx={{ minHeight: 40, textTransform: "none" }}>
                  Visuals
                </ToggleButton>
                <ToggleButton value="captions" data-testid="mobile-overlays-subtab-captions" sx={{ minHeight: 40, textTransform: "none" }}>
                  Captions
                </ToggleButton>
              </ToggleButtonGroup>
            </Box>
            <Box
              className="studio-scroll"
              sx={{ flex: 1, minHeight: 0, overflowY: "auto", p: 1.5, scrollPaddingBottom: "24px" }}
            >
              {overlaysSubTab === "visuals" ? (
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
              ) : (
                <CaptionsPanel
                  edl={effectiveEdl}
                  sourceClips={sourceClips}
                  transcript={detail.transcript}
                  signedSubtitlesUrl={detail.signedSubtitlesUrl}
                  saving={savingEdl}
                  onChangeEdl={edlHistory.applyChange}
                  onSeekTimeline={controller.triggerSeekTimeline}
                />
              )}
            </Box>
          </Box>
        )}

        {activeTab === "more" && (
          <Box
            data-testid="mobile-more-pane"
            sx={{ flex: 1, minHeight: 0, display: "flex", flexDirection: "column", overflow: "hidden" }}
          >
            <Box
              sx={{
                px: 1.5,
                py: 0.75,
                borderBottom: 1,
                borderColor: "divider",
                bgcolor: "background.paper",
                flexShrink: 0,
              }}
            >
              <ToggleButtonGroup
                fullWidth
                size="small"
                exclusive
                value={moreSubTab}
                onChange={(_, val: "clips" | "details" | "versions" | null) => {
                  if (val) setMoreSubTab(val);
                }}
              >
                <ToggleButton value="clips" data-testid="mobile-more-subtab-clips" sx={{ minHeight: 40, textTransform: "none" }}>
                  Clips
                </ToggleButton>
                <ToggleButton value="details" data-testid="mobile-more-subtab-details" sx={{ minHeight: 40, textTransform: "none" }}>
                  Details
                </ToggleButton>
                <ToggleButton value="versions" data-testid="mobile-more-subtab-versions" sx={{ minHeight: 40, textTransform: "none" }}>
                  Versions
                </ToggleButton>
              </ToggleButtonGroup>
            </Box>
            <Box
              className="studio-scroll"
              sx={{ flex: 1, minHeight: 0, overflowY: "auto", p: 1.5, scrollPaddingBottom: "24px" }}
            >
              {moreSubTab === "clips" && (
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
              )}
              {moreSubTab === "details" && (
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
              )}
              {moreSubTab === "versions" && (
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
              )}
            </Box>
          </Box>
        )}
      </Box>

      {selection && effectiveEdl ? (
        <MobileSelectionActionBar
          edl={effectiveEdl}
          selection={selection}
          currentTime={currentTimelineTime}
          saving={savingEdl}
          onDone={() => {
            setInspectorSheetOpen(false);
            setSelection(null);
          }}
          onSplit={() => {
            controller.handleSplitAtPlayhead();
          }}
          onOpenInspector={() => setInspectorSheetOpen(true)}
          onDelete={controller.handleDeleteSelection}
          onChangeEdl={edlHistory.applyChange}
        />
      ) : (
        <MobileBottomDock activeTab={activeTab} onChangeTab={handleChangeTab} />
      )}

      <MobileBottomSheet
        open={inspectorSheetOpen && Boolean(selection)}
        title={
          selection?.kind === "segment"
            ? "Trim & Framing"
            : selection?.kind === "overlay"
              ? "Overlay Properties"
              : "Text Overlay"
        }
        onClose={() => setInspectorSheetOpen(false)}
        testId="mobile-inspector-sheet"
      >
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
      </MobileBottomSheet>

      <MobileBottomSheet
        open={versionsSheetOpen}
        title="Versions"
        onClose={() => setVersionsSheetOpen(false)}
        testId="mobile-version-sheet"
      >
        <List disablePadding>
          {versions.map((ver) => {
            const isActive = ver.id === activeVersion?.id;
            const ratioLabel = ver.aspectRatio === "Portrait9x16" ? "9:16" : "16:9";
            return (
              <ListItemButton
                key={ver.id}
                selected={isActive}
                onClick={() => {
                  setVersionsSheetOpen(false);
                  controller.handleSelectVersion(ver.id);
                }}
                sx={{ minHeight: 52, borderRadius: 1.5, mb: 0.5 }}
              >
                <ListItemIcon sx={{ minWidth: 32 }}>
                  {isActive ? <CheckIcon fontSize="small" color="primary" /> : null}
                </ListItemIcon>
                <ListItemText
                  primary={ver.title}
                  secondary={
                    ver.status === "Rendering"
                      ? `${ratioLabel} · Rendering ${ver.renderProgressPercent}%`
                      : ver.needsReRender
                        ? `${ratioLabel} · Stale`
                        : ver.status === "Rendered"
                          ? `${ratioLabel} · Ready`
                          : ratioLabel
                  }
                />
                <Chip size="small" label={ver.kind} variant="outlined" />
              </ListItemButton>
            );
          })}
        </List>
        <Divider sx={{ my: 1.5 }} />
        <Stack spacing={1}>
          <Button
            fullWidth
            variant="contained"
            startIcon={<AddOutlinedIcon />}
            disabled={!canCreateVersions}
            onClick={() => {
              setVersionsSheetOpen(false);
              controller.setCreateVersionSource(activeVersion);
              controller.setCreateVersionOpen(true);
            }}
            sx={{ minHeight: 44, textTransform: "none" }}
          >
            New Version / Short
          </Button>
          <Button
            fullWidth
            variant="outlined"
            startIcon={<AutoAwesomeOutlinedIcon />}
            disabled={controller.sendingChat || !canCreateVersions}
            onClick={() => {
              setVersionsSheetOpen(false);
              void controller.sendChatMessage(GENERATE_SHORTS_PROMPT);
            }}
            sx={{ minHeight: 44, textTransform: "none" }}
          >
            Pitch Shorts with AI
          </Button>
          {versions.length > 1 && (
            <Button
              fullWidth
              variant="outlined"
              startIcon={<QueuePlayNextOutlinedIcon />}
              disabled={controller.batchRendering || pendingBatchCount === 0}
              onClick={() => {
                setVersionsSheetOpen(false);
                void controller.handleBatchRender();
              }}
              sx={{ minHeight: 44, textTransform: "none" }}
            >
              {pendingBatchCount > 0 ? `Render All (${pendingBatchCount})` : "All Versions Rendered"}
            </Button>
          )}
        </Stack>
      </MobileBottomSheet>

      <MobileBottomSheet
        open={quickAddSheetOpen}
        title="Add to Timeline"
        onClose={() => setQuickAddSheetOpen(false)}
        testId="mobile-quick-add-sheet"
      >
        <List disablePadding>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.setMotionDialogOpen(true);
            }}
          >
            <ListItemIcon>
              <MovieFilterOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Animated Motion Graphic" secondary="Generate a transparent overlay" />
          </ListItemButton>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.setLinkCardDialogOpen(true);
            }}
          >
            <ListItemIcon>
              <LinkOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Link Card" secondary="Pull headline card from a URL" />
          </ListItemButton>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.visualImageInputRef.current?.click();
            }}
          >
            <ListItemIcon>
              <AddPhotoAlternateOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Upload Image" secondary="Overlay a PNG, JPEG, or WebP" />
          </ListItemButton>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            disabled={!effectiveEdl || effectiveEdl.segments.length === 0}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.handleAddTextAtPlayhead();
            }}
          >
            <ListItemIcon>
              <TitleOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Text Overlay" secondary="Insert editable text at playhead" />
          </ListItemButton>
          <Divider sx={{ my: 1 }} />
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            disabled={!canAddMedia}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.addClipCameraInputRef.current?.click();
            }}
          >
            <ListItemIcon>
              <VideocamOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Record Camera Clip" />
          </ListItemButton>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            disabled={!canAddMedia}
            onClick={() => {
              setQuickAddSheetOpen(false);
              controller.addClipFileInputRef.current?.click();
            }}
          >
            <ListItemIcon>
              <UploadFileOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Add Video Clip" />
          </ListItemButton>
        </List>
      </MobileBottomSheet>

      <MobileBottomSheet
        open={moreSheetOpen}
        title="Export & Studio"
        onClose={() => setMoreSheetOpen(false)}
        testId="mobile-more-sheet"
      >
        <List disablePadding>
          {detail.signedOutputUrl && (
            <ListItemButton
              component="a"
              href={detail.signedOutputUrl}
              download={`${activeDownloadName}.mp4`}
              sx={{ minHeight: 52, borderRadius: 1.5 }}
              onClick={() => setMoreSheetOpen(false)}
            >
              <ListItemIcon>
                <DownloadOutlinedIcon fontSize="small" />
              </ListItemIcon>
              <ListItemText primary="Download MP4" />
            </ListItemButton>
          )}
          {detail.signedSubtitlesUrl && (
            <ListItemButton
              component="a"
              href={detail.signedSubtitlesUrl}
              download={`${activeDownloadName}.srt`}
              sx={{ minHeight: 52, borderRadius: 1.5 }}
              onClick={() => setMoreSheetOpen(false)}
            >
              <ListItemIcon>
                <DownloadOutlinedIcon fontSize="small" />
              </ListItemIcon>
              <ListItemText primary="Download SRT Subtitles" />
            </ListItemButton>
          )}
          <ListItemButton
            disabled={!canRender}
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setMoreSheetOpen(false);
              void controller.handleRender();
            }}
          >
            <ListItemIcon>
              <QueuePlayNextOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary={edlHistory.dirty ? "Save & Render Video" : "Render / Re-render Video"} />
          </ListItemButton>
          <Divider sx={{ my: 1 }} />
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setMoreSheetOpen(false);
              controller.setSettingsDialogOpen(true);
            }}
          >
            <ListItemIcon>
              <TuneOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Project Settings" />
          </ListItemButton>
          <ListItemButton
            disabled={!canRebuildBaseline}
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setMoreSheetOpen(false);
              void controller.handleRebuildBaseline();
            }}
          >
            <ListItemIcon>
              <ContentCutOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary={savingEdl ? "Rebuilding..." : "Rebuild Rough Cut"} />
          </ListItemButton>
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            onClick={() => {
              setMoreSheetOpen(false);
              toggleColorMode();
            }}
          >
            <ListItemIcon>
              {mode === "dark" ? (
                <LightModeOutlinedIcon fontSize="small" />
              ) : (
                <DarkModeOutlinedIcon fontSize="small" />
              )}
            </ListItemIcon>
            <ListItemText primary={mode === "dark" ? "Light Mode" : "Dark Mode"} />
          </ListItemButton>
          <Divider sx={{ my: 1 }} />
          <ListItemButton
            sx={{ minHeight: 52, borderRadius: 1.5 }}
            data-testid="mobile-switch-desktop-btn"
            onClick={() => {
              setMoreSheetOpen(false);
              onSwitchToDesktop();
            }}
          >
            <ListItemIcon>
              <DesktopWindowsOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Switch to Desktop View" secondary="Full multi-pane NLE layout" />
          </ListItemButton>
        </List>
      </MobileBottomSheet>
    </Box>
  );
};
