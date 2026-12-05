using System;
using System.Text.Json;
using System.Threading.Tasks;

namespace SocialWorker.AgentCore.Tools;

public abstract class AgentToolBase<TArgs, TResult> : IAgentTool<TArgs, TResult>
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public abstract string Name { get; }
    public abstract string Description { get; }
    public abstract JsonElement Parameters { get; }
    public virtual bool RequiresVision => false;

    public abstract Task<TResult> ExecuteAsync(TArgs args, AgentToolContext context);

    public async Task<ToolExecutionResult> ExecuteRawAsync(string argumentsJson, AgentToolContext context)
    {
        var json = string.IsNullOrWhiteSpace(argumentsJson) ? "{}" : argumentsJson;
        var args = JsonSerializer.Deserialize<TArgs>(json, SerializerOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize arguments to {typeof(TArgs).Name}");

        var result = await ExecuteAsync(args, context);
        return BuildResult(result);
    }

    protected virtual ToolExecutionResult BuildResult(TResult result)
    {
        return ToolExecutionResult.Success(result!);
    }
}
