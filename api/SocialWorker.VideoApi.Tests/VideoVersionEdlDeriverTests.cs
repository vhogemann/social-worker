using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using Xunit;

namespace SocialWorker.VideoApi.Tests;

public sealed class VideoVersionEdlDeriverTests
{
    private readonly VideoVersionEdlDeriver _deriver = new();

    private static VideoEdl CreateSourceEdl(
        Guid clipA,
        Guid clipB,
        Guid chartAssetId,
        Guid linkCardAssetId,
        Guid imageAssetId)
    {
        return new VideoEdl
        {
            AspectRatio = "16:9",
            FramingMode = "crop",
            TargetDurationSeconds = 120,
            Segments =
            [
                new VideoEdlSegment { Id = "seg-1", ClipId = clipA, SourceStart = 0.0, SourceEnd = 10.0, Label = "Intro" },
                new VideoEdlSegment { Id = "seg-2", ClipId = clipA, SourceStart = 12.0, SourceEnd = 22.0, Label = "Middle" },
                new VideoEdlSegment { Id = "seg-3", ClipId = clipB, SourceStart = 5.0, SourceEnd = 15.0, Label = "Outro" }
            ],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov-early",
                    MediaAssetId = imageAssetId,
                    Kind = "generated_image",
                    TimelineStart = 2.0,
                    TimelineEnd = 6.0,
                    Layout = "pip_bottom_right"
                },
                new VideoEdlOverlay
                {
                    Id = "ov-chart",
                    MediaAssetId = chartAssetId,
                    Kind = "chart",
                    TimelineStart = 12.0,
                    TimelineEnd = 18.0,
                    Layout = "pip_top_right"
                },
                new VideoEdlOverlay
                {
                    Id = "ov-link",
                    MediaAssetId = linkCardAssetId,
                    Kind = "link_card",
                    TimelineStart = 22.0,
                    TimelineEnd = 27.0,
                    Layout = "pip_bottom_right"
                }
            ],
            TextOverlays =
            [
                new VideoEdlTextOverlay { Id = "txt-1", Text = "Hook", TimelineStart = 11.0, TimelineEnd = 16.0 },
                new VideoEdlTextOverlay { Id = "txt-out", Text = "Early", TimelineStart = 1.0, TimelineEnd = 3.0 }
            ],
            Captions = new VideoEdlCaptionSettings
            {
                Enabled = true,
                Style = "clean",
                Position = "bottom",
                CueOverrides = [new VideoEdlCaptionCueOverride { Index = 0, Text = "Edited cue" }]
            }
        };
    }

    [Fact]
    public void Derive_FullClone_PreservesSegmentsOverlaysAndCueOverrides()
    {
        var clipA = Guid.NewGuid();
        var clipB = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var source = CreateSourceEdl(clipA, clipB, chartId, linkId, imageId);

        var derived = _deriver.Derive(source, new DeriveVersionEdlOptions(
            VideoAspectRatio.Landscape16x9,
            VideoFramingMode.BlurPad,
            TargetDurationSeconds: 180,
            EnableWordHighlightCaptions: false));

        Assert.Equal("16:9", derived.AspectRatio);
        Assert.Equal("blur_pad", derived.FramingMode);
        Assert.Equal(180, derived.TargetDurationSeconds);
        Assert.Equal(3, derived.Segments.Count);
        Assert.Equal(3, derived.Overlays.Count);
        Assert.Equal("pip_top_right", derived.Overlays[1].Layout);
        Assert.Single(derived.Captions.CueOverrides);
    }

    [Fact]
    public void Derive_SegmentIdsSubset_RemapsOverlaysAndResetsCueOverrides()
    {
        var clipA = Guid.NewGuid();
        var clipB = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var source = CreateSourceEdl(clipA, clipB, chartId, linkId, imageId);

        var derived = _deriver.Derive(source, new DeriveVersionEdlOptions(
            VideoAspectRatio.Landscape16x9,
            VideoFramingMode.Crop,
            TargetDurationSeconds: 60,
            SegmentIds: ["seg-2"]));

        Assert.Single(derived.Segments);
        Assert.Equal(clipA, derived.Segments[0].ClipId);
        Assert.Equal(12.0, derived.Segments[0].SourceStart);
        Assert.Equal(22.0, derived.Segments[0].SourceEnd);

        var chartOverlay = Assert.Single(derived.Overlays);
        Assert.Equal(chartId, chartOverlay.MediaAssetId);
        Assert.Equal(2.0, chartOverlay.TimelineStart, 2);
        Assert.Equal(8.0, chartOverlay.TimelineEnd, 2);

        var textOverlay = Assert.Single(derived.TextOverlays);
        Assert.Equal("Hook", textOverlay.Text);
        Assert.Equal(1.0, textOverlay.TimelineStart, 2);
        Assert.Equal(6.0, textOverlay.TimelineEnd, 2);

        Assert.Empty(derived.Captions.CueOverrides);
    }

    [Fact]
    public void Derive_TimeRangeAcrossClipBoundary_SlicesSegmentsAndDropsOutOfRangeOverlays()
    {
        var clipA = Guid.NewGuid();
        var clipB = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var source = CreateSourceEdl(clipA, clipB, chartId, linkId, imageId);

        var derived = _deriver.Derive(source, new DeriveVersionEdlOptions(
            VideoAspectRatio.Landscape16x9,
            VideoFramingMode.Crop,
            TargetDurationSeconds: 30,
            SourceTimelineStart: 15.0,
            SourceTimelineEnd: 25.0));

        Assert.Equal(2, derived.Segments.Count);
        Assert.Equal(clipA, derived.Segments[0].ClipId);
        Assert.Equal(17.0, derived.Segments[0].SourceStart, 2);
        Assert.Equal(22.0, derived.Segments[0].SourceEnd, 2);
        Assert.Equal(clipB, derived.Segments[1].ClipId);
        Assert.Equal(5.0, derived.Segments[1].SourceStart, 2);
        Assert.Equal(10.0, derived.Segments[1].SourceEnd, 2);

        Assert.DoesNotContain(derived.Overlays, o => o.MediaAssetId == imageId);
        var chartOverlay = Assert.Single(derived.Overlays, o => o.MediaAssetId == chartId);
        Assert.Equal(0.0, chartOverlay.TimelineStart, 2);
        Assert.Equal(3.0, chartOverlay.TimelineEnd, 2);

        var linkOverlay = Assert.Single(derived.Overlays, o => o.MediaAssetId == linkId);
        Assert.Equal(7.0, linkOverlay.TimelineStart, 2);
        Assert.Equal(10.0, linkOverlay.TimelineEnd, 2);
    }

    [Fact]
    public void Derive_ExplicitSegments_CarriesMatchingOverlays()
    {
        var clipA = Guid.NewGuid();
        var clipB = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var source = CreateSourceEdl(clipA, clipB, chartId, linkId, imageId);

        var derived = _deriver.Derive(source, new DeriveVersionEdlOptions(
            VideoAspectRatio.Landscape16x9,
            VideoFramingMode.Crop,
            TargetDurationSeconds: 20,
            ExplicitSegments:
            [
                new VideoEdlSegment { Id = "custom-1", ClipId = clipB, SourceStart = 6.0, SourceEnd = 12.0, Label = "Cut" }
            ]));

        Assert.Single(derived.Segments);
        Assert.Equal(clipB, derived.Segments[0].ClipId);
        Assert.Equal(6.0, derived.Segments[0].SourceStart, 2);
        Assert.Equal(12.0, derived.Segments[0].SourceEnd, 2);

        var linkOverlay = Assert.Single(derived.Overlays);
        Assert.Equal(linkId, linkOverlay.MediaAssetId);
        Assert.Equal(1.0, linkOverlay.TimelineStart, 2);
        Assert.Equal(6.0, linkOverlay.TimelineEnd, 2);
        Assert.Empty(derived.Captions.CueOverrides);
    }

    [Fact]
    public void Derive_Portrait9x16FromLandscape_PromotesTextRichPipAndEnablesWordHighlightCaptions()
    {
        var clipA = Guid.NewGuid();
        var clipB = Guid.NewGuid();
        var chartId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var imageId = Guid.NewGuid();
        var source = CreateSourceEdl(clipA, clipB, chartId, linkId, imageId);

        var derived = _deriver.Derive(source, new DeriveVersionEdlOptions(
            VideoAspectRatio.Portrait9x16,
            VideoFramingMode.Crop,
            TargetDurationSeconds: 45,
            EnableWordHighlightCaptions: true,
            AssetKindsById: new Dictionary<Guid, VideoVisualAssetKind>
            {
                [chartId] = VideoVisualAssetKind.Chart,
                [linkId] = VideoVisualAssetKind.LinkCard,
                [imageId] = VideoVisualAssetKind.GeneratedImage
            }));

        Assert.Equal("9:16", derived.AspectRatio);
        Assert.Equal("split_top", derived.Overlays.Single(o => o.MediaAssetId == chartId).Layout);
        Assert.Equal("split_top", derived.Overlays.Single(o => o.MediaAssetId == linkId).Layout);
        Assert.Equal("pip_bottom_right", derived.Overlays.Single(o => o.MediaAssetId == imageId).Layout);

        Assert.True(derived.Captions.Enabled);
        Assert.Equal("word_highlight", derived.Captions.Style);
        Assert.Equal("bottom", derived.Captions.Position);
        Assert.Equal(3, derived.Captions.MaxWordsPerCue);
    }
}
