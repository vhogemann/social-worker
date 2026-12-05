using System.Text.Json.Serialization;
using SocialWorker.VideoApi.Data.Entities;

namespace SocialWorker.VideoApi.Features.Uploads;

public sealed record CreateUploadSessionRequest(
    Guid ProjectId,
    string FileName,
    string? ContentType,
    long TotalSizeBytes,
    string? ClipTitle = null);

public sealed record UploadSessionResponse(
    Guid Id,
    Guid ProjectId,
    string FileName,
    string? ContentType,
    long TotalSizeBytes,
    int ChunkSizeBytes,
    int TotalChunks,
    IReadOnlyList<int> ReceivedChunks,
    [property: JsonConverter(typeof(JsonStringEnumConverter))]
    VideoUploadStatus Status,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    DateTime ExpiresAt,
    Guid? ClipId = null)
{
    public UploadSessionResponse(VideoUploadSession session)
        : this(
            session.Id,
            session.ProjectId,
            session.FileName,
            session.ContentType,
            session.TotalSizeBytes,
            session.ChunkSizeBytes,
            session.TotalChunks,
            session.GetReceivedChunks(),
            session.Status,
            session.ErrorMessage,
            session.CreatedAt,
            session.UpdatedAt,
            session.ExpiresAt,
            session.ClipId)
    {
    }
}

public sealed record UploadChunkResult(
    UploadSessionResponse Session,
    int ChunkIndex,
    long ChunkBytesWritten);

public sealed record CompleteUploadResult(
    UploadSessionResponse Session,
    string RawVideoPath,
    Guid IngestTaskId,
    Guid? ClipId = null);

public sealed record UploadOperationResult<T>
{
    private UploadOperationResult(bool isSuccess, bool isNotFound, T? value, string? error)
    {
        IsSuccess = isSuccess;
        IsNotFound = isNotFound;
        Value = value;
        Error = error;
    }

    public bool IsSuccess { get; }
    public bool IsNotFound { get; }
    public T? Value { get; }
    public string? Error { get; }

    public static UploadOperationResult<T> Ok(T value) => new(true, false, value, null);
    public static UploadOperationResult<T> NotFound(string error) => new(false, true, default, error);
    public static UploadOperationResult<T> Fail(string error) => new(false, false, default, error);
}
