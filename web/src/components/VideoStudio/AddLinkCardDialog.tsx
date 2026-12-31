import React, { useEffect, useState } from "react";
import Alert from "@mui/material/Alert";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Checkbox from "@mui/material/Checkbox";
import CircularProgress from "@mui/material/CircularProgress";
import Dialog from "@mui/material/Dialog";
import DialogActions from "@mui/material/DialogActions";
import DialogContent from "@mui/material/DialogContent";
import DialogTitle from "@mui/material/DialogTitle";
import FormControlLabel from "@mui/material/FormControlLabel";
import Stack from "@mui/material/Stack";
import TextField from "@mui/material/TextField";
import ToggleButton from "@mui/material/ToggleButton";
import ToggleButtonGroup from "@mui/material/ToggleButtonGroup";
import Typography from "@mui/material/Typography";
import { useTheme } from "@mui/material/styles";
import useMediaQuery from "@mui/material/useMediaQuery";
import {
  createVideoLinkCardAsset,
  fetchLinkMetadataPreview,
  type LinkCardLayout,
  type LinkCardTheme,
  type VideoVisualAssetDto,
} from "../../api/videos";

export interface AddLinkCardDialogProps {
  open: boolean;
  projectId: string;
  versionId?: string | null;
  hasEdl: boolean;
  onClose: () => void;
  onCreated: (
    asset: VideoVisualAssetDto,
    options: { placeOnTimeline: boolean; layout: LinkCardLayout }
  ) => void;
}

export const AddLinkCardDialog: React.FC<AddLinkCardDialogProps> = ({
  open,
  projectId,
  versionId,
  hasEdl,
  onClose,
  onCreated,
}) => {
  const muiTheme = useTheme();
  const isSmallScreen = useMediaQuery(muiTheme.breakpoints.down("sm"));
  const [url, setUrl] = useState("");
  const [headline, setHeadline] = useState("");
  const [siteName, setSiteName] = useState("");
  const [excerpt, setExcerpt] = useState("");
  const [highlightQuote, setHighlightQuote] = useState("");
  const [badge, setBadge] = useState("");
  const [publishedDate, setPublishedDate] = useState("");
  const [imageUrl, setImageUrl] = useState("");
  const [layout, setLayout] = useState<LinkCardLayout>("large");
  const [theme, setTheme] = useState<LinkCardTheme>("dark");
  const [placeOnTimeline, setPlaceOnTimeline] = useState(hasEdl);

  const [fetching, setFetching] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [warning, setWarning] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (open) {
      setPlaceOnTimeline(hasEdl);
      setError(null);
    }
  }, [open, hasEdl]);

  const handleFetchPreview = async () => {
    const trimmedUrl = url.trim();
    if (!trimmedUrl) return;
    setFetching(true);
    setError(null);
    setWarning(null);
    try {
      const preview = await fetchLinkMetadataPreview(trimmedUrl);
      setUrl(preview.url || trimmedUrl);
      if (preview.title) setHeadline(preview.title);
      if (preview.siteName || preview.domain) setSiteName(preview.siteName || preview.domain);
      if (preview.description) setExcerpt(preview.description);
      if (preview.publishedDate) setPublishedDate(preview.publishedDate);
      if (preview.imageUrl) setImageUrl(preview.imageUrl);
      if (!preview.fetchSucceeded || preview.warning) {
        setWarning(
          preview.warning ||
            "Could not auto-fetch full metadata from this site. Enter the headline and summary manually below."
        );
      }
    } catch (err: unknown) {
      setWarning(
        err instanceof Error
          ? `${err.message} You can still fill in the headline manually below.`
          : "Could not fetch page metadata. Enter fields manually below."
      );
    } finally {
      setFetching(false);
    }
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!url.trim()) return;
    setSubmitting(true);
    setError(null);
    try {
      const asset = await createVideoLinkCardAsset(projectId, {
        url: url.trim(),
        headline: headline.trim() || null,
        siteName: siteName.trim() || null,
        excerpt: excerpt.trim() || null,
        highlightQuote: highlightQuote.trim() || null,
        badge: badge.trim() || null,
        publishedDate: publishedDate.trim() || null,
        imageUrl: imageUrl.trim() || null,
        layout,
        theme,
        versionId: versionId ?? null,
      });
      onCreated(asset, { placeOnTimeline: hasEdl && placeOnTimeline, layout });
      setUrl("");
      setHeadline("");
      setSiteName("");
      setExcerpt("");
      setHighlightQuote("");
      setBadge("");
      setPublishedDate("");
      setImageUrl("");
      setWarning(null);
      onClose();
    } catch (err: unknown) {
      setError(err instanceof Error ? err.message : "Failed creating link preview card.");
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={() => !submitting && onClose()}
      maxWidth="sm"
      fullWidth
      fullScreen={isSmallScreen}
    >
      <form onSubmit={handleSubmit}>
        <DialogTitle>Add News / URL Link Preview Card</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 0.5 }}>
            <Stack direction="row" spacing={1} alignItems="flex-start">
              <TextField
                size="small"
                fullWidth
                required
                label="Article or Website URL"
                placeholder="https://arstechnica.com/..."
                value={url}
                onChange={(e) => setUrl(e.target.value)}
                disabled={fetching || submitting}
                inputProps={{ "data-testid": "link-card-url-input" }}
              />
              <Button
                type="button"
                variant="outlined"
                onClick={() => void handleFetchPreview()}
                disabled={!url.trim() || fetching || submitting}
                data-testid="link-card-fetch-btn"
                sx={{ whiteSpace: "nowrap", height: 40 }}
              >
                {fetching ? <CircularProgress size={18} /> : "Fetch Preview"}
              </Button>
            </Stack>

            {warning && (
              <Alert severity="warning" data-testid="link-card-warning">
                {warning}
              </Alert>
            )}

            {error && (
              <Alert severity="error" data-testid="link-card-error">
                {error}
              </Alert>
            )}

            <Stack direction={{ xs: "column", sm: "row" }} spacing={2}>
              <Box sx={{ flex: 1 }}>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Card Layout
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  fullWidth
                  value={layout}
                  disabled={submitting}
                  onChange={(_, val: LinkCardLayout | null) => {
                    if (val) setLayout(val);
                  }}
                >
                  <ToggleButton value="large" data-testid="link-card-layout-large">
                    Large Card (Split/Full)
                  </ToggleButton>
                  <ToggleButton value="compact" data-testid="link-card-layout-compact">
                    Compact (Lower Third)
                  </ToggleButton>
                </ToggleButtonGroup>
              </Box>

              <Box>
                <Typography variant="caption" color="text.secondary" sx={{ display: "block", mb: 0.5 }}>
                  Theme
                </Typography>
                <ToggleButtonGroup
                  size="small"
                  exclusive
                  value={theme}
                  disabled={submitting}
                  onChange={(_, val: LinkCardTheme | null) => {
                    if (val) setTheme(val);
                  }}
                >
                  <ToggleButton value="dark" data-testid="link-card-theme-dark">Dark</ToggleButton>
                  <ToggleButton value="light" data-testid="link-card-theme-light">Light</ToggleButton>
                </ToggleButtonGroup>
              </Box>
            </Stack>

            <TextField
              size="small"
              fullWidth
              label="Headline"
              placeholder="Auto-filled on fetch (or enter manually if site blocks scraping)"
              value={headline}
              onChange={(e) => setHeadline(e.target.value)}
              disabled={submitting}
              inputProps={{ "data-testid": "link-card-headline-input" }}
            />

            <Stack direction={{ xs: "column", sm: "row" }} spacing={1.5}>
              <TextField
                size="small"
                fullWidth
                label="Publication / Site Name"
                value={siteName}
                onChange={(e) => setSiteName(e.target.value)}
                disabled={submitting}
                inputProps={{ "data-testid": "link-card-sitename-input" }}
              />
              <TextField
                size="small"
                label="Badge (optional)"
                placeholder="NEWS"
                value={badge}
                onChange={(e) => setBadge(e.target.value)}
                disabled={submitting}
                inputProps={{ "data-testid": "link-card-badge-input" }}
                sx={{ width: { sm: 140 } }}
              />
              <TextField
                size="small"
                label="Date (optional)"
                placeholder="Dec 5, 2026"
                value={publishedDate}
                onChange={(e) => setPublishedDate(e.target.value)}
                disabled={submitting}
                sx={{ width: { sm: 150 } }}
              />
            </Stack>

            <TextField
              size="small"
              fullWidth
              multiline
              minRows={2}
              label="Excerpt (optional)"
              value={excerpt}
              onChange={(e) => setExcerpt(e.target.value)}
              disabled={submitting}
              inputProps={{ "data-testid": "link-card-excerpt-input" }}
            />

            <TextField
              size="small"
              fullWidth
              label="Highlight Quote (optional key pull quote)"
              value={highlightQuote}
              onChange={(e) => setHighlightQuote(e.target.value)}
              disabled={submitting}
              inputProps={{ "data-testid": "link-card-quote-input" }}
            />

            <TextField
              size="small"
              fullWidth
              label="Thumbnail Image URL (optional override)"
              value={imageUrl}
              onChange={(e) => setImageUrl(e.target.value)}
              disabled={submitting}
              inputProps={{ "data-testid": "link-card-imageurl-input" }}
            />

            {hasEdl && (
              <FormControlLabel
                control={
                  <Checkbox
                    checked={placeOnTimeline}
                    disabled={submitting}
                    onChange={(e) => setPlaceOnTimeline(e.target.checked)}
                    inputProps={{ "data-testid": "link-card-place-checkbox" } as React.InputHTMLAttributes<HTMLInputElement>}
                  />
                }
                label={
                  <Typography variant="body2">
                    Place on timeline at current playhead ({layout === "compact" ? "lower_third" : "split_top"})
                  </Typography>
                }
              />
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ pb: "max(12px, env(safe-area-inset-bottom, 0px))", px: 2 }}>
          <Button onClick={onClose} disabled={submitting}>
            Cancel
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={!url.trim() || submitting}
            data-testid="link-card-create-btn"
          >
            {submitting ? "Rendering Card..." : "Render Link Card"}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
};
