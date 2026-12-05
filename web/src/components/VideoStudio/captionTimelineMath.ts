import type {
  TranscriptDocumentDto,
  TranscriptWordDto,
  VideoCaptionCueDto,
  VideoCaptionWordDto,
  VideoEdl,
  VideoEdlCaptionSettings,
  VideoEdlTextOverlay,
  VideoSourceClipDto,
} from "../../api/videos";

const PAUSE_BREAK_SECONDS = 0.6;
const MAX_CUE_SPAN_SECONDS = 3.2;
const MIN_WORD_DURATION_SECONDS = 0.04;

export const DEFAULT_CAPTION_SETTINGS: VideoEdlCaptionSettings = {
  enabled: false,
  style: "word_highlight",
  position: "bottom",
  maxWordsPerCue: 4,
  fontScale: 1.0,
  uppercase: false,
  primaryColor: "#FFFFFF",
  highlightColor: "#FACC15",
  cueOverrides: [],
};

function extractWordsForSegment(
  doc: TranscriptDocumentDto,
  segStart: number,
  segEnd: number
): TranscriptWordDto[] {
  const result: TranscriptWordDto[] = [];
  for (const line of doc.segments) {
    if (line.end <= segStart + 0.01 || line.start >= segEnd - 0.01) {
      continue;
    }

    if (line.words && line.words.length > 0) {
      for (const word of line.words) {
        if (word.end > segStart + 0.01 && word.start < segEnd - 0.01) {
          result.push(word);
        }
      }
    } else {
      const tokens = line.text.trim().split(/\s+/).filter(Boolean);
      if (tokens.length === 0) continue;
      const span = Math.max(0.1, line.end - line.start);
      const perWord = span / tokens.length;
      for (let i = 0; i < tokens.length; i++) {
        const wStart = line.start + i * perWord;
        const wEnd = i === tokens.length - 1 ? line.end : line.start + (i + 1) * perWord;
        if (wEnd > segStart + 0.01 && wStart < segEnd - 0.01) {
          result.push({ word: tokens[i], start: wStart, end: wEnd, probability: 1.0 });
        }
      }
    }
  }
  return result;
}

function remapWordsForOverride(
  overrideText: string,
  originalWords: VideoCaptionWordDto[],
  cueStart: number,
  cueEnd: number
): VideoCaptionWordDto[] {
  const tokens = overrideText.trim().split(/\s+/).filter(Boolean);
  if (tokens.length === 0) return [];

  if (tokens.length === originalWords.length) {
    return tokens.map((word, idx) => ({
      word,
      start: originalWords[idx].start,
      end: originalWords[idx].end,
    }));
  }

  const totalSpan = Math.max(MIN_WORD_DURATION_SECONDS * tokens.length, cueEnd - cueStart);
  const totalChars = Math.max(1, tokens.reduce((acc, t) => acc + t.length, 0));
  const mapped: VideoCaptionWordDto[] = [];
  let cursor = cueStart;

  for (let i = 0; i < tokens.length; i++) {
    const weight = tokens[i].length / totalChars;
    const wordDur =
      i === tokens.length - 1
        ? Math.max(MIN_WORD_DURATION_SECONDS, cueEnd - cursor)
        : Math.max(MIN_WORD_DURATION_SECONDS, totalSpan * weight);
    const end =
      i === tokens.length - 1
        ? Math.max(cursor + MIN_WORD_DURATION_SECONDS, cueEnd)
        : Math.round((cursor + wordDur) * 1000) / 1000;
    mapped.push({
      word: tokens[i],
      start: Math.round(cursor * 1000) / 1000,
      end,
    });
    cursor = end;
  }

  return mapped;
}

function endsSentence(word: string): boolean {
  return word.endsWith(".") || word.endsWith("!") || word.endsWith("?");
}

export function buildCaptionCues(
  edl: VideoEdl | null | undefined,
  sourceClips?: VideoSourceClipDto[] | null,
  fallbackTranscript?: TranscriptDocumentDto | null
): VideoCaptionCueDto[] {
  if (!edl || !Array.isArray(edl.segments) || edl.segments.length === 0) {
    return [];
  }

  const maxWords = Math.max(1, Math.min(10, edl.captions?.maxWordsPerCue ?? 4));
  const clipTranscripts = new Map<string, TranscriptDocumentDto>();
  for (const clip of sourceClips ?? []) {
    if (clip.transcript) {
      clipTranscripts.set(clip.id, clip.transcript);
    }
  }
  const defaultClipId = sourceClips?.[0]?.id ?? null;

  const projectedWords: { segIdx: number; word: VideoCaptionWordDto }[] = [];
  let timelineCursor = 0;

  for (let segIdx = 0; segIdx < edl.segments.length; segIdx++) {
    const seg = edl.segments[segIdx];
    const segDur = Math.max(0, seg.sourceEnd - seg.sourceStart);
    if (segDur <= 0) continue;

    const resolvedClipId = seg.clipId ?? defaultClipId;
    const doc =
      (resolvedClipId ? clipTranscripts.get(resolvedClipId) : undefined) ??
      fallbackTranscript ??
      null;

    if (doc) {
      const rawWords = extractWordsForSegment(doc, seg.sourceStart, seg.sourceEnd);
      for (const w of rawWords) {
        const trimmed = w.word.trim();
        if (!trimmed) continue;

        const clampedStart = Math.max(seg.sourceStart, w.start);
        const clampedEnd = Math.min(seg.sourceEnd, Math.max(clampedStart + MIN_WORD_DURATION_SECONDS, w.end));
        if (clampedEnd <= seg.sourceStart || clampedStart >= seg.sourceEnd) {
          continue;
        }

        const outStart = Math.round((timelineCursor + (clampedStart - seg.sourceStart)) * 1000) / 1000;
        const outEnd = Math.round(
          Math.max(outStart + MIN_WORD_DURATION_SECONDS, timelineCursor + (clampedEnd - seg.sourceStart)) * 1000
        ) / 1000;

        projectedWords.push({
          segIdx,
          word: { word: trimmed, start: outStart, end: outEnd },
        });
      }
    }

    timelineCursor += segDur;
  }

  if (projectedWords.length === 0) {
    return [];
  }

  const overrideMap = new Map(
    (edl.captions?.cueOverrides ?? []).map((ov) => [ov.index, ov])
  );

  const cues: VideoCaptionCueDto[] = [];
  let current: VideoCaptionWordDto[] = [];
  let currentSegIdx = projectedWords[0].segIdx;

  const flushCurrent = () => {
    if (current.length === 0) return;

    const cueIndex = cues.length;
    const cueStart = current[0].start;
    const cueEnd = Math.max(cueStart + 0.1, current[current.length - 1].end);
    let words = current.slice();
    let text = words.map((w) => w.word).join(" ");
    let isOverridden = false;
    let isHidden = false;

    const ov = overrideMap.get(cueIndex);
    if (ov) {
      isHidden = ov.hidden;
      if (ov.text && ov.text.trim()) {
        text = ov.text.trim();
        isOverridden = true;
        words = remapWordsForOverride(text, words, cueStart, cueEnd);
      }
    }

    cues.push({
      index: cueIndex,
      start: cueStart,
      end: cueEnd,
      text,
      words,
      isOverridden,
      isHidden,
    });

    current = [];
  };

  for (const item of projectedWords) {
    if (current.length > 0) {
      const prev = current[current.length - 1];
      const pauseGap = item.word.start - prev.end;
      const spanIfAdded = item.word.end - current[0].start;
      const prevEnds = endsSentence(prev.word) && current.length >= 2;

      if (
        item.segIdx !== currentSegIdx ||
        current.length >= maxWords ||
        pauseGap > PAUSE_BREAK_SECONDS ||
        prevEnds ||
        spanIfAdded > MAX_CUE_SPAN_SECONDS
      ) {
        flushCurrent();
      }
    }

    currentSegIdx = item.segIdx;
    current.push(item.word);
  }

  flushCurrent();
  return cues;
}

export function getActiveCaptionCue(
  cues: VideoCaptionCueDto[],
  timelineTime: number
): { cue: VideoCaptionCueDto; activeWordIndex: number } | null {
  for (const cue of cues) {
    if (cue.isHidden) continue;
    if (timelineTime >= cue.start && timelineTime <= cue.end) {
      let activeWordIndex = -1;
      for (let i = 0; i < cue.words.length; i++) {
        const w = cue.words[i];
        if (timelineTime >= w.start && timelineTime <= w.end) {
          activeWordIndex = i;
          break;
        }
      }
      return { cue, activeWordIndex };
    }
  }
  return null;
}

export function getActiveTextOverlays(
  edl: VideoEdl | null | undefined,
  timelineTime: number
): { overlay: VideoEdlTextOverlay; opacity: number }[] {
  const list = edl?.textOverlays;
  if (!list || list.length === 0) {
    return [];
  }

  const active: { overlay: VideoEdlTextOverlay; opacity: number }[] = [];
  for (const overlay of list) {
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
