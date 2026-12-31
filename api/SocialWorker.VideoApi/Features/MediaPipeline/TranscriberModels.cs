using System.Text.Json.Serialization;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed record TranscriberFileRequest(
    [property: JsonPropertyName("filePath")] string FilePath,
    [property: JsonPropertyName("outputPath")] string OutputPath,
    [property: JsonPropertyName("language")] string? Language = null,
    [property: JsonPropertyName("wordTimestamps")] bool WordTimestamps = true,
    [property: JsonPropertyName("diarize")] bool Diarize = true,
    [property: JsonPropertyName("numSpeakers")] int? NumSpeakers = null);

public sealed record TranscriberFileResponse(
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("transcriptPath")] string? TranscriptPath,
    [property: JsonPropertyName("duration")] double? Duration,
    [property: JsonPropertyName("language")] string? Language,
    [property: JsonPropertyName("error")] string? Error,
    [property: JsonPropertyName("speakers")] List<string>? Speakers = null);
