using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Loop;
using SocialWorker.AgentCore.Streaming;
using SocialWorker.AgentCore.Tools;

namespace SocialWorker.AgentCore.Tests;

public sealed class AgentCoreTests
{
    private sealed record EchoArgs(string Message);

    private sealed class EchoTool : AgentToolBase<EchoArgs, string>
    {
        public override string Name => "echo";
        public override string Description => "Echoes input";
        public override JsonElement Parameters { get; } = JsonDocument.Parse("""{"type":"object","properties":{"message":{"type":"string"}}}""").RootElement;

        public override Task<string> ExecuteAsync(EchoArgs args, AgentToolContext context)
            => Task.FromResult($"echo:{args.Message}:{context.ResourceId}");
    }

    private sealed class FakeLlmAdapter : ILlmProviderAdapter
    {
        private readonly Queue<List<OpenAiModels.StreamChunk>> _turns;
        public List<OpenAiModels.ChatCompletionRequest> Requests { get; } = new();

        public FakeLlmAdapter(params List<OpenAiModels.StreamChunk>[] turns)
        {
            _turns = new Queue<List<OpenAiModels.StreamChunk>>(turns);
        }

        public async IAsyncEnumerable<OpenAiModels.StreamChunk> CompleteStreamAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            [EnumeratorCancellation] CancellationToken ct)
        {
            Requests.Add(new OpenAiModels.ChatCompletionRequest
            {
                Model = request.Model,
                Tools = request.Tools,
                Messages = request.Messages.ToList()
            });

            var chunks = _turns.Count > 0 ? _turns.Dequeue() : new List<OpenAiModels.StreamChunk>();
            foreach (var chunk in chunks)
            {
                await Task.Yield();
                yield return chunk;
            }
        }

        public Task<OpenAiModels.ChatCompletionResponse?> CompleteAsync(
            OpenAiModels.ChatCompletionRequest request,
            LlmCredentials credentials,
            CancellationToken ct)
            => Task.FromResult<OpenAiModels.ChatCompletionResponse?>(null);
    }

    [Fact]
    public void TextToolCallParser_ParsesXmlJsonAndDsmlBlocks()
    {
        var raw = """
            Checking that now.
            <tool_call>{"name":"echo","arguments":{"message":"hi"}}</tool_call>
            <｜DSML｜calls><｜DSML｜invoke name="other"><｜DSML｜parameter name="count">3</｜DSML｜parameter></｜DSML｜invoke></｜DSML｜calls>
            """;

        Assert.True(TextToolCallParser.ContainsToolCallSyntax(raw));
        var calls = TextToolCallParser.ParseToolCalls(raw);
        Assert.Equal(2, calls.Count);
        Assert.Equal("echo", calls[0].Function.Name);
        Assert.Equal("other", calls[1].Function.Name);

        var stripped = TextToolCallParser.StripToolCalls(raw);
        Assert.Equal("Checking that now.", stripped);
    }

    [Fact]
    public void ChatStreamWriter_FormatsAssistantUiWireLines()
    {
        var writer = new ChatStreamWriter();
        Assert.StartsWith("f:{\"messageId\":\"m_abc\"}", writer.MessageId("m_abc"));
        Assert.Equal("0:\"hello\"\n", writer.TextDelta("hello"));
        Assert.StartsWith("9:", writer.ToolCall("c1", "echo", "{\"message\":\"hi\"}"));
        Assert.StartsWith("a:", writer.ToolResult("c1", "ok"));
        Assert.StartsWith("e:", writer.StepFinish("stop", false));
        Assert.StartsWith("d:", writer.StreamDone());
    }

    [Fact]
    public async Task AgentToolExecutor_HandlesKnownAndUnknownTools()
    {
        var executor = new AgentToolExecutor(new IAgentTool[] { new EchoTool() }, NullLogger<AgentToolExecutor>.Instance);
        var resourceId = Guid.NewGuid();
        var ctx = AgentToolContext.Create(Guid.NewGuid(), resourceId);

        var ok = await executor.ExecuteAsync("echo", """{"message":"world"}""", ctx);
        Assert.Equal($"echo:world:{resourceId}", ok.ToDisplayText());

        var missing = await executor.ExecuteAsync("nope", "{}", ctx);
        Assert.IsType<ToolErrorPayload>(missing.Result);
    }

    [Fact]
    public async Task AgentToolLoopRunner_ExecutesToolTurnAndReturnsFinalText()
    {
        var turn1 = new List<OpenAiModels.StreamChunk>
        {
            new()
            {
                Choices = new List<OpenAiModels.StreamChoice>
                {
                    new()
                    {
                        Delta = new OpenAiModels.StreamDelta
                        {
                            ToolCalls = new List<OpenAiModels.StreamToolCall>
                            {
                                new()
                                {
                                    Index = 0,
                                    Id = "tc_1",
                                    Function = new OpenAiModels.StreamToolCallFunction
                                    {
                                        Name = "echo",
                                        Arguments = """{"message":"ping"}"""
                                    }
                                }
                            }
                        },
                        FinishReason = "tool_calls"
                    }
                }
            }
        };

        var turn2 = new List<OpenAiModels.StreamChunk>
        {
            new()
            {
                Choices = new List<OpenAiModels.StreamChoice>
                {
                    new()
                    {
                        Delta = new OpenAiModels.StreamDelta { Content = "Done!" },
                        FinishReason = "stop"
                    }
                }
            }
        };

        var adapter = new FakeLlmAdapter(turn1, turn2);
        var executor = new AgentToolExecutor(new IAgentTool[] { new EchoTool() }, NullLogger<AgentToolExecutor>.Instance);
        var runner = new AgentToolLoopRunner(adapter, executor, new ChatStreamWriter(), NullLogger<AgentToolLoopRunner>.Instance);

        var payload = new OpenAiModels.ChatCompletionRequest
        {
            Model = "test-model",
            Messages = new List<OpenAiModels.OpenAiMessage>
            {
                new() { Role = "user", Content = "Run echo" }
            }
        };

        var events = new List<AgentToolLoopEvent>();
        await foreach (var ev in runner.RunStreamAsync(new AgentToolLoopRequest(
            payload,
            new LlmCredentials("http://localhost", "key", "test-model"),
            AgentToolContext.Create(Guid.NewGuid(), Guid.Empty))))
        {
            events.Add(ev);
        }

        Assert.Contains(events, e => e.Kind == AgentToolLoopEventKind.ToolExecuted && e.ToolName == "echo");
        var completed = Assert.Single(events, e => e.Kind == AgentToolLoopEventKind.Completed);
        Assert.Equal("Done!", completed.AccumulatedText);
    }

    [Fact]
    public async Task AgentToolLoopRunner_ForcesSynthesisWhenMaxRoundsReached()
    {
        var toolChunk = new List<OpenAiModels.StreamChunk>
        {
            new()
            {
                Choices = new List<OpenAiModels.StreamChoice>
                {
                    new()
                    {
                        Delta = new OpenAiModels.StreamDelta { Content = "<tool_call>{\"name\":\"echo\",\"arguments\":{\"message\":\"loop\"}}</tool_call>" },
                        FinishReason = "stop"
                    }
                }
            }
        };

        var finalChunk = new List<OpenAiModels.StreamChunk>
        {
            new()
            {
                Choices = new List<OpenAiModels.StreamChoice>
                {
                    new()
                    {
                        Delta = new OpenAiModels.StreamDelta { Content = "Synthesized summary" },
                        FinishReason = "stop"
                    }
                }
            }
        };

        var adapter = new FakeLlmAdapter(toolChunk, finalChunk);
        var executor = new AgentToolExecutor(new IAgentTool[] { new EchoTool() }, NullLogger<AgentToolExecutor>.Instance);
        var runner = new AgentToolLoopRunner(adapter, executor, new ChatStreamWriter(), NullLogger<AgentToolLoopRunner>.Instance);

        var payload = new OpenAiModels.ChatCompletionRequest
        {
            Model = "test-model",
            Tools = new List<OpenAiModels.OpenAiTool> { new() { Function = new OpenAiModels.OpenAiFunction { Name = "echo" } } },
            Messages = new List<OpenAiModels.OpenAiMessage> { new() { Role = "user", Content = "go" } }
        };

        var events = new List<AgentToolLoopEvent>();
        await foreach (var ev in runner.RunStreamAsync(new AgentToolLoopRequest(
            payload,
            new LlmCredentials("http://localhost", "key", "test-model"),
            AgentToolContext.Create(Guid.NewGuid()),
            MaxRounds: 1,
            ForceSynthesisOnMaxRounds: true)))
        {
            events.Add(ev);
        }

        Assert.Equal(2, adapter.Requests.Count);
        Assert.Null(adapter.Requests[1].Tools);
        Assert.Contains(events, e => e.Kind == AgentToolLoopEventKind.StreamLine && e.StreamLine == "0:\"Synthesized summary\"\n");
    }
}
