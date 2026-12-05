using System;
using System.Collections.Generic;
using System.Reflection;
using SkiaSharp;

namespace SocialWorker.VisualClients.CodeImages;

public sealed record CodeRenderOptions(
    float FontSize = 14f,
    int MinWidth = 460,
    int MaxWidth = 1200,
    string? Title = null,
    bool ShowWindowControls = false);

public sealed class CodeImageRenderer : IDisposable
{
    private const float BaseFontSize = 14f;
    private const float LineHeightMultiplier = 1.6f;
    private const float BaseHorizontalPadding = 24f;
    private const float BaseVerticalPadding = 20f;
    private const float BaseFooterPadding = 16f;
    private const float BaseLineNumWidth = 34f;
    private const float BaseWatermarkFontSize = 10f;
    private const float BaseWatermarkInset = 12f;
    private const float BaseWatermarkBaselineOffset = 2f;
    private const float MinCornerRadius = 8f;
    private const float MaxCornerRadius = 28f;
    private const float CornerRadiusRatio = 0.06f;

    private readonly SKTypeface _typeface;

    public CodeImageRenderer()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceName = "SocialWorker.VisualClients.CodeImages.Fonts.JetBrainsMono-Regular.ttf";
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded font resource not found: {resourceName}");
        _typeface = SKTypeface.FromStream(stream);
    }

    public byte[] Render(CodeBlock block, CodeTheme theme)
        => Render(block, theme, null);

    public byte[] Render(CodeBlock block, CodeTheme theme, CodeRenderOptions? options)
    {
        var resolved = options ?? new CodeRenderOptions();
        var fontSize = resolved.FontSize > 0 ? resolved.FontSize : BaseFontSize;
        var scale = fontSize / BaseFontSize;
        var horizontalPadding = BaseHorizontalPadding * scale;
        var verticalPadding = BaseVerticalPadding * scale;
        var footerPadding = BaseFooterPadding * scale;
        var lineNumWidth = BaseLineNumWidth * scale;
        var watermarkFontSize = BaseWatermarkFontSize * scale;
        var watermarkInset = BaseWatermarkInset * scale;
        var watermarkBaselineOffset = BaseWatermarkBaselineOffset * scale;

        var hasHeader = resolved.ShowWindowControls || !string.IsNullOrWhiteSpace(resolved.Title);
        var headerHeight = hasHeader ? fontSize * 2.2f : 0f;

        var code = block.Code.Replace("\t", "    ");
        var runs = CodeTokenizer.Tokenize(code, block.Language, theme);
        var lines = SplitRunsIntoLines(runs);

        using var measureFont = MakeTextFont(fontSize);
        var charWidth = measureFont.MeasureText("M");
        var fontMetrics = measureFont.Metrics;
        var ascent = -fontMetrics.Ascent;
        var lineHeight = (float)Math.Ceiling((ascent + fontMetrics.Descent + fontMetrics.Leading) * LineHeightMultiplier);

        var maxLineChars = 0;
        foreach (var line in lines)
        {
            var lineLen = 0;
            foreach (var run in line) lineLen += run.Text.Length;
            if (lineLen > maxLineChars) maxLineChars = lineLen;
        }

        var textAreaWidth = maxLineChars * charWidth;
        var contentWidth = lineNumWidth + textAreaWidth + horizontalPadding * 2;
        var minWidth = Math.Max(100, resolved.MinWidth);
        var maxWidth = Math.Max(minWidth, resolved.MaxWidth);
        var canvasWidth = (int)Math.Clamp(Math.Ceiling(contentWidth), minWidth, maxWidth);
        var canvasHeight = (int)Math.Ceiling(headerHeight + verticalPadding + lines.Count * lineHeight + verticalPadding + footerPadding);

        using var bitmap = new SKBitmap(canvasWidth, canvasHeight);
        using var canvas = new SKCanvas(bitmap);

        canvas.Clear(SKColors.Transparent);

        DrawBackground(canvas, theme, canvasWidth, canvasHeight);
        if (hasHeader)
        {
            DrawHeader(canvas, theme, canvasWidth, canvasHeight, headerHeight, fontSize, horizontalPadding, resolved);
        }
        DrawCode(canvas, lines, theme, measureFont, fontSize, lineHeight, ascent, headerHeight, horizontalPadding, verticalPadding, lineNumWidth);
        DrawWatermark(canvas, theme, canvasWidth, canvasHeight, watermarkFontSize, watermarkInset, watermarkBaselineOffset, block.Language);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawBackground(SKCanvas canvas, CodeTheme theme, int width, int height)
    {
        var cornerRadius = CalculateCornerRadius(width, height);
        using var bgPaint = new SKPaint { Color = theme.Background, IsAntialias = true };
        canvas.DrawRoundRect(new SKRoundRect(new SKRect(0, 0, width, height), cornerRadius), bgPaint);
    }

    private void DrawHeader(
        SKCanvas canvas,
        CodeTheme theme,
        int canvasWidth,
        int canvasHeight,
        float headerHeight,
        float fontSize,
        float horizontalPadding,
        CodeRenderOptions options)
    {
        var cornerRadius = CalculateCornerRadius(canvasWidth, canvasHeight);
        using var clipPath = new SKPath();
        clipPath.AddRoundRect(new SKRoundRect(new SKRect(0, 0, canvasWidth, canvasHeight), cornerRadius));

        canvas.Save();
        canvas.ClipPath(clipPath);
        using var chromePaint = new SKPaint { Color = theme.ChromeBackground, IsAntialias = true };
        canvas.DrawRect(new SKRect(0, 0, canvasWidth, headerHeight), chromePaint);
        canvas.Restore();

        var centerY = headerHeight / 2f;
        var nextX = horizontalPadding;

        if (options.ShowWindowControls)
        {
            var dotRadius = fontSize * 0.34f;
            var dotGap = dotRadius * 2.7f;
            SKColor[] dotColors = [theme.DotClose, theme.DotMinimize, theme.DotExpand];
            for (var i = 0; i < dotColors.Length; i++)
            {
                using var dotPaint = MakePaint(dotColors[i]);
                canvas.DrawCircle(nextX + dotRadius + i * dotGap, centerY, dotRadius, dotPaint);
            }
            nextX += dotRadius * 2f + dotGap * 2.5f;
        }

        if (!string.IsNullOrWhiteSpace(options.Title))
        {
            using var titleFont = MakeTextFont(fontSize * 0.72f);
            using var titlePaint = MakePaint(theme.LineNumberText);
            var titleMetrics = titleFont.Metrics;
            var titleY = centerY + (-titleMetrics.Ascent - titleMetrics.Descent) / 2f;
            canvas.DrawText(options.Title.Trim(), nextX, titleY, SKTextAlign.Left, titleFont, titlePaint);
        }
    }

    private static float CalculateCornerRadius(int width, int height)
    {
        var scaled = MathF.Min(width, height) * CornerRadiusRatio;
        return Math.Clamp(scaled, MinCornerRadius, MaxCornerRadius);
    }

    private void DrawCode(
        SKCanvas canvas,
        List<List<ColoredRun>> lines,
        CodeTheme theme,
        SKFont measureFont,
        float fontSize,
        float lineHeight,
        float ascent,
        float headerHeight,
        float horizontalPadding,
        float verticalPadding,
        float lineNumWidth)
    {
        var codeLeft = horizontalPadding + lineNumWidth;
        var baselineY = headerHeight + verticalPadding + ascent;
        var scale = fontSize / BaseFontSize;

        for (int i = 0; i < lines.Count; i++)
        {
            var y = baselineY + i * lineHeight;

            using var numPaint = MakePaint(theme.LineNumberText);
            using var numFont = MakeTextFont(fontSize);
            var numText = (i + 1).ToString();
            var numWidth = numFont.MeasureText(numText);
            canvas.DrawText(numText, horizontalPadding + lineNumWidth - numWidth - 8f * scale, y, SKTextAlign.Left, numFont, numPaint);

            var x = codeLeft;
            foreach (var run in lines[i])
            {
                if (run.Text.Length == 0) continue;
                using var textPaint = MakePaint(run.Color);
                canvas.DrawText(run.Text, x, y, SKTextAlign.Left, measureFont, textPaint);
                x += measureFont.MeasureText(run.Text);
            }
        }
    }

    private void DrawWatermark(
        SKCanvas canvas,
        CodeTheme theme,
        int canvasWidth,
        int canvasHeight,
        float watermarkFontSize,
        float watermarkInset,
        float watermarkBaselineOffset,
        string language)
    {
        var watermark = string.IsNullOrWhiteSpace(language)
            ? "TEXT"
            : language.Trim().ToUpperInvariant();

        using var watermarkPaint = MakePaint(theme.DefaultText.WithAlpha(132));
        using var watermarkFont = MakeTextFont(watermarkFontSize);
        var watermarkWidth = watermarkFont.MeasureText(watermark);
        var x = canvasWidth - watermarkInset - watermarkWidth;
        var y = canvasHeight - watermarkInset - watermarkBaselineOffset;
        canvas.DrawText(watermark, x, y, SKTextAlign.Left, watermarkFont, watermarkPaint);
    }

    private SKFont MakeTextFont(float size) => new(_typeface, size);

    private static SKPaint MakePaint(SKColor color) => new()
    {
        Color = color,
        IsAntialias = true,
    };

    private static List<List<ColoredRun>> SplitRunsIntoLines(IReadOnlyList<ColoredRun> runs)
    {
        var lines = new List<List<ColoredRun>>();
        var current = new List<ColoredRun>();

        foreach (var run in runs)
        {
            var parts = run.Text.Split('\n');
            for (var i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length > 0)
                    current.Add(new ColoredRun(parts[i], run.Color));

                if (i < parts.Length - 1)
                {
                    lines.Add(current);
                    current = new List<ColoredRun>();
                }
            }
        }

        lines.Add(current);
        return lines;
    }

    public void Dispose() => _typeface.Dispose();
}
