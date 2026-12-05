import type { VideoEdl, VideoEdlOverlay, VideoEdlSegment } from "../../api/videos";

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

  return {
    ...edl,
    segments: remaining,
    overlays: clampedOverlays,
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
