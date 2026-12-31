import React, { useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Chip from "@mui/material/Chip";
import Divider from "@mui/material/Divider";
import IconButton from "@mui/material/IconButton";
import LinearProgress from "@mui/material/LinearProgress";
import ListItemIcon from "@mui/material/ListItemIcon";
import ListItemText from "@mui/material/ListItemText";
import Menu from "@mui/material/Menu";
import MenuItem from "@mui/material/MenuItem";
import Stack from "@mui/material/Stack";
import Tooltip from "@mui/material/Tooltip";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import AddPhotoAlternateOutlinedIcon from "@mui/icons-material/AddPhotoAlternateOutlined";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import CheckIcon from "@mui/icons-material/Check";
import ContentCutOutlinedIcon from "@mui/icons-material/ContentCutOutlined";
import DarkModeOutlinedIcon from "@mui/icons-material/DarkModeOutlined";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import KeyboardArrowDownIcon from "@mui/icons-material/KeyboardArrowDown";
import LightModeOutlinedIcon from "@mui/icons-material/LightModeOutlined";
import LinkOutlinedIcon from "@mui/icons-material/LinkOutlined";
import MoreHorizIcon from "@mui/icons-material/MoreHoriz";
import MovieFilterOutlinedIcon from "@mui/icons-material/MovieFilterOutlined";
import QueuePlayNextOutlinedIcon from "@mui/icons-material/QueuePlayNextOutlined";
import SmartphoneOutlinedIcon from "@mui/icons-material/SmartphoneOutlined";
import TuneOutlinedIcon from "@mui/icons-material/TuneOutlined";
import UploadFileOutlinedIcon from "@mui/icons-material/UploadFileOutlined";
import VideocamOutlinedIcon from "@mui/icons-material/VideocamOutlined";
import type {
  VideoAspectRatio,
  VideoProjectSummaryDto,
  VideoVersionSummaryDto,
} from "../../api/videos";
import { useColorMode } from "../../theme/ColorModeContext";

export interface StudioTopBarProps {
  project: VideoProjectSummaryDto;
  versions: VideoVersionSummaryDto[];
  activeVersion: VideoVersionSummaryDto | null;
  activeAspectRatio: VideoAspectRatio;
  activeStatusLabel: string;
  activeDownloadName: string;
  signedOutputUrl?: string | null;
  signedSubtitlesUrl?: string | null;
  edlDirty: boolean;
  canRender: boolean;
  canCreateVersions: boolean;
  canRebuildBaseline: boolean;
  uploadingRaw: boolean;
  uploadingLabel?: string | null;
  uploadPercent?: number | null;
  anyClipIngesting: boolean;
  ingestingClipMessage?: string | null;
  isActiveVersionRendering: boolean;
  activeRenderPercent: number;
  failedClipId?: string | null;
  savingEdl: boolean;
  sendingChat: boolean;
  batchRendering: boolean;
  pendingBatchCount: number;
  rightOpen: boolean;
  onBack: () => void;
  onOpenDetails: () => void;
  onSelectVersion: (versionId: string) => void;
  onOpenNewVersion: () => void;
  onGenerateShortsAi: () => void;
  onBatchRender: () => void;
  onRetryFailedClip: (clipId: string) => void;
  onOpenMotionDialog: () => void;
  onOpenLinkCardDialog: () => void;
  onTriggerUploadImage: () => void;
  onTriggerAddClip: () => void;
  onTriggerRecordClip: () => void;
  onRender: () => void;
  onOpenSettings: () => void;
  onRebuildBaseline: () => void;
  onToggleRightPane: () => void;
  onSwitchToMobile?: () => void;
}

export const StudioTopBar: React.FC<StudioTopBarProps> = ({
  project,
  versions,
  activeVersion,
  activeAspectRatio,
  activeStatusLabel,
  activeDownloadName,
  signedOutputUrl,
  signedSubtitlesUrl,
  edlDirty,
  canRender,
  canCreateVersions,
  canRebuildBaseline,
  uploadingRaw,
  uploadingLabel,
  uploadPercent,
  anyClipIngesting,
  ingestingClipMessage,
  isActiveVersionRendering,
  activeRenderPercent,
  failedClipId,
  savingEdl,
  sendingChat,
  batchRendering,
  pendingBatchCount,
  onBack,
  onOpenDetails,
  onSelectVersion,
  onOpenNewVersion,
  onGenerateShortsAi,
  onBatchRender,
  onRetryFailedClip,
  onOpenMotionDialog,
  onOpenLinkCardDialog,
  onTriggerUploadImage,
  onTriggerAddClip,
  onTriggerRecordClip,
  onRender,
  onOpenSettings,
  onRebuildBaseline,
  onSwitchToMobile,
}) => {
  const { mode, toggleColorMode } = useColorMode();
  const [versionMenuAnchor, setVersionMenuAnchor] = useState<HTMLElement | null>(null);
  const [addMenuAnchor, setAddMenuAnchor] = useState<HTMLElement | null>(null);
  const [exportMenuAnchor, setExportMenuAnchor] = useState<HTMLElement | null>(null);
  const [moreMenuAnchor, setMoreMenuAnchor] = useState<HTMLElement | null>(null);

  const aspectBadge =
    activeAspectRatio === "Auto"
      ? "Auto"
      : activeAspectRatio === "Portrait9x16"
        ? "9:16"
        : "16:9";
  const activeVersionLabel = activeVersion
    ? `${activeVersion.title} · ${aspectBadge}`
    : `${aspectBadge}`;

  const showBusyProgress =
    uploadingRaw || project.status === "Ingesting" || isActiveVersionRendering || anyClipIngesting;
  const busyText = uploadingRaw
    ? `Uploading ${uploadingLabel || "clip"}${uploadPercent != null ? ` (${uploadPercent}%)` : "..."}`
    : isActiveVersionRendering
      ? `Rendering ${activeRenderPercent}%`
      : anyClipIngesting && project.status === "ReadyForReview"
        ? ingestingClipMessage || "Ingesting clip..."
        : activeVersion?.statusMessage || project.statusMessage || activeStatusLabel;

  const canAddMedia =
    !uploadingRaw && project.status !== "Uploading" && project.status !== "Rendering";

  return (
    <Box
      component="header"
      data-testid="studio-top-bar"
      sx={{
        position: "relative",
        flexShrink: 0,
        minHeight: 52,
        px: 1.25,
        py: 0.5,
        display: "flex",
        alignItems: "center",
        justifyContent: "space-between",
        gap: 1,
        bgcolor: "background.paper",
        borderBottom: 1,
        borderColor: "divider",
      }}
    >
      <Stack direction="row" spacing={1} alignItems="center" sx={{ minWidth: 0, flexShrink: 1 }}>
        <Tooltip title="Back to Videos">
          <IconButton
            size="small"
            onClick={onBack}
            aria-label="Back to Videos"
            data-testid="studio-back-btn"
          >
            <ArrowBackOutlinedIcon fontSize="small" />
          </IconButton>
        </Tooltip>

        <Button
          size="small"
          color="inherit"
          onClick={onOpenDetails}
          data-testid="studio-title-btn"
          sx={{
            minWidth: 0,
            maxWidth: { xs: 140, sm: 240, md: 300 },
            px: 0.75,
            py: 0.25,
            textTransform: "none",
            justifyContent: "flex-start",
          }}
        >
          <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
            {project.title}
          </Typography>
        </Button>

        <Button
          size="small"
          variant="outlined"
          endIcon={<KeyboardArrowDownIcon fontSize="small" />}
          onClick={(e) => setVersionMenuAnchor(e.currentTarget)}
          data-testid="version-switcher-bar"
          sx={{
            textTransform: "none",
            whiteSpace: "nowrap",
            flexShrink: 0,
            px: 1,
            py: 0.25,
            fontSize: 12,
          }}
        >
          {activeVersionLabel}
          {activeVersion?.needsReRender ? " · Stale" : ""}
        </Button>

        <Menu
          anchorEl={versionMenuAnchor}
          open={Boolean(versionMenuAnchor)}
          onClose={() => setVersionMenuAnchor(null)}
          PaperProps={{ sx: { minWidth: 260 } }}
        >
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
              <MenuItem
                key={ver.id}
                selected={isActive}
                onClick={() => {
                  setVersionMenuAnchor(null);
                  onSelectVersion(ver.id);
                }}
                data-testid={`version-chip-${ver.id}`}
              >
                <ListItemIcon sx={{ minWidth: 28 }}>
                  {isActive ? <CheckIcon fontSize="small" color="primary" /> : null}
                </ListItemIcon>
                <ListItemText
                  primary={`${ver.title} (${ratioLabel}${suffix})`}
                  primaryTypographyProps={{ variant: "body2", fontWeight: isActive ? 700 : 400 }}
                />
              </MenuItem>
            );
          })}
          {versions.length > 0 && <Divider />}
          <MenuItem
            disabled={!canCreateVersions}
            onClick={() => {
              setVersionMenuAnchor(null);
              onOpenNewVersion();
            }}
            data-testid="new-version-btn"
          >
            <ListItemIcon>
              <AddOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="New Version" />
          </MenuItem>
          <MenuItem
            disabled={sendingChat || !canCreateVersions}
            onClick={() => {
              setVersionMenuAnchor(null);
              onGenerateShortsAi();
            }}
            data-testid="generate-shorts-ai-btn"
          >
            <ListItemIcon>
              <AutoAwesomeOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Generate Shorts (AI)" />
          </MenuItem>
          {versions.length > 1 && (
            <MenuItem
              disabled={batchRendering || pendingBatchCount === 0}
              onClick={() => {
                setVersionMenuAnchor(null);
                onBatchRender();
              }}
              data-testid="render-all-versions-btn"
            >
              <ListItemIcon>
                <QueuePlayNextOutlinedIcon fontSize="small" />
              </ListItemIcon>
              <ListItemText
                primary={
                  batchRendering
                    ? "Queueing..."
                    : pendingBatchCount > 0
                      ? `Render All (${pendingBatchCount})`
                      : "All Rendered"
                }
              />
            </MenuItem>
          )}
        </Menu>
      </Stack>

      <Stack
        direction="row"
        spacing={0.75}
        alignItems="center"
        justifyContent="center"
        sx={{ minWidth: 0, display: { xs: "none", sm: "flex" } }}
      >
        {project.status === "Failed" && (
          <Chip
            size="small"
            color="error"
            label={project.errorMessage || "Video processing failed."}
            data-testid="project-failed-alert"
            onDelete={failedClipId ? () => onRetryFailedClip(failedClipId) : undefined}
            deleteIcon={
              failedClipId ? (
                <Button
                  size="small"
                  color="inherit"
                  data-testid="project-failed-retry-btn"
                  sx={{ minWidth: 0, px: 0.75, py: 0, fontSize: 11, textTransform: "none" }}
                >
                  Retry Ingest
                </Button>
              ) : undefined
            }
            sx={{ maxWidth: 340 }}
          />
        )}

        {!project.status.startsWith("Failed") && showBusyProgress && (
          <Chip size="small" color="info" variant="outlined" label={busyText} />
        )}

        {!showBusyProgress && project.status !== "Failed" && edlDirty && (
          <Chip
            size="small"
            color="warning"
            variant="outlined"
            label="Unsaved"
            data-testid="studio-unsaved-chip"
          />
        )}
      </Stack>

      <Stack direction="row" spacing={0.75} alignItems="center" sx={{ flexShrink: 0 }}>
        <Button
          size="small"
          variant="outlined"
          startIcon={<AddOutlinedIcon fontSize="small" />}
          onClick={(e) => setAddMenuAnchor(e.currentTarget)}
          data-testid="studio-add-menu-btn"
          sx={{ textTransform: "none", whiteSpace: "nowrap" }}
        >
          Add
        </Button>

        <Menu
          anchorEl={addMenuAnchor}
          open={Boolean(addMenuAnchor)}
          onClose={() => setAddMenuAnchor(null)}
        >
          <MenuItem
            onClick={() => {
              setAddMenuAnchor(null);
              onOpenMotionDialog();
            }}
            data-testid="top-add-motion-graphic-item"
          >
            <ListItemIcon>
              <AutoAwesomeOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Motion Graphic" />
          </MenuItem>
          <MenuItem
            onClick={() => {
              setAddMenuAnchor(null);
              onOpenLinkCardDialog();
            }}
            data-testid="top-add-link-card-item"
          >
            <ListItemIcon>
              <LinkOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Link Card" />
          </MenuItem>
          <MenuItem
            onClick={() => {
              setAddMenuAnchor(null);
              onTriggerUploadImage();
            }}
            data-testid="top-add-upload-image-item"
          >
            <ListItemIcon>
              <AddPhotoAlternateOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Upload Image" />
          </MenuItem>
          <Divider />
          <MenuItem
            disabled={!canAddMedia}
            onClick={() => {
              setAddMenuAnchor(null);
              onTriggerAddClip();
            }}
            data-testid="top-add-clip-item"
          >
            <ListItemIcon>
              <UploadFileOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Add Clip" />
          </MenuItem>
          <MenuItem
            disabled={!canAddMedia}
            onClick={() => {
              setAddMenuAnchor(null);
              onTriggerRecordClip();
            }}
            data-testid="top-record-clip-item"
          >
            <ListItemIcon>
              <VideocamOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Record Clip" />
          </MenuItem>
        </Menu>

        <Stack direction="row" sx={{ borderRadius: 1, overflow: "hidden" }}>
          <Button
            size="small"
            variant="contained"
            startIcon={<MovieFilterOutlinedIcon fontSize="small" />}
            disabled={!canRender}
            onClick={onRender}
            data-testid="render-final-video-btn"
            sx={{
              textTransform: "none",
              whiteSpace: "nowrap",
              borderTopRightRadius: 0,
              borderBottomRightRadius: 0,
            }}
          >
            {isActiveVersionRendering
              ? `Rendering (${activeRenderPercent}%)`
              : edlDirty
                ? "Save & Render"
                : "Render"}
          </Button>
          <Button
            size="small"
            variant="contained"
            aria-label="Export options"
            onClick={(e) => setExportMenuAnchor(e.currentTarget)}
            data-testid="studio-export-menu-btn"
            sx={{
              minWidth: 28,
              px: 0.5,
              borderTopLeftRadius: 0,
              borderBottomLeftRadius: 0,
              borderLeft: 1,
              borderColor: "rgba(255,255,255,0.25)",
            }}
          >
            <KeyboardArrowDownIcon fontSize="small" />
          </Button>
        </Stack>

        <Menu
          anchorEl={exportMenuAnchor}
          open={Boolean(exportMenuAnchor)}
          onClose={() => setExportMenuAnchor(null)}
        >
          <MenuItem
            component="a"
            href={signedOutputUrl || undefined}
            download={`${activeDownloadName}.mp4`}
            disabled={!signedOutputUrl}
            onClick={() => setExportMenuAnchor(null)}
            data-testid="header-download-mp4-btn"
          >
            <ListItemIcon>
              <DownloadOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Download MP4" />
          </MenuItem>
          <MenuItem
            component="a"
            href={signedSubtitlesUrl || undefined}
            download={`${activeDownloadName}.srt`}
            disabled={!signedSubtitlesUrl}
            onClick={() => setExportMenuAnchor(null)}
            data-testid="header-download-srt-btn"
          >
            <ListItemIcon>
              <DownloadOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Download SRT" />
          </MenuItem>
          {versions.length > 1 && (
            <>
              <Divider />
              <MenuItem
                disabled={batchRendering || pendingBatchCount === 0}
                onClick={() => {
                  setExportMenuAnchor(null);
                  onBatchRender();
                }}
                data-testid="export-render-all-item"
              >
                <ListItemIcon>
                  <QueuePlayNextOutlinedIcon fontSize="small" />
                </ListItemIcon>
                <ListItemText
                  primary={
                    pendingBatchCount > 0 ? `Render All (${pendingBatchCount})` : "All Rendered"
                  }
                />
              </MenuItem>
            </>
          )}
        </Menu>

        <Tooltip title="More actions">
          <IconButton
            size="small"
            aria-label="More actions"
            onClick={(e) => setMoreMenuAnchor(e.currentTarget)}
            data-testid="studio-more-menu-btn"
          >
            <MoreHorizIcon fontSize="small" />
          </IconButton>
        </Tooltip>

        <Menu
          anchorEl={moreMenuAnchor}
          open={Boolean(moreMenuAnchor)}
          onClose={() => setMoreMenuAnchor(null)}
        >
          <MenuItem
            onClick={() => {
              setMoreMenuAnchor(null);
              onOpenSettings();
            }}
            data-testid="open-project-settings-btn"
          >
            <ListItemIcon>
              <TuneOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary="Project Settings" />
          </MenuItem>
          <MenuItem
            disabled={!canRebuildBaseline}
            onClick={() => {
              setMoreMenuAnchor(null);
              onRebuildBaseline();
            }}
            data-testid="rebuild-baseline-btn"
          >
            <ListItemIcon>
              <ContentCutOutlinedIcon fontSize="small" />
            </ListItemIcon>
            <ListItemText primary={savingEdl ? "Rebuilding..." : "Rebuild Rough Cut"} />
          </MenuItem>
          <Divider />
          <MenuItem
            onClick={() => {
              setMoreMenuAnchor(null);
              toggleColorMode();
            }}
            data-testid="studio-theme-toggle-item"
          >
            <ListItemIcon>
              {mode === "dark" ? (
                <LightModeOutlinedIcon fontSize="small" />
              ) : (
                <DarkModeOutlinedIcon fontSize="small" />
              )}
            </ListItemIcon>
            <ListItemText primary={mode === "dark" ? "Light Mode" : "Dark Mode"} />
          </MenuItem>
          {onSwitchToMobile && (
            <MenuItem
              onClick={() => {
                setMoreMenuAnchor(null);
                onSwitchToMobile();
              }}
              data-testid="studio-switch-mobile-item"
            >
              <ListItemIcon>
                <SmartphoneOutlinedIcon fontSize="small" />
              </ListItemIcon>
              <ListItemText primary="Switch to Mobile Studio" />
            </MenuItem>
          )}
        </Menu>
      </Stack>

      {showBusyProgress && (
        <LinearProgress
          variant={
            uploadingRaw && uploadPercent != null
              ? "determinate"
              : isActiveVersionRendering
                ? "determinate"
                : "indeterminate"
          }
          value={uploadingRaw && uploadPercent != null ? uploadPercent : activeRenderPercent}
          sx={{
            position: "absolute",
            left: 0,
            right: 0,
            bottom: 0,
            height: 2,
          }}
        />
      )}
    </Box>
  );
};
