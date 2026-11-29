import { Chart, registerables, ChartConfiguration, ChartType as ChartJsType, Plugin, LegendItem } from 'chart.js';
import { createCanvas } from '@napi-rs/canvas';
import { initFonts } from './template.service.js';
import { drawSocialCard } from './card-layout.service.js';
import { ChartRenderSpec } from '../types/chart.js';

Chart.register(...registerables);

const DEFAULT_PALETTE = [
  '#6366f1',
  '#10b981',
  '#f59e0b',
  '#f43f5e',
  '#0ea5e9',
  '#8b5cf6',
  '#14b8a6',
  '#ec4899',
];

function parseHexRgb(color: string): { r: number; g: number; b: number } | null {
  const clean = color.trim().replace('#', '');
  if (/^[0-9a-f]{3}$/i.test(clean)) {
    return {
      r: parseInt(clean[0] + clean[0], 16),
      g: parseInt(clean[1] + clean[1], 16),
      b: parseInt(clean[2] + clean[2], 16),
    };
  }
  if (/^[0-9a-f]{6}$/i.test(clean)) {
    return {
      r: parseInt(clean.substring(0, 2), 16),
      g: parseInt(clean.substring(2, 4), 16),
      b: parseInt(clean.substring(4, 6), 16),
    };
  }
  return null;
}

function hexToRgba(hex: string, alpha: number): string {
  const rgb = parseHexRgb(hex);
  if (!rgb) {
    return hex;
  }
  return `rgba(${rgb.r}, ${rgb.g}, ${rgb.b}, ${alpha})`;
}

function relativeLuminance(rgb: { r: number; g: number; b: number }): number {
  const channel = (c: number) => {
    const s = c / 255;
    return s <= 0.03928 ? s / 12.92 : Math.pow((s + 0.055) / 1.055, 2.4);
  };
  return 0.2126 * channel(rgb.r) + 0.7152 * channel(rgb.g) + 0.0722 * channel(rgb.b);
}

function pickHighContrastTextColor(bgColor: string, fallback: string): string {
  const rgb = parseHexRgb(bgColor);
  if (!rgb) {
    return fallback;
  }
  const lum = relativeLuminance(rgb);
  const whiteContrast = 1.05 / (lum + 0.05);
  const darkContrast = (lum + 0.05) / (relativeLuminance({ r: 15, g: 23, b: 42 }) + 0.05);
  return whiteContrast >= darkContrast ? '#ffffff' : '#0f172a';
}

export function getResolution(aspectRatio: '16:9' | '1:1' | '4:5'): { width: number; height: number } {
  switch (aspectRatio) {
    case '1:1':
      return { width: 1080, height: 1080 };
    case '4:5':
      return { width: 1080, height: 1350 };
    case '16:9':
    default:
      return { width: 1200, height: 675 };
  }
}

export function formatCompactNumber(value: number): string {
  if (!Number.isFinite(value)) {
    return '';
  }
  if (value === 0) {
    return '0';
  }
  const sign = value < 0 ? '-' : '';
  const abs = Math.abs(value);

  const formatScaled = (divisor: number, suffix: string): string => {
    const scaled = abs / divisor;
    const rounded = scaled >= 100 ? Math.round(scaled) : Math.round(scaled * 10) / 10;
    const str = Number.isInteger(rounded) ? String(rounded) : rounded.toFixed(1).replace(/\.0$/, '');
    return `${sign}${str}${suffix}`;
  };

  if (abs >= 1e9) {
    return formatScaled(1e9, 'B');
  }
  if (abs >= 1e6) {
    return formatScaled(1e6, 'M');
  }
  if (abs >= 1e3) {
    return formatScaled(1e3, 'K');
  }
  if (abs >= 1) {
    const rounded = Math.round(abs * 10) / 10;
    const str = Number.isInteger(rounded) ? String(rounded) : rounded.toFixed(1).replace(/\.0$/, '');
    return `${sign}${str}`;
  }
  return String(Number(value.toPrecision(2)));
}

function truncateWithEllipsis(text: string, maxChars: number): string {
  const trimmed = text.trim();
  if (trimmed.length <= maxChars) {
    return trimmed;
  }
  const sliced = trimmed.slice(0, Math.max(1, maxChars - 1)).trimEnd();
  return `${sliced}…`;
}

export function wrapTickLabel(
  label: string,
  maxCharsPerLine: number,
  maxLines = 2
): string | string[] {
  const trimmed = label.trim();
  if (!trimmed || maxCharsPerLine <= 0 || maxLines <= 0) {
    return trimmed;
  }
  if (trimmed.length <= maxCharsPerLine) {
    return trimmed;
  }

  const words = trimmed.split(/\s+/);
  const lines: string[] = [];
  let current = '';

  for (const word of words) {
    if (word.length > maxCharsPerLine) {
      if (current) {
        lines.push(current);
        current = '';
      }
      let remaining = word;
      while (remaining.length > maxCharsPerLine) {
        lines.push(remaining.slice(0, maxCharsPerLine));
        remaining = remaining.slice(maxCharsPerLine);
      }
      current = remaining;
      continue;
    }

    const candidate = current ? `${current} ${word}` : word;
    if (candidate.length <= maxCharsPerLine || !current) {
      current = candidate;
    } else {
      lines.push(current);
      current = word;
    }
  }

  if (current) {
    lines.push(current);
  }

  if (lines.length > maxLines) {
    const capped = lines.slice(0, maxLines);
    const last = capped[maxLines - 1].trimEnd();
    const base =
      last.length + 1 <= maxCharsPerLine
        ? last
        : last.slice(0, Math.max(1, maxCharsPerLine - 1)).trimEnd();
    capped[maxLines - 1] = `${base}…`;
    return capped;
  }

  return lines.length <= 1 ? (lines[0] ?? '') : lines;
}

export function shouldShowLegend(spec: ChartRenderSpec): boolean {
  if (spec.type === 'pie' || spec.type === 'doughnut') {
    return true;
  }

  const hasAnyLabel = spec.datasets.some((ds) => Boolean(ds.label && ds.label.trim().length > 0));
  if (!hasAnyLabel) {
    return false;
  }

  if (
    (spec.type === 'bar' || spec.type === 'horizontal_bar') &&
    spec.datasets.length === 1 &&
    (spec.datasets[0].backgroundColor == null || Array.isArray(spec.datasets[0].backgroundColor))
  ) {
    return false;
  }

  return true;
}

export async function renderChart(spec: ChartRenderSpec): Promise<Buffer> {
  initFonts();

  const { width: totalWidth, height: totalHeight } = getResolution(spec.aspectRatio);
  const isDark = spec.theme !== 'light';
  const isWide = spec.aspectRatio === '16:9';

  const themeColors = isDark
    ? {
        bg: '#0f172a',
        cardBg: '#1e293b',
        border: '#334155',
        divider: 'rgba(148, 163, 184, 0.22)',
        title: '#f8fafc',
        subtitle: '#cbd5e1',
        text: '#cbd5e1',
        grid: 'rgba(148, 163, 184, 0.16)',
        zeroLine: 'rgba(226, 232, 240, 0.42)',
        legend: '#e2e8f0',
        valueLabel: '#f8fafc',
      }
    : {
        bg: '#f1f5f9',
        cardBg: '#ffffff',
        border: '#cbd5e1',
        divider: 'rgba(15, 23, 42, 0.10)',
        title: '#0f172a',
        subtitle: '#475569',
        text: '#334155',
        grid: 'rgba(15, 23, 42, 0.10)',
        zeroLine: 'rgba(15, 23, 42, 0.38)',
        legend: '#1e293b',
        valueLabel: '#0f172a',
      };

  const mainCanvas = createCanvas(totalWidth, totalHeight);
  const mainCtx = mainCanvas.getContext('2d');

  const { contentX, contentY, contentW, contentH } = drawSocialCard(mainCtx, {
    width: totalWidth,
    height: totalHeight,
    cardStyle: spec.cardStyle,
    transparent: !spec.cardStyle,
    outerBg: themeColors.bg,
    cardBg: themeColors.cardBg,
    cardBorder: themeColors.border,
    dividerColor: themeColors.divider,
    titleColor: themeColors.title,
    subtitleColor: themeColors.subtitle,
    title: spec.title,
    subtitle: spec.subtitle,
  });

  const chartCanvas = createCanvas(contentW, contentH);
  (chartCanvas as any).style = {};

  const isRadial = spec.type === 'pie' || spec.type === 'doughnut';
  const isHorizontal = spec.type === 'horizontal_bar';
  const isArea = spec.type === 'area';
  const isVerticalBar = spec.type === 'bar';

  const tickFontSize = isWide ? 15 : 17;
  const legendFontSize = isWide ? 16 : 18;
  const valueLabelFontSize = isWide ? 14 : 16;

  const hasNegative = spec.datasets.some((ds) => ds.data.some((v) => Number.isFinite(v) && v < 0));
  const radialSliceColors = spec.labels.map((_, i) => DEFAULT_PALETTE[i % DEFAULT_PALETTE.length]);

  const processedDatasets = spec.datasets.map((ds, dsIdx) => {
    const defaultColor = DEFAULT_PALETTE[dsIdx % DEFAULT_PALETTE.length];

    if (isRadial) {
      const explicitBg = ds.backgroundColor;
      const bg = Array.isArray(explicitBg)
        ? explicitBg
        : typeof explicitBg === 'string'
          ? spec.labels.map(() => explicitBg)
          : radialSliceColors;

      return {
        label: ds.label ?? '',
        data: ds.data,
        backgroundColor: bg,
        borderColor: ds.borderColor ?? themeColors.cardBg,
        borderWidth: 2.5,
      };
    }

    if (isVerticalBar || isHorizontal) {
      const bg =
        ds.backgroundColor ??
        (spec.datasets.length === 1
          ? spec.labels.map((_, i) => DEFAULT_PALETTE[i % DEFAULT_PALETTE.length])
          : defaultColor);

      return {
        label: ds.label ?? '',
        data: ds.data,
        backgroundColor: bg,
        borderColor: ds.borderColor ?? bg,
        borderRadius: 6,
        borderSkipped: false,
        maxBarThickness: isHorizontal ? 44 : 84,
      };
    }

    const color =
      (typeof ds.borderColor === 'string' ? ds.borderColor : null) ??
      (typeof ds.backgroundColor === 'string' ? ds.backgroundColor : null) ??
      defaultColor;

    const fillArea = isArea || ds.fill === true;
    const explicitAreaBg = typeof ds.backgroundColor === 'string' ? ds.backgroundColor : null;

    const areaBg = explicitAreaBg
      ? explicitAreaBg
      : (scriptCtx: any) => {
          const chart = scriptCtx.chart;
          const area = chart?.chartArea;
          if (!area || !Number.isFinite(area.top) || !Number.isFinite(area.bottom) || area.bottom <= area.top) {
            return hexToRgba(color, 0.18);
          }
          const grad = chart.ctx.createLinearGradient(0, area.top, 0, area.bottom);
          grad.addColorStop(0, hexToRgba(color, 0.28));
          grad.addColorStop(1, hexToRgba(color, 0.02));
          return grad;
        };

    return {
      label: ds.label ?? '',
      data: ds.data,
      borderColor: color,
      backgroundColor: fillArea ? areaBg : 'transparent',
      fill: fillArea,
      tension: 0.32,
      borderWidth: 3.5,
      pointRadius: spec.labels.length <= 16 ? 4.5 : 3,
      pointHoverRadius: 6,
      pointBackgroundColor: color,
      pointBorderColor: themeColors.cardBg,
      pointBorderWidth: 2,
    };
  });

  const valueLabelsPlugin: Plugin = {
    id: 'valueLabelsPlugin',
    afterDatasetsDraw(chart) {
      const ctx = chart.ctx as any;
      const area = chart.chartArea;
      if (!area) {
        return;
      }

      ctx.save();
      ctx.font = `700 ${valueLabelFontSize}px Inter, sans-serif`;

      if (isRadial) {
        const meta = chart.getDatasetMeta(0);
        const rawData = spec.datasets[0]?.data ?? [];
        const positiveSum = rawData.reduce((acc, v) => (Number.isFinite(v) && v > 0 ? acc + v : acc), 0);
        if (positiveSum <= 0) {
          ctx.restore();
          return;
        }

        const bgOption = (processedDatasets[0] as any)?.backgroundColor;
        const colors: string[] = Array.isArray(bgOption) ? bgOption : radialSliceColors;

        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';

        meta.data.forEach((element: any, idx: number) => {
          const val = rawData[idx];
          if (!Number.isFinite(val) || val <= 0) {
            return;
          }
          const startAngle = element.startAngle ?? 0;
          const endAngle = element.endAngle ?? 0;
          const span = endAngle - startAngle;
          if (span < 0.38) {
            return;
          }
          const midAngle = (startAngle + endAngle) / 2;
          const innerR = element.innerRadius ?? 0;
          const outerR = element.outerRadius ?? 0;
          const labelR = spec.type === 'doughnut' ? (innerR + outerR) / 2 : outerR * 0.64;
          const x = element.x + Math.cos(midAngle) * labelR;
          const y = element.y + Math.sin(midAngle) * labelR;
          const pct = Math.round((val / positiveSum) * 100);
          const sliceColor = colors[idx % colors.length] ?? '#6366f1';

          ctx.fillStyle = pickHighContrastTextColor(sliceColor, themeColors.valueLabel);
          ctx.fillText(`${pct}%`, x, y);
        });

        ctx.restore();
        return;
      }

      if (isVerticalBar || isHorizontal) {
        const totalBars = spec.datasets.length * spec.labels.length;
        if (totalBars > 16) {
          ctx.restore();
          return;
        }

        ctx.fillStyle = themeColors.valueLabel;

        spec.datasets.forEach((ds, dsIdx) => {
          const meta = chart.getDatasetMeta(dsIdx);
          meta.data.forEach((element: any, idx: number) => {
            const val = ds.data[idx];
            if (!Number.isFinite(val)) {
              return;
            }
            const formatted = formatCompactNumber(val);
            if (!formatted) {
              return;
            }

            if (isHorizontal) {
              const barHeight = element.height ?? 0;
              if (barHeight < 18) {
                return;
              }
              ctx.textBaseline = 'middle';
              if (val >= 0) {
                ctx.textAlign = 'left';
                const x = Math.min(contentW - 8, element.x + 8);
                ctx.fillText(formatted, x, element.y);
              } else {
                ctx.textAlign = 'right';
                const x = Math.max(area.left + 8, element.x - 8);
                ctx.fillText(formatted, x, element.y);
              }
            } else {
              const barWidth = element.width ?? 0;
              if (barWidth < 28) {
                return;
              }
              ctx.textAlign = 'center';
              if (val >= 0) {
                ctx.textBaseline = 'bottom';
                const y = Math.max(area.top + valueLabelFontSize + 2, element.y - 6);
                ctx.fillText(formatted, element.x, y);
              } else {
                ctx.textBaseline = 'top';
                const y = Math.min(area.bottom - valueLabelFontSize - 2, element.y + 6);
                ctx.fillText(formatted, element.x, y);
              }
            }
          });
        });

        ctx.restore();
        return;
      }

      if (spec.datasets.length === 1 && spec.labels.length <= 10) {
        const meta = chart.getDatasetMeta(0);
        const ds = spec.datasets[0];
        ctx.fillStyle = themeColors.valueLabel;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'bottom';

        meta.data.forEach((element: any, idx: number) => {
          const val = ds.data[idx];
          if (!Number.isFinite(val)) {
            return;
          }
          const formatted = formatCompactNumber(val);
          if (!formatted) {
            return;
          }
          const x = Math.max(area.left + 16, Math.min(area.right - 16, element.x));
          const y = Math.max(area.top + 14, element.y - 10);
          ctx.fillText(formatted, x, y);
        });
      }

      ctx.restore();
    },
  };

  const chartType: ChartJsType = isHorizontal ? 'bar' : isArea ? 'line' : (spec.type as ChartJsType);
  const legendVisible = shouldShowLegend(spec);
  const rawRadialData = spec.datasets[0]?.data ?? [];
  const radialPositiveSum = rawRadialData.reduce((acc, v) => (Number.isFinite(v) && v > 0 ? acc + v : acc), 0);

  const chartConfig: ChartConfiguration = {
    type: chartType,
    data: {
      labels: spec.labels,
      datasets: processedDatasets as any,
    },
    plugins: [valueLabelsPlugin],
    options: {
      responsive: false,
      animation: false,
      indexAxis: isHorizontal ? 'y' : 'x',
      ...(spec.type === 'doughnut' ? { cutout: '56%' } : {}),
      layout: {
        padding: isRadial
          ? { top: 12, right: 16, bottom: 12, left: 16 }
          : { top: 8, right: isHorizontal ? 48 : 18, bottom: 8, left: 8 },
      },
      plugins: {
        legend: {
          display: legendVisible,
          position: isRadial ? (isWide ? 'right' : 'bottom') : 'top',
          labels: {
            color: themeColors.legend,
            font: {
              family: 'Inter, sans-serif',
              size: legendFontSize,
              weight: 'bold',
            },
            padding: isWide ? 18 : 22,
            usePointStyle: true,
            pointStyle: 'circle',
            boxWidth: 16,
            boxHeight: 12,
            pointStyleWidth: 18,
            generateLabels: isRadial
              ? (chart): LegendItem[] => {
                  const bgOption = (processedDatasets[0] as any)?.backgroundColor;
                  const colors: string[] = Array.isArray(bgOption) ? bgOption : radialSliceColors;
                  const maxLabelChars = isWide ? 24 : 26;
                  return spec.labels.map((label, idx) => {
                    const rawVal = rawRadialData[idx];
                    const cleanLabel = truncateWithEllipsis(label, maxLabelChars);
                    const pctText =
                      radialPositiveSum > 0 && Number.isFinite(rawVal) && rawVal > 0
                        ? ` — ${Math.round((rawVal / radialPositiveSum) * 100)}%`
                        : '';
                    const color = colors[idx % colors.length] ?? '#6366f1';
                    return {
                      text: `${cleanLabel}${pctText}`,
                      fillStyle: color,
                      strokeStyle: color,
                      fontColor: themeColors.legend,
                      hidden: !chart.getDataVisibility(idx),
                      index: idx,
                      pointStyle: 'circle',
                    };
                  });
                }
              : undefined,
          },
        },
        tooltip: {
          enabled: false,
        },
      },
      scales: isRadial
        ? undefined
        : {
            x: isHorizontal
              ? {
                  beginAtZero: true,
                  grace: '16%',
                  grid: {
                    color: (ctx: any) =>
                      hasNegative && ctx.tick?.value === 0 ? themeColors.zeroLine : themeColors.grid,
                    lineWidth: (ctx: any) => (hasNegative && ctx.tick?.value === 0 ? 1.75 : 1),
                  },
                  ticks: {
                    color: themeColors.text,
                    font: {
                      family: 'Inter, sans-serif',
                      size: tickFontSize,
                    },
                    maxTicksLimit: isWide ? 6 : 7,
                    callback: (value) => formatCompactNumber(Number(value)),
                  },
                  border: {
                    color: themeColors.border,
                  },
                }
              : {
                  grid: {
                    color: 'transparent',
                  },
                  ticks: {
                    color: themeColors.text,
                    font: {
                      family: 'Inter, sans-serif',
                      size: tickFontSize,
                    },
                    maxRotation: 35,
                    autoSkipPadding: 12,
                    callback: (_val, index) => {
                      const raw = spec.labels[index] ?? '';
                      if (spec.labels.length <= 8) {
                        return wrapTickLabel(raw, 16, 2);
                      }
                      return truncateWithEllipsis(raw, 14);
                    },
                  },
                  border: {
                    color: themeColors.border,
                  },
                },
            y: isHorizontal
              ? {
                  grid: {
                    color: 'transparent',
                  },
                  ticks: {
                    color: themeColors.text,
                    font: {
                      family: 'Inter, sans-serif',
                      size: tickFontSize,
                    },
                    autoSkip: false,
                    callback: (_val, index) => wrapTickLabel(spec.labels[index] ?? '', isWide ? 24 : 22, 2),
                  },
                  border: {
                    color: themeColors.border,
                  },
                }
              : {
                  beginAtZero: isVerticalBar || isArea ? true : undefined,
                  grace: '14%',
                  grid: {
                    color: (ctx: any) =>
                      hasNegative && ctx.tick?.value === 0 ? themeColors.zeroLine : themeColors.grid,
                    lineWidth: (ctx: any) => (hasNegative && ctx.tick?.value === 0 ? 1.75 : 1),
                  },
                  ticks: {
                    color: themeColors.text,
                    font: {
                      family: 'Inter, sans-serif',
                      size: tickFontSize,
                    },
                    maxTicksLimit: isWide ? 6 : 7,
                    callback: (value) => formatCompactNumber(Number(value)),
                  },
                  border: {
                    color: themeColors.border,
                  },
                },
          },
    },
  };

  const chart = new Chart(chartCanvas as any, chartConfig);
  chart.render();

  mainCtx.drawImage(chartCanvas, contentX, contentY);
  chart.destroy();
  return mainCanvas.toBuffer('image/png');
}
