import React, { useState } from "react";
import Box from "@mui/material/Box";
import Button from "@mui/material/Button";
import Card from "@mui/material/Card";
import CardContent from "@mui/material/CardContent";
import Chip from "@mui/material/Chip";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import AddPhotoAlternateOutlinedIcon from "@mui/icons-material/AddPhotoAlternateOutlined";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import DeleteOutlineIcon from "@mui/icons-material/DeleteOutline";
import LinkOutlinedIcon from "@mui/icons-material/LinkOutlined";
import type { VideoEdl, VideoVisualAssetDto } from "../../api/videos";
import { VISUAL_ASSET_DRAG_MIME } from "./EdlTimeline";
import { formatTimecode } from "./edlTimelineMath";

export interface StudioVisualsDrawerProps {
  visualAssets: VideoVisualAssetDto[];
  edl?: VideoEdl | null;
  uploadingVisual: boolean;
  busyAssetId: string | null;
  onTriggerUploadImage: () => void;
  onOpenLinkCardDialog: () => void;
  onOpenMotionDialog: () => void;
  onPlaceAtPlayhead: (asset: VideoVisualAssetDto) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
  onDeleteAsset: (assetId: string) => void;
}

const VisualAssetCard: React.FC<{
  asset: VideoVisualAssetDto;
  edl?: VideoEdl | null;
  busy: boolean;
  onPlaceAtPlayhead: (asset: VideoVisualAssetDto) => void;
  onSeekTimeline: (timelineSeconds: number) => void;
  onDeleteAsset: (assetId: string) => void;
}> = ({ asset, edl, busy, onPlaceAtPlayhead, onSeekTimeline, onDeleteAsset }) => {
  const [hovered, setHovered] = useState(false);
  const isMotion = asset.kind === "MotionGraphic" || Boolean(asset.mimeType?.startsWith("video/"));
  const previewSrc = isMotion ? asset.posterSignedUrl ?? asset.signedUrl : asset.signedUrl;
  const refOverlay = edl?.overlays.find((o) => o.mediaAssetId === asset.id);

  return (
    <Card
      variant="outlined"
      draggable={Boolean(edl)}
      onDragStart={(e) => {
        e.dataTransfer.setData(VISUAL_ASSET_DRAG_MIME, asset.id);
        e.dataTransfer.effectAllowed = "copy";
      }}
      onMouseEnter={() => setHovered(true)}
      onMouseLeave={() => setHovered(false)}
      data-testid={`visual-asset-card-${asset.id}`}
      sx={{
        borderRadius: 2,
        cursor: edl ? "grab" : "default",
      }}
    >
      <Box sx={{ bgcolor: "#09090b", position: "relative", overflow: "hidden" }}>
        {isMotion && (hovered || !asset.posterSignedUrl) ? (
          <video
            src={asset.signedUrl}
            autoPlay={hovered}
            muted
            loop
            playsInline
            data-testid={`visual-asset-video-${asset.id}`}
            className="w-full h-28 object-contain bg-black block"
          />
        ) : (
          <img
            src={previewSrc}
            alt={asset.title}
            className="w-full h-28 object-contain bg-black block"
          />
        )}
      </Box>
      <CardContent sx={{ p: 1, "&:last-child": { pb: 1 } }}>
        <Stack direction="row" spacing={0.5} alignItems="center" justifyContent="space-between" sx={{ mb: 0.5 }}>
          <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap>
            <Chip
              size="small"
              label={isMotion ? "Motion" : asset.kind}
              color={isMotion ? "secondary" : "default"}
              sx={{ height: 20, fontSize: 10 }}
            />
            {isMotion && asset.durationSeconds && (
              <Typography variant="caption" color="text.secondary" sx={{ fontSize: 10 }}>
                {asset.durationSeconds.toFixed(1)}s
              </Typography>
            )}
          </Stack>
          <IconButton
            size="small"
            color="error"
            aria-label={`Delete ${asset.title}`}
            disabled={Boolean(refOverlay) || busy}
            title={
              refOverlay
                ? "Remove this asset from the timeline before deleting"
                : "Delete unused asset"
            }
            onClick={() => onDeleteAsset(asset.id)}
            data-testid={`delete-visual-asset-btn-${asset.id}`}
          >
            <DeleteOutlineIcon fontSize="small" />
          </IconButton>
        </Stack>
        <Typography variant="caption" sx={{ fontWeight: 600, display: "block", mb: 0.5 }} noWrap>
          {asset.title}
        </Typography>
        {refOverlay ? (
          <Chip
            size="small"
            color="primary"
            variant="outlined"
            clickable
            label={`On Timeline (${formatTimecode(refOverlay.timelineStart)})`}
            onClick={() => onSeekTimeline(refOverlay.timelineStart)}
            sx={{ height: 22, fontSize: 10 }}
          />
        ) : (
          edl && (
            <Button
              size="small"
              variant="text"
              onClick={() => onPlaceAtPlayhead(asset)}
              sx={{ px: 0.5, py: 0, minHeight: 22, fontSize: 11, textTransform: "none" }}
            >
              Place at Playhead
            </Button>
          )
        )}
      </CardContent>
    </Card>
  );
};

export const StudioVisualsDrawer: React.FC<StudioVisualsDrawerProps> = ({
  visualAssets,
  edl,
  uploadingVisual,
  busyAssetId,
  onTriggerUploadImage,
  onOpenLinkCardDialog,
  onOpenMotionDialog,
  onPlaceAtPlayhead,
  onSeekTimeline,
  onDeleteAsset,
}) => {
  return (
    <Stack spacing={1.5}>
      <Stack spacing={0.75}>
        <Button
          size="small"
          variant="contained"
          fullWidth
          startIcon={<AutoAwesomeOutlinedIcon fontSize="small" />}
          onClick={onOpenMotionDialog}
          data-testid="add-motion-graphic-btn"
          sx={{ textTransform: "none" }}
        >
          Add Motion Graphic
        </Button>
        <Stack direction="row" spacing={0.75}>
          <Button
            size="small"
            variant="outlined"
            fullWidth
            startIcon={<LinkOutlinedIcon fontSize="small" />}
            onClick={onOpenLinkCardDialog}
            data-testid="add-link-card-btn"
            sx={{ textTransform: "none" }}
          >
            Link Card
          </Button>
          <Button
            size="small"
            variant="outlined"
            fullWidth
            startIcon={<AddPhotoAlternateOutlinedIcon fontSize="small" />}
            disabled={uploadingVisual}
            onClick={onTriggerUploadImage}
            data-testid="upload-visual-image-btn"
            sx={{ textTransform: "none" }}
          >
            {uploadingVisual ? "Uploading..." : "Upload"}
          </Button>
        </Stack>
      </Stack>

      {visualAssets.length === 0 ? (
        <Typography variant="caption" color="text.secondary">
          No visual assets yet. Generate a motion graphic, link card, or upload an image. Drag any asset onto the timeline Overlays track.
        </Typography>
      ) : (
        <Stack spacing={1}>
          {visualAssets.map((asset) => (
            <VisualAssetCard
              key={asset.id}
              asset={asset}
              edl={edl}
              busy={busyAssetId === asset.id}
              onPlaceAtPlayhead={onPlaceAtPlayhead}
              onSeekTimeline={onSeekTimeline}
              onDeleteAsset={onDeleteAsset}
            />
          ))}
        </Stack>
      )}
    </Stack>
  );
};
