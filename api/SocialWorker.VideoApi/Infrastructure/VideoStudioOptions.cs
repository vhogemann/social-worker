namespace SocialWorker.VideoApi.Infrastructure;

public sealed class VideoStudioOptions
{
    public const string SectionName = "VideoStudio";

    public string VideosRootPath { get; set; } = "/videos";
    public string VideoEngineBaseUrl { get; set; } = "http://localhost:8104";
    public int VideoEngineTimeoutSeconds { get; set; } = 3600;
    public string TranscriberBaseUrl { get; set; } = "http://localhost:8102";
    public int TranscriberTimeoutSeconds { get; set; } = 1800;
    public string TranscriptsRootPath { get; set; } = "/app/transcripts";
    public string UploadsRootPath { get; set; } = "/app/uploads";
    public string InternalServiceKey { get; set; } = string.Empty;
    public int SignedUrlTtlSeconds { get; set; } = 7200;
    public long MaxUploadBytes { get; set; } = 10L * 1024 * 1024 * 1024;
    public int ChunkSizeBytes { get; set; } = 8 * 1024 * 1024;
    public int UploadSessionTtlHours { get; set; } = 48;
    public int DefaultTargetDurationSeconds { get; set; } = 600;
    public int SilencePaddingLeadMs { get; set; } = 60;
    public int SilencePaddingTrailMs { get; set; } = 90;
    public double WordGapMinSilenceSeconds { get; set; } = 0.55;
    public int MaxAgentToolRounds { get; set; } = 6;
    public string OpenRouterApiKey { get; set; } = string.Empty;
}
