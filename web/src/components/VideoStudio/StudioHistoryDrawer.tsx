import React, { useState } from "react";
import Button from "@mui/material/Button";
import Stack from "@mui/material/Stack";
import Tab from "@mui/material/Tab";
import Tabs from "@mui/material/Tabs";
import Typography from "@mui/material/Typography";
import RestoreOutlinedIcon from "@mui/icons-material/RestoreOutlined";
import type { VideoEdlRevisionDto, VideoVersionSummaryDto } from "../../api/videos";
import { VersionsPanel } from "./VersionsPanel";
import { formatTimecode } from "./edlTimelineMath";

export interface StudioHistoryDrawerProps {
  projectTitle: string;
  versions: VideoVersionSummaryDto[];
  activeVersionId?: string | null;
  revisions: VideoEdlRevisionDto[];
  busy: boolean;
  onSelectVersion: (versionId: string) => void;
  onRenderVersion: (versionId: string) => void;
  onBatchRender: () => void;
  onCreateVersion: (sourceVersion?: VideoVersionSummaryDto | null) => void;
  onGenerateShortsWithAi: () => void;
  onDeleteVersion: (versionId: string) => void;
  onRestoreRevision: (revisionNumber: number) => void;
}

export const StudioHistoryDrawer: React.FC<StudioHistoryDrawerProps> = ({
  projectTitle,
  versions,
  activeVersionId,
  revisions,
  busy,
  onSelectVersion,
  onRenderVersion,
  onBatchRender,
  onCreateVersion,
  onGenerateShortsWithAi,
  onDeleteVersion,
  onRestoreRevision,
}) => {
  const [subTab, setSubTab] = useState<"versions" | "revisions">("versions");

  return (
    <Stack spacing={1.5}>
      <Tabs
        value={subTab}
        onChange={(_, v: "versions" | "revisions") => setSubTab(v)}
        variant="fullWidth"
        sx={{ minHeight: 34, borderBottom: 1, borderColor: "divider" }}
      >
        <Tab
          value="versions"
          label={`Versions (${versions.length || 1})`}
          data-testid="history-subtab-versions"
          sx={{ minHeight: 34, py: 0.5, fontSize: 12, textTransform: "none" }}
        />
        <Tab
          value="revisions"
          label={`Revisions (${revisions.length})`}
          data-testid="history-subtab-revisions"
          sx={{ minHeight: 34, py: 0.5, fontSize: 12, textTransform: "none" }}
        />
      </Tabs>

      {subTab === "versions" ? (
        <VersionsPanel
          projectTitle={projectTitle}
          versions={versions}
          activeVersionId={activeVersionId}
          busy={busy}
          onSelectVersion={onSelectVersion}
          onRenderVersion={onRenderVersion}
          onBatchRender={onBatchRender}
          onCreateVersion={onCreateVersion}
          onGenerateShortsWithAi={onGenerateShortsWithAi}
          onDeleteVersion={onDeleteVersion}
        />
      ) : revisions.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No revisions saved yet.
        </Typography>
      ) : (
        <Stack spacing={0.75}>
          {revisions.map((rev) => (
            <Stack
              key={rev.id}
              direction="row"
              justifyContent="space-between"
              alignItems="center"
              sx={{
                p: 1,
                borderRadius: 1.5,
                border: 1,
                borderColor: "divider",
                gap: 1,
              }}
            >
              <div style={{ minWidth: 0 }}>
                <Typography variant="caption" sx={{ fontWeight: 700, display: "block" }}>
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
                startIcon={<RestoreOutlinedIcon fontSize="small" />}
                disabled={busy}
                onClick={() => onRestoreRevision(rev.revisionNumber)}
              >
                Restore
              </Button>
            </Stack>
          ))}
        </Stack>
      )}
    </Stack>
  );
};
