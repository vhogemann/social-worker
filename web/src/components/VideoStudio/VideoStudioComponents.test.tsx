import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { AgentQuestionCards } from "./AgentQuestionCards";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
import { TranscriptPanel } from "./TranscriptPanel";
import { VideoCapturePage } from "./VideoCapturePage";
import { VideoProjectsPage } from "./VideoProjectsPage";
import { WorkflowSourcesSelector } from "../WorkflowsPanel/WorkflowSourcesSelector";
import * as videosApi from "../../api/videos";

describe("Video Studio UI Components", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("submits selected chip options and free text from AgentQuestionCards", async () => {
    const onSubmit = vi.fn().mockResolvedValue(undefined);
    render(
      <AgentQuestionCards
        submitting={false}
        onSubmitBatch={onSubmit}
        batches={[
          {
            batchId: "batch-1",
            contextSummary: "Confirm retake style",
            isAnswered: false,
            createdAt: "2026-01-01T00:00:00Z",
            questions: [
              {
                id: "q1",
                prompt: "Which take should we keep?",
                multiSelect: false,
                allowFreeText: true,
                options: [
                  { id: "take1", label: "Take 1 (Calm)" },
                  { id: "take2", label: "Take 2 (Energetic)" },
                ],
              },
            ],
          },
        ]}
      />
    );

    fireEvent.click(screen.getByText("Take 2 (Energetic)"));
    fireEvent.change(screen.getByPlaceholderText(/optional note/i), {
      target: { value: "Keep pause after punchline" },
    });
    fireEvent.click(screen.getByTestId("submit-question-answers-btn"));

    await waitFor(() => {
      expect(onSubmit).toHaveBeenCalledWith("batch-1", [
        {
          questionId: "q1",
          selectedOptionIds: ["take2"],
          freeText: "Keep pause after punchline",
        },
      ]);
    });
  });

  it("renders listed video projects in VideoProjectsPage", async () => {
    vi.spyOn(videosApi, "listVideoProjects").mockResolvedValue([
      {
        id: "vid-1",
        userId: "user-1",
        title: "Product Keynote",
        aspectRatio: "Landscape16x9",
        framingMode: "Crop",
        targetDurationSeconds: 600,
        status: "ReadyForReview",
        renderProgressPercent: 0,
        currentEdlRevision: 1,
        tags: ["product"],
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
      },
    ]);

    render(
      <MemoryRouter>
        <VideoProjectsPage />
      </MemoryRouter>
    );

    expect(await screen.findByText("Product Keynote")).toBeInTheDocument();
    expect(screen.getByText("ReadyForReview")).toBeInTheDocument();
  });

  it("allows selecting Video Studio source and editing tag filter in WorkflowSourcesSelector", () => {
    const onKindChange = vi.fn();
    const onTagsChange = vi.fn();

    render(
      <WorkflowSourcesSelector
        sourceKind="VideoStudio"
        onSourceKindChange={onKindChange}
        availableFeeds={[]}
        selectedFeedIds={[]}
        onToggleFeed={vi.fn()}
        availableWorkflows={[]}
        selectedSourceWorkflowIds={[]}
        onToggleSourceWorkflow={vi.fn()}
        lookbackDays={7}
        onLookbackDaysChange={vi.fn()}
        videoStudioRequiredTags="ai"
        onVideoStudioRequiredTagsChange={onTagsChange}
        videoStudioAttachAssets={true}
        onVideoStudioAttachAssetsChange={vi.fn()}
      />
    );

    expect(screen.getByText(/Video Studio Rendered Episodes/i)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText(/Required Project Tags/i), {
      target: { value: "ai, launch" },
    });
    expect(onTagsChange).toHaveBeenCalledWith("ai, launch");

    fireEvent.click(screen.getByRole("button", { name: "Video Studio" }));
    expect(onKindChange).toHaveBeenCalledWith("VideoStudio");
  });

  it("renders overlays strictly inside the aspect-ratio-locked video canvas", () => {
    const baseEdl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      targetDurationSeconds: 180,
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 30 }],
      overlays: [
        {
          id: "ovl_pip",
          mediaAssetId: "asset-1",
          kind: "diagram",
          title: "Diesel flow",
          timelineStart: 0,
          timelineEnd: 10,
          layout: "pip_top_right",
          transition: "none",
          transitionDurationMs: 0,
        },
      ],
    };

    const assets: videosApi.VideoVisualAssetDto[] = [
      {
        id: "asset-1",
        kind: "Diagram",
        title: "Diesel flow",
        width: 1200,
        height: 675,
        signedUrl: "https://example.test/asset-1.png",
        createdAt: "2026-01-01T00:00:00Z",
      },
    ];

    const { rerender, container } = render(
      <EdlPreviewPlayer
        signedProxyUrl="https://example.test/proxy.mp4"
        edl={baseEdl}
        visualAssets={assets}
        targetDurationSeconds={180}
      />
    );

    const stage = screen.getByTestId("preview-stage");
    const canvas = screen.getByTestId("preview-video-canvas");
    expect(stage).toContainElement(canvas);
    expect(canvas).toHaveAttribute("data-aspect-ratio", "9:16");
    expect(getComputedStyle(canvas).overflow).toBe("hidden");

    const overlayImg = screen.getByTestId("preview-overlay-ovl_pip");
    expect(canvas).toContainElement(overlayImg);
    expect(overlayImg).toHaveStyle({
      top: "3%",
      right: "4%",
      maxWidth: "46%",
      maxHeight: "30%",
      width: "auto",
      height: "auto",
    });

    const videoEl = container.querySelector("video");
    expect(videoEl).not.toBeNull();
    expect(videoEl).toHaveClass("object-cover");

    rerender(
      <EdlPreviewPlayer
        signedProxyUrl="https://example.test/proxy.mp4"
        edl={{ ...baseEdl, framingMode: "blur_pad" }}
        visualAssets={assets}
        targetDurationSeconds={180}
      />
    );
    expect(container.querySelector("video")).toHaveClass("object-contain");
  });

  it("renders cuts and overlays on EdlTimeline and allows selecting, editing, removing, and seeking", async () => {
    const onSeekTimeline = vi.fn();
    const onChangeEdl = vi.fn();
    const onSaveEdl = vi.fn().mockResolvedValue(undefined);
    const onDiscardEdl = vi.fn();

    const sampleEdl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      targetDurationSeconds: 60,
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [
        { id: "seg_01", sourceStart: 0, sourceEnd: 10, label: "Hook" },
        { id: "seg_02", sourceStart: 15, sourceEnd: 30, label: "Main Point" },
      ],
      overlays: [
        {
          id: "ov_01",
          mediaAssetId: "asset-1",
          title: "Metrics Card",
          timelineStart: 3,
          timelineEnd: 9,
          layout: "fullscreen",
          transition: "fade",
          transitionDurationMs: 300,
        },
      ],
    };

    const assets: videosApi.VideoVisualAssetDto[] = [
      {
        id: "asset-1",
        kind: "TemplateCard",
        title: "Metrics Card",
        width: 1080,
        height: 1080,
        signedUrl: "https://example.test/asset-1.png",
        createdAt: "2026-01-01T00:00:00Z",
      },
    ];

    render(
      <EdlTimeline
        edl={sampleEdl}
        visualAssets={assets}
        waveformPeaks={[0.2, 0.5, 0.8, 0.4, 0.7, 0.3]}
        sourceDurationSeconds={30}
        currentTime={4}
        dirty={true}
        saving={false}
        onSeekTimeline={onSeekTimeline}
        onChangeEdl={onChangeEdl}
        onSaveEdl={onSaveEdl}
        onDiscardEdl={onDiscardEdl}
      />
    );

    expect(screen.getByTestId("timeline-segment-seg_01")).toBeInTheDocument();
    expect(screen.getByTestId("timeline-segment-seg_02")).toBeInTheDocument();
    expect(screen.getByTestId("timeline-overlay-ov_01")).toBeInTheDocument();
    expect(screen.getByTestId("timeline-playhead")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("timeline-overlay-ov_01"));
    expect(onSeekTimeline).toHaveBeenCalledWith(3);
    expect(screen.getByTestId("timeline-inspector")).toHaveTextContent("Overlay: Metrics Card");

    fireEvent.change(screen.getByTestId("timeline-overlay-layout-select"), {
      target: { value: "split_top" },
    });
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        overlays: [expect.objectContaining({ id: "ov_01", layout: "split_top" })],
      })
    );

    fireEvent.click(screen.getByTestId("timeline-remove-overlay-btn"));
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        overlays: [],
      })
    );

    fireEvent.click(screen.getByTestId("timeline-segment-seg_02"));
    expect(onSeekTimeline).toHaveBeenCalledWith(10);
    expect(screen.getByTestId("timeline-inspector")).toHaveTextContent("Cut: Main Point");

    fireEvent.click(screen.getByTestId("timeline-remove-segment-btn"));
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        segments: [expect.objectContaining({ id: "seg_01" })],
      })
    );

    fireEvent.click(screen.getByTestId("timeline-ruler"));
    expect(onSeekTimeline).toHaveBeenCalled();

    fireEvent.click(screen.getByTestId("timeline-discard-btn"));
    expect(onDiscardEdl).toHaveBeenCalled();

    fireEvent.click(screen.getByTestId("timeline-save-btn"));
    await waitFor(() => {
      expect(onSaveEdl).toHaveBeenCalled();
    });
  });

  it("renders TranscriptPanel lines with Cut and Earlier Retake badges and seeks on click", () => {
    const onSeekSource = vi.fn();
    const edl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "16:9",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 5 }],
      overlays: [],
    };

    render(
      <TranscriptPanel
        edl={edl}
        retakeClusters={[{ start: 6, end: 9, keptSegmentId: 1, droppedSegmentIds: [2], similarity: 0.9 }]}
        currentSourceTime={2}
        onSeekSource={onSeekSource}
        transcript={{
          transcript: "Keep this take. Dropped retake. Cut aside.",
          segments: [
            { id: 1, start: 0, end: 4, text: "Keep this take.", words: [] },
            { id: 2, start: 6, end: 9, text: "Dropped retake.", words: [] },
            { id: 3, start: 12, end: 15, text: "Cut aside.", words: [] },
          ],
        }}
      />
    );

    expect(screen.getByText("Earlier Retake")).toBeInTheDocument();
    expect(screen.getByText("Cut")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("transcript-line-3"));
    expect(onSeekSource).toHaveBeenCalledWith(12);
  });

  it("defaults VideoCapturePage aspectRatio to Auto and allows explicit 9:16 selection", async () => {
    const createSpy = vi.spyOn(videosApi, "createVideoProject").mockResolvedValue({
      id: "vid-auto",
      userId: "user-1",
      title: "Auto Aspect Video",
      aspectRatio: "Auto",
      framingMode: "Crop",
      targetDurationSeconds: 600,
      status: "Uploading",
      renderProgressPercent: 0,
      currentEdlRevision: 0,
      tags: [],
      createdAt: "2026-01-01T00:00:00Z",
      updatedAt: "2026-01-01T00:00:00Z",
    });

    render(
      <MemoryRouter>
        <VideoCapturePage />
      </MemoryRouter>
    );

    expect(screen.getByTestId("aspect-auto-btn")).toHaveAttribute("aria-pressed", "true");
    fireEvent.change(screen.getByTestId("video-title-input"), { target: { value: "My Clip" } });
    fireEvent.click(screen.getByTestId("create-video-submit-btn"));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          title: "My Clip",
          aspectRatio: "Auto",
        })
      );
    });

    fireEvent.click(screen.getByTestId("aspect-9x16-btn"));
    expect(screen.getByTestId("aspect-9x16-btn")).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(screen.getByTestId("create-video-submit-btn"));

    await waitFor(() => {
      expect(createSpy).toHaveBeenLastCalledWith(
        expect.objectContaining({
          aspectRatio: "Portrait9x16",
        })
      );
    });
  });

  it("renders multi-clip badges in EdlTimeline, reorders cuts, and warns on overlay displacement", () => {
    const onChangeEdl = vi.fn();
    const multiEdl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "16:9",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [
        { id: "seg_01", clipId: "clip-1", sourceStart: 0, sourceEnd: 5, label: "Clip1 Intro" },
        { id: "seg_02", clipId: "clip-2", sourceStart: 0, sourceEnd: 4, label: "Clip2 Hook" },
      ],
      overlays: [
        {
          id: "ov_01",
          timelineStart: 2,
          timelineEnd: 7,
          layout: "fullscreen",
          transition: "fade",
          transitionDurationMs: 300,
        },
      ],
    };

    const clips: videosApi.VideoSourceClipDto[] = [
      {
        id: "clip-1",
        clipIndex: 1,
        title: "Main",
        status: "Ready",
        durationSeconds: 10,
        silenceIntervals: [],
        waveformPeaks: [0.3, 0.8],
        retakeClusters: [],
        createdAt: "2026-01-01T00:00:00Z",
      },
      {
        id: "clip-2",
        clipIndex: 2,
        title: "Bonus",
        status: "Ready",
        durationSeconds: 8,
        silenceIntervals: [],
        waveformPeaks: [0.5, 0.9],
        retakeClusters: [],
        createdAt: "2026-01-01T00:01:00Z",
      },
    ];

    render(
      <EdlTimeline
        edl={multiEdl}
        sourceClips={clips}
        visualAssets={[]}
        waveformPeaks={[]}
        sourceDurationSeconds={18}
        currentTime={0}
        dirty={false}
        saving={false}
        onSeekTimeline={vi.fn()}
        onChangeEdl={onChangeEdl}
        onSaveEdl={vi.fn().mockResolvedValue(undefined)}
        onDiscardEdl={vi.fn()}
      />
    );

    expect(screen.getByText(/\[C1\] Clip1 Intro/)).toBeInTheDocument();
    expect(screen.getByText(/\[C2\] Clip2 Hook/)).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("timeline-segment-seg_02"));
    fireEvent.click(screen.getByTestId("timeline-move-segment-left-btn"));

    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        segments: [
          expect.objectContaining({ id: "seg_02" }),
          expect.objectContaining({ id: "seg_01" }),
        ],
      })
    );
    expect(screen.getByTestId("timeline-reorder-overlay-warning")).toBeInTheDocument();
  });

  it("renders clip-grouped transcripts in TranscriptPanel and seeks with clipId", () => {
    const onSeekSource = vi.fn();
    const clips: videosApi.VideoSourceClipDto[] = [
      {
        id: "clip-1",
        clipIndex: 1,
        title: "Opening",
        status: "Ready",
        durationSeconds: 10,
        silenceIntervals: [],
        waveformPeaks: [],
        retakeClusters: [],
        transcript: {
          transcript: "Hello first.",
          segments: [{ id: 1, start: 0.5, end: 3.0, text: "Hello first.", words: [] }],
        },
        createdAt: "2026-01-01T00:00:00Z",
      },
      {
        id: "clip-2",
        clipIndex: 2,
        title: "Follow-up",
        status: "Ready",
        durationSeconds: 8,
        silenceIntervals: [],
        waveformPeaks: [],
        retakeClusters: [],
        transcript: {
          transcript: "Second clip point.",
          segments: [{ id: 1, start: 1.2, end: 4.5, text: "Second clip point.", words: [] }],
        },
        createdAt: "2026-01-01T00:01:00Z",
      },
    ];

    render(
      <TranscriptPanel
        sourceClips={clips}
        retakeClusters={[]}
        currentClipId="clip-2"
        currentSourceTime={2.0}
        onSeekSource={onSeekSource}
      />
    );

    expect(screen.getByText("Clip 1")).toBeInTheDocument();
    expect(screen.getByText("Clip 2")).toBeInTheDocument();
    fireEvent.click(screen.getByTestId("transcript-line-2-1"));
    expect(onSeekSource).toHaveBeenCalledWith(1.2, "clip-2");
  });

  it("queues multiple chosen clips and allows removing one in VideoCapturePage", () => {
    render(
      <MemoryRouter>
        <VideoCapturePage />
      </MemoryRouter>
    );

    const file1 = new File(["aaa"], "part1.mp4", { type: "video/mp4" });
    const file2 = new File(["bbb"], "part2.mov", { type: "video/quicktime" });
    const input = screen.getByTestId("video-file-input");

    fireEvent.change(input, { target: { files: [file1, file2] } });

    expect(screen.getByText("Clip 1: part1.mp4")).toBeInTheDocument();
    expect(screen.getByText("Clip 2: part2.mov")).toBeInTheDocument();

    fireEvent.click(screen.getByLabelText("Remove part1.mp4"));
    expect(screen.queryByText("Clip 1: part1.mp4")).not.toBeInTheDocument();
    expect(screen.getByText("Clip 1: part2.mov")).toBeInTheDocument();
  });
});
