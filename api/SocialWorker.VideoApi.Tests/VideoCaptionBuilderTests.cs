using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Tests;

public class VideoCaptionBuilderTests
{
    [Fact]
    public void BuildCaptionCues_ProjectsMultiClipWordsAppliesOverridesAndFormatsSrt()
    {
        var clip1 = Guid.NewGuid();
        var clip2 = Guid.NewGuid();

        var edl = new VideoEdl
        {
            Segments =
            [
                new VideoEdlSegment { Id = "seg_01", ClipId = clip2, SourceStart = 1.0, SourceEnd = 4.0 },
                new VideoEdlSegment { Id = "seg_02", ClipId = clip1, SourceStart = 5.0, SourceEnd = 8.0 }
            ],
            Captions = new VideoEdlCaptionSettings
            {
                Enabled = true,
                Style = "word_highlight",
                MaxWordsPerCue = 3,
                CueOverrides =
                [
                    new VideoEdlCaptionCueOverride { Index = 0, Text = "Linux booted fast" },
                    new VideoEdlCaptionCueOverride { Index = 1, Hidden = true }
                ]
            }
        };

        var transcripts = new Dictionary<Guid, TranscriptDocumentDto>
        {
            [clip1] = new(
                "t1.json",
                "en",
                10.0,
                "Before cut. Then next point.",
                [
                    new TranscriptSegmentDto(0, 0.0, 2.0, "Before cut.", []),
                    new TranscriptSegmentDto(
                        1,
                        5.2,
                        7.5,
                        "Then next point.",
                        [
                            new TranscriptWordDto("Then", 5.2, 5.6, 0.99),
                            new TranscriptWordDto("next", 5.7, 6.1, 0.99),
                            new TranscriptWordDto("point.", 6.2, 6.8, 0.99)
                        ])
                ]),
            [clip2] = new(
                "t2.json",
                "en",
                6.0,
                "Lynux budded fast",
                [
                    new TranscriptSegmentDto(
                        0,
                        1.1,
                        3.5,
                        "Lynux budded fast",
                        [
                            new TranscriptWordDto("Lynux", 1.1, 1.6, 0.8),
                            new TranscriptWordDto("budded", 1.7, 2.3, 0.8),
                            new TranscriptWordDto("fast", 2.4, 3.0, 0.9)
                        ])
                ])
        };

        var builder = new VideoCaptionBuilder();
        var cues = builder.BuildCaptionCues(edl, transcripts, clip1);

        Assert.Equal(2, cues.Count);
        Assert.Equal(0, cues[0].Index);
        Assert.True(cues[0].IsOverridden);
        Assert.False(cues[0].IsHidden);
        Assert.Equal("Linux booted fast", cues[0].Text);
        Assert.Equal(0.1, cues[0].Start, 3);
        Assert.Equal(2.0, cues[0].End, 3);
        Assert.Equal(3, cues[0].Words.Count);
        Assert.Equal("Linux", cues[0].Words[0].Word);

        Assert.Equal(1, cues[1].Index);
        Assert.True(cues[1].IsHidden);
        Assert.Equal(3.2, cues[1].Start, 3);
        Assert.Equal(4.8, cues[1].End, 3);

        var srt = builder.BuildSrt(cues);
        Assert.Contains("00:00:00,100 --> 00:00:02,000", srt);
        Assert.Contains("Linux booted fast", srt);
        Assert.DoesNotContain("Then next point.", srt);
    }

    [Fact]
    public void BuildCaptionCues_SplitsOnSentencePunctuationPauseAndSynthesizesWords()
    {
        var edl = new VideoEdl
        {
            Segments = [new VideoEdlSegment { Id = "seg_01", SourceStart = 0.0, SourceEnd = 6.0 }],
            Captions = new VideoEdlCaptionSettings { Enabled = true, MaxWordsPerCue = 6 }
        };

        var fallback = new TranscriptDocumentDto(
            "t.json",
            "en",
            6.0,
            "One two. Three four!",
            [
                new TranscriptSegmentDto(0, 0.2, 4.2, "One two. Three four!", [])
            ]);

        var builder = new VideoCaptionBuilder();
        var cues = builder.BuildCaptionCues(edl, new Dictionary<Guid, TranscriptDocumentDto>(), null, fallback);

        Assert.Equal(2, cues.Count);
        Assert.Equal("One two.", cues[0].Text);
        Assert.Equal("Three four!", cues[1].Text);
    }
}
