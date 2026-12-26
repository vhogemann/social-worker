import { describe, expect, it } from "vitest";
import { buildPresetHtml, MOTION_PRESETS } from "../src/presets/index.js";
import { PathSecurityError, resolveSafeVideoPath } from "../src/services/paths.js";

describe("motion presets", () => {
  it("exposes 6 curated presets with fullscreen_transparent recommendation", () => {
    expect(MOTION_PRESETS).toHaveLength(6);
    for (const preset of MOTION_PRESETS) {
      expect(preset.recommendedLayout).toBe("fullscreen_transparent");
      expect(preset.fields.length).toBeGreaterThan(0);
    }
  });

  it("renders valid transparent HyperFrames HTML for every preset in 16:9 and 9:16", () => {
    const sampleProps: Record<string, Record<string, unknown>> = {
      lower_third: { title: "Alice <script>alert(1)</script>", subtitle: "Host", badge: "LIVE" },
      stat_callout: { value: 42.5, prefix: "$", suffix: "M", decimals: 1, label: "Revenue", delta: "+18%" },
      bar_chart: {
        title: "Speed",
        unit: "fps",
        items: [
          { label: "NVENC", value: 240 },
          { label: "CPU", value: 60 },
        ],
      },
      callout_card: {
        headline: "Takeaways",
        badge: "TIP",
        bullets: ["Fast rough cuts", "Alpha overlays"],
      },
      code_reveal: {
        title: "demo.ts",
        language: "typescript",
        code: "const ok = true;\nconsole.log(ok);",
      },
      chapter_bumper: { tag: "PART 1", title: "Hybrid Pipeline", subtitle: "FFmpeg + HyperFrames" },
    };

    for (const preset of MOTION_PRESETS) {
      for (const ratio of ["16:9", "9:16"] as const) {
        const res = buildPresetHtml({
          presetId: preset.id,
          aspectRatio: ratio,
          durationSeconds: 4.0,
          theme: "dark",
          accentColor: "#38bdf8",
          props: sampleProps[preset.id],
        });

        expect(res.width).toBe(ratio === "9:16" ? 1080 : 1920);
        expect(res.height).toBe(ratio === "9:16" ? 1920 : 1080);
        expect(res.html).toContain('data-composition-id="overlay"');
        expect(res.html).toContain('data-duration="4.00"');
        expect(res.html).toContain("background: transparent !important;");
        expect(res.html).toContain("./gsap.min.js");
        expect(res.html).toContain("window.__timelines.overlay = tl;");
        expect(res.html).not.toContain("<script>alert(1)</script>");
      }
    }
  });

  it("rejects path traversal outside VIDEOS_DIR", () => {
    expect(() => resolveSafeVideoPath("../../etc/passwd")).toThrow(PathSecurityError);
    const safe = resolveSafeVideoPath("projects/demo/assets/a.webm");
    expect(safe.endsWith("projects/demo/assets/a.webm")).toBe(true);
  });
});
