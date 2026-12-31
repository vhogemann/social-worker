import React from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import IconButton from "@mui/material/IconButton";
import LinearProgress from "@mui/material/LinearProgress";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import ArrowBackOutlinedIcon from "@mui/icons-material/ArrowBackOutlined";
import KeyboardArrowDownIcon from "@mui/icons-material/KeyboardArrowDown";
import MoreVertIcon from "@mui/icons-material/MoreVert";
import type {
  VideoAspectRatio,
  VideoProjectSummaryDto,
  VideoVersionSummaryDto,
} from "../../../api/videos";

export interface MobileTopBarProps {
  project: VideoProjectSummaryDto;
  activeVersion: VideoVersionSummaryDto | null;
  activeAspectRatio: VideoAspectRatio;
  signedOutputUrl?: string | null;
  edlDirty: boolean;
  savingEdl: boolean;
  canRender: boolean;
  uploadingRaw: boolean;
  uploadPercent?: number | null;
  anyClipIngesting: boolean;
  isActiveVersionRendering: boolean;
  activeRenderPercent: number;
  failedClipId?: string | null;
  error: string | null;
  onDismissError: () => void;
  onBack: () => void;
  onOpenVersions: () => void;
  onSaveEdl: () => void;
  onRender: () => void;
  onOpenExport: () => void;
  onOpenMore: () => void;
  onRetryFailedClip: (clipId: string) => void;
}

export const MobileTopBar: React.FC<MobileTopBarProps> = ({
  project,
  activeVersion,
  activeAspectRatio,
  signedOutputUrl,
  edlDirty,
  savingEdl,
  canRender,
  uploadingRaw,
  uploadPercent,
  anyClipIngesting,
  isActiveVersionRendering,
  activeRenderPercent,
  failedClipId,
  error,
  onDismissError,
  onBack,
  onOpenVersions,
  onSaveEdl,
  onRender,
  onOpenExport,
  onOpenMore,
  onRetryFailedClip,
}) => {
  const aspectBadge =
    activeAspectRatio === "Auto"
      ? "Auto"
      : activeAspectRatio === "Portrait9x16"
        ? "9:16"
        : "16:9";
  const displayTitle = activeVersion && !activeVersion.isPrimary ? activeVersion.title : project.title;
  const showBusyProgress =
    uploadingRaw || project.status === "Ingesting" || isActiveVersionRendering || anyClipIngesting;
  const isReadyToExport = Boolean(signedOutputUrl && !edlDirty && !activeVersion?.needsReRender && !isActiveVersionRendering);

  return (
    <Box sx={{ flexShrink: 0, bgcolor: "background.paper" }}>
      <Box
        component="header"
        data-testid="mobile-top-bar"
        sx={{
          position: "relative",
          minHeight: 52,
          pt: "env(safe-area-inset-top, 0px)",
          pl: "max(4px, env(safe-area-inset-left, 0px))",
          pr: "max(4px, env(safe-area-inset-right, 0px))",
          display: "flex",
          alignItems: "center",
          justifyContent: "space-between",
          gap: 0.5,
          borderBottom: 1,
          borderColor: "divider",
        }}
      >
        <Stack direction="row" spacing={0.25} alignItems="center" sx={{ minWidth: 0, flex: 1 }}>
          <IconButton
            onClick={onBack}
            aria-label="Back to Videos"
            data-testid="mobile-back-btn"
            sx={{ minWidth: 44, minHeight: 44, flexShrink: 0 }}
          >
            <ArrowBackOutlinedIcon fontSize="small" />
          </IconButton>

          <Button
            color="inherit"
            onClick={onOpenVersions}
            endIcon={<KeyboardArrowDownIcon fontSize="small" />}
            data-testid="mobile-version-pill"
            sx={{
              minWidth: 0,
              minHeight: 44,
              maxWidth: "100%",
              px: 0.75,
              textTransform: "none",
              justifyContent: "flex-start",
              "& .MuiButton-endIcon": { ml: 0.25 },
            }}
          >
            <Box sx={{ minWidth: 0, textAlign: "left" }}>
              <Typography variant="subtitle2" sx={{ fontWeight: 700, lineHeight: 1.15 }} noWrap>
                {displayTitle}
              </Typography>
              <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10, lineHeight: 1.1 }} noWrap>
                {aspectBadge}
                {activeVersion?.needsReRender ? " · Stale" : ""}
                {edlDirty ? " · Unsaved" : ""}
              </Typography>
            </Box>
          </Button>
        </Stack>

        <Stack direction="row" spacing={0.5} alignItems="center" sx={{ flexShrink: 0 }}>
          {edlDirty && (
            <Button
              size="small"
              variant="outlined"
              disabled={savingEdl}
              onClick={onSaveEdl}
              data-testid="mobile-save-btn"
              sx={{ minHeight: 36, minWidth: 44, px: 1, textTransform: "none", fontSize: 12 }}
            >
              {savingEdl ? "..." : "Save"}
            </Button>
          )}

          <Button
            size="small"
            variant="contained"
            disabled={isActiveVersionRendering || (!isReadyToExport && !canRender)}
            onClick={isReadyToExport ? onOpenExport : onRender}
            data-testid="mobile-render-btn"
            sx={{
              minHeight: 36,
              minWidth: 44,
              px: 1.25,
              textTransform: "none",
              fontSize: 12,
              whiteSpace: "nowrap",
            }}
          >
            {isActiveVersionRendering
              ? `${activeRenderPercent}%`
              : edlDirty
                ? "Save & Render"
                : isReadyToExport
                  ? "Export"
                  : "Render"}
          </Button>

          <IconButton
            onClick={onOpenMore}
            aria-label="More studio actions"
            data-testid="mobile-more-menu-btn"
            sx={{ minWidth: 44, minHeight: 44, flexShrink: 0 }}
          >
            <MoreVertIcon fontSize="small" />
          </IconButton>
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
            sx={{ position: "absolute", left: 0, right: 0, bottom: 0, height: 2 }}
          />
        )}
      </Box>

      {error && (
        <Alert
          severity="error"
          onClose={onDismissError}
          sx={{ borderRadius: 0, py: 0.25, fontSize: 12 }}
        >
          {error}
        </Alert>
      )}

      {project.status === "Failed" && (
        <Alert
          severity="error"
          data-testid="project-failed-alert"
          sx={{ borderRadius: 0, py: 0.25, fontSize: 12 }}
          action={
            failedClipId ? (
              <Button
                color="inherit"
                size="small"
                disabled={savingEdl}
                onClick={() => onRetryFailedClip(failedClipId)}
                sx={{ minHeight: 36, textTransform: "none" }}
              >
                Retry
              </Button>
            ) : undefined
          }
        >
          {project.errorMessage || "Processing failed."}
        </Alert>
      )}
    </Box>
  );
};
