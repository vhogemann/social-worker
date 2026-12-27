import React from "react";
import Box from "@mui/material/Box";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Tooltip from "@mui/material/Tooltip";
import Typography from "@mui/material/Typography";
import AutoAwesomeMosaicOutlinedIcon from "@mui/icons-material/AutoAwesomeMosaicOutlined";
import CloseIcon from "@mui/icons-material/Close";
import ClosedCaptionOutlinedIcon from "@mui/icons-material/ClosedCaptionOutlined";
import DescriptionOutlinedIcon from "@mui/icons-material/DescriptionOutlined";
import HistoryOutlinedIcon from "@mui/icons-material/HistoryOutlined";
import SubtitlesOutlinedIcon from "@mui/icons-material/SubtitlesOutlined";
import VideoLibraryOutlinedIcon from "@mui/icons-material/VideoLibraryOutlined";
import type { StudioLeftTab } from "./useStudioLayout";

interface RailItem {
  id: StudioLeftTab;
  label: string;
  icon: React.ReactElement;
}

const RAIL_ITEMS: RailItem[] = [
  { id: "transcript", label: "Transcript", icon: <SubtitlesOutlinedIcon fontSize="small" /> },
  { id: "visuals", label: "Visuals", icon: <AutoAwesomeMosaicOutlinedIcon fontSize="small" /> },
  { id: "captions", label: "Captions", icon: <ClosedCaptionOutlinedIcon fontSize="small" /> },
  { id: "clips", label: "Clips", icon: <VideoLibraryOutlinedIcon fontSize="small" /> },
  { id: "details", label: "Details", icon: <DescriptionOutlinedIcon fontSize="small" /> },
  { id: "history", label: "History", icon: <HistoryOutlinedIcon fontSize="small" /> },
];

export const STUDIO_RAIL_WIDTH = 52;

export interface StudioLeftRailProps {
  activeTab: StudioLeftTab | null;
  onToggleTab: (tab: StudioLeftTab) => void;
  drawerWidth: number;
  onCloseDrawer: () => void;
  children?: React.ReactNode;
}

export const StudioLeftRail: React.FC<StudioLeftRailProps> = ({
  activeTab,
  onToggleTab,
  drawerWidth,
  onCloseDrawer,
  children,
}) => {
  const activeMeta = activeTab ? RAIL_ITEMS.find((i) => i.id === activeTab) : null;

  return (
    <Box sx={{ display: "flex", height: "100%", minHeight: 0, flexShrink: 0 }}>
      <Stack
        spacing={0.5}
        alignItems="center"
        sx={{
          width: STUDIO_RAIL_WIDTH,
          py: 1,
          flexShrink: 0,
          bgcolor: "background.paper",
          borderRight: 1,
          borderColor: "divider",
        }}
        data-testid="studio-left-rail"
      >
        {RAIL_ITEMS.map((item) => {
          const isSelected = activeTab === item.id;
          return (
            <Tooltip key={item.id} title={item.label} placement="right">
              <IconButton
                size="small"
                aria-label={item.label}
                color={isSelected ? "primary" : "default"}
                onClick={() => onToggleTab(item.id)}
                data-testid={`studio-rail-${item.id}`}
                sx={{
                  width: 38,
                  height: 38,
                  borderRadius: 1.5,
                  bgcolor: isSelected ? "action.selected" : "transparent",
                }}
              >
                {item.icon}
              </IconButton>
            </Tooltip>
          );
        })}
      </Stack>

      {activeTab && activeMeta && (
        <Box
          data-testid={`studio-drawer-${activeTab}`}
          sx={{
            width: drawerWidth,
            height: "100%",
            minHeight: 0,
            display: "flex",
            flexDirection: "column",
            bgcolor: "background.paper",
            overflow: "hidden",
          }}
        >
          <Stack
            direction="row"
            justifyContent="space-between"
            alignItems="center"
            sx={{
              px: 1.5,
              py: 1,
              flexShrink: 0,
              borderBottom: 1,
              borderColor: "divider",
            }}
          >
            <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
              {activeMeta.label}
            </Typography>
            <IconButton
              size="small"
              aria-label={`Close ${activeMeta.label} drawer`}
              onClick={onCloseDrawer}
              data-testid="studio-left-drawer-close-btn"
            >
              <CloseIcon fontSize="small" />
            </IconButton>
          </Stack>
          <Box
            className="studio-scroll"
            sx={{
              flex: 1,
              minHeight: 0,
              overflowY: "auto",
              p: 1.5,
            }}
          >
            {children}
          </Box>
        </Box>
      )}
    </Box>
  );
};
