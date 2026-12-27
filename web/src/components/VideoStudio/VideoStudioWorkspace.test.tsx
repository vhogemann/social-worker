import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import * as videosApi from "../../api/videos";
import { ColorModeProvider } from "../../theme/ColorModeContext";
import { VISUAL_ASSET_DRAG_MIME } from "./EdlTimeline";
import { VideoStudioPage } from "./VideoStudioPage";

function makeDetail(): videosApi.VideoProjectDetailDto {
  return {
    project: {
      id: "proj-ws-1",
      userId: "user-1",
      title: "Studio Workspace Episode",
      description: "Episode description",
      aspectRatio: "Landscape16x9",
      framingMode: "Crop",
      targetDurationSeconds: 120,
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
      aspectRatio: "16:9",
      framingMode: "crop",
      targetDurationSeconds: 120,
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.05 },
      segments: [
        { id: "seg_1", clipId: "clip-1", sourceStart: 0, sourceEnd: 10, label: "Intro" },
        { id: "seg_2", clipId: "clip-1", sourceStart: 12, sourceEnd: 22, label: "Demo" },
      ],
      overlays: [],
      textOverlays: [],
    },
    silenceIntervals: [],
    waveformPeaks: [],
    retakeClusters: [],
    signedProxyUrl: "https://example.test/proxy.mp4",
    signedOutputUrl: "https://example.test/output.mp4",
    signedSubtitlesUrl: "https://example.test/subtitles.srt",
    transcript: {
      transcript: "Welcome to the studio.",
      segments: [{ id: 0, start: 0, end: 4, text: "Welcome to the studio.", words: [] }],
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
    visualAssets: [
      {
        id: "asset-motion-1",
        kind: "MotionGraphic",
        title: "Lower Third Intro",
        signedUrl: "https://example.test/lt.webm",
        posterSignedUrl: "https://example.test/lt-poster.png",
        mimeType: "video/webm",
        durationSeconds: 4.0,
        width: 1920,
        height: 1080,
        createdAt: "2026-01-01T00:00:00Z",
      },
    ],
    sourceClips: [
      {
        id: "clip-1",
        clipIndex: 1,
        title: "Main Camera",
        status: "Ready",
        durationSeconds: 30,
        width: 1920,
        height: 1080,
        silenceIntervals: [],
        waveformPeaks: [],
        retakeClusters: [],
        createdAt: "2026-01-01T00:00:00Z",
      },
    ],
  };
}

describe("VideoStudioPage NLE Workspace", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    window.localStorage.clear();
  });

  it("auto-switches right pane to Inspector on selection and returns to AI Producer on Escape", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });

    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos/proj-ws-1"]}>
          <Routes>
            <Route path="/videos/:id" element={<VideoStudioPage />} />
          </Routes>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(await screen.findByTestId("studio-ai-chat-pane")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("timeline-segment-seg_1"));
    expect(await screen.findByTestId("timeline-inspector")).toBeInTheDocument();
    expect(screen.queryByTestId("studio-ai-chat-pane")).not.toBeInTheDocument();

    fireEvent.keyDown(window, { key: "Escape" });
    expect(await screen.findByTestId("studio-ai-chat-pane")).toBeInTheDocument();
  });

  it("supports left rail drawer toggling, top bar menus, hover-to-play video cards, and drag-drop onto timeline", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });

    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos/proj-ws-1"]}>
          <Routes>
            <Route path="/videos/:id" element={<VideoStudioPage />} />
          </Routes>
        </MemoryRouter>
      </ColorModeProvider>
    );

    fireEvent.click(await screen.findByTestId("studio-rail-visuals"));
    expect(await screen.findByTestId("studio-drawer-visuals")).toBeInTheDocument();

    const card = screen.getByTestId("visual-asset-card-asset-motion-1");
    expect(screen.queryByTestId("visual-asset-video-asset-motion-1")).not.toBeInTheDocument();
    fireEvent.mouseEnter(card);
    expect(screen.getByTestId("visual-asset-video-asset-motion-1")).toBeInTheDocument();
    fireEvent.mouseLeave(card);

    const overlayTrack = screen.getByTestId("timeline-overlays-track");
    const transferData: Record<string, string> = {
      [VISUAL_ASSET_DRAG_MIME]: "asset-motion-1",
    };
    const dataTransfer = {
      types: [VISUAL_ASSET_DRAG_MIME],
      getData: (type: string) => transferData[type] ?? "",
      setData: (type: string, val: string) => {
        transferData[type] = val;
      },
      dropEffect: "copy",
      effectAllowed: "copy",
    };
    fireEvent.drop(overlayTrack, { clientX: 120, dataTransfer });

    const inspector = await screen.findByTestId("timeline-inspector");
    expect(within(inspector).getByText(/Lower Third Intro/)).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("studio-rail-visuals"));
    expect(screen.queryByTestId("studio-drawer-visuals")).not.toBeInTheDocument();

    fireEvent.click(screen.getByTestId("studio-add-menu-btn"));
    expect(await screen.findByTestId("top-add-motion-graphic-item")).toBeInTheDocument();
    fireEvent.keyDown(screen.getByTestId("top-add-motion-graphic-item"), { key: "Escape" });

    fireEvent.click(screen.getByTestId("studio-export-menu-btn"));
    expect(await screen.findByTestId("header-download-mp4-btn")).toBeInTheDocument();
    fireEvent.keyDown(screen.getByTestId("header-download-mp4-btn"), { key: "Escape" });

    fireEvent.click(screen.getByTestId("studio-more-menu-btn"));
    expect(await screen.findByTestId("open-project-settings-btn")).toBeInTheDocument();
    expect(screen.getByTestId("studio-theme-toggle-item")).toBeInTheDocument();
  });

  it("supports keyboard Undo, Redo, Split, Delete, Save shortcuts and ignores them while typing", async () => {
    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(makeDetail());
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({ messages: [], questionBatches: [] });
    const updateEdlSpy = vi.spyOn(videosApi, "updateVideoEdl").mockResolvedValue({
      id: "rev-2",
      revisionNumber: 2,
      author: "User",
      estimatedDurationSeconds: 20,
      createdAt: "2026-01-01T00:00:00Z",
    });

    render(
      <ColorModeProvider>
        <MemoryRouter initialEntries={["/videos/proj-ws-1"]}>
          <Routes>
            <Route path="/videos/:id" element={<VideoStudioPage />} />
          </Routes>
        </MemoryRouter>
      </ColorModeProvider>
    );

    expect(await screen.findByTestId("timeline-segment-seg_1")).toBeInTheDocument();

    const chatInput = screen.getByTestId("video-chat-input");
    fireEvent.click(screen.getByTestId("timeline-segment-seg_1"));
    fireEvent.keyDown(chatInput, { key: "Delete" });
    expect(screen.getByTestId("timeline-segment-seg_1")).toBeInTheDocument();

    fireEvent.keyDown(window, { key: "Delete" });
    expect(screen.queryByTestId("timeline-segment-seg_1")).not.toBeInTheDocument();
    expect(screen.getByTestId("studio-unsaved-chip")).toBeInTheDocument();

    fireEvent.keyDown(window, { key: "z", ctrlKey: true });
    expect(screen.getByTestId("timeline-segment-seg_1")).toBeInTheDocument();

    fireEvent.keyDown(window, { key: "z", ctrlKey: true, shiftKey: true });
    expect(screen.queryByTestId("timeline-segment-seg_1")).not.toBeInTheDocument();

    fireEvent.keyDown(window, { key: "s", ctrlKey: true });
    await waitFor(() => {
      expect(updateEdlSpy).toHaveBeenCalledWith(
        "proj-ws-1",
        expect.objectContaining({
          segments: [expect.objectContaining({ id: "seg_2" })],
        }),
        "Manual timeline edit"
      );
    });
  });
});
