using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace SocialWorker.AgentCore.Tools;

public sealed class AgentToolExecutor
{
    private readonly IEnumerable<IAgentTool> _tools;
    private readonly ILogger<AgentToolExecutor> _log;

    public AgentToolExecutor(IEnumerable<IAgentTool> tools, ILogger<AgentToolExecutor> log)
    {
        _tools = tools;
        _log = log;
    }

    public async Task<ToolExecutionResult> ExecuteAsync(
        string name,
        string argumentsJson,
        AgentToolContext context)
    {
        var tool = _tools.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));
        if (tool == null)
        {
            _log.LogWarning("Unknown tool call request: {ToolName}", name);
            return ToolExecutionResult.Error($"unknown tool: {name}");
        }

        try
        {
            _log.LogInformation(
                "Executing agent tool {ToolName} (Resource: {ResourceId}, User: {UserId}) with args: {Args}",
                name,
                context.ResourceId,
                context.UserId,
                argumentsJson);
            var result = await tool.ExecuteRawAsync(argumentsJson, context);
            _log.LogInformation("Successfully executed agent tool {ToolName}", name);
            return result;
        }
        catch (Exception ex)
        {
            var inner = ex.InnerException ?? ex;
            _log.LogError(inner, "Error executing agent tool {ToolName} with args {Args}", name, argumentsJson);
            return ToolExecutionResult.Error(inner.Message);
        }
    }
}
