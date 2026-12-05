using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Streaming;
using SocialWorker.AgentCore.Tools;

namespace SocialWorker.AgentCore.Loop;

public sealed class AgentToolLoopRunner
{
    private sealed class AccumulatedToolCall
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public StringBuilder Arguments { get; } = new();
    }

    private readonly ILlmProviderAdapter _adapter;
    private readonly AgentToolExecutor _executor;
    private readonly ChatStreamWriter _writer;
    private readonly ILogger<AgentToolLoopRunner> _logger;

    public AgentToolLoopRunner(
        ILlmProviderAdapter adapter,
        AgentToolExecutor executor,
        ChatStreamWriter writer,
        ILogger<AgentToolLoopRunner> logger)
    {
        _adapter = adapter;
        _executor = executor;
        _writer = writer;
        _logger = logger;
    }

    public async IAsyncEnumerable<AgentToolLoopEvent> RunStreamAsync(
        AgentToolLoopRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var fullResponse = new StringBuilder();
        var maxRounds = Math.Max(1, request.MaxRounds);

        for (var round = 0; round < maxRounds; round++)
        {
            var toolCalls = new Dictionary<int, AccumulatedToolCall>();
            string? finishReason = null;
            var roundText = new StringBuilder();

            await foreach (var chunk in _adapter.CompleteStreamAsync(request.Payload, request.Credentials, ct))
            {
                foreach (var choice in chunk.Choices)
                {
                    if (choice.Delta.Content is { } content)
                    {
                        roundText.Append(content);
                        fullResponse.Append(content);
                        yield return new AgentToolLoopEvent(AgentToolLoopEventKind.StreamLine, StreamLine: _writer.TextDelta(content));
                    }

                    if (choice.Delta.ToolCalls is { } deltaToolCalls)
                    {
                        foreach (var tc in deltaToolCalls)
                        {
                            if (!toolCalls.TryGetValue(tc.Index, out var acc))
                            {
                                acc = new AccumulatedToolCall();
                                toolCalls[tc.Index] = acc;
                            }

                            if (!string.IsNullOrEmpty(tc.Id))
                            {
                                acc.Id = tc.Id;
                            }

                            if (tc.Function?.Name is { } name)
                            {
                                acc.Name += name;
                            }

                            if (tc.Function?.Arguments is { } args)
                            {
                                acc.Arguments.Append(args);
                            }
                        }
                    }

                    if (choice.FinishReason is not null)
                    {
                        finishReason = choice.FinishReason;
                    }
                }
            }

            var resolvedToolCalls = toolCalls
                .OrderBy(kv => kv.Key)
                .Select(kv => new OpenAiModels.OpenAiToolCall
                {
                    Id = string.IsNullOrWhiteSpace(kv.Value.Id) ? $"call_{Guid.NewGuid():N}" : kv.Value.Id,
                    Type = "function",
                    Function = new OpenAiModels.OpenAiToolCallFunction
                    {
                        Name = kv.Value.Name,
                        Arguments = kv.Value.Arguments.Length == 0 ? "{}" : kv.Value.Arguments.ToString()
                    }
                })
                .Where(tc => !string.IsNullOrWhiteSpace(tc.Function.Name))
                .ToList();

            var rawRoundText = roundText.ToString();
            if (resolvedToolCalls.Count == 0 && TextToolCallParser.ContainsToolCallSyntax(rawRoundText))
            {
                resolvedToolCalls = TextToolCallParser.ParseToolCalls(rawRoundText);
                rawRoundText = TextToolCallParser.StripToolCalls(rawRoundText);
            }

            if (resolvedToolCalls.Count == 0)
            {
                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.StreamLine,
                    StreamLine: _writer.StepFinish(finishReason ?? "stop", false));
                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.StreamLine,
                    StreamLine: _writer.StreamDone());
                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.Completed,
                    AccumulatedText: fullResponse.ToString());
                yield break;
            }

            request.Payload.Messages.Add(new OpenAiModels.OpenAiMessage
            {
                Role = "assistant",
                Content = string.IsNullOrWhiteSpace(rawRoundText) ? null : rawRoundText,
                ToolCalls = resolvedToolCalls
            });

            foreach (var tc in resolvedToolCalls)
            {
                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.StreamLine,
                    StreamLine: _writer.ToolCall(tc.Id, tc.Function.Name, tc.Function.Arguments));

                var toolResult = await _executor.ExecuteAsync(tc.Function.Name, tc.Function.Arguments, request.ToolContext);
                var displayPayload = toolResult.ToDisplayPayload();

                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.StreamLine,
                    StreamLine: _writer.ToolResult(tc.Id, displayPayload));

                yield return new AgentToolLoopEvent(
                    AgentToolLoopEventKind.ToolExecuted,
                    ToolName: tc.Function.Name,
                    ToolCallId: tc.Id,
                    ArgumentsJson: tc.Function.Arguments,
                    ToolResult: toolResult);

                foreach (var msg in toolResult.ToMessages(tc.Id))
                {
                    request.Payload.Messages.Add(msg);
                }
            }

            yield return new AgentToolLoopEvent(
                AgentToolLoopEventKind.StreamLine,
                StreamLine: _writer.StepFinish("tool-calls", true));
        }

        if (request.ForceSynthesisOnMaxRounds)
        {
            _logger.LogInformation("Agent tool loop reached max rounds ({MaxRounds}); running forced final synthesis.", maxRounds);
            request.Payload.Tools = null;

            await foreach (var chunk in _adapter.CompleteStreamAsync(request.Payload, request.Credentials, ct))
            {
                foreach (var choice in chunk.Choices)
                {
                    if (choice.Delta.Content is { } content)
                    {
                        fullResponse.Append(content);
                        yield return new AgentToolLoopEvent(
                            AgentToolLoopEventKind.StreamLine,
                            StreamLine: _writer.TextDelta(content));
                    }
                }
            }
        }

        yield return new AgentToolLoopEvent(
            AgentToolLoopEventKind.StreamLine,
            StreamLine: _writer.StepFinish("stop", false));
        yield return new AgentToolLoopEvent(
            AgentToolLoopEventKind.StreamLine,
            StreamLine: _writer.StreamDone());
        yield return new AgentToolLoopEvent(
            AgentToolLoopEventKind.Completed,
            AccumulatedText: fullResponse.ToString());
    }
}
