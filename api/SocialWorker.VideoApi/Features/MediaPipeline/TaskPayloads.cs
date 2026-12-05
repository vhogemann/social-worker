namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed record VideoIngestTaskPayload(Guid ProjectId, Guid? ClipId = null);

public sealed record VideoRenderTaskPayload(Guid ProjectId, int? RevisionNumber = null);

public sealed record WorkflowVideoReadyPayload(
    Guid VideoProjectId,
    Guid UserId,
    string Title,
    string? OutputVideoPath,
    double? OutputDurationSeconds);
