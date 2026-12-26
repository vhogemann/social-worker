import { BarChartPropsSchema, CalloutCardPropsSchema, ChapterBumperPropsSchema, CodeRevealPropsSchema, LowerThirdPropsSchema, StatCalloutPropsSchema, } from "../types/motion.js";
import { escapeHtml, getCanvasDimensions, resolvePalette, wrapHyperframesDocument, } from "./html-utils.js";
export const MOTION_PRESETS = [
    {
        id: "lower_third",
        name: "Animated Lower Third",
        description: "Speaker name, role, or topic banner that slides in cleanly at the bottom.",
        defaultDurationSeconds: 4.5,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "title", label: "Primary Title", type: "text", required: true, placeholder: "Jane Doe" },
            { name: "subtitle", label: "Subtitle / Role", type: "text", required: false, placeholder: "Staff Engineer, AI Systems" },
            { name: "badge", label: "Badge (optional)", type: "text", required: false, placeholder: "HOST" },
        ],
    },
    {
        id: "stat_callout",
        name: "Animated Stat Counter",
        description: "High-impact KPI callout card with smooth numeric count-up and optional delta pill.",
        defaultDurationSeconds: 4.5,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "value", label: "Numeric Value", type: "number", required: true, placeholder: "42" },
            { name: "prefix", label: "Prefix", type: "text", required: false, placeholder: "$" },
            { name: "suffix", label: "Suffix", type: "text", required: false, placeholder: "%" },
            { name: "decimals", label: "Decimals", type: "number", required: false, placeholder: "0" },
            { name: "label", label: "Label", type: "text", required: true, placeholder: "Latency Reduction" },
            { name: "sublabel", label: "Sublabel", type: "text", required: false, placeholder: "Measured on 1080p renders" },
            { name: "delta", label: "Delta Badge", type: "text", required: false, placeholder: "+18% YoY" },
        ],
    },
    {
        id: "bar_chart",
        name: "Animated Bar Chart",
        description: "Horizontal comparison bar chart with staggered bar growth and value reveal.",
        defaultDurationSeconds: 6.0,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "title", label: "Chart Title", type: "text", required: true, placeholder: "Render Speed Comparison" },
            { name: "subtitle", label: "Subtitle", type: "text", required: false, placeholder: "Frames per second (higher is better)" },
            { name: "unit", label: "Unit Suffix", type: "text", required: false, placeholder: "fps" },
            { name: "items", label: "Bars (2-6 items)", type: "bar_items", required: true },
        ],
    },
    {
        id: "callout_card",
        name: "Kinetic Callout Card",
        description: "Animated key takeaway or quote card with staggered line reveals.",
        defaultDurationSeconds: 5.5,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "headline", label: "Headline", type: "text", required: true, placeholder: "Key Takeaways" },
            { name: "badge", label: "Badge", type: "text", required: false, placeholder: "INSIGHT" },
            { name: "bullets", label: "Bullet Points", type: "string_array", required: false },
            { name: "quote", label: "Quote (alternative to bullets)", type: "textarea", required: false },
            { name: "attribution", label: "Attribution", type: "text", required: false },
        ],
    },
    {
        id: "code_reveal",
        name: "Animated Code Reveal",
        description: "Syntax-framed code snippet with staggered line-by-line entrance.",
        defaultDurationSeconds: 6.0,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "title", label: "Filename / Header", type: "text", required: false, placeholder: "overlay.ts" },
            { name: "language", label: "Language", type: "text", required: false, placeholder: "typescript" },
            { name: "code", label: "Code Snippet", type: "textarea", required: true },
        ],
    },
    {
        id: "chapter_bumper",
        name: "Chapter Title Bumper",
        description: "Clean animated section title sting with accent bar and optional chapter tag.",
        defaultDurationSeconds: 3.5,
        recommendedLayout: "fullscreen_transparent",
        fields: [
            { name: "tag", label: "Chapter Tag", type: "text", required: false, placeholder: "CHAPTER 02" },
            { name: "title", label: "Title", type: "text", required: true, placeholder: "Architecture Deep Dive" },
            { name: "subtitle", label: "Subtitle", type: "text", required: false, placeholder: "How the hybrid pipeline works" },
        ],
    },
];
export function buildPresetHtml(input) {
    const { width, height } = getCanvasDimensions(input.aspectRatio);
    const isPortrait = input.aspectRatio === "9:16";
    const palette = resolvePalette(input.theme, input.accentColor);
    const dur = Math.max(1.0, Math.min(15.0, input.durationSeconds));
    const exitStart = Math.max(0.6, dur - 0.5);
    switch (input.presetId) {
        case "lower_third": {
            const p = LowerThirdPropsSchema.parse(input.props);
            const bottomOffset = isPortrait ? 240 : 86;
            const leftOffset = isPortrait ? 54 : 84;
            const maxW = isPortrait ? 972 : 1080;
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .lt-wrap {
            position: absolute;
            left: ${leftOffset}px;
            bottom: ${bottomOffset}px;
            max-width: ${maxW}px;
            display: flex;
            align-items: stretch;
            border-radius: 20px;
            overflow: hidden;
            background: ${palette.surface};
            border: 1.5px solid ${palette.surfaceBorder};
            box-shadow: ${palette.shadow};
          }
          .lt-accent { width: 12px; background: ${palette.accent}; transform-origin: top center; }
          .lt-body { padding: ${isPortrait ? "26px 34px" : "24px 36px"}; display: flex; flex-direction: column; gap: 6px; }
          .lt-badge {
            display: inline-block;
            align-self: flex-start;
            font-size: 18px;
            font-weight: 800;
            letter-spacing: 0.12em;
            text-transform: uppercase;
            color: ${palette.accent};
            margin-bottom: 2px;
          }
          .lt-title { font-size: ${isPortrait ? 46 : 48}px; font-weight: 800; color: ${palette.text}; line-height: 1.1; }
          .lt-sub { font-size: ${isPortrait ? 28 : 28}px; font-weight: 500; color: ${palette.muted}; line-height: 1.25; }
        `,
                bodyHtml: `
          <div class="lt-wrap clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0" id="lt-card">
            <div class="lt-accent" id="lt-bar"></div>
            <div class="lt-body">
              ${p.badge ? `<span class="lt-badge" id="lt-badge">${escapeHtml(p.badge)}</span>` : ""}
              <div class="lt-title" id="lt-title">${escapeHtml(p.title)}</div>
              ${p.subtitle ? `<div class="lt-sub" id="lt-sub">${escapeHtml(p.subtitle)}</div>` : ""}
            </div>
          </div>
        `,
                timelineScript: `
          tl.fromTo("#lt-card", { opacity: 0, x: -72 }, { opacity: 1, x: 0, duration: 0.5, ease: "power3.out" }, 0);
          tl.fromTo("#lt-bar", { scaleY: 0 }, { scaleY: 1, duration: 0.45, ease: "power2.out" }, 0.08);
          tl.fromTo("#lt-title", { opacity: 0, y: 16 }, { opacity: 1, y: 0, duration: 0.4, ease: "power3.out" }, 0.18);
          ${p.subtitle ? 'tl.fromTo("#lt-sub", { opacity: 0, y: 14 }, { opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }, 0.28);' : ""}
          ${p.badge ? 'tl.fromTo("#lt-badge", { opacity: 0, y: 10 }, { opacity: 1, y: 0, duration: 0.3, ease: "power2.out" }, 0.14);' : ""}
          tl.to("#lt-card", { opacity: 0, x: -48, duration: 0.42, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
        case "stat_callout": {
            const p = StatCalloutPropsSchema.parse(input.props);
            const cardW = isPortrait ? 860 : 720;
            const prefixJson = JSON.stringify(p.prefix ?? "");
            const suffixJson = JSON.stringify(p.suffix ?? "");
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .sc-stage {
            position: absolute;
            ${isPortrait ? "left: 50%; top: 18%; transform: translateX(-50%);" : "right: 84px; top: 96px;"}
          }
          .sc-card {
            width: ${cardW}px;
            padding: ${isPortrait ? "44px 48px" : "40px 48px"};
            border-radius: 28px;
            background: ${palette.surface};
            border: 1.5px solid ${palette.surfaceBorder};
            border-top: 8px solid ${palette.accent};
            box-shadow: ${palette.shadow};
            display: flex;
            flex-direction: column;
            gap: 12px;
          }
          .sc-top { display: flex; justify-content: space-between; align-items: center; gap: 16px; }
          .sc-label { font-size: 30px; font-weight: 700; color: ${palette.muted}; text-transform: uppercase; letter-spacing: 0.06em; }
          .sc-delta {
            padding: 8px 18px;
            border-radius: 999px;
            font-size: 22px;
            font-weight: 800;
            color: #0b1120;
            background: ${palette.accent};
          }
          .sc-value { font-size: ${isPortrait ? 128 : 116}px; font-weight: 900; color: ${palette.text}; line-height: 1.02; font-variant-numeric: tabular-nums; }
          .sc-sub { font-size: 26px; font-weight: 500; color: ${palette.muted}; line-height: 1.3; }
        `,
                bodyHtml: `
          <div class="sc-stage clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0">
            <div class="sc-card" id="sc-card">
              <div class="sc-top">
                <div class="sc-label">${escapeHtml(p.label)}</div>
                ${p.delta ? `<div class="sc-delta" id="sc-delta">${escapeHtml(p.delta)}</div>` : ""}
              </div>
              <div class="sc-value" id="sc-value">${escapeHtml(`${p.prefix ?? ""}0${p.suffix ?? ""}`)}</div>
              ${p.sublabel ? `<div class="sc-sub" id="sc-sub">${escapeHtml(p.sublabel)}</div>` : ""}
            </div>
          </div>
        `,
                timelineScript: `
          const counter = { v: 0 };
          const valEl = document.getElementById("sc-value");
          const fmt = (n) => ${prefixJson} + n.toLocaleString("en-US", { minimumFractionDigits: ${p.decimals}, maximumFractionDigits: ${p.decimals} }) + ${suffixJson};
          tl.fromTo("#sc-card", { opacity: 0, y: 40, scale: 0.94 }, { opacity: 1, y: 0, scale: 1, duration: 0.45, ease: "power3.out" }, 0);
          tl.to(counter, { v: ${p.value}, duration: 1.25, ease: "power2.out", onUpdate: () => { valEl.textContent = fmt(counter.v); } }, 0.18);
          ${p.delta ? 'tl.fromTo("#sc-delta", { opacity: 0, scale: 0.8 }, { opacity: 1, scale: 1, duration: 0.35, ease: "back.out(1.6)" }, 0.65);' : ""}
          ${p.sublabel ? 'tl.fromTo("#sc-sub", { opacity: 0, y: 12 }, { opacity: 1, y: 0, duration: 0.35, ease: "power2.out" }, 0.45);' : ""}
          tl.to("#sc-card", { opacity: 0, y: -24, scale: 0.96, duration: 0.4, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
        case "bar_chart": {
            const p = BarChartPropsSchema.parse(input.props);
            const maxValue = Math.max(...p.items.map((i) => i.value), 1);
            const cardW = isPortrait ? 940 : 1240;
            const barColors = [palette.accent, "#a78bfa", "#34d399", "#fbbf24", "#f87171", "#60a5fa"];
            const rowsHtml = p.items
                .map((item, idx) => {
                const pct = Math.max(4, Math.round((item.value / maxValue) * 100));
                const color = item.color ?? barColors[idx % barColors.length];
                const valLabel = `${item.value.toLocaleString("en-US")}${p.unit ? ` ${p.unit}` : ""}`;
                return `
            <div class="bc-row" id="bc-row-${idx}">
              <div class="bc-meta">
                <span class="bc-name">${escapeHtml(item.label)}</span>
                <span class="bc-val" id="bc-val-${idx}">${escapeHtml(valLabel)}</span>
              </div>
              <div class="bc-track">
                <div class="bc-fill" id="bc-fill-${idx}" style="width:${pct}%;background:${color};"></div>
              </div>
            </div>
          `;
            })
                .join("");
            const animLines = p.items
                .map((_, idx) => `
          tl.fromTo("#bc-row-${idx}", { opacity: 0, x: -24 }, { opacity: 1, x: 0, duration: 0.35, ease: "power2.out" }, ${(0.22 + idx * 0.14).toFixed(2)});
          tl.fromTo("#bc-fill-${idx}", { scaleX: 0 }, { scaleX: 1, duration: 0.72, ease: "power3.out" }, ${(0.3 + idx * 0.14).toFixed(2)});
          tl.fromTo("#bc-val-${idx}", { opacity: 0 }, { opacity: 1, duration: 0.3 }, ${(0.62 + idx * 0.14).toFixed(2)});
        `)
                .join("\n");
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .bc-stage {
            position: absolute;
            left: 50%;
            top: ${isPortrait ? "14%" : "50%"};
            transform: ${isPortrait ? "translateX(-50%)" : "translate(-50%, -50%)"};
          }
          .bc-card {
            width: ${cardW}px;
            padding: ${isPortrait ? "44px 44px" : "48px 56px"};
            border-radius: 28px;
            background: ${palette.surface};
            border: 1.5px solid ${palette.surfaceBorder};
            box-shadow: ${palette.shadow};
            display: flex;
            flex-direction: column;
            gap: 24px;
          }
          .bc-title { font-size: ${isPortrait ? 44 : 46}px; font-weight: 800; color: ${palette.text}; line-height: 1.12; }
          .bc-sub { font-size: 26px; color: ${palette.muted}; margin-top: -12px; }
          .bc-rows { display: flex; flex-direction: column; gap: 22px; }
          .bc-meta { display: flex; justify-content: space-between; align-items: baseline; margin-bottom: 8px; }
          .bc-name { font-size: 28px; font-weight: 700; color: ${palette.text}; }
          .bc-val { font-size: 28px; font-weight: 800; color: ${palette.accent}; font-variant-numeric: tabular-nums; }
          .bc-track { width: 100%; height: 28px; border-radius: 999px; background: ${palette.track}; overflow: hidden; }
          .bc-fill { height: 100%; border-radius: 999px; transform-origin: left center; }
        `,
                bodyHtml: `
          <div class="bc-stage clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0">
            <div class="bc-card" id="bc-card">
              <div class="bc-title">${escapeHtml(p.title)}</div>
              ${p.subtitle ? `<div class="bc-sub">${escapeHtml(p.subtitle)}</div>` : ""}
              <div class="bc-rows">${rowsHtml}</div>
            </div>
          </div>
        `,
                timelineScript: `
          tl.fromTo("#bc-card", { opacity: 0, y: 36, scale: 0.96 }, { opacity: 1, y: 0, scale: 1, duration: 0.45, ease: "power3.out" }, 0);
          ${animLines}
          tl.to("#bc-card", { opacity: 0, y: -24, scale: 0.97, duration: 0.42, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
        case "callout_card": {
            const p = CalloutCardPropsSchema.parse(input.props);
            const cardW = isPortrait ? 940 : 1120;
            const bullets = p.bullets ?? [];
            const bulletsHtml = bullets
                .map((b, idx) => `
          <div class="cc-bullet" id="cc-b-${idx}">
            <span class="cc-dot"></span>
            <span>${escapeHtml(b)}</span>
          </div>`)
                .join("");
            const bulletsAnim = bullets
                .map((_, idx) => `tl.fromTo("#cc-b-${idx}", { opacity: 0, x: -20 }, { opacity: 1, x: 0, duration: 0.36, ease: "power2.out" }, ${(0.35 + idx * 0.22).toFixed(2)});`)
                .join("\n");
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .cc-stage {
            position: absolute;
            left: 50%;
            top: ${isPortrait ? "14%" : "50%"};
            transform: ${isPortrait ? "translateX(-50%)" : "translate(-50%, -50%)"};
          }
          .cc-card {
            width: ${cardW}px;
            padding: ${isPortrait ? "48px 46px" : "48px 56px"};
            border-radius: 28px;
            background: ${palette.surface};
            border: 1.5px solid ${palette.surfaceBorder};
            border-left: 10px solid ${palette.accent};
            box-shadow: ${palette.shadow};
            display: flex;
            flex-direction: column;
            gap: 20px;
          }
          .cc-badge {
            align-self: flex-start;
            padding: 6px 16px;
            border-radius: 999px;
            font-size: 20px;
            font-weight: 800;
            letter-spacing: 0.1em;
            text-transform: uppercase;
            color: ${palette.accent};
            border: 1.5px solid ${palette.accent};
          }
          .cc-headline { font-size: ${isPortrait ? 48 : 52}px; font-weight: 800; color: ${palette.text}; line-height: 1.15; }
          .cc-quote { font-size: ${isPortrait ? 38 : 40}px; font-weight: 600; color: ${palette.text}; line-height: 1.35; font-style: italic; }
          .cc-attr { font-size: 26px; font-weight: 600; color: ${palette.muted}; }
          .cc-bullets { display: flex; flex-direction: column; gap: 16px; }
          .cc-bullet { display: flex; align-items: flex-start; gap: 16px; font-size: ${isPortrait ? 32 : 34}px; font-weight: 500; color: ${palette.text}; line-height: 1.3; }
          .cc-dot { width: 14px; height: 14px; border-radius: 50%; background: ${palette.accent}; margin-top: 13px; flex-shrink: 0; }
        `,
                bodyHtml: `
          <div class="cc-stage clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0">
            <div class="cc-card" id="cc-card">
              ${p.badge ? `<div class="cc-badge" id="cc-badge">${escapeHtml(p.badge)}</div>` : ""}
              <div class="cc-headline" id="cc-headline">${escapeHtml(p.headline)}</div>
              ${p.quote ? `<div class="cc-quote" id="cc-quote">&ldquo;${escapeHtml(p.quote)}&rdquo;</div>` : ""}
              ${p.attribution ? `<div class="cc-attr" id="cc-attr">— ${escapeHtml(p.attribution)}</div>` : ""}
              ${bullets.length > 0 ? `<div class="cc-bullets">${bulletsHtml}</div>` : ""}
            </div>
          </div>
        `,
                timelineScript: `
          tl.fromTo("#cc-card", { opacity: 0, y: 36, scale: 0.96 }, { opacity: 1, y: 0, scale: 1, duration: 0.45, ease: "power3.out" }, 0);
          ${p.badge ? 'tl.fromTo("#cc-badge", { opacity: 0, y: 12 }, { opacity: 1, y: 0, duration: 0.3 }, 0.12);' : ""}
          tl.fromTo("#cc-headline", { opacity: 0, y: 18 }, { opacity: 1, y: 0, duration: 0.4, ease: "power2.out" }, 0.2);
          ${p.quote ? 'tl.fromTo("#cc-quote", { opacity: 0, y: 16 }, { opacity: 1, y: 0, duration: 0.45 }, 0.34);' : ""}
          ${p.attribution ? 'tl.fromTo("#cc-attr", { opacity: 0 }, { opacity: 1, duration: 0.35 }, 0.56);' : ""}
          ${bulletsAnim}
          tl.to("#cc-card", { opacity: 0, y: -22, duration: 0.42, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
        case "code_reveal": {
            const p = CodeRevealPropsSchema.parse(input.props);
            const cardW = isPortrait ? 960 : 1320;
            const lines = p.code.replace(/\r\n/g, "\n").split("\n").slice(0, 18);
            const codeLinesHtml = lines
                .map((line, idx) => `<div class="cr-line" id="cr-l-${idx}"><span class="cr-num">${idx + 1}</span><span class="cr-txt">${escapeHtml(line || " ")}</span></div>`)
                .join("");
            const step = Math.min(0.18, Math.max(0.06, 2.0 / Math.max(lines.length, 1)));
            const lineAnim = lines
                .map((_, idx) => `tl.fromTo("#cr-l-${idx}", { opacity: 0, x: -18 }, { opacity: 1, x: 0, duration: 0.28, ease: "power2.out" }, ${(0.28 + idx * step).toFixed(2)});`)
                .join("\n");
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .cr-stage {
            position: absolute;
            left: 50%;
            top: ${isPortrait ? "12%" : "50%"};
            transform: ${isPortrait ? "translateX(-50%)" : "translate(-50%, -50%)"};
          }
          .cr-card {
            width: ${cardW}px;
            border-radius: 24px;
            overflow: hidden;
            background: ${palette.codeBg};
            border: 1.5px solid ${palette.surfaceBorder};
            box-shadow: ${palette.shadow};
          }
          .cr-header {
            display: flex;
            align-items: center;
            justify-content: space-between;
            padding: 18px 28px;
            border-bottom: 1px solid ${palette.surfaceBorder};
          }
          .cr-dots { display: flex; gap: 10px; }
          .cr-dot { width: 14px; height: 14px; border-radius: 50%; }
          .cr-title { font-size: 24px; font-weight: 700; color: ${palette.text}; }
          .cr-lang {
            font-size: 18px;
            font-weight: 700;
            text-transform: uppercase;
            letter-spacing: 0.08em;
            color: ${palette.accent};
          }
          .cr-body {
            padding: 26px 32px;
            font-family: "JetBrains Mono", "DejaVu Sans Mono", monospace;
            font-size: ${isPortrait ? 24 : 26}px;
            line-height: 1.55;
            color: ${palette.text};
            white-space: pre;
            overflow: hidden;
          }
          .cr-line { display: flex; gap: 22px; }
          .cr-num { color: ${palette.muted}; opacity: 0.55; width: 32px; text-align: right; flex-shrink: 0; }
          .cr-txt { white-space: pre-wrap; word-break: break-word; }
        `,
                bodyHtml: `
          <div class="cr-stage clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0">
            <div class="cr-card" id="cr-card">
              <div class="cr-header">
                <div class="cr-dots">
                  <span class="cr-dot" style="background:#ef4444;"></span>
                  <span class="cr-dot" style="background:#f59e0b;"></span>
                  <span class="cr-dot" style="background:#22c55e;"></span>
                </div>
                <div class="cr-title">${escapeHtml(p.title ?? "snippet")}</div>
                <div class="cr-lang">${escapeHtml(p.language)}</div>
              </div>
              <div class="cr-body">${codeLinesHtml}</div>
            </div>
          </div>
        `,
                timelineScript: `
          tl.fromTo("#cr-card", { opacity: 0, y: 36, scale: 0.96 }, { opacity: 1, y: 0, scale: 1, duration: 0.45, ease: "power3.out" }, 0);
          ${lineAnim}
          tl.to("#cr-card", { opacity: 0, y: -24, duration: 0.42, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
        case "chapter_bumper": {
            const p = ChapterBumperPropsSchema.parse(input.props);
            const cardW = isPortrait ? 920 : 1280;
            const html = wrapHyperframesDocument({
                width,
                height,
                durationSeconds: dur,
                styles: `
          .cb-stage {
            position: absolute;
            left: 50%;
            top: 50%;
            transform: translate(-50%, -50%);
            width: ${cardW}px;
            display: flex;
            flex-direction: column;
            align-items: center;
            text-align: center;
            gap: 18px;
            padding: ${isPortrait ? "56px 44px" : "56px 72px"};
            border-radius: 32px;
            background: ${palette.surface};
            border: 1.5px solid ${palette.surfaceBorder};
            box-shadow: ${palette.shadow};
          }
          .cb-tag {
            font-size: 24px;
            font-weight: 800;
            letter-spacing: 0.18em;
            text-transform: uppercase;
            color: ${palette.accent};
          }
          .cb-rule { width: 160px; height: 6px; border-radius: 999px; background: ${palette.accent}; transform-origin: center; }
          .cb-title { font-size: ${isPortrait ? 64 : 74}px; font-weight: 900; color: ${palette.text}; line-height: 1.08; }
          .cb-sub { font-size: ${isPortrait ? 32 : 34}px; font-weight: 500; color: ${palette.muted}; line-height: 1.3; }
        `,
                bodyHtml: `
          <div class="cb-stage clip" data-start="0" data-duration="${dur.toFixed(2)}" data-track-index="0" id="cb-card">
            ${p.tag ? `<div class="cb-tag" id="cb-tag">${escapeHtml(p.tag)}</div>` : ""}
            <div class="cb-rule" id="cb-rule"></div>
            <div class="cb-title" id="cb-title">${escapeHtml(p.title)}</div>
            ${p.subtitle ? `<div class="cb-sub" id="cb-sub">${escapeHtml(p.subtitle)}</div>` : ""}
          </div>
        `,
                timelineScript: `
          tl.fromTo("#cb-card", { opacity: 0, scale: 0.92 }, { opacity: 1, scale: 1, duration: 0.45, ease: "power3.out" }, 0);
          ${p.tag ? 'tl.fromTo("#cb-tag", { opacity: 0, y: -14 }, { opacity: 1, y: 0, duration: 0.35 }, 0.1);' : ""}
          tl.fromTo("#cb-rule", { scaleX: 0 }, { scaleX: 1, duration: 0.45, ease: "power3.out" }, 0.14);
          tl.fromTo("#cb-title", { opacity: 0, y: 20 }, { opacity: 1, y: 0, duration: 0.45, ease: "power3.out" }, 0.22);
          ${p.subtitle ? 'tl.fromTo("#cb-sub", { opacity: 0, y: 14 }, { opacity: 1, y: 0, duration: 0.35 }, 0.38);' : ""}
          tl.to("#cb-card", { opacity: 0, scale: 1.04, duration: 0.38, ease: "power2.in" }, ${exitStart.toFixed(2)});
        `,
            });
            return { html, width, height };
        }
    }
}
