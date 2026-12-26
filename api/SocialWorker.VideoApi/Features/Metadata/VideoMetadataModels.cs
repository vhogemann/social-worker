using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Metadata;

public sealed record VideoMetadataGenerationContext(
    VideoProject Project,
    VideoProjectVersion Version,
    string TranscriptText,
    IReadOnlyList<TranscriptSegmentDto> TranscriptSegments,
    double? DurationSeconds,
    string? UserInstructions = null);

public sealed record GeneratedVideoMetadata(
    string? Title,
    string? Description);

public sealed record RegenerateVideoMetadataRequest(
    bool IncludeTitle = true,
    bool IncludeDescription = true,
    string? Instructions = null);

public sealed record RegenerateVideoMetadataResponse(
    string Title,
    string? Description,
    Guid VersionId,
    bool IsPrimary);

internal sealed record GeneratedMetadataJsonPayload(
    string? Title,
    string? Description);
