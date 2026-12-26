using SocialWorker.VideoApi.Data.Entities;

namespace SocialWorker.VideoApi.Features.Agent;

public sealed record OverlayRenderedSize(int Width, int Height)
{
    public string Label => $"{Width}x{Height}";
}

public sealed record AssetDisplayHint(
    string Orientation,
    string Canvas,
    string Fullscreen,
    string SplitTop,
    string Pip,
    string LowerThird,
    IReadOnlyList<string> RecommendedLayouts,
    string? VisibilityWarning);

public static class VideoOverlayLayoutGuide
{
    public static (int Width, int Height) GetCanvasDimensions(VideoAspectRatio aspectRatio)
        => aspectRatio == VideoAspectRatio.Portrait9x16 ? (1080, 1920) : (1920, 1080);

    public static OverlayRenderedSize FitInside(int srcWidth, int srcHeight, int maxWidth, int maxHeight)
    {
        var w = srcWidth > 0 ? srcWidth : maxWidth;
        var h = srcHeight > 0 ? srcHeight : maxHeight;
        var scale = Math.Min(maxWidth / (double)w, maxHeight / (double)h);
        var fittedW = TruncEven((int)Math.Round(w * scale, MidpointRounding.AwayFromZero));
        var fittedH = TruncEven((int)Math.Round(h * scale, MidpointRounding.AwayFromZero));
        return new OverlayRenderedSize(Math.Max(2, fittedW), Math.Max(2, fittedH));
    }

    public static AssetDisplayHint ComputeAssetDisplayHint(
        int assetWidth,
        int assetHeight,
        VideoVisualAssetKind kind,
        VideoAspectRatio projectAspectRatio)
    {
        var (canvasW, canvasH) = GetCanvasDimensions(projectAspectRatio);
        var isPortrait = projectAspectRatio == VideoAspectRatio.Portrait9x16;

        var orientation = assetHeight > assetWidth
            ? "portrait"
            : assetWidth > assetHeight
                ? "landscape"
                : "square";

        var splitBoxH = RoundEven(canvasH * 0.45);
        var pipBoxW = RoundEven(canvasW * (isPortrait ? 0.46 : 0.38));
        var pipBoxH = RoundEven(canvasH * (isPortrait ? 0.30 : 0.42));
        var lowerBoxW = RoundEven(canvasW * (isPortrait ? 0.90 : 0.86));
        var lowerBoxH = RoundEven(canvasH * (isPortrait ? 0.20 : 0.22));

        var fsSize = FitInside(assetWidth, assetHeight, canvasW, canvasH);
        var splitSize = FitInside(assetWidth, assetHeight, canvasW, splitBoxH);
        var pipSize = FitInside(assetWidth, assetHeight, pipBoxW, pipBoxH);
        var lowerSize = FitInside(assetWidth, assetHeight, lowerBoxW, lowerBoxH);

        var isMotionGraphic = kind == VideoVisualAssetKind.MotionGraphic;
        var isTextRichOverlay = kind is VideoVisualAssetKind.Chart
            or VideoVisualAssetKind.Diagram
            or VideoVisualAssetKind.TemplateCard
            or VideoVisualAssetKind.CodeBlock
            or VideoVisualAssetKind.LinkCard;
        var isCompactBanner = kind == VideoVisualAssetKind.LinkCard && assetWidth > assetHeight * 2;
        IReadOnlyList<string> recommendedLayouts = isMotionGraphic
            ? ["fullscreen_transparent", "lower_third", "split_top"]
            : isCompactBanner
                ? ["lower_third", "split_top"]
                : isTextRichOverlay
                    ? ["fullscreen", "split_top"]
                    : ["fullscreen", "split_top", "pip_top_right", "pip_bottom_right"];

        var canvasLabel = $"{canvasW}x{canvasH}";
        string? warning = null;
        if (isMotionGraphic)
        {
            warning = null;
        }
        else if (isCompactBanner && (pipSize.Width < 500 || pipSize.Height < 140))
        {
            warning = $"In pip_top_right/pip_bottom_right this compact LinkCard renders at only {pipSize.Label}px on {canvasLabel}. Use 'lower_third' ({lowerSize.Label}px) or 'split_top' ({splitSize.Label}px) instead.";
        }
        else if (isTextRichOverlay && (pipSize.Width < 600 || pipSize.Height < 360))
        {
            warning = $"In pip_top_right/pip_bottom_right this {kind} renders at only {pipSize.Label}px on {canvasLabel} (too small for readable text/labels). Use 'fullscreen' ({fsSize.Label}px) or 'split_top' ({splitSize.Label}px) instead.";
        }
        else if (!isTextRichOverlay && Math.Min(pipSize.Width, pipSize.Height) < 420)
        {
            warning = $"In pip_top_right/pip_bottom_right this image renders at {pipSize.Label}px on {canvasLabel}. Use 'fullscreen' ({fsSize.Label}px) or 'split_top' ({splitSize.Label}px) if fine details matter.";
        }

        return new AssetDisplayHint(
            Orientation: orientation,
            Canvas: canvasLabel,
            Fullscreen: fsSize.Label,
            SplitTop: splitSize.Label,
            Pip: pipSize.Label,
            LowerThird: lowerSize.Label,
            RecommendedLayouts: recommendedLayouts,
            VisibilityWarning: warning);
    }

    public static string BuildPromptLayoutGuide(VideoAspectRatio aspectRatio)
    {
        var (w, h) = GetCanvasDimensions(aspectRatio);
        var isPortrait = aspectRatio == VideoAspectRatio.Portrait9x16;
        var ratioLabel = isPortrait ? "9:16" : "16:9";
        var splitH = RoundEven(h * 0.45);
        var pipW = RoundEven(w * (isPortrait ? 0.46 : 0.38));
        var pipH = RoundEven(h * (isPortrait ? 0.30 : 0.42));
        var pipWPercent = isPortrait ? "46%" : "38%";
        var pipHPercent = isPortrait ? "30%" : "42%";
        var lowerW = RoundEven(w * (isPortrait ? 0.90 : 0.86));
        var lowerH = RoundEven(h * (isPortrait ? 0.20 : 0.22));
        var lowerWPercent = isPortrait ? "90%" : "86%";
        var lowerHPercent = isPortrait ? "20%" : "22%";

        var orientationAdvice = isPortrait
            ? "- For 9:16 vertical video, prefer `flowchart TD` (top-down) over wide `flowchart LR` when creating multi-step Mermaid diagrams so boxes stay large and legible."
            : "- Match chart/diagram aspect ratios to 16:9 when using fullscreen or split_top.";

        return string.Join(Environment.NewLine,
            $"Overlay Anchor Modes & Visibility Guide (Canvas: {ratioLabel}, {w}x{h}px):",
            $"- `fullscreen`: 100% W x 100% H (up to {w}x{h}px, dark backdrop). Best for elaborate Mermaid diagrams, labeled charts, social template cards, code blocks, detailed illustrations, and full-bleed B-roll.",
            $"- `fullscreen_transparent`: 100% W x 100% H (up to {w}x{h}px, transparent alpha background with no dark backdrop). REQUIRED default for animated MotionGraphic WebM overlays (animated lower-thirds, stat counters, kinetic callouts, growing bar charts, code reveals, chapter bumpers).",
            $"- `split_top`: 100% W x 45% H (up to {w}x{splitH}px, top panel with dark backdrop, speaker remains visible below). Best for medium charts/flowcharts/cards/code blocks when keeping the speaker on screen while preserving full width.",
            $"- `pip_top_right` / `pip_bottom_right`: compact corner box (up to {pipWPercent} W x {pipHPercent} H, max {pipW}x{pipH}px). ONLY for simple icons, bold single-subject photos, or minimal callouts. Do NOT use for detailed diagrams, social template cards, or text-heavy charts.",
            $"- `lower_third`: wide short bottom banner (up to {lowerWPercent} W x {lowerHPercent} H, max {lowerW}x{lowerH}px). ONLY for wide horizontal banners/captions; too short for tall charts, cards, or multi-row diagrams.",
            orientationAdvice);
    }

    public static bool ShouldPromotePipToSplitTop(
        VideoVisualAssetKind? assetKind,
        string? overlayKindText,
        VideoAspectRatio targetAspectRatio)
    {
        if (targetAspectRatio != VideoAspectRatio.Portrait9x16)
        {
            return false;
        }

        if (assetKind is VideoVisualAssetKind.Chart
            or VideoVisualAssetKind.Diagram
            or VideoVisualAssetKind.TemplateCard
            or VideoVisualAssetKind.CodeBlock
            or VideoVisualAssetKind.LinkCard)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(overlayKindText))
        {
            return false;
        }

        var normalized = overlayKindText.Trim().ToLowerInvariant();
        return normalized is "chart"
            or "diagram"
            or "template"
            or "templatecard"
            or "template_card"
            or "code"
            or "codeblock"
            or "code_block"
            or "link"
            or "linkcard"
            or "link_card";
    }

    private static int RoundEven(double value)
    {
        var n = (int)Math.Round(value, MidpointRounding.AwayFromZero);
        return n % 2 == 0 ? n : n + 1;
    }

    private static int TruncEven(int value)
    {
        var even = (value / 2) * 2;
        return even > 0 ? even : 2;
    }
}
