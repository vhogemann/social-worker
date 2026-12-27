import React, { useEffect, useRef, useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import Typography from "@mui/material/Typography";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import CheckIcon from "@mui/icons-material/Check";
import CloseIcon from "@mui/icons-material/Close";
import ContentCopyOutlinedIcon from "@mui/icons-material/ContentCopyOutlined";
import EditOutlinedIcon from "@mui/icons-material/EditOutlined";
import type { RegenerateVideoMetadataRequest } from "../../api/videos";

const MAX_DESCRIPTION_CHARS = 5000;

export interface VideoMetadataPanelProps {
  title: string;
  description?: string | null;
  versionLabel?: string;
  isIngesting?: boolean;
  canGenerate?: boolean;
  saving?: boolean;
  regenerating?: boolean;
  compact?: boolean;
  onSave: (patch: { title: string; description: string }) => Promise<void>;
  onRegenerate: (req?: RegenerateVideoMetadataRequest) => Promise<void>;
}

export const VideoMetadataPanel: React.FC<VideoMetadataPanelProps> = ({
  title,
  description,
  versionLabel,
  isIngesting = false,
  canGenerate = false,
  saving = false,
  regenerating = false,
  compact = false,
  onSave,
  onRegenerate,
}) => {
  const normalizedIncomingDescription = description ?? "";
  const [editing, setEditing] = useState(false);
  const [draftTitle, setDraftTitle] = useState(title);
  const [draftDescription, setDraftDescription] = useState(normalizedIncomingDescription);
  const [aiInstructions, setAiInstructions] = useState("");
  const [copiedField, setCopiedField] = useState<"title" | "description" | null>(null);
  const copyTimerRef = useRef<number | null>(null);

  useEffect(() => {
    if (!editing) {
      setDraftTitle(title);
      setDraftDescription(normalizedIncomingDescription);
    }
  }, [title, normalizedIncomingDescription, editing]);

  useEffect(() => {
    setEditing(false);
    setDraftTitle(title);
    setDraftDescription(normalizedIncomingDescription);
    setAiInstructions("");
  }, [versionLabel]);

  useEffect(() => {
    return () => {
      if (copyTimerRef.current !== null) {
        window.clearTimeout(copyTimerRef.current);
      }
    };
  }, []);

  const isDirty =
    draftTitle.trim() !== title.trim() ||
    draftDescription.trim() !== normalizedIncomingDescription.trim();

  const handleCopy = async (field: "title" | "description", value: string) => {
    if (!value) return;
    if (typeof navigator !== "undefined" && navigator.clipboard?.writeText) {
      await navigator.clipboard.writeText(value);
    }
    setCopiedField(field);
    if (copyTimerRef.current !== null) {
      window.clearTimeout(copyTimerRef.current);
    }
    copyTimerRef.current = window.setTimeout(() => {
      setCopiedField(null);
    }, 1800);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!draftTitle.trim() || saving || !isDirty) return;
    await onSave({
      title: draftTitle.trim(),
      description: draftDescription.trim(),
    });
    setEditing(false);
  };

  const handleRegenerate = async () => {
    if (!canGenerate || regenerating || saving) return;
    const trimmedInstructions = aiInstructions.trim();
    await onRegenerate({
      includeTitle: true,
      includeDescription: true,
      instructions: trimmedInstructions || null,
    });
  };

  const busy = saving || regenerating;

  return (
    <Card
      variant={compact ? "elevation" : "outlined"}
      elevation={compact ? 0 : undefined}
      sx={compact ? { bgcolor: "transparent" } : { mb: 2, borderRadius: 2.5 }}
      data-testid="video-metadata-panel"
    >
      <CardContent sx={compact ? { p: 0, "&:last-child": { pb: 0 } } : { py: 1.5, "&:last-child": { pb: 1.5 } }}>
        {!editing ? (
          <Stack
            direction={compact ? "column" : { xs: "column", md: "row" }}
            justifyContent="space-between"
            alignItems={compact ? "stretch" : { xs: "stretch", md: "flex-start" }}
            spacing={1.5}
          >
            <Box sx={{ minWidth: 0, flex: 1 }}>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" sx={{ mb: 0.5 }}>
                <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                  Title &amp; Description
                </Typography>
                {versionLabel && (
                  <Chip size="small" variant="outlined" label={versionLabel} />
                )}
              </Stack>

              <Typography variant="subtitle2" sx={{ fontWeight: 700 }} noWrap>
                {title}
              </Typography>

              {normalizedIncomingDescription ? (
                <Typography
                  variant="body2"
                  color="text.secondary"
                  data-testid="metadata-description-preview"
                  sx={{
                    mt: 0.25,
                    whiteSpace: "pre-line",
                    display: "-webkit-box",
                    WebkitLineClamp: 2,
                    WebkitBoxOrient: "vertical",
                    overflow: "hidden",
                  }}
                >
                  {normalizedIncomingDescription}
                </Typography>
              ) : (
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mt: 0.25 }}>
                  {isIngesting
                    ? "Generating title and description after transcription..."
                    : "No description yet — click Generate with AI or Edit."}
                </Typography>
              )}
            </Box>

            <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ flexShrink: 0 }}>
              <Button
                size="small"
                variant="text"
                startIcon={copiedField === "title" ? <CheckIcon /> : <ContentCopyOutlinedIcon />}
                disabled={!title.trim()}
                onClick={() => void handleCopy("title", title)}
                data-testid="metadata-copy-title-btn"
              >
                {copiedField === "title" ? "Copied" : "Copy Title"}
              </Button>
              <Button
                size="small"
                variant="text"
                startIcon={copiedField === "description" ? <CheckIcon /> : <ContentCopyOutlinedIcon />}
                disabled={!normalizedIncomingDescription.trim()}
                onClick={() => void handleCopy("description", normalizedIncomingDescription)}
                data-testid="metadata-copy-description-btn"
              >
                {copiedField === "description" ? "Copied" : "Copy Description"}
              </Button>
              <Button
                size="small"
                variant="outlined"
                startIcon={<AutoAwesomeOutlinedIcon />}
                disabled={!canGenerate || busy}
                onClick={() => void handleRegenerate()}
                data-testid="metadata-regenerate-btn"
              >
                {regenerating
                  ? "Generating..."
                  : normalizedIncomingDescription
                    ? "Regenerate with AI"
                    : "Generate with AI"}
              </Button>
              <Button
                size="small"
                variant="outlined"
                startIcon={<EditOutlinedIcon />}
                disabled={busy}
                onClick={() => {
                  setDraftTitle(title);
                  setDraftDescription(normalizedIncomingDescription);
                  setEditing(true);
                }}
                data-testid="metadata-edit-toggle-btn"
              >
                Edit
              </Button>
            </Stack>
          </Stack>
        ) : (
          <form onSubmit={handleSave}>
            <Stack spacing={1.5}>
              <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                <Stack direction="row" spacing={1} alignItems="center">
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    Edit Title &amp; Description
                  </Typography>
                  {versionLabel && (
                    <Chip size="small" variant="outlined" label={versionLabel} />
                  )}
                </Stack>
                <Button
                  size="small"
                  variant="text"
                  startIcon={<CloseIcon />}
                  disabled={busy}
                  onClick={() => {
                    setDraftTitle(title);
                    setDraftDescription(normalizedIncomingDescription);
                    setEditing(false);
                  }}
                  data-testid="metadata-cancel-btn"
                >
                  Cancel
                </Button>
              </Stack>

              <TextField
                size="small"
                label="Title"
                value={draftTitle}
                onChange={(e) => setDraftTitle(e.target.value)}
                disabled={busy}
                fullWidth
                inputProps={{ maxLength: 200, "data-testid": "metadata-title-input" }}
              />

              <TextField
                size="small"
                label="Description"
                value={draftDescription}
                onChange={(e) => setDraftDescription(e.target.value)}
                disabled={busy}
                multiline
                minRows={5}
                maxRows={12}
                fullWidth
                helperText={`${draftDescription.length}/${MAX_DESCRIPTION_CHARS} characters`}
                inputProps={{ maxLength: MAX_DESCRIPTION_CHARS, "data-testid": "metadata-description-input" }}
              />

              <TextField
                size="small"
                label="AI Regeneration Instructions (optional)"
                value={aiInstructions}
                onChange={(e) => setAiInstructions(e.target.value)}
                placeholder="Optional instructions for AI regeneration (e.g. shorter, focus on benchmarks)..."
                disabled={busy}
                fullWidth
                inputProps={{ "data-testid": "metadata-ai-instructions-input" }}
              />

              <Stack direction="row" spacing={1} justifyContent="space-between" flexWrap="wrap" useFlexGap>
                <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap>
                  <Button
                    size="small"
                    variant="outlined"
                    startIcon={<AutoAwesomeOutlinedIcon />}
                    disabled={!canGenerate || busy}
                    onClick={() => void handleRegenerate()}
                    data-testid="metadata-regenerate-expanded-btn"
                  >
                    {regenerating ? "Generating..." : "Regenerate with AI"}
                  </Button>
                  <Button
                    size="small"
                    variant="text"
                    startIcon={copiedField === "title" ? <CheckIcon /> : <ContentCopyOutlinedIcon />}
                    disabled={!draftTitle.trim()}
                    onClick={() => void handleCopy("title", draftTitle)}
                  >
                    {copiedField === "title" ? "Copied" : "Copy Title"}
                  </Button>
                  <Button
                    size="small"
                    variant="text"
                    startIcon={copiedField === "description" ? <CheckIcon /> : <ContentCopyOutlinedIcon />}
                    disabled={!draftDescription.trim()}
                    onClick={() => void handleCopy("description", draftDescription)}
                  >
                    {copiedField === "description" ? "Copied" : "Copy Description"}
                  </Button>
                </Stack>

                <Stack direction="row" spacing={1}>
                  <Button
                    size="small"
                    variant="outlined"
                    disabled={busy}
                    onClick={() => {
                      setDraftTitle(title);
                      setDraftDescription(normalizedIncomingDescription);
                      setEditing(false);
                    }}
                  >
                    Cancel
                  </Button>
                  <Button
                    type="submit"
                    size="small"
                    variant="contained"
                    disabled={busy || !draftTitle.trim() || !isDirty}
                    data-testid="metadata-save-btn"
                  >
                    {saving ? "Saving..." : "Save"}
                  </Button>
                </Stack>
              </Stack>
            </Stack>
          </form>
        )}
      </CardContent>
    </Card>
  );
};
