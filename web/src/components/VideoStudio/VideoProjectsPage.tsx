import React, { useCallback, useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardActionArea from "@mui/material/CardActionArea";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import CircularProgress from "@mui/material/CircularProgress";
import IconButton from "@mui/material/IconButton";
import LinearProgress from "@mui/material/LinearProgress";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import AddOutlinedIcon from "@mui/icons-material/AddOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import MovieCreationOutlinedIcon from "@mui/icons-material/MovieCreationOutlined";
import {
  deleteVideoProject,
  listVideoProjects,
  type VideoProjectStatus,
  type VideoProjectSummaryDto,
} from "../../api/videos";
import { formatTimecode } from "./edlTimelineMath";

const ACTIVE_POLL_STATUSES = new Set<VideoProjectStatus>(["Uploading", "Ingesting", "Rendering"]);

function getStatusColor(
  status: VideoProjectStatus
): "default" | "primary" | "secondary" | "success" | "warning" | "error" {
  switch (status) {
    case "Rendered":
      return "success";
    case "Rendering":
    case "Ingesting":
      return "primary";
    case "ReadyForReview":
    case "Editing":
      return "secondary";
    case "Failed":
      return "error";
    default:
      return "default";
  }
}

export const VideoProjectsPage: React.FC = () => {
  const navigate = useNavigate();
  const [projects, setProjects] = useState<VideoProjectSummaryDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const loadProjects = useCallback(async () => {
    try {
      const items = await listVideoProjects();
      setProjects(items);
      setError(null);
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to load video projects.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadProjects();
  }, [loadProjects]);

  useEffect(() => {
    const hasActive = projects.some((p) => ACTIVE_POLL_STATUSES.has(p.status) || p.hasActiveRender);
    if (!hasActive) return;

    const timer = setInterval(() => {
      void loadProjects();
    }, 4000);
    return () => clearInterval(timer);
  }, [projects, loadProjects]);

  const handleDelete = async (e: React.MouseEvent, project: VideoProjectSummaryDto) => {
    e.stopPropagation();
    if (!window.confirm(`Delete "${project.title}" and all generated media?`)) {
      return;
    }
    try {
      await deleteVideoProject(project.id);
      setProjects((prev) => prev.filter((p) => p.id !== project.id));
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed to delete project.");
    }
  };

  return (
    <Box sx={{ maxWidth: 1120, mx: "auto", p: { xs: 2, md: 3 } }}>
      <Stack
        direction={{ xs: "column", sm: "row" }}
        justifyContent="space-between"
        alignItems={{ xs: "stretch", sm: "center" }}
        spacing={2}
        sx={{ mb: 3 }}
      >
        <div>
          <Typography variant="h5" sx={{ fontWeight: 700 }}>
            Video Studio
          </Typography>
          <Typography variant="body2" color="text.secondary">
            Record, rough-cut silences and retakes, insert visual charts, and render for workflows.
          </Typography>
        </div>
        <Button
          variant="contained"
          startIcon={<AddOutlinedIcon />}
          onClick={() => navigate("/videos/new")}
          data-testid="new-video-btn"
        >
          New Video
        </Button>
      </Stack>

      {error && (
        <Alert severity="error" sx={{ mb: 2 }}>
          {error}
        </Alert>
      )}

      {loading ? (
        <Box sx={{ display: "flex", justifyContent: "center", py: 6 }}>
          <CircularProgress />
        </Box>
      ) : projects.length === 0 ? (
        <Card variant="outlined" sx={{ borderRadius: 3, textAlign: "center", py: 6, px: 3 }}>
          <MovieCreationOutlinedIcon sx={{ fontSize: 44, color: "text.secondary", mb: 1 }} />
          <Typography variant="h6" sx={{ mb: 0.5 }}>
            No Video Projects Yet
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mb: 2.5 }}>
            Capture or upload a talking-head video to start AI editing.
          </Typography>
          <Button
            variant="contained"
            startIcon={<AddOutlinedIcon />}
            onClick={() => navigate("/videos/new")}
          >
            Create First Video
          </Button>
        </Card>
      ) : (
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3">
          {projects.map((project) => (
            <Card
              key={project.id}
              variant="outlined"
              sx={{ borderRadius: 3, position: "relative" }}
              data-testid={`video-project-card-${project.id}`}
            >
              <CardActionArea onClick={() => navigate(`/videos/${project.id}`)}>
                <CardContent sx={{ pr: 6 }}>
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
                    <Chip
                      label={project.status}
                      size="small"
                      color={getStatusColor(project.status)}
                    />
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

                  <Typography variant="subtitle1" sx={{ fontWeight: 700 }} noWrap>
                    {project.title}
                  </Typography>

                  {project.description && (
                    <Typography
                      variant="caption"
                      color="text.secondary"
                      sx={{
                        display: "-webkit-box",
                        WebkitLineClamp: 2,
                        WebkitBoxOrient: "vertical",
                        overflow: "hidden",
                        mb: 0.75,
                      }}
                    >
                      {project.description}
                    </Typography>
                  )}

                  <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 1 }}>
                    Target: {formatTimecode(project.targetDurationSeconds)}
                    {project.outputDurationSeconds
                      ? ` · Output: ${formatTimecode(project.outputDurationSeconds)}`
                      : project.sourceDurationSeconds
                        ? ` · Raw: ${formatTimecode(project.sourceDurationSeconds)}`
                        : ""}
                    {(project.versionCount ?? 1) > 1
                      ? ` · ${project.versionCount} versions (${project.renderedVersionCount ?? 0} rendered)`
                      : ""}
                  </Typography>

                  {project.statusMessage && (
                    <Typography variant="caption" color="text.secondary" sx={{ display: "block" }} noWrap>
                      {project.statusMessage}
                    </Typography>
                  )}

                  {project.status === "Rendering" && (
                    <LinearProgress
                      variant="determinate"
                      value={project.renderProgressPercent}
                      sx={{ mt: 1.5, borderRadius: 1 }}
                    />
                  )}
                </CardContent>
              </CardActionArea>

              <IconButton
                size="small"
                aria-label={`Delete ${project.title}`}
                onClick={(e) => handleDelete(e, project)}
                sx={{ position: "absolute", top: 10, right: 10 }}
              >
                <DeleteOutlineIcon fontSize="small" />
              </IconButton>
            </Card>
          ))}
        </div>
      )}
    </Box>
  );
};
