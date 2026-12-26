import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { AddMotionGraphicDialog } from "./AddMotionGraphicDialog";
import * as videosApi from "../../api/videos";

describe("AddMotionGraphicDialog", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("loads presets, submits selected motion graphic, and passes placement options", async () => {
    vi.spyOn(videosApi, "listMotionPresets").mockResolvedValue([
      {
        id: "lower_third",
        name: "Animated Lower Third",
        description: "Speaker banner",
        defaultDurationSeconds: 4.5,
        recommendedLayout: "fullscreen_transparent",
        fields: [
          { name: "title", label: "Primary Title", type: "text", required: true },
          { name: "subtitle", label: "Subtitle / Role", type: "text", required: false },
        ],
      },
    ]);

    const createdAsset: videosApi.VideoVisualAssetDto = {
      id: "asset-motion-1",
      kind: "MotionGraphic",
      title: "Host Banner",
      signedUrl: "http://example.com/asset.webm",
      posterSignedUrl: "http://example.com/asset_poster.png",
      mimeType: "video/webm",
      durationSeconds: 4.5,
      width: 1920,
      height: 1080,
      createdAt: "2026-01-01T00:00:00Z",
    };

    const createSpy = vi
      .spyOn(videosApi, "createVideoMotionGraphicAsset")
      .mockResolvedValue(createdAsset);
    const onCreated = vi.fn();
    const onClose = vi.fn();

    render(
      <AddMotionGraphicDialog
        open={true}
        projectId="proj-1"
        hasEdl={true}
        onClose={onClose}
        onCreated={onCreated}
      />
    );

    expect(await screen.findByTestId("motion-field-title")).toBeInTheDocument();
    fireEvent.change(screen.getByTestId("motion-field-title"), { target: { value: "Jane Doe" } });
    fireEvent.change(screen.getByTestId("motion-field-subtitle"), { target: { value: "Engineer" } });
    fireEvent.change(screen.getByTestId("motion-title-input"), { target: { value: "Host Banner" } });
    fireEvent.click(screen.getByTestId("motion-submit-btn"));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith("proj-1", {
        presetId: "lower_third",
        props: { title: "Jane Doe", subtitle: "Engineer" },
        title: "Host Banner",
        durationSeconds: 4.5,
        theme: "dark",
        accentColor: "#38bdf8",
        versionId: null,
      });
      expect(onCreated).toHaveBeenCalledWith(createdAsset, {
        placeOnTimeline: true,
        layout: "fullscreen_transparent",
      });
      expect(onClose).toHaveBeenCalled();
    });
  });
});
