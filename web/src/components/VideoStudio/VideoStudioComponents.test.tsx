import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { AgentQuestionCards } from "./AgentQuestionCards";
import { AddLinkCardDialog } from "./AddLinkCardDialog";
import { CaptionsPanel } from "./CaptionsPanel";
import { EdlPreviewPlayer } from "./EdlPreviewPlayer";
import { EdlTimeline } from "./EdlTimeline";
import { ProjectSettingsDialog } from "./ProjectSettingsDialog";
import { TranscriptPanel } from "./TranscriptPanel";
import { VideoCapturePage } from "./VideoCapturePage";
import { VideoProjectsPage } from "./VideoProjectsPage";
import { VideoStudioPage } from "./VideoStudioPage";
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
    fireEvent.change(screen.getByTestId("video-description-input"), { target: { value: "Custom overview" } });
    fireEvent.click(screen.getByTestId("create-video-submit-btn"));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith(
        expect.objectContaining({
          title: "",
          description: "Custom overview",
          aspectRatio: "Auto",
        })
      );
    });

    fireEvent.change(screen.getByTestId("video-title-input"), { target: { value: "My Clip" } });
    fireEvent.click(screen.getByTestId("aspect-9x16-btn"));
    expect(screen.getByTestId("aspect-9x16-btn")).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(screen.getByTestId("create-video-submit-btn"));

    await waitFor(() => {
      expect(createSpy).toHaveBeenLastCalledWith(
        expect.objectContaining({
          title: "My Clip",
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
    expect((screen.getByTestId("video-title-input") as HTMLInputElement).value).toBe("");

    fireEvent.click(screen.getByLabelText("Remove part1.mp4"));
    expect(screen.queryByText("Clip 1: part1.mp4")).not.toBeInTheDocument();
    expect(screen.getByText("Clip 1: part2.mov")).toBeInTheDocument();
  });

  it("renders burned-in caption preview and text overlay in EdlPreviewPlayer", () => {
    const edl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 5 }],
      overlays: [],
      textOverlays: [
        {
          id: "txt_01",
          text: "Linux Boot Test",
          subtitle: "MacBook Air",
          timelineStart: 0,
          timelineEnd: 3,
          preset: "callout",
          position: "top",
          fontScale: 1,
          color: "#FFFFFF",
          backgroundColor: "#09090B",
          backgroundOpacity: 0.8,
          transition: "none",
          transitionDurationMs: 0,
        },
      ],
      captions: {
        enabled: true,
        style: "word_highlight",
        position: "bottom",
        maxWordsPerCue: 4,
        fontScale: 1,
        uppercase: false,
        primaryColor: "#FFFFFF",
        highlightColor: "#FACC15",
        cueOverrides: [],
      },
    };

    render(
      <EdlPreviewPlayer
        signedProxyUrl="https://example.test/proxy.mp4"
        edl={edl}
        visualAssets={[]}
        targetDurationSeconds={60}
        transcript={{
          transcript: "Booting fast now.",
          segments: [
            {
              id: 0,
              start: 0,
              end: 2,
              text: "Booting fast now.",
              words: [
                { word: "Booting", start: 0, end: 0.6, probability: 0.99 },
                { word: "fast", start: 0.7, end: 1.2, probability: 0.99 },
                { word: "now.", start: 1.3, end: 1.9, probability: 0.99 },
              ],
            },
          ],
        }}
      />
    );

    expect(screen.getByTestId("preview-text-overlay-txt_01")).toHaveTextContent("Linux Boot Test");
    expect(screen.getByTestId("preview-caption")).toHaveTextContent("Bootingfastnow.");
  });

  it("allows adding, editing, and removing a text overlay in EdlTimeline", () => {
    const onChangeEdl = vi.fn();
    const baseEdl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "16:9",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10, label: "Main" }],
      overlays: [],
      textOverlays: [],
    };

    const { rerender } = render(
      <EdlTimeline
        edl={baseEdl}
        visualAssets={[]}
        waveformPeaks={[]}
        sourceDurationSeconds={10}
        currentTime={2}
        dirty={false}
        saving={false}
        onSeekTimeline={vi.fn()}
        onChangeEdl={onChangeEdl}
        onSaveEdl={vi.fn().mockResolvedValue(undefined)}
        onDiscardEdl={vi.fn()}
      />
    );

    fireEvent.click(screen.getByTestId("timeline-add-text-btn"));
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        textOverlays: [expect.objectContaining({ id: "txt_01", text: "Key Takeaway" })],
      })
    );

    const withTextEdl = onChangeEdl.mock.calls[0][0] as videosApi.VideoEdl;
    rerender(
      <EdlTimeline
        edl={withTextEdl}
        visualAssets={[]}
        waveformPeaks={[]}
        sourceDurationSeconds={10}
        currentTime={2}
        dirty={true}
        saving={false}
        onSeekTimeline={vi.fn()}
        onChangeEdl={onChangeEdl}
        onSaveEdl={vi.fn().mockResolvedValue(undefined)}
        onDiscardEdl={vi.fn()}
      />
    );

    fireEvent.click(screen.getByTestId("timeline-text-txt_01"));
    fireEvent.change(screen.getByTestId("timeline-text-content-input"), {
      target: { value: "Step 1: Boot USB" },
    });
    expect(onChangeEdl).toHaveBeenLastCalledWith(
      expect.objectContaining({
        textOverlays: [expect.objectContaining({ id: "txt_01", text: "Step 1: Boot USB" })],
      })
    );

    fireEvent.click(screen.getByTestId("timeline-remove-text-btn"));
    expect(onChangeEdl).toHaveBeenLastCalledWith(
      expect.objectContaining({ textOverlays: [] })
    );
  });

  it("toggles burn-in captions, switches style, and edits cue overrides in CaptionsPanel", () => {
    const onChangeEdl = vi.fn();
    const edl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "9:16",
      framingMode: "crop",
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
      jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.04 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 5 }],
      overlays: [],
      captions: {
        enabled: false,
        style: "word_highlight",
        position: "bottom",
        maxWordsPerCue: 4,
        fontScale: 1,
        uppercase: false,
        primaryColor: "#FFFFFF",
        highlightColor: "#FACC15",
        cueOverrides: [],
      },
    };

    render(
      <CaptionsPanel
        edl={edl}
        signedSubtitlesUrl="https://example.test/subtitles.srt"
        transcript={{
          transcript: "Hello world.",
          segments: [{ id: 0, start: 0.2, end: 2.0, text: "Hello world.", words: [] }],
        }}
        onChangeEdl={onChangeEdl}
        onSeekTimeline={vi.fn()}
      />
    );

    expect(screen.getByTestId("download-srt-btn")).toHaveAttribute(
      "href",
      "https://example.test/subtitles.srt"
    );

    fireEvent.click(screen.getByTestId("captions-enabled-switch"));
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        captions: expect.objectContaining({ enabled: true }),
      })
    );

    fireEvent.click(screen.getByTestId("caption-style-bold_outline"));
    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        captions: expect.objectContaining({ style: "bold_outline" }),
      })
    );

    fireEvent.change(screen.getByTestId("caption-cue-input-0"), {
      target: { value: "Hello corrected world!" },
    });
    expect(onChangeEdl).toHaveBeenLastCalledWith(
      expect.objectContaining({
        captions: expect.objectContaining({
          cueOverrides: [{ index: 0, text: "Hello corrected world!", hidden: false }],
        }),
      })
    );
  });

  it("fetches link metadata, handles scrape warnings, and creates a Link Card asset in AddLinkCardDialog", async () => {
    vi.spyOn(videosApi, "fetchLinkMetadataPreview").mockResolvedValue({
      url: "https://news.example.com/linux-boot",
      domain: "news.example.com",
      siteName: "Tech Daily",
      title: null,
      description: null,
      imageUrl: null,
      publishedDate: null,
      fetchSucceeded: false,
      warning: "Site returned HTTP 403 Forbidden. Provide a manual headline to continue.",
    });

    const createdAsset: videosApi.VideoVisualAssetDto = {
      id: "asset-link-1",
      kind: "LinkCard",
      title: "Linux Boot Benchmarks",
      width: 1200,
      height: 350,
      signedUrl: "https://example.test/asset-link-1.png",
      createdAt: "2026-12-05T12:00:00Z",
    };
    const createCardSpy = vi
      .spyOn(videosApi, "createVideoLinkCardAsset")
      .mockResolvedValue(createdAsset);

    const onCreated = vi.fn();
    const onClose = vi.fn();

    render(
      <AddLinkCardDialog
        open={true}
        projectId="proj-1"
        hasEdl={true}
        onClose={onClose}
        onCreated={onCreated}
      />
    );

    fireEvent.change(screen.getByTestId("link-card-url-input"), {
      target: { value: "https://news.example.com/linux-boot" },
    });
    fireEvent.click(screen.getByTestId("link-card-fetch-btn"));

    expect(await screen.findByTestId("link-card-warning")).toHaveTextContent("403");

    fireEvent.click(screen.getByTestId("link-card-layout-compact"));
    fireEvent.change(screen.getByTestId("link-card-headline-input"), {
      target: { value: "Linux Boot Benchmarks" },
    });
    fireEvent.change(screen.getByTestId("link-card-badge-input"), {
      target: { value: "NEWS" },
    });

    fireEvent.click(screen.getByTestId("link-card-create-btn"));

    await waitFor(() => {
      expect(createCardSpy).toHaveBeenCalledWith(
        "proj-1",
        expect.objectContaining({
          url: "https://news.example.com/linux-boot",
          headline: "Linux Boot Benchmarks",
          badge: "NEWS",
          layout: "compact",
          theme: "dark",
        })
      );
      expect(onCreated).toHaveBeenCalledWith(createdAsset, {
        placeOnTimeline: true,
        layout: "compact",
      });
      expect(onClose).toHaveBeenCalled();
    });
  });

  it("supports splitting, trimming source range, and overriding framing on timeline cuts", () => {
    const onChangeEdl = vi.fn();
    const StatefulTimeline: React.FC = () => {
      const [edl, setEdl] = React.useState<videosApi.VideoEdl>({
        schemaVersion: 1,
        aspectRatio: "16:9",
        framingMode: "crop",
        targetDurationSeconds: 600,
        audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
        jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.08 },
        segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10, label: "Opening" }],
        overlays: [],
      });

      return (
        <EdlTimeline
          edl={edl}
          visualAssets={[]}
          waveformPeaks={[]}
          sourceDurationSeconds={20}
          currentTime={4.0}
          dirty={false}
          saving={false}
          onSeekTimeline={vi.fn()}
          onChangeEdl={(next) => {
            onChangeEdl(next);
            setEdl(next);
          }}
          onSaveEdl={vi.fn().mockResolvedValue(undefined)}
          onDiscardEdl={vi.fn()}
        />
      );
    };

    render(<StatefulTimeline />);

    fireEvent.click(screen.getByTestId("timeline-segment-seg_01"));
    fireEvent.click(screen.getByTestId("timeline-split-segment-btn"));

    expect(onChangeEdl).toHaveBeenCalledWith(
      expect.objectContaining({
        segments: [
          expect.objectContaining({ id: "seg_01", sourceStart: 0, sourceEnd: 4 }),
          expect.objectContaining({ id: "seg_02", sourceStart: 4, sourceEnd: 10 }),
        ],
      })
    );

    fireEvent.change(screen.getByTestId("timeline-segment-end-input"), {
      target: { value: "8.5" },
    });
    expect(onChangeEdl).toHaveBeenLastCalledWith(
      expect.objectContaining({
        segments: [
          expect.objectContaining({ id: "seg_01", sourceStart: 0, sourceEnd: 4 }),
          expect.objectContaining({ id: "seg_02", sourceStart: 4, sourceEnd: 8.5 }),
        ],
      })
    );
  });

  it("filters TranscriptPanel lines by search text and kept/cut toggle", () => {
    const edl: videosApi.VideoEdl = {
      schemaVersion: 1,
      aspectRatio: "16:9",
      framingMode: "crop",
      targetDurationSeconds: 600,
      audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
      jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.08 },
      segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 3 }],
      overlays: [],
    };

    render(
      <TranscriptPanel
        edl={edl}
        retakeClusters={[]}
        transcript={{
          transcript: "Keep intro line. Drop noisy retake.",
          segments: [
            { id: 0, start: 0.5, end: 2.5, text: "Keep intro line.", words: [] },
            { id: 1, start: 4.0, end: 6.5, text: "Drop noisy retake.", words: [] },
          ],
        }}
        onSeekSource={vi.fn()}
      />
    );

    expect(screen.getByText("Keep intro line.")).toBeInTheDocument();
    expect(screen.getByText("Drop noisy retake.")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("transcript-filter-cut"));
    expect(screen.queryByText("Keep intro line.")).not.toBeInTheDocument();
    expect(screen.getByText("Drop noisy retake.")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("transcript-filter-all"));
    fireEvent.change(screen.getByTestId("transcript-search-input"), {
      target: { value: "intro" },
    });
    expect(screen.getByText("Keep intro line.")).toBeInTheDocument();
    expect(screen.queryByText("Drop noisy retake.")).not.toBeInTheDocument();
  });

  it("controls speed, mute, and keyboard shortcuts in EdlPreviewPlayer", () => {
    const { container } = render(
      <EdlPreviewPlayer
        signedProxyUrl="https://example.test/proxy.mp4"
        edl={{
          schemaVersion: 1,
          aspectRatio: "16:9",
          framingMode: "crop",
          targetDurationSeconds: 600,
          audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
          jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.08 },
          segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10 }],
          overlays: [],
        }}
        visualAssets={[]}
        targetDurationSeconds={600}
      />
    );

    const videoEl = container.querySelector("video") as HTMLVideoElement;
    expect(videoEl).toBeTruthy();

    fireEvent.click(screen.getByTestId("preview-speed-btn"));
    expect(screen.getByTestId("preview-speed-btn")).toHaveTextContent("1.25x");
    expect(videoEl.playbackRate).toBe(1.25);

    fireEvent.click(screen.getByTestId("preview-mute-btn"));
    expect(videoEl.muted).toBe(true);

    fireEvent.keyDown(window, { key: "ArrowRight" });
    expect(videoEl.currentTime).toBe(1);

    fireEvent.keyDown(window, { key: "ArrowLeft" });
    expect(videoEl.currentTime).toBe(0);
  });

  it("saves project and EDL audio/jump-cut settings from ProjectSettingsDialog", async () => {
    const onSave = vi.fn().mockResolvedValue(undefined);
    const onClose = vi.fn();

    render(
      <ProjectSettingsDialog
        open={true}
        project={{
          id: "proj-1",
          userId: "user-1",
          title: "Old Title",
          description: "Old description",
          goalPrompt: "Old goal",
          aspectRatio: "Landscape16x9",
          framingMode: "Crop",
          targetDurationSeconds: 300,
          status: "ReadyForReview",
          renderProgressPercent: 0,
          currentEdlRevision: 1,
          tags: [],
          createdAt: "2026-01-01T00:00:00Z",
          updatedAt: "2026-01-01T00:00:00Z",
        }}
        edl={{
          schemaVersion: 1,
          aspectRatio: "16:9",
          framingMode: "crop",
          targetDurationSeconds: 300,
          audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
          jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.08 },
          segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10 }],
          overlays: [],
        }}
        onClose={onClose}
        onSave={onSave}
      />
    );

    fireEvent.change(screen.getByTestId("settings-title-input"), {
      target: { value: "Updated Title" },
    });
    fireEvent.change(screen.getByTestId("settings-description-input"), {
      target: { value: "Updated description" },
    });
    fireEvent.click(screen.getByTestId("settings-aspect-9x16"));
    fireEvent.click(screen.getByTestId("settings-jumpcut-switch"));
    fireEvent.click(screen.getByTestId("settings-save-btn"));

    await waitFor(() => {
      expect(onSave).toHaveBeenCalledWith({
        projectPatch: {
          title: "Updated Title",
          description: "Updated description",
          goalPrompt: "Old goal",
          aspectRatio: "Portrait9x16",
          framingMode: "Crop",
          targetDurationSeconds: 300,
        },
        edlPatch: {
          aspectRatio: "9:16",
          framingMode: "crop",
          targetDurationSeconds: 300,
          audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
          jumpCutSmoothing: { enabled: true, alternatingZoomFactor: 1.08 },
        },
      });
    });
  });

  it("auto-saves dirty EDL before rendering, shows Failed banner, retries failed clip, and uploads/deletes visuals in VideoStudioPage", async () => {
    const projectDetail: videosApi.VideoProjectDetailDto = {
      project: {
        id: "proj-gap-1",
        userId: "user-1",
        title: "Gap Test Episode",
        aspectRatio: "Landscape16x9",
        framingMode: "Crop",
        targetDurationSeconds: 300,
        status: "Failed",
        errorMessage: "Clip 2 failed transcription",
        sourceDurationSeconds: 20,
        renderProgressPercent: 0,
        currentEdlRevision: 1,
        tags: [],
        createdAt: "2026-01-01T00:00:00Z",
        updatedAt: "2026-01-01T00:00:00Z",
      },
      currentEdl: {
        schemaVersion: 1,
        aspectRatio: "16:9",
        framingMode: "crop",
        targetDurationSeconds: 300,
        audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 30 },
        jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.08 },
        segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 8, label: "Main" }],
        overlays: [],
        textOverlays: [],
      },
      silenceIntervals: [],
      waveformPeaks: [],
      retakeClusters: [],
      visualAssets: [
        {
          id: "asset-unused-1",
          kind: "Chart",
          title: "Unused Chart",
          signedUrl: "https://example.test/chart.png",
          width: 1920,
          height: 1080,
          createdAt: "2026-01-01T00:00:00Z",
        },
      ],
      revisions: [],
      sourceClips: [
        {
          id: "clip-failed-1",
          clipIndex: 1,
          title: "Broken Clip",
          status: "Failed",
          errorMessage: "Transcriber down",
          silenceIntervals: [],
          waveformPeaks: [],
          retakeClusters: [],
          createdAt: "2026-01-01T00:00:00Z",
        },
      ],
    };

    vi.spyOn(videosApi, "getVideoProject").mockResolvedValue(projectDetail);
    vi.spyOn(videosApi, "getVideoChatHistory").mockResolvedValue({
      messages: [],
      questionBatches: [],
    });
    const updateEdlSpy = vi.spyOn(videosApi, "updateVideoEdl").mockResolvedValue({
      id: "rev-2",
      revisionNumber: 2,
      author: "User",
      estimatedDurationSeconds: 8,
      createdAt: "2026-01-01T00:00:00Z",
    });
    const renderSpy = vi.spyOn(videosApi, "triggerVideoRender").mockResolvedValue({
      taskId: "task-1",
      project: projectDetail.project,
    });
    const retrySpy = vi.spyOn(videosApi, "retryVideoClipIngest").mockResolvedValue({
      ...projectDetail.sourceClips![0],
      status: "Ingesting",
    });
    const deleteAssetSpy = vi.spyOn(videosApi, "deleteVideoVisualAsset").mockResolvedValue(undefined);
    const uploadAssetSpy = vi.spyOn(videosApi, "uploadVideoVisualAsset").mockResolvedValue({
      id: "asset-uploaded-1",
      kind: "UploadedImage",
      title: "Architecture Slide",
      signedUrl: "https://example.test/uploaded.png",
      width: 1920,
      height: 1080,
      createdAt: "2026-01-01T00:00:00Z",
    });

    render(
      <MemoryRouter initialEntries={["/videos/proj-gap-1"]}>
        <Routes>
          <Route path="/videos/:id" element={<VideoStudioPage />} />
        </Routes>
      </MemoryRouter>
    );

    expect(await screen.findByTestId("project-failed-alert")).toHaveTextContent(
      "Clip 2 failed transcription"
    );

    fireEvent.click(screen.getByTestId("timeline-add-text-btn"));
    expect(screen.getByTestId("render-final-video-btn")).toHaveTextContent("Save & Render");
    fireEvent.click(screen.getByTestId("render-final-video-btn"));

    await waitFor(() => {
      expect(updateEdlSpy).toHaveBeenCalledWith(
        "proj-gap-1",
        expect.objectContaining({
          textOverlays: [expect.objectContaining({ id: "txt_01" })],
        }),
        "Auto-saved before render"
      );
      expect(renderSpy).toHaveBeenCalledWith("proj-gap-1");
    });

    fireEvent.click(screen.getByTestId("studio-rail-visuals"));
    const fileInput = screen.getByTestId("upload-visual-image-input") as HTMLInputElement;
    const pngFile = new File([new Uint8Array([137, 80, 78, 71])], "slide.png", { type: "image/png" });
    fireEvent.change(fileInput, { target: { files: [pngFile] } });

    await waitFor(() => {
      expect(uploadAssetSpy).toHaveBeenCalledWith("proj-gap-1", pngFile);
      expect(screen.getByText("Architecture Slide")).toBeInTheDocument();
    });

    fireEvent.click(screen.getByTestId("delete-visual-asset-btn-asset-unused-1"));
    await waitFor(() => {
      expect(deleteAssetSpy).toHaveBeenCalledWith("proj-gap-1", "asset-unused-1");
    });

    fireEvent.click(screen.getByTestId("studio-rail-clips"));
    fireEvent.click(screen.getByTestId("retry-clip-ingest-btn-clip-failed-1"));
    await waitFor(() => {
      expect(retrySpy).toHaveBeenCalledWith("proj-gap-1", "clip-failed-1");
    });
  });

  it("renders a muted video overlay element for MotionGraphic assets with fullscreen_transparent layout", () => {
    render(
      <EdlPreviewPlayer
        signedProxyUrl="https://example.test/proxy.mp4"
        edl={{
          schemaVersion: 1,
          aspectRatio: "16:9",
          framingMode: "crop",
          segments: [{ id: "seg-1", sourceStart: 0, sourceEnd: 10 }],
          overlays: [
            {
              id: "ov_m1",
              mediaAssetId: "asset-motion-1",
              timelineStart: 0,
              timelineEnd: 4,
              layout: "fullscreen_transparent",
              transition: "none",
              transitionDurationMs: 0,
              title: "Speaker Lower Third",
            },
          ],
          audio: { normalizeLoudness: true, targetLufs: -16, crossfadeMs: 0 },
          jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.0 },
        }}
        visualAssets={[
          {
            id: "asset-motion-1",
            kind: "MotionGraphic",
            title: "Speaker Lower Third",
            signedUrl: "https://example.test/lower-third.webm",
            posterSignedUrl: "https://example.test/lower-third-poster.png",
            mimeType: "video/webm",
            durationSeconds: 4,
            width: 1920,
            height: 1080,
            createdAt: "2026-01-01T00:00:00Z",
          },
        ]}
        targetDurationSeconds={10}
      />
    );

    const videoOverlay = screen.getByTestId("preview-overlay-video-ov_m1") as HTMLVideoElement;
    expect(videoOverlay.tagName).toBe("VIDEO");
    expect(videoOverlay.src).toBe("https://example.test/lower-third.webm");
    expect(videoOverlay.muted).toBe(true);
  });

  it("renders speaker badges, filters by speaker or custom name, and renames speakers in TranscriptPanel", async () => {
    const onUpdateSpeakerNames = vi.fn().mockResolvedValue(undefined);
    render(
      <TranscriptPanel
        edl={{
          schemaVersion: 1,
          aspectRatio: "16:9",
          framingMode: "crop",
          targetDurationSeconds: 60,
          audio: { normalizeLoudness: true, targetLufs: -14, crossfadeMs: 25 },
          jumpCutSmoothing: { enabled: false, alternatingZoomFactor: 1.05 },
          segments: [{ id: "seg_01", sourceStart: 0, sourceEnd: 10 }],
          overlays: [],
        }}
        retakeClusters={[]}
        speakerNames={{ SPEAKER_00: "Victor", SPEAKER_01: "Ada" }}
        transcript={{
          transcript: "Intro line. Reply line.",
          speakers: ["SPEAKER_00", "SPEAKER_01"],
          segments: [
            { id: 0, start: 0.0, end: 2.0, text: "Intro line.", words: [], speaker: "SPEAKER_00" },
            { id: 1, start: 2.5, end: 5.0, text: "Reply line.", words: [], speaker: "SPEAKER_01" },
          ],
        }}
        onSeekSource={vi.fn()}
        onUpdateSpeakerNames={onUpdateSpeakerNames}
      />
    );

    expect(screen.getByTestId("transcript-segment-speaker-0")).toHaveTextContent("Victor");
    expect(screen.getByTestId("transcript-segment-speaker-1")).toHaveTextContent("Ada");

    fireEvent.click(screen.getByTestId("transcript-speaker-filter-SPEAKER_01"));
    expect(screen.queryByText("Intro line.")).not.toBeInTheDocument();
    expect(screen.getByText("Reply line.")).toBeInTheDocument();

    fireEvent.click(screen.getByTestId("transcript-speaker-filter-all"));
    fireEvent.change(screen.getByTestId("transcript-search-input"), { target: { value: "victor" } });
    expect(screen.getByText("Intro line.")).toBeInTheDocument();
    expect(screen.queryByText("Reply line.")).not.toBeInTheDocument();

    fireEvent.change(screen.getByTestId("transcript-search-input"), { target: { value: "" } });
    fireEvent.click(screen.getByTestId("transcript-rename-speakers-btn"));
    fireEvent.change(screen.getByTestId("speaker-name-input-SPEAKER_01"), { target: { value: "Grace" } });
    fireEvent.click(screen.getByTestId("speaker-names-save-btn"));

    await waitFor(() => {
      expect(onUpdateSpeakerNames).toHaveBeenCalledWith({
        SPEAKER_00: "Victor",
        SPEAKER_01: "Grace",
      });
    });
  });
});
