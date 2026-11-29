import { describe, it, expect } from 'vitest';
import { createCanvas } from '@napi-rs/canvas';
import { initFonts } from '../src/services/template.service.js';
import { drawSocialCard, wrapLines } from '../src/services/card-layout.service.js';

describe('card-layout.service', () => {
  it('wraps multi-word titles, breaks long tokens, and caps maxLines with ellipsis', () => {
    initFonts();
    const canvas = createCanvas(1200, 675);
    const ctx = canvas.getContext('2d');
    ctx.font = '700 34px Inter, sans-serif';

    expect(wrapLines(ctx, '   ', 600, 2)).toEqual([]);
    expect(wrapLines(ctx, 'Valid', 0, 2)).toEqual([]);
    expect(wrapLines(ctx, 'Valid', 600, 0)).toEqual([]);

    const wrapped = wrapLines(
      ctx,
      'Quarterly Cloud Infrastructure Spend Across Production Clusters (FY 2026 Breakdown)',
      680,
      2
    );
    expect(wrapped.length).toBe(2);
    expect(wrapped[1].endsWith('…')).toBe(true);
    for (const line of wrapped) {
      expect(ctx.measureText(line).width).toBeLessThanOrEqual(680);
    }

    const longTokenLines = wrapLines(ctx, 'A'.repeat(80), 400, 2);
    expect(longTokenLines.length).toBe(2);
    expect(longTokenLines[1].endsWith('…')).toBe(true);
    for (const line of longTokenLines) {
      expect(ctx.measureText(line).width).toBeLessThanOrEqual(400);
    }
  });

  it('computes bounded content boxes across 16:9, 1:1, and 4:5 with and without headers', () => {
    initFonts();
    const cases: Array<{ width: number; height: number }> = [
      { width: 1200, height: 675 },
      { width: 1080, height: 1080 },
      { width: 1080, height: 1350 },
    ];

    for (const { width, height } of cases) {
      const canvasWithHeader = createCanvas(width, height);
      const ctxWithHeader = canvasWithHeader.getContext('2d');
      const boxWithHeader = drawSocialCard(ctxWithHeader, {
        width,
        height,
        cardStyle: true,
        transparent: false,
        outerBg: '#0f172a',
        cardBg: '#1e293b',
        cardBorder: '#334155',
        titleColor: '#f8fafc',
        subtitleColor: '#cbd5e1',
        title: 'End-to-End Social Worker Async Publishing & Media Rendering Architecture Overview',
        subtitle: 'Illustrating idempotent background task leasing and decoupled platform workers across regions',
      });

      const canvasNoHeader = createCanvas(width, height);
      const ctxNoHeader = canvasNoHeader.getContext('2d');
      const boxNoHeader = drawSocialCard(ctxNoHeader, {
        width,
        height,
        cardStyle: true,
        transparent: false,
        outerBg: '#0f172a',
        cardBg: '#1e293b',
        cardBorder: '#334155',
        titleColor: '#f8fafc',
        subtitleColor: '#cbd5e1',
      });

      expect(boxWithHeader.contentX).toBeGreaterThan(0);
      expect(boxWithHeader.contentY).toBeGreaterThan(boxNoHeader.contentY);
      expect(boxWithHeader.contentW).toBeGreaterThan(100);
      expect(boxWithHeader.contentH).toBeGreaterThan(100);
      expect(boxWithHeader.contentX + boxWithHeader.contentW).toBeLessThan(width);
      expect(boxWithHeader.contentY + boxWithHeader.contentH).toBeLessThan(height);
    }
  });

  it('preserves outer transparency when cardStyle is false and transparent is true', () => {
    initFonts();
    const canvas = createCanvas(1200, 675);
    const ctx = canvas.getContext('2d');
    const box = drawSocialCard(ctx, {
      width: 1200,
      height: 675,
      cardStyle: false,
      transparent: true,
      outerBg: '#0f172a',
      cardBg: '#1e293b',
      cardBorder: '#334155',
      titleColor: '#f8fafc',
      subtitleColor: '#cbd5e1',
      title: 'Transparent Mode Header',
      subtitle: 'Should preserve outer transparency',
    });

    expect(box.contentX).toBe(16);
    expect(box.contentY).toBeGreaterThan(16);
    expect(box.contentW).toBe(1200 - 32);

    const topLeftPixel = ctx.getImageData(0, 0, 1, 1).data;
    expect(topLeftPixel[3]).toBe(0);
  });

  it('fills canvas with cardBg when cardStyle is false and transparent is false', () => {
    initFonts();
    const canvas = createCanvas(1080, 1080);
    const ctx = canvas.getContext('2d');
    const box = drawSocialCard(ctx, {
      width: 1080,
      height: 1080,
      cardStyle: false,
      transparent: false,
      outerBg: '#0f172a',
      cardBg: '#1e293b',
      cardBorder: '#334155',
      titleColor: '#f8fafc',
      subtitleColor: '#cbd5e1',
    });

    expect(box).toEqual({
      contentX: 24,
      contentY: 24,
      contentW: 1032,
      contentH: 1032,
    });

    const topLeftPixel = ctx.getImageData(0, 0, 1, 1).data;
    expect(topLeftPixel[0]).toBe(0x1e);
    expect(topLeftPixel[1]).toBe(0x29);
    expect(topLeftPixel[2]).toBe(0x3b);
    expect(topLeftPixel[3]).toBe(255);
  });
});
