using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using SocialWorker.Api.Features.Chat.Models;
using SocialWorker.Api.Features.Chat.Tools;
using SocialWorker.Api.Features.Sources;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Sources;

public sealed class TranscriptExtractionDiarizationTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastBody = request.Content is not null
                ? await request.Content.ReadAsStringAsync(cancellationToken)
                : null;
            var responseJson = JsonSerializer.Serialize(new
            {
                status = "success",
                transcriptPath = "yt1.json",
                duration = 12.5,
                language = "en",
                speakers = new[] { "SPEAKER_00", "SPEAKER_01" }
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class FakeTranscriber : ITranscriptExtractionService
    {
        public bool? LastDiarize { get; private set; }
        public int? LastNumSpeakers { get; private set; }
        public string TranscriptText { get; init; } = "[SPEAKER_00]: Hello\n\n[SPEAKER_01]: Hi";

        public Task<bool> HealthAsync(CancellationToken ct) => Task.FromResult(true);

        public Task<TranscriptExtractionResult> ExtractAsync(
            string videoUrl,
            string outputPath,
            CancellationToken ct)
            => ExtractAsync(videoUrl, outputPath, ct, diarize: null, numSpeakers: null);

        public Task<TranscriptExtractionResult> ExtractAsync(
            string videoUrl,
            string outputPath,
            CancellationToken ct,
            bool? diarize,
            int? numSpeakers = null)
        {
            LastDiarize = diarize;
            LastNumSpeakers = numSpeakers;
            return Task.FromResult(new TranscriptExtractionResult(
                true,
                outputPath,
                10.0,
                "en",
                null,
                ["SPEAKER_00", "SPEAKER_01"]));
        }

        public Task<TranscriptDocument?> ReadTranscriptAsync(string transcriptPath, CancellationToken ct)
            => Task.FromResult<TranscriptDocument?>(new TranscriptDocument(
                "https://youtube.com/watch?v=abc",
                "en",
                10.0,
                TranscriptText,
                ["SPEAKER_00", "SPEAKER_01"]));
    }

    [Fact]
    public async Task ExtractAsync_SendsDiarizeAndNumSpeakersOnlyWhenSpecified()
    {
        var handler = new CapturingHandler();
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://transcriber:8000") };
        var service = new TranscriptExtractionService(http, Options.Create(new TranscriberOptions()));

        await service.ExtractAsync("https://youtube.com/watch?v=abc", "out.json", CancellationToken.None);
        Assert.NotNull(handler.LastBody);
        Assert.DoesNotContain("diarize", handler.LastBody);
        Assert.DoesNotContain("numSpeakers", handler.LastBody);

        var diarized = await service.ExtractAsync(
            "https://youtube.com/watch?v=abc",
            "out.json",
            CancellationToken.None,
            diarize: true,
            numSpeakers: 2);

        Assert.True(diarized.Success);
        Assert.Equal(["SPEAKER_00", "SPEAKER_01"], diarized.Speakers);
        Assert.Contains("\"diarize\":true", handler.LastBody);
        Assert.Contains("\"numSpeakers\":2", handler.LastBody);
    }

    [Fact]
    public async Task TranscribeVideoTool_ForwardsDiarizeOptionsAndReturnsSpeakers()
    {
        var fake = new FakeTranscriber();
        var tool = new TranscribeVideoTool(fake);
        var context = new ToolExecutionContext(Guid.NewGuid(), Guid.NewGuid(), CancellationToken: CancellationToken.None);

        var result = await tool.ExecuteAsync(
            new TranscribeVideoArgs("https://youtube.com/watch?v=abc", Diarize: true, NumSpeakers: 2),
            context);

        Assert.True(result.Success);
        Assert.True(fake.LastDiarize);
        Assert.Equal(2, fake.LastNumSpeakers);
        Assert.Equal(["SPEAKER_00", "SPEAKER_01"], result.Speakers);
        Assert.Contains("2 speakers", result.ToDisplayText());
    }
}
