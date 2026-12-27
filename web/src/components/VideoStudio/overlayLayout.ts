import type React from "react";
import type { SxProps, Theme } from "@mui/material/styles";

export type OverlayAspectRatio = "16:9" | "9:16";

export interface OverlayRenderSpec {
  kind: "anchored" | "backdrop";
  containerStyle?: React.CSSProperties;
  imageStyle: React.CSSProperties;
}

export function getOverlayRenderSpec(
  layout: string,
  aspectRatio: OverlayAspectRatio
): OverlayRenderSpec {
  const isPortrait = aspectRatio === "9:16";

  switch (layout) {
    case "pip_top_right":
      return {
        kind: "anchored",
        imageStyle: {
          position: "absolute",
          top: isPortrait ? "3%" : "4%",
          right: isPortrait ? "4%" : "3%",
          maxWidth: isPortrait ? "46%" : "38%",
          maxHeight: isPortrait ? "30%" : "42%",
          width: "auto",
          height: "auto",
          display: "block",
          pointerEvents: "none",
        },
      };
    case "pip_bottom_right":
      return {
        kind: "anchored",
        imageStyle: {
          position: "absolute",
          bottom: isPortrait ? "4%" : "5%",
          right: isPortrait ? "4%" : "3%",
          maxWidth: isPortrait ? "46%" : "38%",
          maxHeight: isPortrait ? "30%" : "42%",
          width: "auto",
          height: "auto",
          display: "block",
          pointerEvents: "none",
        },
      };
    case "lower_third":
      return {
        kind: "anchored",
        imageStyle: {
          position: "absolute",
          bottom: isPortrait ? "4%" : "5%",
          left: "50%",
          transform: "translateX(-50%)",
          maxWidth: isPortrait ? "90%" : "86%",
          maxHeight: isPortrait ? "20%" : "22%",
          width: "auto",
          height: "auto",
          display: "block",
          pointerEvents: "none",
        },
      };
    case "split_top":
      return {
        kind: "backdrop",
        containerStyle: {
          position: "absolute",
          top: 0,
          left: 0,
          width: "100%",
          height: "45%",
          backgroundColor: "#09090b",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          overflow: "hidden",
          pointerEvents: "none",
        },
        imageStyle: {
          maxWidth: "100%",
          maxHeight: "100%",
          width: "auto",
          height: "auto",
          objectFit: "contain",
          display: "block",
        },
      };
    case "fullscreen_transparent":
      return {
        kind: "anchored",
        imageStyle: {
          position: "absolute",
          inset: 0,
          width: "100%",
          height: "100%",
          objectFit: "contain",
          display: "block",
          pointerEvents: "none",
        },
      };
    case "fullscreen":
    default:
      return {
        kind: "backdrop",
        containerStyle: {
          position: "absolute",
          inset: 0,
          backgroundColor: "#09090b",
          display: "flex",
          alignItems: "center",
          justifyContent: "center",
          overflow: "hidden",
          pointerEvents: "none",
        },
        imageStyle: {
          maxWidth: "100%",
          maxHeight: "100%",
          width: "auto",
          height: "auto",
          objectFit: "contain",
          display: "block",
        },
      };
  }
}

export function getCanvasContainerSx(isPortrait: boolean, fluid = false): SxProps<Theme> {
  if (fluid) {
    return {
      position: "relative",
      overflow: "hidden",
      bgcolor: "#000000",
      aspectRatio: isPortrait ? "9 / 16" : "16 / 9",
      width: isPortrait
        ? "min(100%, 100cqw, calc(100cqh * 9 / 16))"
        : "min(100%, 100cqw, calc(100cqh * 16 / 9))",
      maxWidth: "100%",
      maxHeight: "100%",
      display: "flex",
      alignItems: "center",
      justifyContent: "center",
    };
  }

  return {
    position: "relative",
    overflow: "hidden",
    bgcolor: "#000000",
    aspectRatio: isPortrait ? "9 / 16" : "16 / 9",
    width: isPortrait
      ? {
          xs: "min(100%, calc(420px * 9 / 16))",
          md: "min(100%, calc(520px * 9 / 16))",
        }
      : {
          xs: "min(100%, calc(360px * 16 / 9))",
          md: "min(100%, calc(440px * 16 / 9))",
        },
    display: "flex",
    alignItems: "center",
    justifyContent: "center",
  };
}
