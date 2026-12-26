namespace SocialWorker.VisualClients.MotionEngine;

public sealed class MotionEngineOptions
{
    public const string SectionName = "MotionEngine";

    public string BaseUrl { get; set; } = "http://localhost:8106";
    public int TimeoutSeconds { get; set; } = 120;
}
