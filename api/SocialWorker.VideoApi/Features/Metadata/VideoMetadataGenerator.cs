using System.Globalization;
using System.Text;
using System.Text.Json;
using SocialWorker.AgentCore.Llm;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Metadata;

public interface IVideoMetadataGenerator
{
    Task<GeneratedVideoMetadata?> GenerateAsync(VideoMetadataGenerationContext context, CancellationToken ct = default);
}

public sealed class VideoMetadataGenerator : IVideoMetadataGenerator
{
    private const int MaxTranscriptChars = 10000;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ILlmProviderAdapter _llmAdapter;
    private readonly IVideoLlmCredentialsResolver _credentialsResolver;
    private readonly ILogger<VideoMetadataGenerator> _logger;

    public VideoMetadataGenerator(
        ILlmProviderAdapter llmAdapter,
        IVideoLlmCredentialsResolver credentialsResolver,
        ILogger<VideoMetadataGenerator> logger)
    {
        _llmAdapter = llmAdapter;
        _credentialsResolver = credentialsResolver;
        _logger = logger;
    }

    public async Task<GeneratedVideoMetadata?> GenerateAsync(
        VideoMetadataGenerationContext context,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (string.IsNullOrWhiteSpace(context.TranscriptText) && context.TranscriptSegments.Count == 0)
        {
            return null;
        }

        var transcriptExcerpt = BuildTranscriptExcerpt(
            context.TranscriptText,
            context.TranscriptSegments,
            context.Project.GetSpeakerNames());
        if (string.IsNullOrWhiteSpace(transcriptExcerpt))
        {
            return null;
        }

        var credentials = await _credentialsResolver.ResolveForUserAsync(context.Project.UserId, ct);
        var request = new OpenAiModels.ChatCompletionRequest
        {
            Model = credentials.Model,
            Stream = false,
            Temperature = 0.5,
            Messages =
            [
                new OpenAiModels.OpenAiMessage
                {
                    Role = "system",
                    Content = BuildSystemPrompt(context)
                },
                new OpenAiModels.OpenAiMessage
                {
                    Role = "user",
                    Content = BuildUserPrompt(context, transcriptExcerpt)
                }
            ]
        };

        var response = await _llmAdapter.CompleteAsync(request, credentials, ct);
        var rawContent = response?.Choices.FirstOrDefault()?.Message.Content;
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            _logger.LogWarning("LLM returned empty response while generating metadata for project {ProjectId}.", context.Project.Id);
            return null;
        }

        return ParseResponse(rawContent, context.Project.Id);
    }

    private static string BuildSystemPrompt(VideoMetadataGenerationContext context)
    {
        var isShort = context.Version.Kind == VideoVersionKind.Short
            || (context.DurationSeconds.HasValue && context.DurationSeconds.Value < 90);

        var sb = new StringBuilder();
        sb.AppendLine("You generate clear, accurate, publish-ready video titles and descriptions grounded strictly in the provided video transcript.");
        sb.AppendLine("Return ONLY a valid JSON object with exactly two string fields: {\"title\": \"...\", \"description\": \"...\"}. Do not include markdown fences or surrounding prose.");
        sb.AppendLine("Match the language of the transcript (or the requested project language if specified).");
        sb.AppendLine("Do not invent claims, benchmarks, guests, URLs, or facts that are not supported by the transcript.");
        sb.AppendLine();
        sb.AppendLine("Title rules:");
        sb.AppendLine("- Clear, engaging, accurate summary of the video's main subject.");
        sb.AppendLine("- Keep under 100 characters. No surrounding quotation marks.");
        sb.AppendLine();
        sb.AppendLine("Description rules:");
        if (isShort)
        {
            sb.AppendLine("- Write a punchy 1 to 2 sentence hook/summary suitable for a short-form video post.");
            sb.AppendLine("- Follow with a blank line and 2 to 3 concise bulleted key takeaways starting with '- '.");
            sb.AppendLine("- Do not add a Chapters section for short clips.");
        }
        else
        {
            sb.AppendLine("- Write an engaging 2 to 3 sentence publish-ready summary.");
            sb.AppendLine("- Follow with a blank line and concise bulleted key takeaways starting with '- '.");
            if (context.DurationSeconds is >= 60 && context.TranscriptSegments.Count >= 3)
            {
                sb.AppendLine("- When the transcript spans distinct topic shifts, include a 'Chapters:' section at the end using MM:SS timestamps derived directly from the provided transcript timestamps (for example: 00:00 Intro).");
            }
        }

        return sb.ToString().Trim();
    }

    private static string BuildUserPrompt(VideoMetadataGenerationContext context, string transcriptExcerpt)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Version Kind: {context.Version.Kind} (isPrimary: {context.Version.IsPrimary})");
        sb.AppendLine($"Aspect Ratio: {context.Version.AspectRatio}");
        if (context.DurationSeconds.HasValue)
        {
            sb.AppendLine($"Duration: {FormatTimestamp(context.DurationSeconds.Value)} ({context.DurationSeconds.Value.ToString("F0", CultureInfo.InvariantCulture)}s)");
        }
        if (!string.IsNullOrWhiteSpace(context.Project.Language))
        {
            sb.AppendLine($"Language: {context.Project.Language}");
        }
        if (!context.Project.HasPlaceholderTitle())
        {
            sb.AppendLine($"Existing Project Title: {context.Project.Title}");
        }
        if (!context.Version.IsPrimary && !string.IsNullOrWhiteSpace(context.Version.Title))
        {
            sb.AppendLine($"Existing Version Title: {context.Version.Title}");
        }
        var goal = context.Version.GoalPrompt ?? context.Project.GoalPrompt;
        if (!string.IsNullOrWhiteSpace(goal))
        {
            sb.AppendLine($"Creator Goal / Context: {goal}");
        }
        if (!string.IsNullOrWhiteSpace(context.UserInstructions))
        {
            sb.AppendLine($"Additional Instructions: {context.UserInstructions.Trim()}");
        }
        sb.AppendLine();
        sb.AppendLine("Timestamped Transcript:");
        sb.AppendLine(transcriptExcerpt);

        return sb.ToString();
    }

    private static string BuildTranscriptExcerpt(
        string transcriptText,
        IReadOnlyList<TranscriptSegmentDto> segments,
        IReadOnlyDictionary<string, string>? speakerNames = null)
    {
        if (segments.Count > 0)
        {
            var sb = new StringBuilder();
            foreach (var seg in segments)
            {
                var lineText = seg.Text?.Trim();
                if (string.IsNullOrWhiteSpace(lineText))
                {
                    continue;
                }

                var speakerLabel = VideoSpeakerHelper.ResolveDisplayName(seg.Speaker, speakerNames);
                var speakerTag = string.IsNullOrWhiteSpace(speakerLabel) ? string.Empty : $" | {speakerLabel}";
                var formatted = $"[{FormatTimestamp(seg.Start)}{speakerTag}] {lineText}";
                if (sb.Length + formatted.Length + 1 > MaxTranscriptChars)
                {
                    break;
                }

                sb.AppendLine(formatted);
            }

            if (sb.Length > 0)
            {
                return sb.ToString().Trim();
            }
        }

        var trimmed = transcriptText.Trim();
        return trimmed.Length > MaxTranscriptChars ? trimmed[..MaxTranscriptChars] : trimmed;
    }

    private static string FormatTimestamp(double seconds)
    {
        var clamped = Math.Max(0, (int)Math.Floor(seconds));
        var hours = clamped / 3600;
        var minutes = (clamped % 3600) / 60;
        var secs = clamped % 60;
        return hours > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{hours:D2}:{minutes:D2}:{secs:D2}")
            : string.Create(CultureInfo.InvariantCulture, $"{minutes:D2}:{secs:D2}");
    }

    private GeneratedVideoMetadata? ParseResponse(string rawContent, Guid projectId)
    {
        var jsonCandidate = ExtractJsonObject(rawContent);
        if (string.IsNullOrWhiteSpace(jsonCandidate))
        {
            _logger.LogWarning("Could not locate JSON object in generated video metadata for project {ProjectId}.", projectId);
            return null;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<GeneratedMetadataJsonPayload>(jsonCandidate, JsonOptions);
            if (parsed is null)
            {
                return null;
            }

            var title = SanitizeTitle(parsed.Title);
            var description = SanitizeDescription(parsed.Description);
            if (title is null && description is null)
            {
                return null;
            }

            return new GeneratedVideoMetadata(title, description);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Failed deserializing generated video metadata JSON for project {ProjectId}.", projectId);
            return null;
        }
    }

    private static string? ExtractJsonObject(string raw)
    {
        var cleaned = raw.Trim();
        if (cleaned.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewline = cleaned.IndexOf('\n');
            if (firstNewline >= 0)
            {
                cleaned = cleaned[(firstNewline + 1)..];
            }

            var lastFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0)
            {
                cleaned = cleaned[..lastFence];
            }

            cleaned = cleaned.Trim();
        }

        var start = cleaned.IndexOf('{');
        var end = cleaned.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        return cleaned[start..(end + 1)];
    }

    private static string? SanitizeTitle(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (trimmed.Length >= 2 &&
            ((trimmed.StartsWith('"') && trimmed.EndsWith('"')) ||
             (trimmed.StartsWith('\'') && trimmed.EndsWith('\''))))
        {
            trimmed = trimmed[1..^1].Trim();
        }

        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        return trimmed.Length > 200 ? trimmed[..200] : trimmed;
    }

    private static string? SanitizeDescription(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        return normalized.Length > VideoProject.MaxDescriptionLength
            ? normalized[..VideoProject.MaxDescriptionLength]
            : normalized;
    }
}
