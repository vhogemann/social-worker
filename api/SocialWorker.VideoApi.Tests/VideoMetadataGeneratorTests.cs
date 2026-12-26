using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.AgentCore.Llm;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Metadata;

namespace SocialWorker.VideoApi.Tests;

public class VideoMetadataGeneratorTests
{
    [Fact]
    public async Task GenerateAsync_FormatsTimestampedPromptAndParsesMarkdownFencedJson()
    {
        var adapter = new FakeLlmAdapter
        {
            ResponseContent = """
            ```json
            {
              "title": "\"Building Local-First AI Video Pipelines\"",
              "description": "A deep dive into local video editing with Whisper and FFmpeg.\n\n- Automated silence trimming\n- Word-level captions\n\nChapters:\n00:00 Intro\n01:05 Architecture"
            }
            ```
            """
        };
        var creds = new FakeCredentialsResolver();
        var generator = new VideoMetadataGenerator(adapter, creds, NullLogger<VideoMetadataGenerator>.Instance);

        var project = VideoProject.Create(Guid.NewGuid(), "Untitled Video", goalPrompt: "Focus on architecture", language: "en");
        var version = VideoProjectVersion.CreatePrimaryFromProject(project);

        var result = await generator.GenerateAsync(new VideoMetadataGenerationContext(
            project,
            version,
            "Intro to pipelines. Architecture walkthrough.",
            [
                new TranscriptSegmentDto(0, 0.0, 25.0, "Intro to pipelines.", []),
                new TranscriptSegmentDto(1, 25.0, 65.0, "Whisper transcription details.", []),
                new TranscriptSegmentDto(2, 65.0, 120.0, "Architecture walkthrough.", [])
            ],
            120.0,
            "Keep takeaways crisp"));

        Assert.NotNull(result);
        Assert.Equal("Building Local-First AI Video Pipelines", result!.Title);
        Assert.Contains("Automated silence trimming", result.Description);
        Assert.Contains("Chapters:", result.Description);

        Assert.NotNull(adapter.LastRequest);
        var userMsg = adapter.LastRequest!.Messages[1].Content?.ToString();
        Assert.Contains("[00:00] Intro to pipelines.", userMsg);
        Assert.Contains("[01:05] Architecture walkthrough.", userMsg);
        Assert.Contains("Focus on architecture", userMsg);
        Assert.Contains("Keep takeaways crisp", userMsg);
    }

    [Fact]
    public async Task GenerateAsync_ReturnsNullWithoutCallingLlm_WhenTranscriptIsEmpty()
    {
        var adapter = new FakeLlmAdapter();
        var creds = new FakeCredentialsResolver();
        var generator = new VideoMetadataGenerator(adapter, creds, NullLogger<VideoMetadataGenerator>.Instance);

        var project = VideoProject.Create(Guid.NewGuid(), "Untitled Video");
        var version = VideoProjectVersion.CreatePrimaryFromProject(project);

        var result = await generator.GenerateAsync(new VideoMetadataGenerationContext(
            project,
            version,
            "   ",
            [],
            30.0));

        Assert.Null(result);
        Assert.Null(adapter.LastRequest);
    }

    [Fact]
    public async Task GenerateAsync_ReturnsNullCleanly_WhenLlmReturnsMalformedJson()
    {
        var adapter = new FakeLlmAdapter
        {
            ResponseContent = "Sorry, I cannot output JSON right now."
        };
        var creds = new FakeCredentialsResolver();
        var generator = new VideoMetadataGenerator(adapter, creds, NullLogger<VideoMetadataGenerator>.Instance);

        var project = VideoProject.Create(Guid.NewGuid(), "Untitled Video");
        var version = VideoProjectVersion.CreatePrimaryFromProject(project);

        var result = await generator.GenerateAsync(new VideoMetadataGenerationContext(
            project,
            version,
            "Valid transcript text",
            [new TranscriptSegmentDto(0, 0, 5, "Valid transcript text", [])],
            5.0));

        Assert.Null(result);
    }

    private sealed class FakeCredentialsResolver : IVideoLlmCredentialsResolver
    {
        public Task<LlmCredentials> ResolveForUserAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult(new LlmCredentials("https://example.invalid/v1", "test-key", "gpt-test"));

        public Task<string> ResolveOpenRouterApiKeyAsync(Guid userId, CancellationToken ct = default)
            => Task.FromResult("test-key");
    }

    private sealed class FakeLlmAdapter : ILlmProviderAdapter
    {
        public string? ResponseContent { get; init; }
        public OpenAiModels.ChatCompletionRequest? LastRequest { get; private set; }

        public Task<OpenAiModels.ChatCompletionResponse?> CompleteAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            CancellationToken ct)
        {
            LastRequest = request;
            if (ResponseContent is null)
            {
                return Task.FromResult<OpenAiModels.ChatCompletionResponse?>(null);
            }

            return Task.FromResult<OpenAiModels.ChatCompletionResponse?>(new OpenAiModels.ChatCompletionResponse
            {
                Choices =
                [
                    new OpenAiModels.ChatCompletionChoice
                    {
                        Message = new OpenAiModels.ChatCompletionMessage
                        {
                            Role = "assistant",
                            Content = ResponseContent
                        }
                    }
                ]
            });
        }

        public async IAsyncEnumerable<OpenAiModels.StreamChunk> CompleteStreamAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            [EnumeratorCancellation] CancellationToken ct)
        {
            await Task.CompletedTask;
            yield break;
        }
    }
}
