import React from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import CircularProgress from "@mui/material/CircularProgress";
import { AddLinkCardDialog } from "./AddLinkCardDialog";
import { AddMotionGraphicDialog } from "./AddMotionGraphicDialog";
import { CreateVersionDialog } from "./CreateVersionDialog";
import { ProjectSettingsDialog } from "./ProjectSettingsDialog";
import { VideoStudioDesktop } from "./VideoStudioDesktop";
import { VideoStudioMobile } from "./mobile/VideoStudioMobile";
import { useStudioViewportMode } from "./useStudioViewportMode";
import { useVideoStudioController } from "./useVideoStudioController";

export const VideoStudioPage: React.FC = () => {
  const controller = useVideoStudioController();
  const viewportMode = useStudioViewportMode();

  if (controller.loading) {
    return (
      <Box sx={{ display: "flex", alignItems: "center", justifyContent: "center", height: "100%", py: 8 }}>
        <CircularProgress />
      </Box>
    );
  }

  if (!controller.detail) {
    return (
      <Box sx={{ p: 3 }}>
        <Alert severity="error">{controller.error || "Video project not found."}</Alert>
      </Box>
    );
  }

  const { project } = controller.detail;

  return (
    <>
      <input
        ref={controller.addClipFileInputRef}
        type="file"
        accept="video/*"
        multiple
        className="hidden"
        onChange={controller.handleAddClips}
        data-testid="add-clip-file-input"
      />
      <input
        ref={controller.addClipCameraInputRef}
        type="file"
        accept="video/*"
        capture="user"
        className="hidden"
        onChange={controller.handleAddClips}
        data-testid="add-clip-camera-input"
      />
      <input
        ref={controller.visualImageInputRef}
        type="file"
        accept="image/png,image/jpeg,image/webp,image/gif"
        className="hidden"
        onChange={controller.handleUploadVisualImage}
        data-testid="upload-visual-image-input"
      />
      <input
        ref={controller.uploadInputRef}
        type="file"
        accept="video/*"
        className="hidden"
        onChange={controller.handleUploadRaw}
      />

      {viewportMode.isMobileMode ? (
        <VideoStudioMobile
          controller={controller}
          onSwitchToDesktop={() => viewportMode.setPreference("desktop")}
        />
      ) : (
        <VideoStudioDesktop
          controller={controller}
          onSwitchToMobile={() => viewportMode.setPreference("mobile")}
        />
      )}

      <AddLinkCardDialog
        open={controller.linkCardDialogOpen}
        projectId={project.id}
        versionId={controller.isSecondaryVersion ? controller.activeVersion?.id : null}
        hasEdl={Boolean(controller.effectiveEdl)}
        onClose={() => controller.setLinkCardDialogOpen(false)}
        onCreated={(asset, opts) =>
          controller.handleAssetCreated(asset, {
            placeOnTimeline: opts.placeOnTimeline,
            targetLayout: opts.layout,
          })
        }
      />

      <AddMotionGraphicDialog
        open={controller.motionDialogOpen}
        projectId={project.id}
        versionId={controller.isSecondaryVersion ? controller.activeVersion?.id : null}
        hasEdl={Boolean(controller.effectiveEdl)}
        onClose={() => controller.setMotionDialogOpen(false)}
        onCreated={(asset, opts) =>
          controller.handleAssetCreated(asset, {
            placeOnTimeline: opts.placeOnTimeline,
            targetLayout: opts.layout,
          })
        }
      />

      <ProjectSettingsDialog
        open={controller.settingsDialogOpen}
        project={project}
        activeVersion={controller.activeVersion}
        edl={controller.effectiveEdl}
        saving={controller.savingSettings}
        onClose={() => controller.setSettingsDialogOpen(false)}
        onSave={controller.handleSaveSettings}
      />

      <CreateVersionDialog
        open={controller.createVersionOpen}
        versions={controller.versions}
        defaultSourceVersion={controller.createVersionSource ?? controller.activeVersion}
        sourceEdl={controller.effectiveEdl}
        playheadSeconds={controller.currentTimelineTime}
        creating={controller.creatingVersion}
        onClose={() => {
          controller.setCreateVersionOpen(false);
          controller.setCreateVersionSource(null);
        }}
        onCreate={controller.handleCreateVersion}
      />
    </>
  );
};
