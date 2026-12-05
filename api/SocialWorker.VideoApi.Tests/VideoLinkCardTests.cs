using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;

namespace SocialWorker.VideoApi.Tests;

public class VideoLinkCardTests
{
    [Fact]
    public void VideoOverlayLayoutGuide_RecommendsLowerThirdForCompactAndSplitFullscreenForLargeLinkCard()
    {
        var compactPortrait = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1200,
            350,
            VideoVisualAssetKind.LinkCard,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal(["lower_third", "split_top"], compactPortrait.RecommendedLayouts);
        Assert.Contains("lower_third", compactPortrait.VisibilityWarning);

        var largePortrait = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            1000,
            780,
            VideoVisualAssetKind.LinkCard,
            VideoAspectRatio.Portrait9x16);

        Assert.Equal(["fullscreen", "split_top"], largePortrait.RecommendedLayouts);
        Assert.Contains("fullscreen", largePortrait.VisibilityWarning);
    }
}
