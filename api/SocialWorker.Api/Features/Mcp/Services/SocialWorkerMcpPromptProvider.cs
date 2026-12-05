using System.Collections.Generic;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Api.Features.Mcp.Services;

public sealed class SocialWorkerMcpPromptProvider : IMcpPromptProvider
{
    public IReadOnlyList<McpPromptDefinition> ListPrompts()
    {
        return new List<McpPromptDefinition>
        {
            new("compose_thread", "Draft an engaging multi-post social media thread from research topic or sources.", new List<McpPromptArgument>
            {
                new("topic", "Topic or summary to compose", true),
                new("platform", "Target platform (e.g. Bluesky)", false)
            })
        };
    }
}
