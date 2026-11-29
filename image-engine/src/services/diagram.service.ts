import { renderMermaidSVG, THEMES } from 'beautiful-mermaid';
import { createCanvas, loadImage } from '@napi-rs/canvas';
import sharp from 'sharp';
import { initFonts } from './template.service.js';
import { drawSocialCard } from './card-layout.service.js';
import { boostThinStrokes, extractSvgDimensions, resolveSvgCssVariables } from './svg-css-resolver.js';
import { DiagramAspectRatio, DiagramRenderSpec, DiagramTheme } from '../types/diagram.js';

export class DiagramSyntaxError extends Error {
  public readonly hint: string;

  constructor(message: string, hint?: string) {
    super(message);
    this.name = 'DiagramSyntaxError';
    this.hint =
      hint ??
      'Supported Mermaid diagram types: flowchart (or graph), sequenceDiagram, stateDiagram-v2, classDiagram, erDiagram. Quote node labels containing parentheses or brackets, e.g. A["API (v2)"].';
  }
}

interface CardThemePalette {
  outerBg: string;
  cardBg: string;
  cardBorder: string;
  titleColor: string;
  subtitleColor: string;
  mermaid: {
    bg: string;
    fg: string;
    accent?: string;
    line?: string;
    muted?: string;
    surface?: string;
    border?: string;
  };
}

export interface DiagramRenderOutput {
  buffer: Buffer;
  width: number;
  height: number;
  resolvedAspectRatio: '16:9' | '1:1' | '4:5';
}

const LIGHT_PRESETS = new Set<string>([
  'light',
  'zinc-light',
  'tokyo-night-light',
  'catppuccin-latte',
  'nord-light',
  'github-light',
  'solarized-light',
]);

function parseHexColor(hex: string): { r: number; g: number; b: number } | null {
  const clean = hex.trim().replace('#', '');
  if (/^[0-9a-f]{3}$/i.test(clean)) {
    return {
      r: parseInt(clean[0] + clean[0], 16),
      g: parseInt(clean[1] + clean[1], 16),
      b: parseInt(clean[2] + clean[2], 16),
    };
  }
  if (/^[0-9a-f]{6}$/i.test(clean)) {
    return {
      r: parseInt(clean.slice(0, 2), 16),
      g: parseInt(clean.slice(2, 4), 16),
      b: parseInt(clean.slice(4, 6), 16),
    };
  }
  return null;
}

function formatHexColor(r: number, g: number, b: number): string {
  const clamp = (v: number) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0');
  return `#${clamp(r)}${clamp(g)}${clamp(b)}`;
}

function blendHex(hexA: string, hexB: string, t: number): string {
  const a = parseHexColor(hexA);
  const b = parseHexColor(hexB);
  if (!a || !b) {
    return hexA;
  }
  const ratio = Math.max(0, Math.min(1, t));
  return formatHexColor(
    a.r + (b.r - a.r) * ratio,
    a.g + (b.g - a.g) * ratio,
    a.b + (b.b - a.b) * ratio
  );
}

function relativeLuminance(rgb: { r: number; g: number; b: number }): number {
  const channel = (c: number) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  };
  return 0.2126 * channel(rgb.r) + 0.7152 * channel(rgb.g) + 0.0722 * channel(rgb.b);
}

export function computeContrastRatio(hexA: string, hexB: string): number {
  const rgbA = parseHexColor(hexA);
  const rgbB = parseHexColor(hexB);
  if (!rgbA || !rgbB) {
    return 1;
  }
  const l1 = relativeLuminance(rgbA);
  const l2 = relativeLuminance(rgbB);
  const lighter = Math.max(l1, l2);
  const darker = Math.min(l1, l2);
  return (lighter + 0.05) / (darker + 0.05);
}

export function ensureContrast(
  colorHex: string,
  bgHex: string,
  towardHex: string,
  minRatio: number
): string {
  if (computeContrastRatio(colorHex, bgHex) >= minRatio) {
    return colorHex;
  }
  if (computeContrastRatio(towardHex, bgHex) < minRatio) {
    return towardHex;
  }

  let low = 0;
  let high = 1;
  let best = towardHex;
  for (let i = 0; i < 16; i++) {
    const mid = (low + high) / 2;
    const candidate = blendHex(colorHex, towardHex, mid);
    if (computeContrastRatio(candidate, bgHex) >= minRatio) {
      best = candidate;
      high = mid;
    } else {
      low = mid;
    }
  }
  return best;
}

export function stripMermaidFences(raw: string): string {
  let cleaned = raw.trim();
  const fenceMatch = cleaned.match(/^```(?:mermaid)?\s*\r?\n([\s\S]*?)\r?\n?```$/i);
  if (fenceMatch) {
    cleaned = fenceMatch[1].trim();
  }
  return cleaned;
}

export function resolveThemePalette(theme: DiagramTheme): CardThemePalette {
  if (theme === 'dark') {
    return {
      outerBg: '#0f172a',
      cardBg: '#1e293b',
      cardBorder: '#334155',
      titleColor: '#f8fafc',
      subtitleColor: '#cbd5e1',
      mermaid: {
        bg: '#1e293b',
        fg: '#f8fafc',
        accent: '#818cf8',
        line: '#94a3b8',
        muted: '#cbd5e1',
        surface: '#0f172a',
        border: '#64748b',
      },
    };
  }

  if (theme === 'light') {
    return {
      outerBg: '#f1f5f9',
      cardBg: '#ffffff',
      cardBorder: '#cbd5e1',
      titleColor: '#0f172a',
      subtitleColor: '#475569',
      mermaid: {
        bg: '#ffffff',
        fg: '#0f172a',
        accent: '#4f46e5',
        line: '#475569',
        muted: '#334155',
        surface: '#f1f5f9',
        border: '#94a3b8',
      },
    };
  }

  const preset = (THEMES as Record<string, CardThemePalette['mermaid']>)[theme];
  const isLight = LIGHT_PRESETS.has(theme);
  if (!preset) {
    return resolveThemePalette(isLight ? 'light' : 'dark');
  }

  const cardBg = preset.bg;
  const fg = preset.fg;
  const extremeContrastTarget = isLight ? '#0f172a' : '#f8fafc';
  const mutedTarget = computeContrastRatio(fg, cardBg) >= 4.6 ? fg : extremeContrastTarget;
  const lineTarget = computeContrastRatio(fg, cardBg) >= 3.2 ? fg : extremeContrastTarget;
  const borderTarget = computeContrastRatio(fg, cardBg) >= 2.4 ? fg : extremeContrastTarget;

  const rawMuted = preset.muted ?? blendHex(cardBg, fg, 0.65);
  const rawLine = preset.line ?? blendHex(cardBg, fg, 0.55);
  const rawBorder = preset.border ?? blendHex(cardBg, fg, 0.35);

  const muted = ensureContrast(rawMuted, cardBg, mutedTarget, 4.6);
  const line = ensureContrast(rawLine, cardBg, lineTarget, 3.2);
  const border = ensureContrast(rawBorder, cardBg, borderTarget, 2.4);
  const surface = preset.surface ?? blendHex(cardBg, fg, isLight ? 0.05 : 0.07);
  const outerBg = preset.surface ?? blendHex(cardBg, '#000000', isLight ? 0.05 : 0.35);

  return {
    outerBg,
    cardBg,
    cardBorder: border,
    titleColor: fg,
    subtitleColor: muted,
    mermaid: {
      bg: cardBg,
      fg,
      accent: preset.accent,
      line,
      muted,
      surface,
      border,
    },
  };
}

export function selectResolution(
  aspectRatio: DiagramAspectRatio,
  svgWidth: number,
  svgHeight: number
): { width: number; height: number; resolvedAspectRatio: '16:9' | '1:1' | '4:5' } {
  let target: '16:9' | '1:1' | '4:5';

  if (aspectRatio === 'auto') {
    const ratio = svgHeight > 0 ? svgWidth / svgHeight : 1;
    if (ratio > 1.3) {
      target = '16:9';
    } else if (ratio < 0.85) {
      target = '4:5';
    } else {
      target = '1:1';
    }
  } else {
    target = aspectRatio;
  }

  switch (target) {
    case '1:1':
      return { width: 1080, height: 1080, resolvedAspectRatio: '1:1' };
    case '4:5':
      return { width: 1080, height: 1350, resolvedAspectRatio: '4:5' };
    case '16:9':
    default:
      return { width: 1200, height: 675, resolvedAspectRatio: '16:9' };
  }
}

export async function renderDiagram(spec: DiagramRenderSpec): Promise<DiagramRenderOutput> {
  initFonts();

  const cleanCode = stripMermaidFences(spec.code);
  if (!cleanCode) {
    throw new DiagramSyntaxError('Mermaid diagram code cannot be empty.');
  }

  const palette = resolveThemePalette(spec.theme);

  let rawSvg: string;
  try {
    rawSvg = renderMermaidSVG(cleanCode, {
      ...palette.mermaid,
      font: 'Inter',
      padding: 12,
      transparent: true,
    });
  } catch (err: any) {
    const msg = err instanceof Error ? err.message : String(err);
    throw new DiagramSyntaxError(`Invalid Mermaid diagram syntax: ${msg}`);
  }

  let resolvedSvg = resolveSvgCssVariables(rawSvg);
  let { width: svgW, height: svgH } = extractSvgDimensions(resolvedSvg);
  const { width: totalWidth, height: totalHeight, resolvedAspectRatio } = selectResolution(
    spec.aspectRatio,
    svgW,
    svgH
  );

  const mainCanvas = createCanvas(totalWidth, totalHeight);
  const mainCtx = mainCanvas.getContext('2d');

  const { contentX, contentY, contentW, contentH } = drawSocialCard(mainCtx, {
    width: totalWidth,
    height: totalHeight,
    cardStyle: spec.cardStyle,
    transparent: false,
    outerBg: palette.outerBg,
    cardBg: palette.cardBg,
    cardBorder: palette.cardBorder,
    titleColor: palette.titleColor,
    subtitleColor: palette.subtitleColor,
    title: spec.title,
    subtitle: spec.subtitle,
  });

  const initialScale = Math.min(contentW / svgW, contentH / svgH);
  if (initialScale < 0.85) {
    try {
      const compactRawSvg = renderMermaidSVG(cleanCode, {
        ...palette.mermaid,
        font: 'Inter',
        padding: 8,
        nodeSpacing: 18,
        layerSpacing: 28,
        transparent: true,
      });
      const compactResolved = resolveSvgCssVariables(compactRawSvg);
      const compactDims = extractSvgDimensions(compactResolved);
      const compactScale = Math.min(contentW / compactDims.width, contentH / compactDims.height);
      if (compactScale > initialScale) {
        resolvedSvg = compactResolved;
        svgW = compactDims.width;
        svgH = compactDims.height;
      }
    } catch {
    }
  }

  const maxScale = 3.6;
  const scale = Math.min(contentW / svgW, contentH / svgH, maxScale);
  const finalSvg = boostThinStrokes(resolvedSvg, scale);

  const targetW = Math.max(1, Math.round(svgW * scale));
  const targetH = Math.max(1, Math.round(svgH * scale));
  const density = Math.max(144, Math.min(500, Math.round(72 * scale * 2)));

  const diagramPngBuffer = await sharp(Buffer.from(finalSvg, 'utf-8'), { density })
    .resize(targetW, targetH, {
      fit: 'inside',
      withoutEnlargement: false,
      background: { r: 0, g: 0, b: 0, alpha: 0 },
    })
    .png()
    .toBuffer();

  const diagramImage = await loadImage(diagramPngBuffer);
  const drawX = Math.round(contentX + (contentW - diagramImage.width) / 2);
  const drawY = Math.round(contentY + (contentH - diagramImage.height) / 2);

  mainCtx.drawImage(diagramImage, drawX, drawY);

  return {
    buffer: mainCanvas.toBuffer('image/png'),
    width: totalWidth,
    height: totalHeight,
    resolvedAspectRatio,
  };
}
