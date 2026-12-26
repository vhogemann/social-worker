export function escapeHtml(value: string): string {
  return value
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;")
    .replace(/"/g, "&quot;")
    .replace(/'/g, "&#39;");
}

export function getCanvasDimensions(aspectRatio: "16:9" | "9:16"): { width: number; height: number } {
  return aspectRatio === "9:16" ? { width: 1080, height: 1920 } : { width: 1920, height: 1080 };
}

export function resolvePalette(theme: "dark" | "light", accentOverride?: string) {
  const accent = accentOverride && /^#[0-9a-fA-F]{6}$/.test(accentOverride)
    ? accentOverride
    : theme === "dark"
      ? "#38bdf8"
      : "#2563eb";

  if (theme === "light") {
    return {
      accent,
      surface: "rgba(255, 255, 255, 0.94)",
      surfaceBorder: "rgba(15, 23, 42, 0.14)",
      text: "#0f172a",
      muted: "#475569",
      track: "rgba(15, 23, 42, 0.10)",
      codeBg: "rgba(248, 250, 252, 0.96)",
      shadow: "0 24px 64px rgba(15, 23, 42, 0.22)",
    };
  }

  return {
    accent,
    surface: "rgba(12, 16, 24, 0.92)",
    surfaceBorder: "rgba(255, 255, 255, 0.16)",
    text: "#f8fafc",
    muted: "#94a3b8",
    track: "rgba(255, 255, 255, 0.12)",
    codeBg: "rgba(9, 13, 22, 0.95)",
    shadow: "0 24px 64px rgba(0, 0, 0, 0.55)",
  };
}

export function wrapHyperframesDocument(options: {
  width: number;
  height: number;
  durationSeconds: number;
  styles: string;
  bodyHtml: string;
  timelineScript: string;
}): string {
  const duration = options.durationSeconds.toFixed(2);
  return `<!doctype html>
<html lang="en">
<head>
  <meta charset="UTF-8" />
  <meta name="viewport" content="width=${options.width}, height=${options.height}" />
  <script src="./gsap.min.js"></script>
  <style>
    * { box-sizing: border-box; margin: 0; padding: 0; }
    html, body {
      width: ${options.width}px;
      height: ${options.height}px;
      background: transparent !important;
      overflow: hidden;
      font-family: "Inter", "DejaVu Sans", sans-serif;
      -webkit-font-smoothing: antialiased;
    }
    #root {
      position: relative;
      width: ${options.width}px;
      height: ${options.height}px;
      background: transparent !important;
      overflow: hidden;
    }
    ${options.styles}
  </style>
</head>
<body>
  <div id="root" data-composition-id="overlay" data-start="0" data-duration="${duration}" data-width="${options.width}" data-height="${options.height}">
    ${options.bodyHtml}
  </div>
  <script>
    window.__timelines = window.__timelines || {};
    const tl = gsap.timeline({ paused: true });
    ${options.timelineScript}
    window.__timelines.overlay = tl;
  </script>
</body>
</html>`;
}
