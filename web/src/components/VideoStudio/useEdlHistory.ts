import { useCallback, useState } from "react";
import type { VideoEdl } from "../../api/videos";

const MAX_HISTORY_ENTRIES = 50;

interface EdlHistoryState {
  base: VideoEdl | null;
  past: VideoEdl[];
  present: VideoEdl | null;
  future: VideoEdl[];
}

export function useEdlHistory(initialEdl: VideoEdl | null = null) {
  const [state, setState] = useState<EdlHistoryState>({
    base: initialEdl,
    past: [],
    present: initialEdl,
    future: [],
  });

  const reset = useCallback((serverEdl: VideoEdl | null) => {
    setState({
      base: serverEdl,
      past: [],
      present: serverEdl,
      future: [],
    });
  }, []);

  const applyChange = useCallback((nextEdl: VideoEdl) => {
    setState((prev) => {
      if (prev.present === nextEdl) return prev;
      const nextPast = prev.present ? [...prev.past, prev.present] : prev.past;
      const cappedPast =
        nextPast.length > MAX_HISTORY_ENTRIES
          ? nextPast.slice(nextPast.length - MAX_HISTORY_ENTRIES)
          : nextPast;
      return {
        base: prev.base,
        past: cappedPast,
        present: nextEdl,
        future: [],
      };
    });
  }, []);

  const undo = useCallback(() => {
    setState((prev) => {
      if (prev.past.length === 0 || !prev.present) return prev;
      const previous = prev.past[prev.past.length - 1];
      return {
        base: prev.base,
        past: prev.past.slice(0, -1),
        present: previous,
        future: [prev.present, ...prev.future],
      };
    });
  }, []);

  const redo = useCallback(() => {
    setState((prev) => {
      if (prev.future.length === 0) return prev;
      const [next, ...rest] = prev.future;
      const nextPast = prev.present ? [...prev.past, prev.present] : prev.past;
      return {
        base: prev.base,
        past:
          nextPast.length > MAX_HISTORY_ENTRIES
            ? nextPast.slice(nextPast.length - MAX_HISTORY_ENTRIES)
            : nextPast,
        present: next,
        future: rest,
      };
    });
  }, []);

  const discard = useCallback(() => {
    setState((prev) => ({
      base: prev.base,
      past: [],
      present: prev.base,
      future: [],
    }));
  }, []);

  return {
    edl: state.present,
    dirty: state.present !== state.base,
    canUndo: state.past.length > 0,
    canRedo: state.future.length > 0,
    reset,
    applyChange,
    undo,
    redo,
    discard,
  };
}
