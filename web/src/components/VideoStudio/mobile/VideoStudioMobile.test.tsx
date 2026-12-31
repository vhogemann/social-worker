import React from "react";
import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import * as videosApi from "../../../api/videos";
import { ColorModeProvider } from "../../../theme/ColorModeContext";
import { VideoStudioPage } from "../VideoStudioPage";

function makeDetail(): videosApi.VideoProjectDetailDto {
  return {
    project: {
      id: "proj-mob-1",
      userId: "user-1",
      title: "Mobile Studio Clip",
      description: "Mobile editing test",
      aspectRatio: "Portrait9x16",
      framingMode: "Crop",
      targetDurationSeconds: 60,
      status: "Rendered",
      sourceDurationSeconds: 30,
      renderProgressPercent: 100,
      currentEdlRevision: 1,
      tags: [],
      createdAt: "2026-01-01T00:00:00Z",
      updatedAt: "2026-01-01T00:00:00Z",
    },
    currentEdl: {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      targetDurationSeconds: 60,
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.05 },
      segments: [
        { id: "seg_1", clipId: "clip-1", sourceStart: 0, sourceEnd: 10, label: "Intro" },
        { id: "seg_2", clipId: "clip-1", sourceStart: 12, sourceEnd: 22, label: "Main Point" },
      ],
      overlays: [],
      textOverlays: [],
    },
    silenceIntervals: [],
    waveformPeaks: [0.2, 0.5, 0.9, 0.4],
    retakeClusters: [],
    signedProxyUrl: "https://example.test/proxy.mp4",
    signedOutputUrl: "https://example.test/output.mp4",
    signedSubtitlesUrl: "https://example.test/subtitles.srt",
    transcript: {
      transcript: "Opening hook. Second line.",
      speakers: ["SPEAKER_00"],
      segments: [
        { id: 0, start: 0, end: 3, text: "Opening hook.", words: [], speaker: "SPEAKER_00" },
        { id: 1, start: 13, end: 17, text: "Second line.", words: [], speaker: "SPEAKER_00" },
      ],
    },
    revisions: [
      {
        id: "rev-1",
        revisionNumber: 1,
        author: "Baseline",
        estimatedDurationSeconds: 20,
        summary: "Initial rough cut",
        createdAt: "2026-01-01T00:00:00Z",
      },
    ],
    versions: [
      {
        id: "ver-primary",
        projectId: "proj-mob-1",
        parentUpdatedSinceFork: false,
        versionIndex: 1,
        title: "Main Edit",
        kind: "Main",
        aspectRatio: "Portrait9x16",
        framingMode: "Crop",
        targetDurationSeconds: 60,
        status: "Rendered",
        renderProgressPercent: 100,
        currentEdlRevision: 1,
        isPrimary: true,
        needsReRender: false,
        estimatedDurationSeconds: 20,
        tags: [],
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
      },
    ],
    activeVersionId: "ver-primary",
    visualAssets: [],
    sourceClips: [
      {
        id: "clip-1",
        clipIndex: 1,
        title: "Phone Camera",
        status: "Ready",
        durationSeconds: 30,
        width: 1080,
        height: 1920,
        silenceIntervals: [],
        waveformPeaks: [0.2, 0.6, 0.8, 0.3],
        retakeClusters: [],
        transcript: {
          transcript: "Opening hook. Second line.",
          speakers: ["SPEAKER_00"],
          segments: [
            { id: 0, start: 0, end: 3, text: "Opening hook.", words: [], speaker: "SPEAKER_00" },
            { id: 1, start: 13, end: 17, text: "Second line.", words: [], speaker: "SPEAKER_00" },
          ],
        },
        createdAt: "2026-01-01T00:00:00Z",
      },
    ],
  };
}

function mockMatchMedia(isMobile: boolean) {
  const original = window.matchMedia;
  window.matchMedia = vi.fn().mockImplementation((query: string) => ({
    matches: query.includes("max-width") ? isMobile : !isMobile,
    media: query,
    onchange: null,
    addListener: vi.fn(),
    removeListener: vi.fn(),
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
    dispatchEvent: vi.fn(),
  }));
  return () => {
    window.matchMedia = original;
  };
}

function renderStudio() {
  return render(
    <ColorModeProvider>
      <MemoryRouter initialEntries={["/videos/proj-mob-1"]}>
        <Routes>
          <Route path="/videos/:id" element={<VideoStudioPage />} />
        </Routes>
      </MemoryRouter>
    </ColorModeProvider>
  );
}

describe("VideoStudioMobile", () => {
  let restoreMatchMedia: (() => void) | null = null;

  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.clear();
    restoreMatchMedia = mockMatchMedia(true);
  });

  afterEach(() => {
    restoreMatchMedia?.();
    restoreMatchMedia = null;
  });

  it("renders dedicated mobile shell and switches workspace tabs while keeping preview pinned", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });

    renderStudio();

    expect(await screen.findByTestId("video-studio-mobile")).toBeInTheDocument();
    expect(screen.getByTestId("mobile-bottom-dock")).toBeInTheDocument();
    expect(screen.queryByTestId("studio-left-rail")).not.toBeInTheDocument();

    const previewStage = screen.getByTestId("mobile-preview-stage");
    expect(previewStage).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-tab-transcript"));
    expect(screen.getByTestId("mobile-transcript-pane")).toBeInTheDocument();
    expect(screen.getByTestId("mobile-preview-stage")).toBe(previewStage);

    fireEvent.click(screen.getByTestId("mobile-tab-ai"));
    expect(screen.getByTestId("mobile-ai-pane")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-tab-overlays"));
    expect(screen.getByTestId("mobile-overlays-pane")).toBeInTheDocument();
    fireEvent.click(screen.getByTestId("mobile-overlays-subtab-captions"));
    expect(screen.getByTestId("captions-panel")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-tab-more"));
    expect(screen.getByTestId("mobile-more-pane")).toBeInTheDocument();
    fireEvent.click(screen.getByTestId("mobile-more-subtab-versions"));
    fireEvent.click(screen.getByTestId("history-subtab-revisions"));
    expect(screen.getByText(/Initial rough cut/)).toBeInTheDocument();
  });

  it("swaps dock to contextual selection bar, opens inspector sheet, deletes, undoes, and saves", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });
    const updateEdlSpy = vi.spyOn(videosApi, "updateVideoEdl").mockResolvedValue({
      id: "rev-2",
      revisionNumber: 2,
      author: "User",
      estimatedDurationSeconds: 10,
      createdAt: "2026-01-01T00:00:00Z",
    });

    renderStudio();

    fireEvent.click(await screen.findByTestId("mobile-segment-seg_1"));
    expect(screen.getByTestId("mobile-selection-bar")).toBeInTheDocument();
    expect(screen.queryByTestId("mobile-bottom-dock")).not.toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-selection-inspector-btn"));
    expect(await screen.findByTestId("mobile-inspector-sheet")).toBeInTheDocument();
    expect(within(screen.getByTestId("mobile-inspector-sheet")).getByTestId("timeline-inspector")).toBeInTheDocument();

    fireEvent.click(screen.getByLabelText("Close Trim & Framing"));
    fireEvent.click(screen.getByTestId("mobile-selection-delete-btn"));
    expect(screen.queryByTestId("mobile-segment-seg_1")).not.toBeInTheDocument();
    expect(screen.getByTestId("mobile-save-btn")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-timeline-undo-btn"));
    expect(screen.getByTestId("mobile-segment-seg_1")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-timeline-redo-btn"));
    expect(screen.queryByTestId("mobile-segment-seg_1")).not.toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-save-btn"));
    await waitFor(() => {
      expect(updateEdlSpy).toHaveBeenCalledWith(
        "proj-mob-1",
        expect.objectContaining({
          segments: [expect.objectContaining({ id: "seg_2" })],
        }),
        "Manual timeline edit"
      );
    });
  });

  it("cuts a transcript range in one tap and switches between mobile and desktop studio modes", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });

    renderStudio();

    fireEvent.click(await screen.findByTestId("mobile-tab-transcript"));
    fireEvent.click(screen.getByTestId("transcript-cut-line-1-0"));
    expect(screen.getByTestId("mobile-save-btn")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("mobile-version-pill"));
    expect(await screen.findByTestId("mobile-version-sheet")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Close Versions"));

    fireEvent.click(screen.getByTestId("mobile-more-menu-btn"));
    expect(await screen.findByTestId("mobile-more-sheet")).toBeInTheDocument();
    fireEvent.click(screen.getByTestId("mobile-switch-desktop-btn"));

    expect(await screen.findByTestId("studio-left-rail")).toBeInTheDocument();
    expect(screen.queryByTestId("video-studio-mobile")).not.toBeInTheDocument();

    fireEvent.click(screen.getByTestId("studio-more-menu-btn"));
    fireEvent.click(await screen.findByTestId("studio-switch-mobile-item"));
    expect(await screen.findByTestId("video-studio-mobile")).toBeInTheDocument();
  });
});
