namespace SocialWorker.AgentCore.Tools;

public interface IChatToolResult
{
    string ToDisplayText();
}

public interface IChatBlockingValidationResult : IChatToolResult
{
    bool HasBlockingErrors { get; }
}
