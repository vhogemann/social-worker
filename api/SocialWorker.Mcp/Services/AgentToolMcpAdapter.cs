using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.AgentCore.Tools;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Mcp.Services;

public sealed class AgentToolMcpAdapter : IMcpToolProvider
{
    private readonly IEnumerable<IAgentTool> _tools;
    private readonly AgentToolExecutor _executor;

    public AgentToolMcpAdapter(IEnumerable<IAgentTool> tools, AgentToolExecutor executor)
    {
        _tools = tools;
        _executor = executor;
    }

    public IReadOnlyList<McpToolDefinition> ListTools()
    {
        return _tools
            .Select(t => new McpToolDefinition(t.Name, t.Description, t.Parameters))
            .ToList();
    }

    public async Task<McpToolCallResult> ExecuteToolAsync(
        string toolName,
        JsonElement? arguments,
        Guid userId,
        CancellationToken ct)
    {
        var argsJson = arguments.HasValue && arguments.Value.ValueKind != JsonValueKind.Null && arguments.Value.ValueKind != JsonValueKind.Undefined
            ? arguments.Value.GetRawText()
            : "{}";

        Guid? resourceId = null;
        if (arguments.HasValue && arguments.Value.ValueKind == JsonValueKind.Object)
        {
            if ((arguments.Value.TryGetProperty("resourceId", out var resProp) ||
                 arguments.Value.TryGetProperty("projectId", out resProp) ||
                 arguments.Value.TryGetProperty("draftId", out resProp)) &&
                resProp.ValueKind == JsonValueKind.String &&
                Guid.TryParse(resProp.GetString(), out var parsedId))
            {
                resourceId = parsedId;
            }
        }

        var context = AgentToolContext.Create(userId, resourceId, cancellationToken: ct);
        var execution = await _executor.ExecuteAsync(toolName, argsJson, context);
        var isError = execution.Result is ToolErrorPayload;
        var text = execution.ToDisplayText();
        var parts = new List<McpContentPart> { McpContentPart.AsText(text) };

        if (!isError && execution.Result is IImageToolResult imageResult)
        {
            foreach (var img in imageResult.Images)
            {
                parts.Add(McpContentPart.AsImage(img.Base64Data, img.MimeType));
            }
        }

        return new McpToolCallResult(parts, IsError: isError);
    }
}
