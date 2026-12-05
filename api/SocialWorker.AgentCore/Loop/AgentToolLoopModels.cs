using System.Collections.Generic;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Tools;

namespace SocialWorker.AgentCore.Loop;

public enum AgentToolLoopEventKind
{
    StreamLine,
    ToolExecuted,
    Completed
}

public sealed record AgentToolLoopRequest(
    OpenAiModels.ChatCompletionRequest Payload,
    LlmCredentials Credentials,
    AgentToolContext ToolContext,
    int MaxRounds = 6,
    bool ForceSynthesisOnMaxRounds = true);

public sealed record AgentToolLoopEvent(
    AgentToolLoopEventKind Kind,
    string? StreamLine = null,
    string? ToolName = null,
    string? ToolCallId = null,
    string? ArgumentsJson = null,
    ToolExecutionResult? ToolResult = null,
    string? AccumulatedText = null);
