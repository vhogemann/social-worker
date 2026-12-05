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

    [Fact]
    public void Validate_ValidatesTextOverlaysAndCaptionsSettings()
    {
        var validEdl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 10.0 }],
            TextOverlays =
            [
                new VideoEdlTextOverlay
                {
                    Id = "txt_01",
                    Text = "Key Takeaway",
                    Subtitle = "Benchmarks Q4",
                    TimelineStart = 1.0,
                    TimelineEnd = 4.0,
                    Preset = "callout",
                    Position = "top",
                    FontScale = 1.2,
                    Color = "#FFFFFF",
                    BackgroundColor = "#09090B",
                    BackgroundOpacity = 0.8
                }
            ],
            Captions = new VideoEdlCaptionSettings
            {
                Enabled = true,
                Style = "word_highlight",
                Position = "bottom",
                MaxWordsPerCue = 4,
                FontScale = 1.1,
                PrimaryColor = "#FFFFFF",
                HighlightColor = "#FACC15",
                CueOverrides = [new VideoEdlCaptionCueOverride { Index = 0, Text = "Fixed word" }]
            }
        };

        Assert.True(_validator.Validate(validEdl, 12.0).IsValid);

        var invalidEdl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 5.0 }],
            TextOverlays =
            [
                new VideoEdlTextOverlay
                {
                    Id = "txt_bad",
                    Text = "",
                    TimelineStart = 1.0,
                    TimelineEnd = 7.0,
                    Preset = "neon_banner",
                    Position = "diagonal",
                    Color = "red"
                }
            ],
            Captions = new VideoEdlCaptionSettings
            {
                Enabled = true,
                Style = "karaoke_3d",
                MaxWordsPerCue = 25,
                PrimaryColor = "white"
            }
        };

        var invalidRes = _validator.Validate(invalidEdl, 6.0);
        Assert.False(invalidRes.IsValid);
        Assert.Contains(invalidRes.Errors, e => e.Contains("must have non-empty text"));
        Assert.Contains(invalidRes.Errors, e => e.Contains("invalid preset"));
        Assert.Contains(invalidRes.Errors, e => e.Contains("invalid position"));
        Assert.Contains(invalidRes.Errors, e => e.Contains("exceeds edited timeline duration"));
        Assert.Contains(invalidRes.Errors, e => e.Contains("Invalid captions style"));
        Assert.Contains(invalidRes.Errors, e => e.Contains("maxWordsPerCue"));
    }
}
