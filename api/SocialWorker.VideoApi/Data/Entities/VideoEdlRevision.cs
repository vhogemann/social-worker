namespace SocialWorker.VideoApi.Data.Entities;

public class VideoEdlRevision
{
    protected VideoEdlRevision()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? VersionId { get; private set; }
    public int RevisionNumber { get; private set; }
    public VideoEdlRevisionAuthor Author { get; private set; }
    public string? Summary { get; private set; }
    public string EdlJson { get; private set; } = string.Empty;
    public double EstimatedDurationSeconds { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public VideoProject? Project { get; private set; }
    public VideoProjectVersion? Version { get; private set; }

    public static VideoEdlRevision Create(
        Guid projectId,
        int revisionNumber,
        VideoEdlRevisionAuthor author,
        string? summary,
        string edlJson,
        double estimatedDurationSeconds,
        Guid? versionId = null)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("ProjectId is required.", nameof(projectId));
        }

        if (revisionNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(revisionNumber), "RevisionNumber must be positive.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(edlJson);

        string? normalizedSummary = null;
        if (!string.IsNullOrWhiteSpace(summary))
        {
            var trimmed = summary.Trim();
            normalizedSummary = trimmed.Length > 500 ? trimmed[..500] : trimmed;
        }

        return new VideoEdlRevision
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            VersionId = versionId,
            RevisionNumber = revisionNumber,
            Author = author,
            Summary = normalizedSummary,
            EdlJson = edlJson,
            EstimatedDurationSeconds = Math.Max(0, estimatedDurationSeconds),
            CreatedAt = DateTime.UtcNow
        };
    }
}
