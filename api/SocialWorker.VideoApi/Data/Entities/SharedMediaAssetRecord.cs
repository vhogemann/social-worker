namespace SocialWorker.VideoApi.Data.Entities;

public class SharedMediaAssetRecord
{
    public Guid Id { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "application/octet-stream";
}
