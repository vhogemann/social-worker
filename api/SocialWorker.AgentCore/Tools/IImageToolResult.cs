using System.Collections.Generic;

namespace SocialWorker.AgentCore.Tools;

public sealed record ToolImagePayload(string Base64Data, string MimeType);

public interface IImageToolResult : IChatToolResult
{
    IReadOnlyList<ToolImagePayload> Images { get; }
}
