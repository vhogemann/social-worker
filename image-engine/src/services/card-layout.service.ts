import { SKRSContext2D } from '@napi-rs/canvas';

export interface SocialCardOptions {
  width: number;
  height: number;
  cardStyle: boolean;
  transparent?: boolean;
  outerBg: string;
  cardBg: string;
  cardBorder: string;
  dividerColor?: string;
  titleColor: string;
  subtitleColor: string;
  title?: string | null;
  subtitle?: string | null;
}

export interface ContentBox {
  contentX: number;
  contentY: number;
  contentW: number;
  contentH: number;
}

function breakLongWord(ctx: SKRSContext2D, word: string, maxWidth: number): string[] {
  const chunks: string[] = [];
  let current = '';
  for (const ch of word) {
    const candidate = current + ch;
    if (ctx.measureText(candidate).width <= maxWidth || current.length === 0) {
      current = candidate;
    } else {
      chunks.push(current);
      current = ch;
    }
  }
  if (current) {
    chunks.push(current);
  }
  return chunks;
}

function ellipsizeToWidth(ctx: SKRSContext2D, line: string, maxWidth: number): string {
  const ellipsis = '…';
  let trimmed = line.trimEnd();
  while (trimmed.length > 0 && ctx.measureText(trimmed + ellipsis).width > maxWidth) {
    trimmed = trimmed.slice(0, -1).trimEnd();
  }
  return trimmed ? trimmed + ellipsis : ellipsis;
}

export function wrapLines(
  ctx: SKRSContext2D,
  text: string,
  maxWidth: number,
  maxLines: number
): string[] {
  const normalized = text.trim();
  if (!normalized || maxWidth <= 0 || maxLines <= 0) {
    return [];
  }

  const lines: string[] = [];
  const paragraphs = normalized.split(/\r?\n/);

  for (const paragraph of paragraphs) {
    const trimmedParagraph = paragraph.trim();
    if (!trimmedParagraph) {
      lines.push('');
      continue;
    }

    const words = trimmedParagraph.split(/\s+/);
    let currentLine = '';

    for (const word of words) {
      if (ctx.measureText(word).width > maxWidth) {
        if (currentLine) {
          lines.push(currentLine);
          currentLine = '';
        }
        const chunks = breakLongWord(ctx, word, maxWidth);
        for (let i = 0; i < chunks.length - 1; i++) {
          lines.push(chunks[i]);
        }
        currentLine = chunks[chunks.length - 1] ?? '';
        continue;
      }

      const candidate = currentLine ? `${currentLine} ${word}` : word;
      if (ctx.measureText(candidate).width <= maxWidth || !currentLine) {
        currentLine = candidate;
      } else {
        lines.push(currentLine);
        currentLine = word;
      }
    }

    if (currentLine) {
      lines.push(currentLine);
    }
  }

  if (lines.length <= maxLines) {
    return lines;
  }

  const capped = lines.slice(0, maxLines);
  capped[maxLines - 1] = ellipsizeToWidth(ctx, capped[maxLines - 1], maxWidth);
  return capped;
}

export function drawSocialCard(ctx: SKRSContext2D, opts: SocialCardOptions): ContentBox {
  const { width, height, cardStyle, transparent = false } = opts;
  const isCompactHeight = height <= 720;

  let containerX: number;
  let containerY: number;
  let containerW: number;
  let containerH: number;
  let innerPad: number;

  if (cardStyle) {
    const outerPad = isCompactHeight ? 28 : 32;
    innerPad = isCompactHeight ? 28 : 32;

    ctx.fillStyle = opts.outerBg;
    ctx.fillRect(0, 0, width, height);

    containerX = outerPad;
    containerY = outerPad;
    containerW = width - outerPad * 2;
    containerH = height - outerPad * 2;

    ctx.save();
    ctx.beginPath();
    ctx.roundRect(containerX, containerY, containerW, containerH, 22);
    ctx.fillStyle = opts.cardBg;
    ctx.fill();
    ctx.lineWidth = 1.5;
    ctx.strokeStyle = opts.cardBorder;
    ctx.stroke();
    ctx.restore();
  } else {
    if (transparent) {
      ctx.clearRect(0, 0, width, height);
      innerPad = 16;
    } else {
      ctx.fillStyle = opts.cardBg;
      ctx.fillRect(0, 0, width, height);
      innerPad = 24;
    }
    containerX = 0;
    containerY = 0;
    containerW = width;
    containerH = height;
  }

  const contentX = containerX + innerPad;
  const contentW = Math.max(100, containerW - innerPad * 2);
  let cursorY = containerY + innerPad;

  const titleText = opts.title?.trim() ?? '';
  const subtitleText = opts.subtitle?.trim() ?? '';
  const hasHeader = titleText.length > 0 || subtitleText.length > 0;

  if (titleText.length > 0) {
    const baseTitleSize = isCompactHeight ? 34 : 38;
    ctx.font = `700 ${baseTitleSize}px Inter, sans-serif`;
    let titleLines = wrapLines(ctx, titleText, contentW, 2);
    let titleSize = baseTitleSize;
    if (titleLines.length > 1) {
      titleSize = baseTitleSize - 4;
      ctx.font = `700 ${titleSize}px Inter, sans-serif`;
      titleLines = wrapLines(ctx, titleText, contentW, 2);
    }

    const titleLineHeight = Math.round(titleSize * 1.2);
    ctx.fillStyle = opts.titleColor;
    ctx.textAlign = 'left';
    ctx.textBaseline = 'top';
    for (const line of titleLines) {
      ctx.fillText(line, contentX, cursorY);
      cursorY += titleLineHeight;
    }
  }

  if (subtitleText.length > 0) {
    if (titleText.length > 0) {
      cursorY += 8;
    }
    const subtitleSize = isCompactHeight ? 19 : 21;
    const subtitleLineHeight = Math.round(subtitleSize * 1.32);
    ctx.font = `400 ${subtitleSize}px Inter, sans-serif`;
    const subtitleLines = wrapLines(ctx, subtitleText, contentW, 2);
    ctx.fillStyle = opts.subtitleColor;
    ctx.textAlign = 'left';
    ctx.textBaseline = 'top';
    for (const line of subtitleLines) {
      ctx.fillText(line, contentX, cursorY);
      cursorY += subtitleLineHeight;
    }
  }

  if (hasHeader) {
    cursorY += 14;
    if (cardStyle) {
      ctx.save();
      ctx.beginPath();
      ctx.moveTo(contentX, cursorY);
      ctx.lineTo(contentX + contentW, cursorY);
      ctx.lineWidth = 1;
      if (opts.dividerColor) {
        ctx.strokeStyle = opts.dividerColor;
      } else {
        ctx.globalAlpha = 0.55;
        ctx.strokeStyle = opts.cardBorder;
      }
      ctx.stroke();
      ctx.restore();
    }
    cursorY += 16;
  }

  const contentY = cursorY;
  const contentH = Math.max(100, containerY + containerH - innerPad - contentY);

  return {
    contentX,
    contentY,
    contentW,
    contentH,
  };
}
