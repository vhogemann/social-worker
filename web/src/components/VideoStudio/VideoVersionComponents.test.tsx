import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { CreateVersionDialog } from "./CreateVersionDialog";
import { VersionsPanel } from "./VersionsPanel";
import { VideoStudioPage } from "./VideoStudioPage";
import * as videosApi from "../../api/videos";
import type { VideoEdl, VideoProjectDetailDto, VideoVersionSummaryDto } from "../../api/videos";

const baseEdl: VideoEdl = {
  schemaVersion: 1,
  aspectRatio: "16:9",
  framingMode: "crop",
  targetDurationSeconds: 180,
  audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
  jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
  segments: [
    { id: "seg_1", clipId: "clip-1", sourceStart: 0, sourceEnd: 30, label: "Hook & Opening" },
    { id: "seg_2", clipId: "clip-1", sourceStart: 35, sourceEnd: 95, label: "Deep Dive" },
  ],
  overlays: [],
  textOverlays: [],
  captions: {
    enabled: false,
    style: "clean_bar",
    position: "bottom",
    fontScale: 1.0,
    uppercase: false,
    primaryColor: "#FFFFFF",
    highlightColor: "#FACC15",
    maxWordsPerCue: 8,
    cueOverrides: [],
  },
};

const primaryVersion: VideoVersionSummaryDto = {
  id: "proj-1",
  projectId: "proj-1",
  sourceVersionId: null,
  sourceEdlRevision: null,
  parentUpdatedSinceFork: false,
  isPrimary: true,
  versionIndex: 1,
  title: "Main Edit",
  kind: "Main",
  goalPrompt: "Full walkthrough",
  aspectRatio: "Landscape16x9",
  framingMode: "Crop",
  targetDurationSeconds: 180,
  status: "Rendered",
  statusMessage: "Ready",
  currentEdlRevision: 3,
  renderedEdlRevision: 3,
  needsReRender: false,
  estimatedDurationSeconds: 90,
  outputDurationSeconds: 90,
  renderProgressPercent: 100,
  signedOutputUrl: "http://example.com/main.mp4",
  signedSubtitlesUrl: "http://example.com/main.srt",
  tags: ["demo"],
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

const shortVersion: VideoVersionSummaryDto = {
  id: "ver-2",
  projectId: "proj-1",
  sourceVersionId: "proj-1",
  sourceEdlRevision: 2,
  parentUpdatedSinceFork: true,
  isPrimary: false,
  versionIndex: 2,
  title: "Vertical Hook",
  kind: "Short",
  goalPrompt: "30s vertical hook",
  aspectRatio: "Portrait9x16",
  framingMode: "Crop",
  targetDurationSeconds: 30,
  status: "Rendered",
  statusMessage: "Ready",
  currentEdlRevision: 2,
  renderedEdlRevision: 1,
  needsReRender: true,
  estimatedDurationSeconds: 30,
  outputDurationSeconds: 29,
  renderProgressPercent: 100,
  signedOutputUrl: "http://example.com/short.mp4",
  signedSubtitlesUrl: "http://example.com/short.srt",
  tags: ["demo", "shorts"],
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
};

function makeProjectDetail(activeVer: VideoVersionSummaryDto, edl: VideoEdl): VideoProjectDetailDto {
  return {
    project: {
      id: "proj-1",
      userId: "user-1",
      title: "Q4 Keynote",
      goalPrompt: activeVer.goalPrompt,
      aspectRatio: activeVer.aspectRatio,
      framingMode: activeVer.framingMode,
      targetDurationSeconds: activeVer.targetDurationSeconds,
      language: "en",
      tags: activeVer.tags,
      status: activeVer.status === "Rendered" ? "Rendered" : "ReadyForReview",
      statusMessage: activeVer.statusMessage,
      sourceDurationSeconds: 120,
      sourceWidth: 1920,
      sourceHeight: 1080,
      sourceFps: 30,
      currentEdlRevision: activeVer.currentEdlRevision,
      renderProgressPercent: activeVer.renderProgressPercent,
      createdAt: "2026-01-01T00:00:00Z",
      updatedAt: "2026-01-01T00:00:00Z",
    },
    currentEdl: edl,
    silenceIntervals: [],
    waveformPeaks: [],
    retakeClusters: [],
    signedProxyUrl: "http://example.com/proxy.mp4",
    signedOutputUrl: activeVer.signedOutputUrl,
    signedSubtitlesUrl: activeVer.signedSubtitlesUrl,
    activeVersionId: activeVer.id,
    versions: [primaryVersion, shortVersion],
    transcript: null,
    revisions: [],
    visualAssets: [],
    sourceClips: [
      {
        id: "clip-1",
        clipIndex: 1,
        title: "Keynote Camera A",
        status: "Ready",
        durationSeconds: 120,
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

describe("Multi-Version Video Studio Components", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("submits time-range slice from CreateVersionDialog", async () => {
    const onCreate = vi.fn().mockResolvedValue(undefined);

    render(
      <CreateVersionDialog
        open={true}
        versions={[primaryVersion]}
        defaultSourceVersion={primaryVersion}
        sourceEdl={baseEdl}
        playheadSeconds={15}
        onClose={vi.fn()}
        onCreate={onCreate}
      />
    );

    fireEvent.change(screen.getByTestId("create-version-title-input"), {
      target: { value: "Hook Slice" },
    });
    fireEvent.click(screen.getByTestId("create-version-mode-range"));
    fireEvent.change(screen.getByTestId("create-version-range-start"), {
      target: { value: "10" },
    });
    fireEvent.change(screen.getByTestId("create-version-range-end"), {
      target: { value: "42" },
    });

    fireEvent.click(screen.getByTestId("create-version-submit-btn"));

    await waitFor(() => {
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          title: "Hook Slice",
          kind: "Short",
          sourceVersionId: "proj-1",
          aspectRatio: "Portrait9x16",
          sourceTimelineStart: 10,
          sourceTimelineEnd: 42,
          enableWordHighlightCaptions: true,
        })
      );
    });
  });

  it("submits selected segment IDs from CreateVersionDialog", async () => {
    const onCreate = vi.fn().mockResolvedValue(undefined);

    render(
      <CreateVersionDialog
        open={true}
        versions={[primaryVersion]}
        defaultSourceVersion={primaryVersion}
        sourceEdl={baseEdl}
        playheadSeconds={0}
        onClose={vi.fn()}
        onCreate={onCreate}
      />
    );

    fireEvent.click(screen.getByTestId("create-version-mode-segments"));
    fireEvent.click(screen.getByText(/Hook & Opening/));
    fireEvent.click(screen.getByTestId("create-version-submit-btn"));

    await waitFor(() => {
      expect(onCreate).toHaveBeenCalledWith(
        expect.objectContaining({
          segmentIds: ["seg_2"],
        })
      );
    });
  });

  it("renders stale/parent-updated badges and actions in VersionsPanel while protecting Primary", () => {
    const onSelectVersion = vi.fn();
    const onBatchRender = vi.fn();
    const onDeleteVersion = vi.fn();

    render(
      <VersionsPanel
        projectTitle="Q4 Keynote"
        versions={[primaryVersion, shortVersion]}
        activeVersionId="proj-1"
        onSelectVersion={onSelectVersion}
        onRenderVersion={vi.fn()}
        onBatchRender={onBatchRender}
        onCreateVersion={vi.fn()}
        onGenerateShortsWithAi={vi.fn()}
        onDeleteVersion={onDeleteVersion}
      />
    );

    expect(screen.getByTestId("version-stale-badge-ver-2")).toHaveTextContent("Needs re-render");
    expect(screen.getByTestId("version-parent-updated-badge-ver-2")).toHaveTextContent("Parent updated");
    expect(screen.queryByTestId("version-delete-btn-proj-1")).not.toBeInTheDocument();
    expect(screen.getByTestId("version-delete-btn-ver-2")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("version-edit-btn-ver-2"));
    expect(onSelectVersion).toHaveBeenCalledWith("ver-2");

    fireEvent.click(screen.getByTestId("versions-panel-render-all-btn"));
    expect(onBatchRender).toHaveBeenCalledTimes(1);

    fireEvent.click(screen.getByTestId("version-delete-btn-ver-2"));
    expect(onDeleteVersion).toHaveBeenCalledWith("ver-2");
  });

  it("switches active version, loads per-version chat, triggers AI shorts prompt and batch render in VideoStudioPage", async () => {
    const shortEdl: VideoEdl = { ...baseEdl, aspectRatio: "9:16", segments: [baseEdl.segments[0]] };
    const getDetailSpy = vi.spyOn(videosApi, "getVideoProject").mockImplementation(async (_id, versionId) => {
      if (versionId === "ver-2") {
        return makeProjectDetail(shortVersion, shortEdl);
      }
      return makeProjectDetail(primaryVersion, baseEdl);
    });

    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({
      messages: [{ id: "m-main", role: "assistant", content: "Main Edit ready", createdAt: "2026-01-01T00:00:00Z" }],
      questionBatches: [],
    });
    const getVersionChatSpy = vi.spyOn(videosApi, "getVersionChatHistory").mockResolvedValue({
      messages: [{ id: "m-short", role: "assistant", content: "Vertical Hook chat thread", createdAt: "2026-01-01T00:00:00Z" }],
      questionBatches: [],
    });
    const streamChatSpy = vi.spyOn(videosApi, "streamVersionChat").mockResolvedValue(undefined);
    const batchRenderSpy = vi.spyOn(videosApi, "triggerBatchVideoRender").mockResolvedValue({
      queued: [{ taskId: "task-1", versionId: "ver-2", version: shortVersion }],
      skippedVersionIds: ["proj-1"],
    });

    render(
      <MemoryRouter initialEntries={["/studio/proj-1"]}>
        <Routes>
          <Route path="/studio/:id" element={<VideoStudioPage />} />
        </Routes>
      </MemoryRouter>
    );

    expect(await screen.findByTestId("version-switcher-bar")).toBeInTheDocument();
    expect(await screen.findByText("Main Edit ready")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("version-chip-ver-2"));

    await waitFor(() => {
      expect(getDetailSpy).toHaveBeenCalledWith("proj-1", "ver-2");
      expect(getVersionChatSpy).toHaveBeenCalledWith("proj-1", "ver-2");
    });
    expect(await screen.findByText("Vertical Hook chat thread")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("render-all-versions-btn"));
    await waitFor(() => {
      expect(batchRenderSpy).toHaveBeenCalledWith("proj-1", { includeUpToDate: false });
    });

    fireEvent.click(screen.getByTestId("generate-shorts-ai-btn"));
    await waitFor(() => {
      expect(streamChatSpy).toHaveBeenCalled();
    });
  });
});
