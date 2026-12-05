using System.Text.Json;
using System.Threading.Tasks;

namespace SocialWorker.AgentCore.Tools;

public interface IAgentTool
{
    string Name { get; }
    string Description { get; }
    JsonElement Parameters { get; }
    bool RequiresVision => false;
    Task<ToolExecutionResult> ExecuteRawAsync(string argumentsJson, AgentToolContext context);
}

public interface IAgentTool<in TArgs, TResult> : IAgentTool
{
    Task<TResult> ExecuteAsync(TArgs args, AgentToolContext context);
}
