using System.Text.Json.Serialization;

namespace SocialWorker.AgentCore.Tools;

public sealed record ToolErrorPayload(
    [property: JsonPropertyName("error")] string Error);
