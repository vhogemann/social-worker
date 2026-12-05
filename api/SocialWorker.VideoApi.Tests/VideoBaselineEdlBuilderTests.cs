using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoBaselineEdlBuilderTests
{
    [Fact]
    public void BuildBaseline_TrimsSilencesWithLeadTrailPadding()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions
        {
            SilencePaddingLeadMs = 60,
            SilencePaddingTrailMs = 90
        }));

        var project = VideoProject.Create(
            Guid.NewGuid(),
            "Demo Video",
            aspectRatio: VideoAspectRatio.Portrait9x16,
            framingMode: VideoFramingMode.BlurPad,
            targetDurationSeconds: 180);

        var silences = new List<SilenceIntervalDto>
        {
            new(5.0, 8.0, 3.0),
            new(12.0, 12.2, 0.2)
        };

        var edl = builder.BuildBaseline(project, 20.0, silences, null);

        Assert.Equal("9:16", edl.AspectRatio);
        Assert.Equal("blur_pad", edl.FramingMode);
        Assert.Equal(180, edl.TargetDurationSeconds);
        Assert.Equal(2, edl.Segments.Count);
        Assert.Equal(0.0, edl.Segments[0].SourceStart);
        Assert.Equal(5.06, edl.Segments[0].SourceEnd, 3);
        Assert.Equal(7.91, edl.Segments[1].SourceStart, 3);
        Assert.Equal(20.0, edl.Segments[1].SourceEnd, 3);
    }

    [Fact]
    public void BuildBaseline_DetectsRetakesAndDropsEarlierAttempt()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions()));
        var project = VideoProject.Create(Guid.NewGuid(), "Retake Test");

        var transcript = new TranscriptDocumentDto(
            "projects/demo/transcript.json",
            "en",
            25.0,
            "Welcome back to our weekly engineering recap. Welcome back to our weekly engineering recap and demo.",
            [
                new TranscriptSegmentDto(0, 0.5, 4.0, "Welcome back to our weekly engineering recap.", []),
                new TranscriptSegmentDto(1, 5.0, 9.5, "Welcome back to our weekly engineering recap and demo.", []),
                new TranscriptSegmentDto(2, 10.5, 18.0, "Today we are launching the new distributed video studio.", [])
            ]);

        var edl = builder.BuildBaseline(project, 20.0, [], transcript);
        var hints = builder.DetectRetakeClusters(transcript);

        Assert.Single(hints);
        Assert.Equal(1, hints[0].KeptSegmentId);
        Assert.Contains(0, hints[0].DroppedSegmentIds);
        Assert.DoesNotContain(edl.Segments, s => s.SourceEnd <= 4.0 && s.SourceStart >= 0.4);
        Assert.Contains(edl.Segments, s => s.SourceStart >= 4.0 && s.SourceEnd >= 18.0);
    }

    [Fact]
    public void BuildBaseline_TrimsLongWordGapsWhenAcousticSilencesAreEmpty()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions
        {
            SilencePaddingLeadMs = 60,
            SilencePaddingTrailMs = 90,
            WordGapMinSilenceSeconds = 0.55
        }));

        var project = VideoProject.Create(Guid.NewGuid(), "Noisy Room Test");
        var transcript = new TranscriptDocumentDto(
            "projects/noisy/transcript.json",
            "pt",
            12.0,
            "Bom dia pessoal tudo bem hoje vamos testar",
            [
                new TranscriptSegmentDto(
                    0,
                    0.5,
                    11.0,
                    "Bom dia pessoal tudo bem hoje vamos testar",
                    [
                        new TranscriptWordDto("Bom", 0.5, 0.9, 0.99),
                        new TranscriptWordDto("dia", 1.1, 1.5, 0.99),
                        new TranscriptWordDto("hoje", 3.5, 4.0, 0.99),
                        new TranscriptWordDto("testar", 4.2, 4.8, 0.99)
                    ])
            ]);

        var edl = builder.BuildBaseline(project, 10.0, [], transcript);

        Assert.Equal(2, edl.Segments.Count);
        Assert.Equal(0.0, edl.Segments[0].SourceStart, 3);
        Assert.Equal(1.56, edl.Segments[0].SourceEnd, 3);
        Assert.Equal(3.41, edl.Segments[1].SourceStart, 3);
        Assert.Equal(4.86, edl.Segments[1].SourceEnd, 3);
    }

    [Fact]
    public void BuildBaseline_DoesNotClipSpokenWordOverlappedByAcousticSilence()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions
        {
            SilencePaddingLeadMs = 60,
            SilencePaddingTrailMs = 90,
            WordGapMinSilenceSeconds = 0.55
        }));

        var project = VideoProject.Create(Guid.NewGuid(), "Quiet Word Protection");
        var transcript = new TranscriptDocumentDto(
            "projects/quiet/transcript.json",
            "en",
            6.0,
            "Hello world",
            [
                new TranscriptSegmentDto(
                    0,
                    0.0,
                    5.0,
                    "Hello world",
                    [
                        new TranscriptWordDto("Hello", 0.1, 0.9, 0.99),
                        new TranscriptWordDto("world", 1.1, 2.0, 0.99)
                    ])
            ]);

        var acoustic = new List<SilenceIntervalDto>
        {
            new(0.8, 1.5, 0.7),
            new(2.2, 5.0, 2.8)
        };

        var edl = builder.BuildBaseline(project, 5.0, acoustic, transcript);

        Assert.Single(edl.Segments);
        Assert.Equal(0.0, edl.Segments[0].SourceStart, 3);
        Assert.Equal(2.06, edl.Segments[0].SourceEnd, 3);
    }

    [Fact]
    public void BuildBaseline_FallsBackToFullVideo_WhenNoSpeechDetected()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions()));
        var project = VideoProject.Create(Guid.NewGuid(), "Silent Video");

        var silences = new List<SilenceIntervalDto>
        {
            new(0.0, 10.0, 10.0)
        };

        var edl = builder.BuildBaseline(project, 10.0, silences, null);

        Assert.Single(edl.Segments);
        Assert.Equal(0.0, edl.Segments[0].SourceStart);
        Assert.Equal(10.0, edl.Segments[0].SourceEnd);
    }

    [Fact]
    public void BuildMultiClipBaseline_ProducesContiguousSegmentsAcrossClipsInOrder()
    {
        var builder = new VideoBaselineEdlBuilder(Options.Create(new VideoStudioOptions()));
        var project = VideoProject.Create(Guid.NewGuid(), "Multi Clip Baseline");
        var clip1Id = Guid.NewGuid();
        var clip2Id = Guid.NewGuid();

        var edl = builder.BuildMultiClipBaseline(
            project,
            [
                new ClipBaselineInput(clip2Id, 2, "Second", 10.0, [new SilenceIntervalDto(4.0, 6.0, 2.0)], null),
                new ClipBaselineInput(clip1Id, 1, "First", 8.0, [new SilenceIntervalDto(3.0, 5.0, 2.0)], null)
            ]);

        Assert.Equal(4, edl.Segments.Count);
        Assert.Equal(["seg_01", "seg_02", "seg_03", "seg_04"], edl.Segments.Select(s => s.Id).ToArray());
        Assert.Equal(clip1Id, edl.Segments[0].ClipId);
        Assert.Equal(clip1Id, edl.Segments[1].ClipId);
        Assert.Equal(clip2Id, edl.Segments[2].ClipId);
        Assert.Equal(clip2Id, edl.Segments[3].ClipId);
    }
}
