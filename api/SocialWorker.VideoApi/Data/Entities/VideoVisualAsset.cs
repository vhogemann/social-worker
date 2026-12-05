namespace SocialWorker.VideoApi.Data.Entities;

public class VideoVisualAsset
{
    protected VideoVisualAsset()
    {
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public VideoVisualAssetKind Kind { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? PromptOrSpecJson { get; private set; }
    public string FilePath { get; private set; } = string.Empty;
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTime CreatedAt { get; private set; }

    public VideoProject? Project { get; private set; }

    public static VideoVisualAsset Create(
        Guid projectId,
        VideoVisualAssetKind kind,
        string title,
        string filePath,
        int width,
        int height,
        string? promptOrSpecJson = null)
    {
        if (projectId == Guid.Empty)
        {
            throw new ArgumentException("ProjectId is required.", nameof(projectId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var trimmedTitle = title.Trim();
        return new VideoVisualAsset
        {
            Id = Guid.NewGuid(),
            ProjectId = projectId,
            Kind = kind,
            Title = trimmedTitle.Length > 200 ? trimmedTitle[..200] : trimmedTitle,
            PromptOrSpecJson = promptOrSpecJson,
            FilePath = filePath,
            Width = Math.Max(0, width),
            Height = Math.Max(0, height),
            CreatedAt = DateTime.UtcNow
        };
    }
}
