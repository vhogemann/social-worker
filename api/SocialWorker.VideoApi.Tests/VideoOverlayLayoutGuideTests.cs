using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;

namespace SocialWorker.VideoApi.Tests;

public class VideoOverlayLayoutGuideTests
{
    [Fact]
    public void ComputeAssetDisplayHint_PortraitDiagram_WarnsOnSmallPipAndRecommendsFullscreenOrSplitTop()
    {
        var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1200,
            675,
            VideoVisualAssetKind.Diagram,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal("landscape", hint.Orientation);
        Assert.Equal("1080x1920", hint.Canvas);
        Assert.Equal("1080x608", hint.Fullscreen);
        Assert.Equal("1080x608", hint.SplitTop);
        Assert.Equal("498x280", hint.Pip);
        Assert.Equal(["fullscreen", "split_top"], hint.RecommendedLayouts);
        Assert.NotNull(hint.VisibilityWarning);
        Assert.Contains("498x280px", hint.VisibilityWarning);
        Assert.Contains("fullscreen", hint.VisibilityWarning);
    }

    [Fact]
    public void ComputeAssetDisplayHint_PortraitSquareChart_WarnsOnPipReadability()
    {
        var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1080,
            1080,
            VideoVisualAssetKind.Chart,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal("square", hint.Orientation);
        Assert.Equal("1080x1080", hint.Fullscreen);
        Assert.Equal("864x864", hint.SplitTop);
        Assert.Equal("498x498", hint.Pip);
        Assert.Equal(["fullscreen", "split_top"], hint.RecommendedLayouts);
        Assert.NotNull(hint.VisibilityWarning);
        Assert.Contains("498x498px", hint.VisibilityWarning);
    }

    [Fact]
    public void ComputeAssetDisplayHint_LandscapeImage_WarnsWhenShortEdgeUnder420()
    {
        var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1920,
            1080,
            VideoVisualAssetKind.GeneratedImage,
            VideoAspectRatio.Landscape16x9);

        Assert.Equal("landscape", hint.Orientation);
        Assert.Equal("1920x1080", hint.Canvas);
        Assert.Equal("1920x1080", hint.Fullscreen);
        Assert.Equal("730x410", hint.Pip);
        Assert.Equal(["fullscreen", "split_top", "pip_top_right", "pip_bottom_right"], hint.RecommendedLayouts);
        Assert.NotNull(hint.VisibilityWarning);
        Assert.Contains("730x410px", hint.VisibilityWarning);
    }

    [Fact]
    public void ComputeAssetDisplayHint_PortraitTemplateCard_RecommendsFullscreenOrSplitTopAndWarnsOnPip()
    {
        var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1080,
            1080,
            VideoVisualAssetKind.TemplateCard,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal("square", hint.Orientation);
        Assert.Equal("1080x1080", hint.Fullscreen);
        Assert.Equal("864x864", hint.SplitTop);
        Assert.Equal("498x498", hint.Pip);
        Assert.Equal(["fullscreen", "split_top"], hint.RecommendedLayouts);
        Assert.NotNull(hint.VisibilityWarning);
        Assert.Contains("498x498px", hint.VisibilityWarning);
    }

    [Fact]
    public void ComputeAssetDisplayHint_PortraitCodeBlock_RecommendsFullscreenOrSplitTopAndWarnsOnPip()
    {
        var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            960,
            640,
            VideoVisualAssetKind.CodeBlock,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal(["fullscreen", "split_top"], hint.RecommendedLayouts);
        Assert.NotNull(hint.VisibilityWarning);
        Assert.Contains("pip_top_right", hint.VisibilityWarning);
    }

    [Theory]
    [InlineData(VideoAspectRatio.Portrait9x16, "9:16, 1080x1920px", "498x576px", "1080x864px", "972x384px")]
    [InlineData(VideoAspectRatio.Landscape16x9, "16:9, 1920x1080px", "730x454px", "1920x486px", "1652x238px")]
    public void BuildPromptLayoutGuide_ListsAllFiveModesAndExactCanvasBounds(
        VideoAspectRatio aspectRatio,
        string expectedCanvas,
        string expectedPipBounds,
        string expectedSplitBounds,
        string expectedLowerThirdBounds)
    {
        var guide = VideoOverlayLayoutGuide.BuildPromptLayoutGuide(aspectRatio);

        Assert.Contains("fullscreen", guide);
        Assert.Contains("split_top", guide);
        Assert.Contains("pip_top_right", guide);
        Assert.Contains("pip_bottom_right", guide);
        Assert.Contains("lower_third", guide);
        Assert.Contains(expectedCanvas, guide);
        Assert.Contains(expectedPipBounds, guide);
        Assert.Contains(expectedSplitBounds, guide);
        Assert.Contains(expectedLowerThirdBounds, guide);
    }
}
