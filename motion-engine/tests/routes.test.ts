import { describe, expect, it, vi } from "vitest";
import { buildApp } from "../src/app.js";
import type { MotionRenderer } from "../src/services/hyperframes-runner.js";

describe("motion-engine routes", () => {
  it("serves health, presets, and delegates render/preset", async () => {
    const renderer: MotionRenderer = {
      renderPreset: vi.fn().mockResolvedValue({
        outputPath: "projects/p1/assets/ov.webm",
        posterPath: "projects/p1/assets/ov_poster.png",
        width: 1920,
        height: 1080,
        durationSeconds: 4.5,
        mimeType: "video/webm",
      }),
    };

    const app = buildApp(renderer);

    const health = await app.inject({ method: "GET", url: "/health" });
    expect(health.statusCode).toBe(200);
    expect(health.json().service).toBe("motion-engine");

    const presets = await app.inject({ method: "GET", url: "/presets" });
    expect(presets.statusCode).toBe(200);
    expect(presets.json()).toHaveLength(6);

    const render = await app.inject({
      method: "POST",
      url: "/render/preset",
      payload: {
        presetId: "lower_third",
        aspectRatio: "16:9",
        durationSeconds: 4.5,
        props: { title: "Jane Doe", subtitle: "Engineer" },
        outputRelativePath: "projects/p1/assets/ov.webm",
        posterRelativePath: "projects/p1/assets/ov_poster.png",
      },
    });
    expect(render.statusCode).toBe(200);
    expect(render.json().mimeType).toBe("video/webm");
    expect(renderer.renderPreset).toHaveBeenCalledTimes(1);

    const invalid = await app.inject({
      method: "POST",
      url: "/render/preset",
      payload: {
        presetId: "unknown_preset",
        outputRelativePath: "a.webm",
        posterRelativePath: "a.png",
      },
    });
    expect(invalid.statusCode).toBe(400);

    await app.close();
  });
});
