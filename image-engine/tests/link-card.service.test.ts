import { describe, it, expect } from 'vitest';
import sharp from 'sharp';
import { buildApp } from '../src/app.js';
import { renderLinkCard } from '../src/services/link-card.service.js';

describe('link-card.service', () => {
  it('renders a large stacked card with transparent outer corners, hero thumbnail, quote, and badge', async () => {
    const heroPng = await sharp({
      create: {
        width: 800,
        height: 450,
        channels: 3,
        background: { r: 30, g: 136, b: 229 },
      },
    })
      .png()
      .toBuffer();

    const favPng = await sharp({
      create: {
        width: 32,
        height: 32,
        channels: 3,
        background: { r: 239, g: 68, b: 68 },
      },
    })
      .png()
      .toBuffer();

    const result = await renderLinkCard({
      url: 'https://arstechnica.com/linux/2026/12/macbook-air-boot/',
      domain: 'arstechnica.com',
      siteName: 'Ars Technica',
      headline: 'How Linux Boots Cleanly on Legacy Intel MacBook Air Hardware',
      excerpt: 'Kernel modesetting and Wi-Fi firmware tweaks turn ten-year-old laptops into snappy desktops.',
      highlightQuote: 'Cold boot to Wayland desktop now takes under nine seconds.',
      badge: 'REPORT',
      publishedDate: 'Dec 5, 2026',
      layout: 'large',
      theme: 'dark',
      thumbnailBase64: heroPng.toString('base64'),
      faviconBase64: favPng.toString('base64'),
    });

    expect(result.width).toBe(1000);
    expect(result.height).toBeGreaterThanOrEqual(650);
    expect(result.height).toBeLessThanOrEqual(880);

    const meta = await sharp(result.buffer).metadata();
    expect(meta.format).toBe('png');
    expect(meta.hasAlpha).toBe(true);

    const { data } = await sharp(result.buffer).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    expect(data[3]).toBe(0);
  });

  it('renders compact and text-only light theme link cards via POST /render/link-card', async () => {
    const app = buildApp();
    try {
      const response = await app.inject({
        method: 'POST',
        url: '/render/link-card',
        payload: {
          url: 'https://news.ycombinator.com/item?id=99999',
          domain: 'news.ycombinator.com',
          headline: 'Ask HN: Minimal local video pipelines with FFmpeg and Canvas',
          excerpt: 'Community thread discussing reproducible local-first video rendering.',
          badge: 'NEWS',
          layout: 'compact',
          theme: 'light',
        },
      });

      expect(response.statusCode).toBe(200);
      expect(response.headers['content-type']).toContain('image/png');
      expect(response.headers['x-width']).toBe('1200');
      expect(Number(response.headers['x-height'])).toBe(284);

      const textOnlyLarge = await renderLinkCard({
        url: 'https://example.org/post',
        domain: 'example.org',
        headline: 'No Hero Image Available Still Looks Sharp',
        layout: 'large',
        theme: 'light',
      });
      expect(textOnlyLarge.width).toBe(1000);
      expect(textOnlyLarge.height).toBeLessThan(450);

      const healthRes = await app.inject({
        method: 'GET',
        url: '/health',
      });
      expect(healthRes.statusCode).toBe(200);
      const healthJson = healthRes.json<{ capabilities: string[] }>();
      expect(healthJson.capabilities).toContain('link-card-render');
    } finally {
      await app.close();
    }
  });
});
