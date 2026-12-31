import type {
  OverlayLayout,
  TextOverlayPreset,
  VideoEdl,
  VideoEdlCaptionSettings,
  VideoEdlOverlay,
  VideoEdlSegment,
  VideoEdlTextOverlay,
  VideoVisualAssetDto,
} from "../../api/videos";
import { DEFAULT_CAPTION_SETTINGS } from "./captionTimelineMath";

export interface TimelineSourceMapping {
  segmentIndex: number;
  segment: VideoEdlSegment;
  clipId: string | null;
  sourceTime: number;
  clampedTimelineTime: number;
}

export interface ActiveOverlayFrame {
  overlay: VideoEdlOverlay;
  opacity: number;
}

export function getEditedDuration(edl?: VideoEdl | null): number {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return 0;
  }

  let total = 0;
  for (const seg of edl.segments) {
    total += Math.max(0, seg.sourceEnd - seg.sourceStart);
  }
  return total;
}

export function mapTimelineToSource(
  edl: VideoEdl | null | undefined,
  timelineTime: number
): TimelineSourceMapping | null {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return null;
  }

  const totalDuration = getEditedDuration(edl);
  const clamped = Math.max(0, Math.min(timelineTime, totalDuration));
  let cursor = 0;

  for (let i = 0; i < edl.segments.length; i++) {
    const seg = edl.segments[i];
    const segDur = Math.max(0, seg.sourceEnd - seg.sourceStart);
    if (segDur <= 0) continue;

    if (clamped < cursor + segDur || i === edl.segments.length - 1) {
      const offset = Math.max(0, Math.min(clamped - cursor, segDur));
      return {
        segmentIndex: i,
        segment: seg,
        clipId: seg.clipId ?? null,
        sourceTime: seg.sourceStart + offset,
        clampedTimelineTime: cursor + offset,
      };
    }

    cursor += segDur;
  }

  return null;
}

export function mapSourceToTimeline(
  edl: VideoEdl | null | undefined,
  sourceTime: number,
  clipId?: string | null,
  defaultClipId?: string | null
): number | null {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return null;
  }

  let cursor = 0;
  for (const seg of edl.segments) {
    const segDur = Math.max(0, seg.sourceEnd - seg.sourceStart);
    const segClipId = seg.clipId ?? defaultClipId ?? null;
    const clipMatches = !clipId || segClipId === clipId;
    if (clipMatches && sourceTime >= seg.sourceStart - 0.001 && sourceTime <= seg.sourceEnd + 0.001) {
      const offset = Math.max(0, Math.min(sourceTime - seg.sourceStart, segDur));
      return cursor + offset;
    }
    cursor += segDur;
  }

  return null;
}

export function getActiveOverlays(
  edl: VideoEdl | null | undefined,
  timelineTime: number
): ActiveOverlayFrame[] {
  if (!edl || !Array.isArray(edl.overlays) || edl.overlays.length === 0) {
    return [];
  }

  const active: ActiveOverlayFrame[] = [];

  for (const overlay of edl.overlays) {
    if (timelineTime < overlay.timelineStart || timelineTime > overlay.timelineEnd) {
      continue;
    }

    let opacity = 1;
    if (overlay.transition === "fade" && overlay.transitionDurationMs > 0) {
      const fadeSec = Math.min(
        overlay.transitionDurationMs / 1000,
        (overlay.timelineEnd - overlay.timelineStart) / 2
      );
      if (fadeSec > 0) {
        const into = timelineTime - overlay.timelineStart;
        const remaining = overlay.timelineEnd - timelineTime;
        if (into < fadeSec) {
          opacity = Math.max(0, Math.min(1, into / fadeSec));
        } else if (remaining < fadeSec) {
          opacity = Math.max(0, Math.min(1, remaining / fadeSec));
        }
      }
    }

    active.push({ overlay, opacity });
  }

  return active;
}

export function formatTimecode(seconds: number): string {
  const safe = Math.max(0, Number.isFinite(seconds) ? seconds : 0);
  const mins = Math.floor(safe / 60);
  const secs = Math.floor(safe % 60);
  const tenths = Math.floor((safe - Math.floor(safe)) * 10);
  const hours = Math.floor(mins / 60);
  const remMins = mins % 60;

  if (hours > 0) {
    return `${hours}:${String(remMins).padStart(2, "0")}:${String(secs).padStart(2, "0")}`;
  }
  return `${String(remMins).padStart(2, "0")}:${String(secs).padStart(2, "0")}.${tenths}`;
}

export function removeSegmentFromEdl(edl: VideoEdl, segmentId: string): VideoEdl {
  const remaining = edl.segments.filter((s) => s.id !== segmentId);
  const nextDuration = remaining.reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0);
  const clampedOverlays = edl.overlays
    .filter((o) => o.timelineStart < nextDuration - 0.1)
    .map((o) => ({
      ...o,
      timelineEnd: Math.min(o.timelineEnd, nextDuration),
    }));
  const clampedTextOverlays = (edl.textOverlays ?? [])
    .filter((t) => t.timelineStart < nextDuration - 0.1)
    .map((t) => ({
      ...t,
      timelineEnd: Math.min(t.timelineEnd, nextDuration),
    }));

  return {
    ...edl,
    segments: remaining,
    overlays: clampedOverlays,
    textOverlays: clampedTextOverlays,
  };
}

export interface TimelineSegmentBlock {
  segment: VideoEdlSegment;
  index: number;
  timelineStart: number;
  timelineEnd: number;
  duration: number;
}

export function buildTimelineSegments(edl?: VideoEdl | null): TimelineSegmentBlock[] {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return [];
  }

  const blocks: TimelineSegmentBlock[] = [];
  let cursor = 0;
  for (let i = 0; i < edl.segments.length; i++) {
    const segment = edl.segments[i];
    const duration = Math.max(0, segment.sourceEnd - segment.sourceStart);
    blocks.push({
      segment,
      index: i,
      timelineStart: cursor,
      timelineEnd: cursor + duration,
      duration,
    });
    cursor += duration;
  }
  return blocks;
}

export interface TimelineOverlayBlock {
  overlay: VideoEdlOverlay;
  lane: number;
  start: number;
  end: number;
  duration: number;
}

export function layoutOverlayLanes(
  overlays?: VideoEdlOverlay[] | null,
  totalDuration?: number
): { blocks: TimelineOverlayBlock[]; laneCount: number } {
  if (!overlays || overlays.length === 0) {
    return { blocks: [], laneCount: 0 };
  }

  const hasBound = typeof totalDuration === "number" && Number.isFinite(totalDuration) && totalDuration > 0;
  const maxDur = hasBound ? totalDuration! : Number.POSITIVE_INFINITY;

  const normalized = overlays
    .map((overlay) => {
      const start = Math.max(0, Math.min(overlay.timelineStart, maxDur));
      const end = Math.max(start, Math.min(overlay.timelineEnd, maxDur));
      return {
        overlay,
        start,
        end,
        duration: Math.max(0, end - start),
      };
    })
    .sort((a, b) => {
      if (Math.abs(a.start - b.start) > 0.0001) {
        return a.start - b.start;
      }
      return b.duration - a.duration;
    });

  const laneEnds: number[] = [];
  const blocks: TimelineOverlayBlock[] = [];

  for (const item of normalized) {
    let assignedLane = -1;
    for (let i = 0; i < laneEnds.length; i++) {
      if (laneEnds[i] <= item.start + 0.001) {
        assignedLane = i;
        laneEnds[i] = item.end;
        break;
      }
    }

    if (assignedLane === -1) {
      assignedLane = laneEnds.length;
      laneEnds.push(item.end);
    }

    blocks.push({
      overlay: item.overlay,
      lane: assignedLane,
      start: item.start,
      end: item.end,
      duration: item.duration,
    });
  }

  return { blocks, laneCount: laneEnds.length };
}

export interface TimelineRulerTick {
  time: number;
  major: boolean;
}

export function getRulerTicks(totalDuration: number, pixelsPerSecond: number): TimelineRulerTick[] {
  if (!Number.isFinite(totalDuration) || totalDuration <= 0 || !Number.isFinite(pixelsPerSecond) || pixelsPerSecond <= 0) {
    return [];
  }

  const candidateSteps = [1, 2, 5, 10, 15, 30, 60, 120, 300];
  let majorStep = candidateSteps[candidateSteps.length - 1];
  for (const step of candidateSteps) {
    if (step * pixelsPerSecond >= 80) {
      majorStep = step;
      break;
    }
  }

  const includeMinor = majorStep * pixelsPerSecond >= 90;
  const minorStep = majorStep / 2;
  const ticks: TimelineRulerTick[] = [];

  for (let t = 0; t <= totalDuration + 0.001; t += majorStep) {
    const roundedMajor = Math.round(t * 100) / 100;
    if (roundedMajor <= totalDuration + 0.001) {
      ticks.push({ time: Math.min(totalDuration, roundedMajor), major: true });
    }
    if (includeMinor) {
      const minorTime = Math.round((t + minorStep) * 100) / 100;
      if (minorTime < totalDuration - 0.001) {
        ticks.push({ time: minorTime, major: false });
      }
    }
  }

  return ticks;
}

export function extractSegmentWaveformPeaks(
  waveformPeaks: number[],
  sourceDuration: number,
  sourceStart: number,
  sourceEnd: number,
  targetBars: number
): number[] {
  if (
    !Array.isArray(waveformPeaks) ||
    waveformPeaks.length === 0 ||
    !Number.isFinite(sourceDuration) ||
    sourceDuration <= 0 ||
    !Number.isFinite(targetBars) ||
    targetBars <= 0 ||
    sourceEnd <= sourceStart
  ) {
    return [];
  }

  const bars = Math.max(1, Math.floor(targetBars));
  const startRatio = Math.max(0, Math.min(1, sourceStart / sourceDuration));
  const endRatio = Math.max(startRatio, Math.min(1, sourceEnd / sourceDuration));
  const totalPeaks = waveformPeaks.length;
  const sliceStart = Math.max(0, Math.min(totalPeaks - 1, Math.floor(startRatio * totalPeaks)));
  const sliceEnd = Math.max(sliceStart + 1, Math.min(totalPeaks, Math.ceil(endRatio * totalPeaks)));
  const sliceLen = sliceEnd - sliceStart;

  const result: number[] = [];
  for (let i = 0; i < bars; i++) {
    const bucketStart = sliceStart + Math.floor((i * sliceLen) / bars);
    const bucketEnd = Math.max(
      bucketStart + 1,
      sliceStart + Math.floor(((i + 1) * sliceLen) / bars)
    );
    let peak = 0;
    for (let j = bucketStart; j < Math.min(totalPeaks, bucketEnd); j++) {
      const val = Math.abs(waveformPeaks[j] ?? 0);
      if (val > peak) {
        peak = val;
      }
    }
    result.push(Math.min(1, peak));
  }

  return result;
}

export function removeOverlayFromEdl(edl: VideoEdl, overlayId: string): VideoEdl {
  return {
    ...edl,
    overlays: edl.overlays.filter((o) => o.id !== overlayId),
  };
}

export function updateOverlayInEdl(
  edl: VideoEdl,
  overlayId: string,
  patch: Partial<Pick<VideoEdlOverlay, "timelineStart" | "timelineEnd" | "layout" | "transition" | "transitionDurationMs">>
): VideoEdl {
  const editedDuration = getEditedDuration(edl);
  const hasDurationLimit = editedDuration > 0;

  return {
    ...edl,
    overlays: edl.overlays.map((overlay) => {
      if (overlay.id !== overlayId) {
        return overlay;
      }

      const rawStart = patch.timelineStart ?? overlay.timelineStart;
      const rawEnd = patch.timelineEnd ?? overlay.timelineEnd;
      const roundTenths = (value: number) => Math.round(value * 10) / 10;

      const minDuration = hasDurationLimit ? Math.min(0.1, editedDuration) : 0.1;
      const maxStart = hasDurationLimit ? Math.max(0, editedDuration - minDuration) : Number.POSITIVE_INFINITY;
      const clampedStart = roundTenths(Math.max(0, Math.min(rawStart, maxStart)));
      const maxEnd = hasDurationLimit ? editedDuration : Number.POSITIVE_INFINITY;
      const minEnd = clampedStart + minDuration;
      const clampedEnd = roundTenths(Math.max(minEnd, Math.min(rawEnd, maxEnd)));

      return {
        ...overlay,
        timelineStart: clampedStart,
        timelineEnd: clampedEnd,
        layout: patch.layout ?? overlay.layout,
        transition: patch.transition ?? overlay.transition,
        transitionDurationMs: patch.transitionDurationMs ?? overlay.transitionDurationMs,
      };
    }),
  };
}

export function isSourceRangeInEdl(
  edl: VideoEdl | null | undefined,
  sourceStart: number,
  sourceEnd: number,
  clipId?: string | null,
  defaultClipId?: string | null
): boolean {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return false;
  }

  for (const seg of edl.segments) {
    const segClipId = seg.clipId ?? defaultClipId ?? null;
    if (clipId && segClipId !== clipId) {
      continue;
    }

    if (sourceEnd <= sourceStart) {
      if (sourceStart >= seg.sourceStart && sourceStart <= seg.sourceEnd) {
        return true;
      }
    } else if (seg.sourceEnd > sourceStart && seg.sourceStart < sourceEnd) {
      return true;
    }
  }

  return false;
}

export function reorderSegmentInEdl(
  edl: VideoEdl,
  segmentId: string,
  direction: -1 | 1
): VideoEdl {
  const index = edl.segments.findIndex((s) => s.id === segmentId);
  if (index === -1) {
    return edl;
  }

  const targetIndex = index + direction;
  if (targetIndex < 0 || targetIndex >= edl.segments.length) {
    return edl;
  }

  const nextSegments = [...edl.segments];
  const [moved] = nextSegments.splice(index, 1);
  nextSegments.splice(targetIndex, 0, moved);

  return {
    ...edl,
    segments: nextSegments,
  };
}

export function addOverlayToEdl(
  edl: VideoEdl,
  asset: Pick<VideoVisualAssetDto, "id" | "kind" | "title" | "width" | "height" | "durationSeconds">,
  startSeconds: number,
  layout?: OverlayLayout
): { edl: VideoEdl; added: VideoEdlOverlay } {
  const roundTenths = (v: number) => Math.round(v * 10) / 10;
  const maxDur = getEditedDuration(edl);
  const effectiveMax = maxDur > 0 ? maxDur : 5.0;
  const defaultSpan =
    typeof asset.durationSeconds === "number" && asset.durationSeconds > 0
      ? asset.durationSeconds
      : 5.0;
  const start = roundTenths(Math.max(0, Math.min(startSeconds, Math.max(0, effectiveMax - 0.5))));
  const end = roundTenths(Math.min(effectiveMax, Math.max(start + 0.5, start + defaultSpan)));

  let maxNum = 0;
  for (const overlay of edl.overlays) {
    if (overlay.id.startsWith("ov_")) {
      const parsed = Number.parseInt(overlay.id.slice(3), 10);
      if (Number.isFinite(parsed) && parsed > maxNum) {
        maxNum = parsed;
      }
    }
  }
  const id = `ov_${String(maxNum + 1).padStart(2, "0")}`;

  const resolvedLayout: OverlayLayout =
    layout ??
    (asset.kind === "MotionGraphic"
      ? "fullscreen_transparent"
      : asset.kind === "LinkCard" && asset.width > asset.height * 2
        ? "lower_third"
        : "split_top");

  const added: VideoEdlOverlay = {
    id,
    mediaAssetId: asset.id,
    title: asset.title,
    timelineStart: start,
    timelineEnd: end,
    layout: resolvedLayout,
    transition: "fade",
    transitionDurationMs: 300,
  };

  return {
    edl: {
      ...edl,
      overlays: [...edl.overlays, added],
    },
    added,
  };
}

export function splitSegmentAtTimelineTime(
  edl: VideoEdl,
  segmentId: string,
  timelineTime: number
): { edl: VideoEdl; leftId: string; rightId: string } | null {
  const blocks = buildTimelineSegments(edl);
  const target = blocks.find((b) => b.segment.id === segmentId);
  if (!target) {
    return null;
  }

  if (
    timelineTime <= target.timelineStart + 0.1 ||
    timelineTime >= target.timelineEnd - 0.1
  ) {
    return null;
  }

  const splitSource =
    Math.round((target.segment.sourceStart + (timelineTime - target.timelineStart)) * 100) / 100;
  if (
    splitSource <= target.segment.sourceStart + 0.05 ||
    splitSource >= target.segment.sourceEnd - 0.05
  ) {
    return null;
  }

  let maxNum = 0;
  const existingIds = new Set<string>();
  for (const seg of edl.segments) {
    existingIds.add(seg.id);
    const match = /^seg_(\d+)$/.exec(seg.id);
    if (match) {
      const parsed = Number.parseInt(match[1], 10);
      if (Number.isFinite(parsed) && parsed > maxNum) {
        maxNum = parsed;
      }
    }
  }

  let rightId = `seg_${String(maxNum + 1).padStart(2, "0")}`;
  while (existingIds.has(rightId)) {
    maxNum += 1;
    rightId = `seg_${String(maxNum + 1).padStart(2, "0")}`;
  }

  const baseLabel = target.segment.label?.trim();
  const leftSeg: VideoEdlSegment = {
    ...target.segment,
    sourceEnd: splitSource,
    label: baseLabel ? `${baseLabel} (1)` : target.segment.label,
  };
  const rightSeg: VideoEdlSegment = {
    ...target.segment,
    id: rightId,
    sourceStart: splitSource,
    label: baseLabel ? `${baseLabel} (2)` : target.segment.label,
  };

  const nextSegments = [...edl.segments];
  nextSegments.splice(target.index, 1, leftSeg, rightSeg);

  return {
    edl: {
      ...edl,
      segments: nextSegments,
    },
    leftId: leftSeg.id,
    rightId: rightSeg.id,
  };
}

export function updateSegmentInEdl(
  edl: VideoEdl,
  segmentId: string,
  patch: Partial<Pick<VideoEdlSegment, "sourceStart" | "sourceEnd" | "framingMode">>,
  clipDurationSeconds?: number | null
): VideoEdl {
  const roundTenths = (value: number) => Math.round(value * 10) / 10;
  const hasMax = typeof clipDurationSeconds === "number" && Number.isFinite(clipDurationSeconds) && clipDurationSeconds > 0;
  const maxDuration = hasMax ? clipDurationSeconds! : Number.POSITIVE_INFINITY;

  const nextSegments = edl.segments.map((seg) => {
    if (seg.id !== segmentId) {
      return seg;
    }

    const rawStart = patch.sourceStart ?? seg.sourceStart;
    const rawEnd = patch.sourceEnd ?? seg.sourceEnd;

    const minDur = hasMax ? Math.min(0.1, maxDuration) : 0.1;
    const maxStart = hasMax ? Math.max(0, maxDuration - minDur) : Number.POSITIVE_INFINITY;
    const clampedStart = roundTenths(Math.max(0, Math.min(rawStart, maxStart)));
    const clampedEnd = roundTenths(Math.max(clampedStart + minDur, Math.min(rawEnd, maxDuration)));

    return {
      ...seg,
      sourceStart: clampedStart,
      sourceEnd: clampedEnd,
      framingMode: patch.framingMode !== undefined ? patch.framingMode : seg.framingMode,
    };
  });

  const nextDuration = nextSegments.reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0);
  const clampedOverlays = edl.overlays
    .filter((o) => o.timelineStart < nextDuration - 0.1)
    .map((o) => ({
      ...o,
      timelineEnd: Math.min(o.timelineEnd, nextDuration),
    }));
  const clampedTextOverlays = (edl.textOverlays ?? [])
    .filter((t) => t.timelineStart < nextDuration - 0.1)
    .map((t) => ({
      ...t,
      timelineEnd: Math.min(t.timelineEnd, nextDuration),
    }));

  return {
    ...edl,
    segments: nextSegments,
    overlays: clampedOverlays,
    textOverlays: clampedTextOverlays,
  };
}

export function cutSourceRangeFromEdl(
  edl: VideoEdl,
  start: number,
  end: number,
  clipId?: string | null,
  defaultClipId?: string | null
): VideoEdl | null {
  if (!Number.isFinite(start) || !Number.isFinite(end) || end <= start + 0.05) {
    return null;
  }

  const roundTenths = (value: number) => Math.round(value * 10) / 10;
  let maxNum = 0;
  const existingIds = new Set<string>();
  for (const seg of edl.segments) {
    existingIds.add(seg.id);
    const match = /^seg_(\d+)$/.exec(seg.id);
    if (match) {
      const parsed = Number.parseInt(match[1], 10);
      if (Number.isFinite(parsed) && parsed > maxNum) {
        maxNum = parsed;
      }
    }
  }

  const nextSegmentId = () => {
    maxNum += 1;
    let candidate = `seg_${String(maxNum).padStart(2, "0")}`;
    while (existingIds.has(candidate)) {
      maxNum += 1;
      candidate = `seg_${String(maxNum).padStart(2, "0")}`;
    }
    existingIds.add(candidate);
    return candidate;
  };

  let changed = false;
  const nextSegments: VideoEdlSegment[] = [];

  for (const seg of edl.segments) {
    const segClipId = seg.clipId ?? defaultClipId ?? null;
    const clipMatches = !clipId || segClipId === clipId;
    if (!clipMatches || end <= seg.sourceStart + 0.05 || start >= seg.sourceEnd - 0.05) {
      nextSegments.push(seg);
      continue;
    }

    changed = true;
    const coversAll = start <= seg.sourceStart + 0.05 && end >= seg.sourceEnd - 0.05;
    if (coversAll) {
      continue;
    }

    const strictlyInside = start > seg.sourceStart + 0.15 && end < seg.sourceEnd - 0.15;
    if (strictlyInside) {
      const leftEnd = roundTenths(start);
      const rightStart = roundTenths(end);
      const baseLabel = seg.label?.trim();
      if (leftEnd - seg.sourceStart >= 0.15) {
        nextSegments.push({
          ...seg,
          sourceEnd: leftEnd,
          label: baseLabel ? `${baseLabel} (1)` : seg.label,
        });
      }
      if (seg.sourceEnd - rightStart >= 0.15) {
        nextSegments.push({
          ...seg,
          id: nextSegmentId(),
          sourceStart: rightStart,
          label: baseLabel ? `${baseLabel} (2)` : seg.label,
        });
      }
      continue;
    }

    if (start <= seg.sourceStart + 0.05) {
      const nextStart = roundTenths(end);
      if (seg.sourceEnd - nextStart >= 0.15) {
        nextSegments.push({ ...seg, sourceStart: nextStart });
      }
      continue;
    }

    const nextEnd = roundTenths(start);
    if (nextEnd - seg.sourceStart >= 0.15) {
      nextSegments.push({ ...seg, sourceEnd: nextEnd });
    }
  }

  if (!changed || nextSegments.length === 0) {
    return null;
  }

  const nextDuration = nextSegments.reduce((acc, s) => acc + Math.max(0, s.sourceEnd - s.sourceStart), 0);
  const clampedOverlays = edl.overlays
    .filter((o) => o.timelineStart < nextDuration - 0.1)
    .map((o) => ({
      ...o,
      timelineEnd: Math.min(o.timelineEnd, nextDuration),
    }));
  const clampedTextOverlays = (edl.textOverlays ?? [])
    .filter((t) => t.timelineStart < nextDuration - 0.1)
    .map((t) => ({
      ...t,
      timelineEnd: Math.min(t.timelineEnd, nextDuration),
    }));

  return {
    ...edl,
    segments: nextSegments,
    overlays: clampedOverlays,
    textOverlays: clampedTextOverlays,
  };
}

export interface TimelineTextOverlayBlock {
  overlay: VideoEdlTextOverlay;
  lane: number;
  start: number;
  end: number;
  duration: number;
}

export function layoutTextOverlayLanes(
  textOverlays?: VideoEdlTextOverlay[] | null,
  totalDuration?: number
): { blocks: TimelineTextOverlayBlock[]; laneCount: number } {
  if (!textOverlays || textOverlays.length === 0) {
    return { blocks: [], laneCount: 0 };
  }

  const hasBound = typeof totalDuration === "number" && Number.isFinite(totalDuration) && totalDuration > 0;
  const maxDur = hasBound ? totalDuration! : Number.POSITIVE_INFINITY;

  const normalized = textOverlays
    .map((overlay) => {
      const start = Math.max(0, Math.min(overlay.timelineStart, maxDur));
      const end = Math.max(start, Math.min(overlay.timelineEnd, maxDur));
      return {
        overlay,
        start,
        end,
        duration: Math.max(0, end - start),
      };
    })
    .sort((a, b) => {
      if (Math.abs(a.start - b.start) > 0.0001) {
        return a.start - b.start;
      }
      return b.duration - a.duration;
    });

  const laneEnds: number[] = [];
  const blocks: TimelineTextOverlayBlock[] = [];

  for (const item of normalized) {
    let assignedLane = -1;
    for (let i = 0; i < laneEnds.length; i++) {
      if (laneEnds[i] <= item.start + 0.001) {
        assignedLane = i;
        laneEnds[i] = item.end;
        break;
      }
    }

    if (assignedLane === -1) {
      assignedLane = laneEnds.length;
      laneEnds.push(item.end);
    }

    blocks.push({
      overlay: item.overlay,
      lane: assignedLane,
      start: item.start,
      end: item.end,
      duration: item.duration,
    });
  }

  return { blocks, laneCount: laneEnds.length };
}

export function addTextOverlayToEdl(
  edl: VideoEdl,
  startSeconds: number,
  preset: TextOverlayPreset = "callout"
): { edl: VideoEdl; added: VideoEdlTextOverlay } {
  const existing = edl.textOverlays ?? [];
  let maxNum = 0;
  for (const item of existing) {
    if (item.id.startsWith("txt_")) {
      const parsed = Number.parseInt(item.id.slice(4), 10);
      if (Number.isFinite(parsed) && parsed > maxNum) {
        maxNum = parsed;
      }
    }
  }
  const id = `txt_${String(maxNum + 1).padStart(2, "0")}`;

  const editedDuration = getEditedDuration(edl);
  const roundTenths = (v: number) => Math.round(v * 10) / 10;
  const maxDuration = editedDuration > 0 ? editedDuration : 3.0;
  const clampedStart = roundTenths(Math.max(0, Math.min(startSeconds, Math.max(0, maxDuration - 0.5))));
  const clampedEnd = roundTenths(Math.min(maxDuration, Math.max(clampedStart + 0.5, clampedStart + 3.0)));

  const defaultPosition =
    preset === "lower_third" ? "bottom" : preset === "badge" ? "top_right" : preset === "title" ? "center" : "top";

  const added: VideoEdlTextOverlay = {
    id,
    text: "Key Takeaway",
    subtitle: null,
    timelineStart: clampedStart,
    timelineEnd: clampedEnd,
    preset,
    position: defaultPosition,
    fontScale: 1.0,
    color: "#FFFFFF",
    backgroundColor: preset === "title" ? "transparent" : "#09090B",
    backgroundOpacity: preset === "title" ? 0 : 0.78,
    transition: "fade",
    transitionDurationMs: 250,
  };

  return {
    edl: {
      ...edl,
      textOverlays: [...existing, added],
    },
    added,
  };
}

export function updateTextOverlayInEdl(
  edl: VideoEdl,
  textOverlayId: string,
  patch: Partial<Omit<VideoEdlTextOverlay, "id">>
): VideoEdl {
  const editedDuration = getEditedDuration(edl);
  const hasDurationLimit = editedDuration > 0;
  const roundTenths = (value: number) => Math.round(value * 10) / 10;

  return {
    ...edl,
    textOverlays: (edl.textOverlays ?? []).map((item) => {
      if (item.id !== textOverlayId) {
        return item;
      }

      const rawStart = patch.timelineStart ?? item.timelineStart;
      const rawEnd = patch.timelineEnd ?? item.timelineEnd;
      const minDuration = hasDurationLimit ? Math.min(0.2, editedDuration) : 0.2;
      const maxStart = hasDurationLimit ? Math.max(0, editedDuration - minDuration) : Number.POSITIVE_INFINITY;
      const clampedStart = roundTenths(Math.max(0, Math.min(rawStart, maxStart)));
      const maxEnd = hasDurationLimit ? editedDuration : Number.POSITIVE_INFINITY;
      const minEnd = clampedStart + minDuration;
      const clampedEnd = roundTenths(Math.max(minEnd, Math.min(rawEnd, maxEnd)));

      return {
        ...item,
        ...patch,
        timelineStart: clampedStart,
        timelineEnd: clampedEnd,
      };
    }),
  };
}

export function removeTextOverlayFromEdl(edl: VideoEdl, textOverlayId: string): VideoEdl {
  return {
    ...edl,
    textOverlays: (edl.textOverlays ?? []).filter((t) => t.id !== textOverlayId),
  };
}

export function updateCaptionsInEdl(
  edl: VideoEdl,
  patch: Partial<VideoEdlCaptionSettings>
): VideoEdl {
  const current = edl.captions ?? DEFAULT_CAPTION_SETTINGS;
  return {
    ...edl,
    captions: {
      ...current,
      ...patch,
      cueOverrides: patch.cueOverrides ?? current.cueOverrides ?? [],
    },
  };
}

export function setCaptionCueOverrideInEdl(
  edl: VideoEdl,
  index: number,
  overridePatch: { text?: string | null; hidden?: boolean } | null
): VideoEdl {
  const current = edl.captions ?? DEFAULT_CAPTION_SETTINGS;
  const nextOverrides = (current.cueOverrides ?? []).filter((o) => o.index !== index);

  if (overridePatch && ((overridePatch.text && overridePatch.text.trim()) || overridePatch.hidden)) {
    nextOverrides.push({
      index,
      text: overridePatch.text?.trim() ? overridePatch.text.trim() : null,
      hidden: Boolean(overridePatch.hidden),
    });
    nextOverrides.sort((a, b) => a.index - b.index);
  }

  return {
    ...edl,
    captions: {
      ...current,
      cueOverrides: nextOverrides,
    },
  };
}
