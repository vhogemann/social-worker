using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Tests;

public class VideoEdlValidatorTests
{
    private readonly VideoEdlValidator _validator = new();

    [Fact]
    public void Validate_AcceptsValidEdlAndComputesDuration()
    {
        var assetId = Guid.NewGuid();
        var edl = new VideoEdl
        {
            SchemaVersion = 1,
            AspectRatio = "16:9",
            FramingMode = "crop",
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", SourceStart = 1.0, SourceEnd = 11.0 },
                new VideoEdlSegment { Id = "seg_02", SourceStart = 15.0, SourceEnd = 20.0 }
            ],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov_01",
                    MediaAssetId = assetId,
                    TimelineStart = 2.0,
                    TimelineEnd = 7.0,
                    Layout = "pip_top_right",
                    Transition = "fade",
                    TransitionDurationMs = 250
                }
            ]
        };

        var result = _validator.Validate(edl, 25.0, new HashSet<Guid> { assetId });

        Assert.True(result.IsValid);
        Assert.Equal(15.0, result.EstimatedDurationSeconds);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_RejectsInvalidOverlayBoundsAndUnknownAsset()
    {
        var edl = new VideoEdl
        {
            SchemaVersion = 1,
            AspectRatio = "16:9",
            FramingMode = "crop",
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 5.0 }
            ],
            Overlays =
            [
                new VideoEdlOverlay
                {
                    Id = "ov_01",
                    MediaAssetId = Guid.NewGuid(),
                    TimelineStart = 1.0,
                    TimelineEnd = 8.0,
                    Layout = "invalid_layout"
                }
            ]
        };

        var result = _validator.Validate(edl, 5.0, new HashSet<Guid>());

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("invalid layout"));
        Assert.Contains(result.Errors, e => e.Contains("exceeds edited timeline duration"));
        Assert.Contains(result.Errors, e => e.Contains("unknown mediaAssetId"));
    }

    [Fact]
    public void Validate_RejectsSegmentBeyondSourceDuration()
    {
        var edl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 12.0 }
            ]
        };

        var result = _validator.Validate(edl, 10.0);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("exceeds source duration"));
    }

    [Fact]
    public void Validate_MultiClipOverloadValidatesClipIdsDurationsAndSegmentFramingMode()
    {
        var clip1 = Guid.NewGuid();
        var clip2 = Guid.NewGuid();
        var unknownClip = Guid.NewGuid();
        var durations = new Dictionary<Guid, double>
        {
            [clip1] = 10.0,
            [clip2] = 6.0
        };

        var validEdl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", ClipId = clip1, SourceStart = 0.0, SourceEnd = 9.0 },
                new VideoEdlSegment { Id = "seg_02", ClipId = clip2, SourceStart = 1.0, SourceEnd = 5.5, FramingMode = "blur_pad" }
            ]
        };

        var validResult = _validator.Validate(validEdl, durations, clip1);
        Assert.True(validResult.IsValid);
        Assert.Equal(13.5, validResult.EstimatedDurationSeconds, 3);

        var invalidEdl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", ClipId = unknownClip, SourceStart = 0.0, SourceEnd = 2.0 },
                new VideoEdlSegment { Id = "seg_02", ClipId = clip2, SourceStart = 0.0, SourceEnd = 8.0, FramingMode = "stretch" }
            ]
        };

        var invalidResult = _validator.Validate(invalidEdl, durations, clip1);
        Assert.False(invalidResult.IsValid);
        Assert.Contains(invalidResult.Errors, e => e.Contains("unknown or unready clip"));
        Assert.Contains(invalidResult.Errors, e => e.Contains("exceeds clip"));
        Assert.Contains(invalidResult.Errors, e => e.Contains("framingMode"));
    }
}
