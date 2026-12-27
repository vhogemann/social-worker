import React, { useRef } from "react";
import Box from "@mui/material/Box";

export interface StudioResizeHandleProps {
  orientation: "vertical" | "horizontal";
  ariaLabel: string;
  onResize: (deltaPx: number) => void;
  testId?: string;
}

export const StudioResizeHandle: React.FC<StudioResizeHandleProps> = ({
  orientation,
  ariaLabel,
  onResize,
  testId,
}) => {
  const lastPosRef = useRef<number | null>(null);

  const isVertical = orientation === "vertical";

  const handlePointerDown = (e: React.PointerEvent<HTMLDivElement>) => {
    if (e.button !== 0) return;
    e.preventDefault();
    const target = e.currentTarget;
    target.setPointerCapture?.(e.pointerId);
    lastPosRef.current = isVertical ? e.clientX : e.clientY;
  };

  const handlePointerMove = (e: React.PointerEvent<HTMLDivElement>) => {
    if (lastPosRef.current === null) return;
    const current = isVertical ? e.clientX : e.clientY;
    const delta = current - lastPosRef.current;
    if (delta !== 0) {
      lastPosRef.current = current;
      onResize(delta);
    }
  };

  const handlePointerUp = () => {
    lastPosRef.current = null;
  };

  return (
    <Box
      role="separator"
      aria-orientation={orientation}
      aria-label={ariaLabel}
      data-testid={testId}
      onPointerDown={handlePointerDown}
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      onPointerCancel={handlePointerUp}
      sx={{
        flexShrink: 0,
        width: isVertical ? 5 : "100%",
        height: isVertical ? "100%" : 5,
        cursor: isVertical ? "col-resize" : "row-resize",
        bgcolor: "transparent",
        position: "relative",
        touchAction: "none",
        "&::after": {
          content: '""',
          position: "absolute",
          ...(isVertical
            ? { top: 0, bottom: 0, left: 2, width: 1 }
            : { left: 0, right: 0, top: 2, height: 1 }),
          bgcolor: "divider",
          transition: "background-color 120ms ease",
        },
        "&:hover::after, &:active::after": {
          bgcolor: "primary.main",
        },
      }}
    />
  );
};
