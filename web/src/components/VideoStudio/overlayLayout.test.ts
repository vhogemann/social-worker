import { describe, it, expect } from "vitest";
import { getCanvasContainerSx, getOverlayRenderSpec, type OverlayAspectRatio } from "./overlayLayout";

function parsePercent(val: unknown): number {
  if (typeof val !== "string" || !val.endsWith("%")) {
    throw new Error(`Expected percentage string, got ${String(val)}`);
  }
  return Number.parseFloat(val.slice(0, -1));
}

describe("overlayLayout", () => {
  const aspects: OverlayAspectRatio[] = ["16:9", "9:16"];

  it("keeps pip_top_right and pip_bottom_right strictly inside [0%, 100%] bounds", () => {
    for (const aspect of aspects) {
      const topRight = getOverlayRenderSpec("pip_top_right", aspect);
      expect(topRight.kind).toBe("anchored");
      const top = parsePercent(topRight.imageStyle.top);
      const right = parsePercent(topRight.imageStyle.right);
      const maxW = parsePercent(topRight.imageStyle.maxWidth);
      const maxH = parsePercent(topRight.imageStyle.maxHeight);
      expect(top).toBeGreaterThanOrEqual(0);
      expect(right).toBeGreaterThanOrEqual(0);
      expect(top + maxH).toBeLessThanOrEqual(100);
      expect(right + maxW).toBeLessThanOrEqual(100);

      const bottomRight = getOverlayRenderSpec("pip_bottom_right", aspect);
      expect(bottomRight.kind).toBe("anchored");
      const bottom = parsePercent(bottomRight.imageStyle.bottom);
      const bRight = parsePercent(bottomRight.imageStyle.right);
      const bMaxW = parsePercent(bottomRight.imageStyle.maxWidth);
      const bMaxH = parsePercent(bottomRight.imageStyle.maxHeight);
      expect(bottom).toBeGreaterThanOrEqual(0);
      expect(bRight).toBeGreaterThanOrEqual(0);
      expect(bottom + bMaxH).toBeLessThanOrEqual(100);
      expect(bRight + bMaxW).toBeLessThanOrEqual(100);
    }
  });

  it("centers lower_third horizontally within bounds", () => {
    for (const aspect of aspects) {
      const spec = getOverlayRenderSpec("lower_third", aspect);
      expect(spec.kind).toBe("anchored");
      expect(spec.imageStyle.left).toBe("50%");
      expect(spec.imageStyle.transform).toBe("translateX(-50%)");
      const bottom = parsePercent(spec.imageStyle.bottom);
      const maxW = parsePercent(spec.imageStyle.maxWidth);
      const maxH = parsePercent(spec.imageStyle.maxHeight);
      expect(maxW).toBeLessThanOrEqual(100);
      expect(bottom + maxH).toBeLessThanOrEqual(100);
    }
  });

  it("renders backdrop containers for split_top and fullscreen", () => {
    for (const aspect of aspects) {
      const splitTop = getOverlayRenderSpec("split_top", aspect);
      expect(splitTop.kind).toBe("backdrop");
      expect(splitTop.containerStyle?.top).toBe(0);
      expect(splitTop.containerStyle?.width).toBe("100%");
      expect(splitTop.containerStyle?.height).toBe("45%");
      expect(splitTop.imageStyle.objectFit).toBe("contain");

      const fullscreen = getOverlayRenderSpec("fullscreen", aspect);
      expect(fullscreen.kind).toBe("backdrop");
      expect(fullscreen.containerStyle?.inset).toBe(0);
      expect(fullscreen.imageStyle.objectFit).toBe("contain");

      const transparent = getOverlayRenderSpec("fullscreen_transparent", aspect);
      expect(transparent.kind).toBe("anchored");
      expect(transparent.imageStyle.inset).toBe(0);
      expect(transparent.imageStyle.objectFit).toBe("contain");
    }
  });

  it("computes portrait and landscape canvas sx constraints", () => {
    const portraitSx = getCanvasContainerSx(true) as Record<string, unknown>;
    expect(portraitSx.aspectRatio).toBe("9 / 16");
    expect(portraitSx.overflow).toBe("hidden");

    const landscapeSx = getCanvasContainerSx(false) as Record<string, unknown>;
    expect(landscapeSx.aspectRatio).toBe("16 / 9");
    expect(landscapeSx.overflow).toBe("hidden");
  });

  it("computes fluid container-query canvas sx for studio mode", () => {
    const portraitFluid = getCanvasContainerSx(true, true) as Record<string, unknown>;
    expect(portraitFluid.aspectRatio).toBe("9 / 16");
    expect(String(portraitFluid.width)).toContain("100cqw");
    expect(String(portraitFluid.width)).toContain("100cqh");
    expect(portraitFluid.maxHeight).toBe("100%");

    const landscapeFluid = getCanvasContainerSx(false, true) as Record<string, unknown>;
    expect(landscapeFluid.aspectRatio).toBe("16 / 9");
    expect(String(landscapeFluid.width)).toContain("100cqw");
    expect(String(landscapeFluid.width)).toContain("100cqh");
    expect(landscapeFluid.maxWidth).toBe("100%");
  });
});
