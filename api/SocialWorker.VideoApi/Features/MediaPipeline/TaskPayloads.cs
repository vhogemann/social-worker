namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed record VideoIngestTaskPayload(Guid ProjectId, Guid? ClipId = null);

public sealed record VideoRenderTaskPayload(
    Guid ProjectId,
    int? RevisionNumber = null,
    Guid? VersionId = null);

public sealed record WorkflowVideoReadyPayload(
    Guid VideoProjectId,
    Guid UserId,
    string Title,
    string? OutputVideoPath,
    double? OutputDurationSeconds,
    Guid? VersionId = null,
    string? VersionTitle = null,
    string? AspectRatio = null,
    string? VersionKind = null,
    bool IsPrimary = true);
