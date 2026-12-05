using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Mcp.Abstractions;

public interface IMcpToolProvider
{
    IReadOnlyList<McpToolDefinition> ListTools();
    Task<McpToolCallResult> ExecuteToolAsync(string toolName, JsonElement? arguments, Guid userId, CancellationToken ct);
}
