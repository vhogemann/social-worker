import React from "react";
import Box from "@mui/material/Box";
import ButtonBase from "@mui/material/ButtonBase";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import AutoAwesomeMosaicOutlinedIcon from "@mui/icons-material/AutoAwesomeMosaicOutlined";
import AutoAwesomeOutlinedIcon from "@mui/icons-material/AutoAwesomeOutlined";
import MoreHorizIcon from "@mui/icons-material/MoreHoriz";
import SubtitlesOutlinedIcon from "@mui/icons-material/SubtitlesOutlined";
import ViewTimelineOutlinedIcon from "@mui/icons-material/ViewTimelineOutlined";

export type MobileStudioTab = "timeline" | "transcript" | "ai" | "overlays" | "more";

const DOCK_ITEMS: Array<{ id: MobileStudioTab; label: string; icon: React.ReactElement }> = [
  { id: "timeline", label: "Timeline", icon: <ViewTimelineOutlinedIcon fontSize="small" /> },
  { id: "transcript", label: "Transcript", icon: <SubtitlesOutlinedIcon fontSize="small" /> },
  { id: "ai", label: "AI", icon: <AutoAwesomeOutlinedIcon fontSize="small" /> },
  { id: "overlays", label: "Overlays", icon: <AutoAwesomeMosaicOutlinedIcon fontSize="small" /> },
  { id: "more", label: "More", icon: <MoreHorizIcon fontSize="small" /> },
];

export interface MobileBottomDockProps {
  activeTab: MobileStudioTab;
  onChangeTab: (tab: MobileStudioTab) => void;
}

export const MobileBottomDock: React.FC<MobileBottomDockProps> = ({
  activeTab,
  onChangeTab,
}) => {
  return (
    <Stack
      direction="row"
      role="tablist"
      aria-label="Mobile studio workspace"
      data-testid="mobile-bottom-dock"
      sx={{
        minHeight: 58,
        flexShrink: 0,
        pt: 0.25,
        pb: "max(6px, env(safe-area-inset-bottom, 0px))",
        pl: "env(safe-area-inset-left, 0px)",
        pr: "env(safe-area-inset-right, 0px)",
        bgcolor: "background.paper",
        borderTop: 1,
        borderColor: "divider",
      }}
    >
      {DOCK_ITEMS.map((item) => {
        const active = activeTab === item.id;
        return (
          <ButtonBase
            key={item.id}
            role="tab"
            aria-selected={active}
            aria-label={item.label}
            onClick={() => onChangeTab(item.id)}
            data-testid={`mobile-tab-${item.id}`}
            sx={{
              flex: 1,
              minWidth: 44,
              minHeight: 48,
              position: "relative",
              display: "flex",
              flexDirection: "column",
              alignItems: "center",
              justifyContent: "center",
              gap: 0.25,
              color: active ? "primary.main" : "text.secondary",
            }}
          >
            {active && (
              <Box
                sx={{
                  position: "absolute",
                  top: -2,
                  left: "24%",
                  right: "24%",
                  height: 2,
                  borderRadius: 99,
                  bgcolor: "primary.main",
                }}
              />
            )}
            {item.icon}
            <Typography
              variant="caption"
              sx={{
                fontSize: 10,
                fontWeight: active ? 700 : 500,
                lineHeight: 1.1,
              }}
              noWrap
            >
              {item.label}
            </Typography>
          </ButtonBase>
        );
      })}
    </Stack>
  );
};
