import React from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import LinearProgress from "@mui/material/LinearProgress";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import ContentCopyOutlinedIcon from "@mui/icons-material/ContentCopyOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import DownloadOutlinedIcon from "@mui/icons-material/DownloadOutlined";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import MovieFilterOutlinedIcon from "@mui/icons-material/MovieFilterOutlined";
import QueuePlayNextOutlinedIcon from "@mui/icons-material/QueuePlayNextOutlined";
import type { VideoVersionSummaryDto } from "../../api/videos";
import { formatTimecode } from "./edlTimelineMath";

export interface VersionsPanelProps {
  projectTitle: string;
  versions: VideoVersionSummaryDto[];
  activeVersionId?: string | null;
  busy?: boolean;
  onSelectVersion: (versionId: string) => void;
  onRenderVersion: (versionId: string) => void;
  onBatchRender: () => void;
  onCreateVersion: (sourceVersion?: VideoVersionSummaryDto) => void;
  onGenerateShortsWithAi: () => void;
  onDeleteVersion: (versionId: string) => void;
}

export const VersionsPanel: React.FC<VersionsPanelProps> = ({
  projectTitle,
  versions,
  activeVersionId,
  busy = false,
  onSelectVersion,
  onRenderVersion,
  onBatchRender,
  onCreateVersion,
  onGenerateShortsWithAi,
  onDeleteVersion,
}) => {
  const pendingRenderCount = versions.filter(
    (v) => v.status !== "Rendering" && (v.status !== "Rendered" || v.needsReRender)
  ).length;
  const versionTitleById = new Map(versions.map((v) => [v.id, v.title]));

  return (
    <Stack spacing={2} data-testid="versions-panel">
      <Stack
        direction={{ xs: "column", sm: "row" }}
        justifyContent="space-between"
        alignItems={{ xs: "stretch", sm: "center" }}
        spacing={1}
      >
        <div>
          <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
            Versions &amp; Renders ({versions.length})
          </Typography>
          <Typography variant="caption" color="text.secondary">
            Manage independent aspect ratios, cutdowns, and vertical Shorts sharing this project&apos;s footage and assets.
          </Typography>
        </div>

        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button
            size="small"
            variant="outlined"
            startIcon={<AddOutlinedIcon />}
            disabled={busy}
            onClick={() => onCreateVersion()}
            data-testid="versions-panel-new-btn"
          >
            New Version
          </Button>
          <Button
            size="small"
            variant="outlined"
            startIcon={<AutoAwesomeOutlinedIcon />}
            disabled={busy}
            onClick={onGenerateShortsWithAi}
            data-testid="versions-panel-ai-shorts-btn"
          >
            Generate Shorts (AI)
          </Button>
          <Button
            size="small"
            variant="contained"
            startIcon={<QueuePlayNextOutlinedIcon />}
            disabled={busy || pendingRenderCount === 0}
            onClick={onBatchRender}
            data-testid="versions-panel-render-all-btn"
          >
            {pendingRenderCount > 0 ? `Render All (${pendingRenderCount})` : "All Up-to-Date"}
          </Button>
        </Stack>
      </Stack>

      {versions.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No versions created yet.
        </Typography>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 gap-3">
          {versions.map((ver) => {
            const isActive = ver.id === activeVersionId;
            const sourceTitle = ver.sourceVersionId ? versionTitleById.get(ver.sourceVersionId) : null;
            const downloadName = ver.isPrimary ? projectTitle : `${projectTitle} - ${ver.title}`;

            return (
              <Card
                key={ver.id}
                variant="outlined"
                data-testid={`version-card-${ver.id}`}
                sx={{
                  borderRadius: 2.5,
                  borderColor: isActive ? "primary.main" : "divider",
                  borderWidth: isActive ? 2 : 1,
                }}
              >
                <CardContent sx={{ display: "flex", flexDirection: "column", gap: 1.25 }}>
                  <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                    <Chip size="small" label={ver.kind} color={ver.isPrimary ? "primary" : "default"} />
                    <Chip
                      size="small"
                      variant="outlined"
                      label={ver.aspectRatio === "Portrait9x16" ? "9:16" : "16:9"}
                    />
                    <Chip
                      size="small"
                      label={ver.status}
                      color={
                        ver.status === "Rendered"
                          ? "success"
                          : ver.status === "Rendering"
                            ? "info"
                            : ver.status === "Failed"
                              ? "error"
                              : "default"
                      }
                    />
                    {ver.needsReRender && (
                      <Chip
                        size="small"
                        color="warning"
                        variant="outlined"
                        label="Needs re-render"
                        data-testid={`version-stale-badge-${ver.id}`}
                      />
                    )}
                    {ver.parentUpdatedSinceFork && (
                      <Chip
                        size="small"
                        color="info"
                        variant="outlined"
                        label="Parent updated"
                        data-testid={`version-parent-updated-badge-${ver.id}`}
                      />
                    )}
                    {isActive && <Chip size="small" color="secondary" label="Active" />}
                  </Stack>

                  <Box>
                    <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
                      {ver.title}
                    </Typography>
                    <Typography variant="caption" color="text.secondary" sx={{ display: "block" }}>
                      Rev {ver.currentEdlRevision}
                      {ver.estimatedDurationSeconds > 0
                        ? ` · Est. ${formatTimecode(ver.estimatedDurationSeconds)}`
                        : ""}
                      {ver.outputDurationSeconds
                        ? ` · Rendered ${formatTimecode(ver.outputDurationSeconds)}`
                        : ""}
                      {sourceTitle ? ` · Forked from ${sourceTitle}` : ""}
                    </Typography>
                    {ver.description && (
                      <Typography
                        variant="caption"
                        color="text.secondary"
                        sx={{
                          display: "-webkit-box",
                          WebkitLineClamp: 2,
                          WebkitBoxOrient: "vertical",
                          overflow: "hidden",
                          mt: 0.5,
                        }}
                      >
                        {ver.description}
                      </Typography>
                    )}
                    {ver.errorMessage && (
                      <Typography variant="caption" color="error" sx={{ display: "block", mt: 0.25 }}>
                        {ver.errorMessage}
                      </Typography>
                    )}
                  </Box>

                  {ver.status === "Rendering" && (
                    <Box>
                      <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.25 }}>
                        {ver.statusMessage || "Rendering..."} ({ver.renderProgressPercent}%)
                      </Typography>
                      <LinearProgress variant="determinate" value={ver.renderProgressPercent} />
                    </Box>
                  )}

                  <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                    <Button
                      size="small"
                      variant={isActive ? "contained" : "outlined"}
                      startIcon={<EditOutlinedIcon />}
                      onClick={() => onSelectVersion(ver.id)}
                      data-testid={`version-edit-btn-${ver.id}`}
                    >
                      {isActive ? "Editing" : "Edit"}
                    </Button>
                    <Button
                      size="small"
                      variant="outlined"
                      startIcon={<MovieFilterOutlinedIcon />}
                      disabled={busy || ver.status === "Rendering" || ver.currentEdlRevision === 0}
                      onClick={() => onRenderVersion(ver.id)}
                      data-testid={`version-render-btn-${ver.id}`}
                    >
                      {ver.status === "Rendered" && !ver.needsReRender ? "Re-render" : "Render"}
                    </Button>
                    {ver.signedOutputUrl && (
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<DownloadOutlinedIcon />}
                        component="a"
                        href={ver.signedOutputUrl}
                        download={`${downloadName}.mp4`}
                        data-testid={`version-download-mp4-${ver.id}`}
                      >
                        MP4
                      </Button>
                    )}
                    {ver.signedSubtitlesUrl && (
                      <Button
                        size="small"
                        variant="outlined"
                        startIcon={<DownloadOutlinedIcon />}
                        component="a"
                        href={ver.signedSubtitlesUrl}
                        download={`${downloadName}.srt`}
                        data-testid={`version-download-srt-${ver.id}`}
                      >
                        SRT
                      </Button>
                    )}
                    <Button
                      size="small"
                      variant="text"
                      startIcon={<ContentCopyOutlinedIcon />}
                      disabled={busy}
                      onClick={() => onCreateVersion(ver)}
                      data-testid={`version-duplicate-btn-${ver.id}`}
                    >
                      Fork
                    </Button>
                    {!ver.isPrimary && (
                      <Button
                        size="small"
                        variant="text"
                        color="error"
                        startIcon={<DeleteOutlineIcon />}
                        disabled={busy || ver.status === "Rendering"}
                        onClick={() => onDeleteVersion(ver.id)}
                        data-testid={`version-delete-btn-${ver.id}`}
                      >
                        Delete
                      </Button>
                    )}
                  </Stack>
                </CardContent>
              </Card>
            );
          })}
        </div>
      )}
    </Stack>
  );
};
