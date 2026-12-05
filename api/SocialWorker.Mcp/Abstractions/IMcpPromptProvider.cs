using System.Collections.Generic;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Mcp.Abstractions;

public interface IMcpPromptProvider
{
    IReadOnlyList<McpPromptDefinition> ListPrompts();
}
