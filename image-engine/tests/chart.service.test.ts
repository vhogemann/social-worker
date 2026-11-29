import { describe, it, expect } from 'vitest';
import sharp from 'sharp';
import {
  formatCompactNumber,
  renderChart,
  shouldShowLegend,
  wrapTickLabel,
} from '../src/services/chart.service.js';
import { buildApp } from '../src/app.js';

describe('Chart Rendering Service & Routes', () => {
  it('renders a vertical bar chart card in 16:9 ratio', async () => {
    const buffer = await renderChart({
      type: 'bar',
      title: 'Quarterly Revenue Growth',
      subtitle: 'Values in Millions USD (2026)',
      labels: ['Q1', 'Q2', 'Q3', 'Q4'],
      datasets: [
        {
          label: 'Revenue',
          data: [12.4, 18.2, 24.8, 31.5],
        },
      ],
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: true,
    });

    expect(buffer).toBeInstanceOf(Buffer);
    expect(buffer.length).toBeGreaterThan(1000);

    const metadata = await sharp(buffer).metadata();
    expect(metadata.format).toBe('png');
    expect(metadata.width).toBe(1200);
    expect(metadata.height).toBe(675);
  });

  it('renders a horizontal bar chart in 1:1 ratio with multiple datasets', async () => {
    const buffer = await renderChart({
      type: 'horizontal_bar',
      title: 'Platform Engagement',
      labels: ['Bluesky', 'Twitter/X', 'LinkedIn', 'Threads'],
      datasets: [
        {
          label: 'Shares',
          data: [420, 890, 310, 650],
          backgroundColor: '#6366f1',
        },
        {
          label: 'Likes',
          data: [1250, 3100, 890, 2200],
          backgroundColor: '#10b981',
        },
      ],
      theme: 'light',
      aspectRatio: '1:1',
      cardStyle: true,
    });

    const metadata = await sharp(buffer).metadata();
    expect(metadata.format).toBe('png');
    expect(metadata.width).toBe(1080);
    expect(metadata.height).toBe(1080);
  });

  it('renders line and area charts with 4:5 portrait ratio', async () => {
    const buffer = await renderChart({
      type: 'area',
      title: 'Monthly Active Followers',
      labels: ['Jan', 'Feb', 'Mar', 'Apr', 'May'],
      datasets: [
        {
          label: 'Organic Followers',
          data: [1200, 1900, 3000, 5200, 7800],
          borderColor: '#f59e0b',
        },
      ],
      theme: 'dark',
      aspectRatio: '4:5',
      cardStyle: true,
    });

    const metadata = await sharp(buffer).metadata();
    expect(metadata.width).toBe(1080);
    expect(metadata.height).toBe(1350);
  });

  it('renders a doughnut chart with automatic palette', async () => {
    const buffer = await renderChart({
      type: 'doughnut',
      title: 'Traffic Sources',
      labels: ['Search', 'Direct', 'Referral', 'Social'],
      datasets: [
        {
          data: [45, 25, 20, 10],
        },
      ],
      theme: 'dark',
      aspectRatio: '1:1',
      cardStyle: true,
    });

    const metadata = await sharp(buffer).metadata();
    expect(metadata.width).toBe(1080);
    expect(metadata.height).toBe(1080);
  });

  it('renders bare transparent canvas when cardStyle is false', async () => {
    const buffer = await renderChart({
      type: 'line',
      labels: ['A', 'B', 'C'],
      datasets: [
        {
          label: 'Metric',
          data: [10, 20, 15],
        },
      ],
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: false,
    });

    expect(buffer).toBeInstanceOf(Buffer);
    const metadata = await sharp(buffer).metadata();
    expect(metadata.hasAlpha).toBe(true);
  });

  it('POST /render/chart returns 200 with PNG image stream and dimension headers', async () => {
    const app = buildApp();
    const response = await app.inject({
      method: 'POST',
      url: '/render/chart',
      payload: {
        type: 'bar',
        title: 'Weekly Commits',
        labels: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri'],
        datasets: [
          {
            data: [5, 12, 8, 14, 9],
          },
        ],
        theme: 'dark',
        aspectRatio: '16:9',
        cardStyle: true,
      },
    });

    expect(response.statusCode).toBe(200);
    expect(response.headers['content-type']).toBe('image/png');
    expect(response.headers['x-width']).toBe('1200');
    expect(response.headers['x-height']).toBe('675');
    expect(response.rawPayload.length).toBeGreaterThan(1000);
  });

  it('POST /render/chart returns 400 for invalid chart payloads', async () => {
    const app = buildApp();
    const response = await app.inject({
      method: 'POST',
      url: '/render/chart',
      payload: {
        type: 'unknown_chart_type',
        labels: [],
        datasets: [],
      },
    });

    expect(response.statusCode).toBe(400);
    const body = JSON.parse(response.payload);
    expect(body.error).toBe('Chart validation failed');
  });

  it('formats compact numbers across magnitudes and preserves small decimals', () => {
    expect(formatCompactNumber(0)).toBe('0');
    expect(formatCompactNumber(42)).toBe('42');
    expect(formatCompactNumber(-42)).toBe('-42');
    expect(formatCompactNumber(1000)).toBe('1K');
    expect(formatCompactNumber(1250)).toBe('1.3K');
    expect(formatCompactNumber(1500000)).toBe('1.5M');
    expect(formatCompactNumber(-2500000000)).toBe('-2.5B');
    expect(formatCompactNumber(0.004)).toBe('0.004');
    expect(formatCompactNumber(Number.NaN)).toBe('');
  });

  it('wraps long tick labels cleanly into up to 2 lines', () => {
    expect(wrapTickLabel('Short', 22)).toBe('Short');
    const wrapped = wrapTickLabel('Feature Architecture & Core Implementation Overview Across Regions', 22, 2);
    expect(Array.isArray(wrapped)).toBe(true);
    expect((wrapped as string[]).length).toBe(2);
    expect((wrapped as string[])[1].endsWith('…')).toBe(true);
  });

  it('hides redundant legend for single-series multi-colored bar charts', () => {
    expect(
      shouldShowLegend({
        type: 'bar',
        labels: ['Q1', 'Q2'],
        datasets: [{ label: 'Spend', data: [10, 20] }],
        theme: 'dark',
        aspectRatio: '16:9',
        cardStyle: true,
      })
    ).toBe(false);

    expect(
      shouldShowLegend({
        type: 'bar',
        labels: ['Q1', 'Q2'],
        datasets: [
          { label: '2025', data: [10, 20] },
          { label: '2026', data: [15, 25] },
        ],
        theme: 'dark',
        aspectRatio: '16:9',
        cardStyle: true,
      })
    ).toBe(true);

    expect(
      shouldShowLegend({
        type: 'doughnut',
        labels: ['A', 'B'],
        datasets: [{ data: [60, 40] }],
        theme: 'dark',
        aspectRatio: '1:1',
        cardStyle: true,
      })
    ).toBe(true);
  });

  it('never overflows long titles or subtitles into the rightmost outer margin', async () => {
    const buffer = await renderChart({
      type: 'bar',
      title: 'Quarterly Cloud Infrastructure Spend Across Production Clusters & Regional Edge Routing Gateways (FY 2026 Full Audit)',
      subtitle: 'Detailed financial breakdown covering compute instances, block storage, inter-region egress bandwidth, managed Postgres replicas, and observability ingestion across all active zones',
      labels: ['Q1 2026', 'Q2 2026', 'Q3 2026', 'Q4 2026'],
      datasets: [{ label: 'Spend', data: [142500, 218400, 312900, 489200] }],
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: true,
    });

    const { data, info } = await sharp(buffer).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    for (let y = 0; y < info.height; y++) {
      for (let x = info.width - 14; x < info.width; x++) {
        const idx = (y * info.width + x) * 4;
        expect(data[idx]).toBe(0x0f);
        expect(data[idx + 1]).toBe(0x17);
        expect(data[idx + 2]).toBe(0x2a);
      }
    }
  });

  it('handles dense 18-label bar chart with negative and million-scale values', async () => {
    const labels = Array.from({ length: 18 }, (_, i) => `M${i + 1}`);
    const buffer = await renderChart({
      type: 'bar',
      title: '18-Month Net Cash Flow & Projection',
      labels,
      datasets: [
        { label: 'Actual', data: labels.map((_, i) => (i - 4) * 350000) },
        { label: 'Target', data: labels.map((_, i) => (i - 3) * 320000) },
      ],
      theme: 'light',
      aspectRatio: '1:1',
      cardStyle: true,
    });

    const meta = await sharp(buffer).metadata();
    expect(meta.width).toBe(1080);
    expect(meta.height).toBe(1080);
  });

  it('handles horizontal bar with 8 long 50+ char category labels', async () => {
    const labels = Array.from({ length: 8 }, (_, i) =>
      `Department Operations & Infrastructure Reliability Benchmark Category Number ${i + 1}`
    );
    const buffer = await renderChart({
      type: 'horizontal_bar',
      title: 'Category Breakdown',
      labels,
      datasets: [{ label: 'Hours', data: [42, 38, 31, 29, 24, 19, 14, 9] }],
      theme: 'dark',
      aspectRatio: '1:1',
      cardStyle: true,
    });

    const meta = await sharp(buffer).metadata();
    expect(meta.width).toBe(1080);
    expect(meta.height).toBe(1080);
  });

  it('handles pie and doughnut edge cases including 1 slice, 8 slices, and all-zero datasets', async () => {
    const singleSlice = await renderChart({
      type: 'pie',
      title: 'Single Slice Coverage',
      labels: ['Primary Channel'],
      datasets: [{ data: [100] }],
      theme: 'light',
      aspectRatio: '16:9',
      cardStyle: true,
    });
    expect((await sharp(singleSlice).metadata()).width).toBe(1200);

    const eightSliceLabels = [
      'Organic Search',
      'Communities',
      'Social Threads',
      'Direct Traffic',
      'Partners',
      'Newsletters',
      'Podcasts',
      'Events',
    ];
    for (const aspectRatio of ['1:1', '4:5'] as const) {
      const eightSlice = await renderChart({
        type: 'doughnut',
        title: 'Channel Attribution',
        labels: eightSliceLabels,
        datasets: [{ data: [30, 18, 15, 12, 9, 7, 5, 4] }],
        theme: 'dark',
        aspectRatio,
        cardStyle: true,
      });
      const meta = await sharp(eightSlice).metadata();
      expect(meta.width).toBe(1080);
    }

    const zeroSum = await renderChart({
      type: 'doughnut',
      title: 'Empty Quota',
      labels: ['Alpha', 'Beta', 'Gamma'],
      datasets: [{ data: [0, 0, 0] }],
      theme: 'dark',
      aspectRatio: '1:1',
      cardStyle: true,
    });
    expect(zeroSum.length).toBeGreaterThan(1000);
  });

  it('handles line and area edge cases cleanly', async () => {
    const singlePoint = await renderChart({
      type: 'line',
      title: 'Single Point',
      labels: ['Day 1'],
      datasets: [{ label: 'Latency', data: [42] }],
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: true,
    });
    expect((await sharp(singlePoint).metadata()).width).toBe(1200);

    const constantSeries = await renderChart({
      type: 'area',
      title: 'Constant Baseline',
      labels: ['W1', 'W2', 'W3', 'W4'],
      datasets: [{ label: 'Uptime', data: [50, 50, 50, 50] }],
      theme: 'light',
      aspectRatio: '16:9',
      cardStyle: true,
    });
    expect((await sharp(constantSeries).metadata()).width).toBe(1200);

    const negativeSeries = await renderChart({
      type: 'line',
      title: 'Loss Recovery',
      labels: ['Q1', 'Q2', 'Q3', 'Q4'],
      datasets: [{ label: 'Balance', data: [-120, -85, -40, -15] }],
      theme: 'dark',
      aspectRatio: '1:1',
      cardStyle: true,
    });
    expect((await sharp(negativeSeries).metadata()).width).toBe(1080);

    const smallDecimals = await renderChart({
      type: 'area',
      title: 'Error Rate (%)',
      labels: ['Mon', 'Tue', 'Wed', 'Thu'],
      datasets: [{ label: '5xx Rate', data: [0.004, 0.012, 0.009, 0.018] }],
      theme: 'dark',
      aspectRatio: '4:5',
      cardStyle: true,
    });
    expect((await sharp(smallDecimals).metadata()).height).toBe(1350);
  });

  it('renders title and subtitle when cardStyle is false while preserving alpha transparency', async () => {
    const buffer = await renderChart({
      type: 'line',
      title: 'Transparent Card Header',
      subtitle: 'Keeps alpha channel intact',
      labels: ['Mon', 'Tue', 'Wed', 'Thu', 'Fri'],
      datasets: [{ label: 'Latency (ms)', data: [42, 38, 51, 35, 29] }],
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: false,
    });

    const meta = await sharp(buffer).metadata();
    expect(meta.width).toBe(1200);
    expect(meta.height).toBe(675);
    expect(meta.hasAlpha).toBe(true);

    const { data } = await sharp(buffer).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    expect(data[3]).toBe(0);
  });
});
