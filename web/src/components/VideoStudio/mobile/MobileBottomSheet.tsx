import React from "react";
import Box from "@mui/material/Box";
import Drawer from "@mui/material/Drawer";
import IconButton from "@mui/material/IconButton";
import Stack from "@mui/material/Stack";
import Typography from "@mui/material/Typography";
import CloseIcon from "@mui/icons-material/Close";

export interface MobileBottomSheetProps {
  open: boolean;
  title: string;
  onClose: () => void;
  testId?: string;
  maxHeight?: string;
  children: React.ReactNode;
}

export const MobileBottomSheet: React.FC<MobileBottomSheetProps> = ({
  open,
  title,
  onClose,
  testId,
  maxHeight = "82dvh",
  children,
}) => {
  return (
    <Drawer
      anchor="bottom"
      open={open}
      onClose={onClose}
      PaperProps={{
        "data-testid": testId,
        sx: {
          borderTopLeftRadius: 16,
          borderTopRightRadius: 16,
          maxHeight,
          display: "flex",
          flexDirection: "column",
          bgcolor: "background.paper",
          backgroundImage: "none",
          pb: "env(safe-area-inset-bottom, 0px)",
          pl: "env(safe-area-inset-left, 0px)",
          pr: "env(safe-area-inset-right, 0px)",
        },
      }}
    >
      <Box sx={{ display: "flex", justifyContent: "center", pt: 1, pb: 0.25, flexShrink: 0 }}>
        <Box
          sx={{
            width: 36,
            height: 4,
            borderRadius: 99,
            bgcolor: "divider",
          }}
        />
      </Box>
      <Stack
        direction="row"
        alignItems="center"
        justifyContent="space-between"
        sx={{
          px: 2,
          pb: 1,
          borderBottom: 1,
          borderColor: "divider",
          flexShrink: 0,
        }}
      >
        <Typography variant="subtitle1" sx={{ fontWeight: 700, minWidth: 0 }} noWrap>
          {title}
        </Typography>
        <IconButton
          onClick={onClose}
          aria-label={`Close ${title}`}
          sx={{ minWidth: 44, minHeight: 44 }}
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
          p: 2,
          scrollPaddingBottom: "24px",
        }}
      >
        {children}
      </Box>
    </Drawer>
  );
};
