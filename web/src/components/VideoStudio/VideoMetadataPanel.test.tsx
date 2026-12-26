import React from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { VideoMetadataPanel } from "./VideoMetadataPanel";

describe("VideoMetadataPanel", () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it("renders preview, copies title/description, edits and saves, and triggers AI regeneration with instructions", async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    Object.defineProperty(navigator, "clipboard", {
      value: { writeText },
      configurable: true,
    });

    const onSave = vi.fn().mockResolvedValue(undefined);
    const onRegenerate = vi.fn().mockResolvedValue(undefined);

    render(
      <VideoMetadataPanel
        title="Local-First Video Editing"
        description={"Summary of the episode.\n\n- Fast rough cuts"}
        versionLabel="Main Edit"
        canGenerate={true}
        onSave={onSave}
        onRegenerate={onRegenerate}
      />
    );

    expect(screen.getByTestId("video-metadata-panel")).toBeInTheDocument();
    expect(screen.getByText("Local-First Video Editing")).toBeInTheDocument();
    expect(screen.getByTestId("metadata-description-preview")).toHaveTextContent("Summary of the episode.");

    fireEvent.click(screen.getByTestId("metadata-copy-title-btn"));
    await waitFor(() => {
      expect(writeText).toHaveBeenCalledWith("Local-First Video Editing");
    });

    fireEvent.click(screen.getByTestId("metadata-copy-description-btn"));
    await waitFor(() => {
      expect(writeText).toHaveBeenCalledWith("Summary of the episode.\n\n- Fast rough cuts");
    });

    fireEvent.click(screen.getByTestId("metadata-edit-toggle-btn"));
    fireEvent.change(screen.getByTestId("metadata-title-input"), {
      target: { value: "Edited Video Title" },
    });
    fireEvent.change(screen.getByTestId("metadata-description-input"), {
      target: { value: "Edited description body" },
    });
    fireEvent.click(screen.getByTestId("metadata-save-btn"));

    await waitFor(() => {
      expect(onSave).toHaveBeenCalledWith({
        title: "Edited Video Title",
        description: "Edited description body",
      });
    });

    fireEvent.click(screen.getByTestId("metadata-edit-toggle-btn"));
    fireEvent.change(screen.getByTestId("metadata-ai-instructions-input"), {
      target: { value: "Focus on benchmarks" },
    });
    fireEvent.click(screen.getByTestId("metadata-regenerate-expanded-btn"));

    await waitFor(() => {
      expect(onRegenerate).toHaveBeenCalledWith({
        includeTitle: true,
        includeDescription: true,
        instructions: "Focus on benchmarks",
      });
    });
  });
});
