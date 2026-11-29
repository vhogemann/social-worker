import { describe, it, expect } from 'vitest';
import {
  boostThinStrokes,
  extractSvgDimensions,
  resolveSvgCssVariables,
} from '../src/services/svg-css-resolver.js';

describe('svg-css-resolver', () => {
  it('strips remote @import rules and resolves nested var() and color-mix()', () => {
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 400 200" style="--bg:#000000;--fg:#ffffff;--accent:#6366f1">
<style>
  @import url('https://fonts.googleapis.com/css2?family=Inter:wght@400&display=swap');
  svg {
    --_text: var(--fg);
    --_muted: var(--muted, color-mix(in srgb, var(--fg) 50%, var(--bg)));
    --_arrow: var(--accent, color-mix(in srgb, var(--fg) 80%, var(--bg)));
  }
</style>
<rect fill="var(--_muted)" stroke="var(--_arrow)" />
<text fill="var(--_text)">Hello</text>
</svg>`;

    const resolved = resolveSvgCssVariables(svg);

    expect(resolved).not.toContain('@import');
    expect(resolved).not.toContain('var(--');
    expect(resolved).not.toContain('color-mix(');
    expect(resolved).toContain('fill="#808080"');
    expect(resolved).toContain('stroke="#6366f1"');
    expect(resolved).toContain('fill="#ffffff"');
  });

  it('extracts dimensions from viewBox first and falls back to width/height', () => {
    expect(extractSvgDimensions('<svg viewBox="0 0 512.5 256.25" width="100" height="50"></svg>')).toEqual({
      width: 512.5,
      height: 256.25,
    });
    expect(extractSvgDimensions('<svg width="320" height="480"></svg>')).toEqual({
      width: 320,
      height: 480,
    });
  });

  it('normalizes both sans-serif Inter and monospace font declarations cleanly', () => {
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100">
<style>
  text { font-family: 'Inter', system-ui, sans-serif; }
  code { font-family: 'JetBrains Mono', ui-monospace, SFMono-Regular, monospace; }
  .mono2 { font-family: ui-monospace, monospace; }
</style>
<text>Body</text>
</svg>`;

    const resolved = resolveSvgCssVariables(svg);
    expect(resolved).toContain("font-family: 'Inter', 'Noto Sans', 'DejaVu Sans', sans-serif");
    expect(resolved).toContain("font-family: 'JetBrains Mono', 'DejaVu Sans Mono', monospace");
    expect(resolved).not.toContain('SFMono-Regular');
  });

  it('boosts hairline stroke widths only when downscaled while preserving zero strokes', () => {
    const svg =
      '<svg><path stroke-width="0.75" /><rect style="stroke-width: 1px" /><circle stroke-width="0" /><line stroke-width="2.5" /></svg>';

    expect(boostThinStrokes(svg, 1.0)).toBe(svg);

    const boosted = boostThinStrokes(svg, 0.65);
    expect(boosted).not.toContain('stroke-width="0.75"');
    expect(boosted).not.toContain('stroke-width: 1px');
    expect(boosted).toContain('stroke-width="0"');
    expect(boosted).toContain('stroke-width="2.5"');
  });
});
