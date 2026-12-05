import { createCanvas, Image, loadImage, SKRSContext2D } from '@napi-rs/canvas';
import sharp from 'sharp';
import { initFonts } from './template.service.js';
import { wrapLines } from './card-layout.service.js';
import { LinkCardRenderInput } from '../types/link-card.js';

interface LinkCardPalette {
  cardBg: string;
  border: string;
  headline: string;
  excerpt: string;
  meta: string;
  accent: string;
  badgeBg: string;
  badgeText: string;
  quoteBg: string;
  divider: string;
  shadow: string;
}

const DARK_PALETTE: LinkCardPalette = {
  cardBg: '#111827',
  border: '#334155',
  headline: '#F8FAFC',
  excerpt: '#CBD5E1',
  meta: '#94A3B8',
  accent: '#38BDF8',
  badgeBg: 'rgba(56, 189, 248, 0.16)',
  badgeText: '#7DD3FC',
  quoteBg: 'rgba(56, 189, 248, 0.12)',
  divider: '#1E293B',
  shadow: 'rgba(2, 6, 23, 0.55)',
};

const LIGHT_PALETTE: LinkCardPalette = {
  cardBg: '#FFFFFF',
  border: '#CBD5E1',
  headline: '#0F172A',
  excerpt: '#475569',
  meta: '#64748B',
  accent: '#2563EB',
  badgeBg: 'rgba(37, 99, 235, 0.10)',
  badgeText: '#1D4ED8',
  quoteBg: 'rgba(37, 99, 235, 0.08)',
  divider: '#E2E8F0',
  shadow: 'rgba(15, 23, 42, 0.24)',
};

function decodeImageBuffer(raw?: string | null): Buffer | null {
  if (!raw || !raw.trim()) {
    return null;
  }
  const trimmed = raw.trim();
  const base64Part = trimmed.includes(',') ? trimmed.split(',', 2)[1] : trimmed;
  try {
    const buf = Buffer.from(base64Part, 'base64');
    return buf.length > 0 ? buf : null;
  } catch {
    return null;
  }
}

async function prepareCroppedImage(
  rawBase64: string | null | undefined,
  width: number,
  height: number
): Promise<Image | null> {
  const buf = decodeImageBuffer(rawBase64);
  if (!buf) {
    return null;
  }
  try {
    const pngBuf = await sharp(buf)
      .rotate()
      .resize(width, height, { fit: 'cover', position: 'centre' })
      .png()
      .toBuffer();
    return await loadImage(pngBuf);
  } catch {
    return null;
  }
}

function drawRoundedRectPath(
  ctx: SKRSContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  radii: [number, number, number, number]
): void {
  const [tl, tr, br, bl] = radii;
  ctx.beginPath();
  ctx.moveTo(x + tl, y);
  ctx.lineTo(x + w - tr, y);
  ctx.quadraticCurveTo(x + w, y, x + w, y + tr);
  ctx.lineTo(x + w, y + h - br);
  ctx.quadraticCurveTo(x + w, y + h, x + w - br, y + h);
  ctx.lineTo(x + bl, y + h);
  ctx.quadraticCurveTo(x, y + h, x, y + h - bl);
  ctx.lineTo(x, y + tl);
  ctx.quadraticCurveTo(x, y, x + tl, y);
  ctx.closePath();
}

function drawCardShell(
  ctx: SKRSContext2D,
  x: number,
  y: number,
  w: number,
  h: number,
  radius: number,
  palette: LinkCardPalette
): void {
  ctx.save();
  ctx.shadowColor = palette.shadow;
  ctx.shadowBlur = 24;
  ctx.shadowOffsetX = 0;
  ctx.shadowOffsetY = 8;
  drawRoundedRectPath(ctx, x, y, w, h, [radius, radius, radius, radius]);
  ctx.fillStyle = palette.cardBg;
  ctx.fill();
  ctx.restore();

  ctx.save();
  drawRoundedRectPath(ctx, x, y, w, h, [radius, radius, radius, radius]);
  ctx.lineWidth = 1.5;
  ctx.strokeStyle = palette.border;
  ctx.stroke();
  ctx.restore();
}

function drawMetaRow(
  ctx: SKRSContext2D,
  palette: LinkCardPalette,
  favicon: Image | null,
  domain: string,
  siteName: string | null | undefined,
  publishedDate: string | null | undefined,
  badge: string | null | undefined,
  x: number,
  y: number,
  maxWidth: number
): number {
  const iconSize = 28;
  const centerY = y + iconSize / 2;

  ctx.save();
  if (favicon) {
    ctx.beginPath();
    ctx.arc(x + iconSize / 2, centerY, iconSize / 2, 0, Math.PI * 2);
    ctx.clip();
    ctx.drawImage(favicon, x, y, iconSize, iconSize);
  } else {
    ctx.beginPath();
    ctx.arc(x + iconSize / 2, centerY, iconSize / 2, 0, Math.PI * 2);
    ctx.fillStyle = palette.accent;
    ctx.fill();
    ctx.fillStyle = '#FFFFFF';
    ctx.font = '700 15px Inter, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    const initial = (siteName || domain).trim().charAt(0).toUpperCase() || 'W';
    ctx.fillText(initial, x + iconSize / 2, centerY + 1);
  }
  ctx.restore();

  let badgeWidth = 0;
  const cleanBadge = (badge || '').trim().toUpperCase();
  if (cleanBadge) {
    ctx.save();
    ctx.font = '700 14px Inter, sans-serif';
    const textW = ctx.measureText(cleanBadge).width;
    badgeWidth = Math.ceil(textW + 24);
    const pillH = 28;
    const pillX = x + maxWidth - badgeWidth;
    drawRoundedRectPath(ctx, pillX, y, badgeWidth, pillH, [14, 14, 14, 14]);
    ctx.fillStyle = palette.badgeBg;
    ctx.fill();
    ctx.fillStyle = palette.badgeText;
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(cleanBadge, pillX + badgeWidth / 2, y + pillH / 2 + 0.5);
    ctx.restore();
  }

  const primaryLabel = (siteName || '').trim() || domain.trim();
  const metaParts: string[] = [primaryLabel];
  if (siteName && siteName.trim().toLowerCase() !== domain.trim().toLowerCase()) {
    metaParts.push(domain.trim());
  }
  if (publishedDate && publishedDate.trim()) {
    metaParts.push(publishedDate.trim());
  }

  const textX = x + iconSize + 12;
  const availMetaW = Math.max(80, maxWidth - iconSize - 12 - (badgeWidth > 0 ? badgeWidth + 14 : 0));

  ctx.save();
  ctx.font = '600 19px Inter, sans-serif';
  ctx.fillStyle = palette.meta;
  ctx.textBaseline = 'middle';
  const metaText = wrapLines(ctx, metaParts.join(' · '), availMetaW, 1)[0] ?? primaryLabel;
  ctx.fillText(metaText, textX, centerY + 0.5);
  ctx.restore();

  return y + iconSize;
}

async function renderLargeCard(
  input: LinkCardRenderInput,
  palette: LinkCardPalette,
  thumbnail: Image | null,
  favicon: Image | null
): Promise<{ buffer: Buffer; width: number; height: number }> {
  const width = 1000;
  const outerPad = 24;
  const radius = 24;
  const cardW = width - outerPad * 2;
  const innerPad = 32;
  const contentW = cardW - innerPad * 2;
  const heroH = thumbnail ? 370 : 8;

  const measureCanvas = createCanvas(width, 960);
  const mctx = measureCanvas.getContext('2d');

  mctx.font = '700 34px Inter, sans-serif';
  const headlineLines = wrapLines(mctx, input.headline.trim(), contentW, 3);
  const headlineLineH = 44;

  mctx.font = '600 22px Inter, sans-serif';
  const quoteLines =
    input.highlightQuote && input.highlightQuote.trim()
      ? wrapLines(mctx, input.highlightQuote.trim(), contentW - 34, 3)
      : [];
  const quoteLineH = 30;
  const quoteBoxH = quoteLines.length > 0 ? quoteLines.length * quoteLineH + 26 : 0;

  mctx.font = '400 21px Inter, sans-serif';
  const excerptLines =
    input.excerpt && input.excerpt.trim()
      ? wrapLines(mctx, input.excerpt.trim(), contentW, quoteLines.length > 0 ? 2 : 3)
      : [];
  const excerptLineH = 30;

  let measuredCardH = heroH + 24 + 28 + 16;
  measuredCardH += headlineLines.length * headlineLineH;
  if (quoteBoxH > 0) {
    measuredCardH += 16 + quoteBoxH;
  }
  if (excerptLines.length > 0) {
    measuredCardH += 14 + excerptLines.length * excerptLineH;
  }
  measuredCardH += innerPad;

  const rawHeight = outerPad * 2 + measuredCardH;
  const boundedH = Math.max(300, Math.min(880, Math.ceil(rawHeight)));
  const height = boundedH % 2 === 0 ? boundedH : boundedH + 1;
  const cardH = height - outerPad * 2;

  const canvas = createCanvas(width, height);
  const ctx = canvas.getContext('2d');
  ctx.clearRect(0, 0, width, height);

  drawCardShell(ctx, outerPad, outerPad, cardW, cardH, radius, palette);

  if (thumbnail) {
    ctx.save();
    drawRoundedRectPath(ctx, outerPad, outerPad, cardW, cardH, [radius, radius, radius, radius]);
    ctx.clip();
    ctx.drawImage(thumbnail, outerPad, outerPad, cardW, heroH);
    ctx.fillStyle = palette.divider;
    ctx.fillRect(outerPad, outerPad + heroH - 1, cardW, 1.5);
    ctx.restore();
  } else {
    ctx.save();
    drawRoundedRectPath(ctx, outerPad, outerPad, cardW, cardH, [radius, radius, radius, radius]);
    ctx.clip();
    ctx.fillStyle = palette.accent;
    ctx.fillRect(outerPad, outerPad, cardW, heroH);
    ctx.restore();
  }

  const contentX = outerPad + innerPad;
  let cursorY = outerPad + heroH + 24;

  cursorY = drawMetaRow(
    ctx,
    palette,
    favicon,
    input.domain,
    input.siteName,
    input.publishedDate,
    input.badge,
    contentX,
    cursorY,
    contentW
  );

  cursorY += 16;
  ctx.save();
  ctx.font = '700 34px Inter, sans-serif';
  ctx.fillStyle = palette.headline;
  ctx.textBaseline = 'top';
  for (const line of headlineLines) {
    ctx.fillText(line, contentX, cursorY);
    cursorY += headlineLineH;
  }
  ctx.restore();

  if (quoteLines.length > 0) {
    cursorY += 16;
    ctx.save();
    drawRoundedRectPath(ctx, contentX, cursorY, contentW, quoteBoxH, [10, 10, 10, 10]);
    ctx.fillStyle = palette.quoteBg;
    ctx.fill();
    ctx.fillStyle = palette.accent;
    ctx.fillRect(contentX, cursorY, 5, quoteBoxH);
    ctx.font = '600 22px Inter, sans-serif';
    ctx.fillStyle = palette.headline;
    ctx.textBaseline = 'top';
    let qy = cursorY + 13;
    for (const qLine of quoteLines) {
      ctx.fillText(qLine, contentX + 18, qy);
      qy += quoteLineH;
    }
    ctx.restore();
    cursorY += quoteBoxH;
  }

  if (excerptLines.length > 0) {
    cursorY += 14;
    ctx.save();
    ctx.font = '400 21px Inter, sans-serif';
    ctx.fillStyle = palette.excerpt;
    ctx.textBaseline = 'top';
    for (const eLine of excerptLines) {
      ctx.fillText(eLine, contentX, cursorY);
      cursorY += excerptLineH;
    }
    ctx.restore();
  }

  return {
    buffer: canvas.toBuffer('image/png'),
    width,
    height,
  };
}

async function renderCompactCard(
  input: LinkCardRenderInput,
  palette: LinkCardPalette,
  thumbnail: Image | null,
  favicon: Image | null
): Promise<{ buffer: Buffer; width: number; height: number }> {
  const width = 1200;
  const outerPad = 24;
  const radius = 22;
  const height = thumbnail ? 350 : 284;
  const cardW = width - outerPad * 2;
  const cardH = height - outerPad * 2;
  const innerPad = 26;

  const canvas = createCanvas(width, height);
  const ctx = canvas.getContext('2d');
  ctx.clearRect(0, 0, width, height);

  drawCardShell(ctx, outerPad, outerPad, cardW, cardH, radius, palette);

  let textX = outerPad + innerPad;
  if (thumbnail) {
    const thumbSize = cardH - innerPad * 2;
    const thumbX = outerPad + innerPad;
    const thumbY = outerPad + innerPad;
    ctx.save();
    drawRoundedRectPath(ctx, thumbX, thumbY, thumbSize, thumbSize, [16, 16, 16, 16]);
    ctx.clip();
    ctx.drawImage(thumbnail, thumbX, thumbY, thumbSize, thumbSize);
    ctx.restore();
    textX = thumbX + thumbSize + 26;
  } else {
    ctx.save();
    drawRoundedRectPath(ctx, outerPad, outerPad, cardW, cardH, [radius, radius, radius, radius]);
    ctx.clip();
    ctx.fillStyle = palette.accent;
    ctx.fillRect(outerPad, outerPad, 8, cardH);
    ctx.restore();
    textX = outerPad + innerPad + 8;
  }

  const textW = outerPad + cardW - innerPad - textX;
  let cursorY = outerPad + innerPad;

  cursorY = drawMetaRow(
    ctx,
    palette,
    favicon,
    input.domain,
    input.siteName,
    input.publishedDate,
    input.badge,
    textX,
    cursorY,
    textW
  );

  cursorY += 16;
  ctx.save();
  ctx.font = '700 31px Inter, sans-serif';
  ctx.fillStyle = palette.headline;
  ctx.textBaseline = 'top';
  const headlineLines = wrapLines(ctx, input.headline.trim(), textW, 2);
  for (const line of headlineLines) {
    ctx.fillText(line, textX, cursorY);
    cursorY += 40;
  }
  ctx.restore();

  const secondaryRaw = (input.highlightQuote || input.excerpt || '').trim();
  if (secondaryRaw) {
    cursorY += 10;
    const isQuote = Boolean(input.highlightQuote && input.highlightQuote.trim());
    ctx.save();
    ctx.font = isQuote ? '600 20px Inter, sans-serif' : '400 20px Inter, sans-serif';
    const subLines = wrapLines(ctx, secondaryRaw, isQuote ? textW - 18 : textW, 2);
    if (isQuote && subLines.length > 0) {
      const boxH = subLines.length * 28 + 14;
      drawRoundedRectPath(ctx, textX, cursorY, textW, boxH, [8, 8, 8, 8]);
      ctx.fillStyle = palette.quoteBg;
      ctx.fill();
      ctx.fillStyle = palette.accent;
      ctx.fillRect(textX, cursorY, 4, boxH);
      ctx.fillStyle = palette.headline;
      ctx.textBaseline = 'top';
      let qy = cursorY + 7;
      for (const sLine of subLines) {
        ctx.fillText(sLine, textX + 14, qy);
        qy += 28;
      }
    } else {
      ctx.fillStyle = palette.excerpt;
      ctx.textBaseline = 'top';
      for (const sLine of subLines) {
        ctx.fillText(sLine, textX, cursorY);
        cursorY += 28;
      }
    }
    ctx.restore();
  }

  return {
    buffer: canvas.toBuffer('image/png'),
    width,
    height,
  };
}

export async function renderLinkCard(
  input: LinkCardRenderInput
): Promise<{ buffer: Buffer; width: number; height: number }> {
  initFonts();

  const palette = input.theme === 'light' ? LIGHT_PALETTE : DARK_PALETTE;
  const thumbW = input.layout === 'compact' ? 280 : 952;
  const thumbH = input.layout === 'compact' ? 280 : 370;

  const [thumbnail, favicon] = await Promise.all([
    prepareCroppedImage(input.thumbnailBase64, thumbW, thumbH),
    prepareCroppedImage(input.faviconBase64, 48, 48),
  ]);

  if (input.layout === 'compact') {
    return renderCompactCard(input, palette, thumbnail, favicon);
  }

  return renderLargeCard(input, palette, thumbnail, favicon);
}
