using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.AgentCore.Tools;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;
using SocialWorker.Mcp.Services;

namespace SocialWorker.Mcp.Tests;

public sealed class McpTests
{
    private sealed record GreetArgs(string Name);

    private sealed class GreetTool : AgentToolBase<GreetArgs, string>
    {
        public override string Name => "greet";
        public override string Description => "Greets a user";
        public override JsonElement Parameters { get; } = JsonDocument.Parse("""{"type":"object","properties":{"name":{"type":"string"}}}""").RootElement;

        public override Task<string> ExecuteAsync(GreetArgs args, AgentToolContext context)
            => Task.FromResult($"Hello {args.Name} ({context.ResourceId})");
    }

    private sealed class StubResourceProvider : IMcpResourceProvider
    {
        public Task<IReadOnlyList<McpResourceDefinition>> ListResourcesAsync(Guid userId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<McpResourceDefinition>>(new List<McpResourceDefinition>
            {
                new("test://item/1", "Item 1")
            });

        public Task<McpResourceReadResult?> ReadResourceAsync(string uri, Guid userId, CancellationToken ct)
            => Task.FromResult(uri == "test://item/1"
                ? new McpResourceReadResult(new List<McpResourceContent> { McpResourceContent.AsText(uri, "text/plain", "content") })
                : null);
    }

    private sealed class StubPromptProvider : IMcpPromptProvider
    {
        public IReadOnlyList<McpPromptDefinition> ListPrompts()
            => new List<McpPromptDefinition> { new("sample_prompt", "A sample prompt") };
    }

    [Fact]
    public async Task McpServer_HandlesProtocolLifecycleAndAdaptsAgentTools()
    {
        var executor = new AgentToolExecutor(new IAgentTool[] { new GreetTool() }, NullLogger<AgentToolExecutor>.Instance);
        var toolProvider = new AgentToolMcpAdapter(new IAgentTool[] { new GreetTool() }, executor);
        var options = new McpServerOptions { ServerName = "VideoStudio", ServerVersion = "2.0.0" };
        var server = new McpServer(toolProvider, new StubResourceProvider(), new StubPromptProvider(), options);
        var userId = Guid.NewGuid();
        var projectId = Guid.NewGuid();

        var init = await server.HandleRequestAsync(new McpRequest("2.0", 1, "initialize", null), userId, CancellationToken.None);
        Assert.NotNull(init);
        var initResult = Assert.IsType<McpInitializeResult>(init!.Result);
        Assert.Equal("VideoStudio", initResult.ServerInfo.Name);

        Assert.Null(await server.HandleRequestAsync(new McpRequest("2.0", null, "notifications/initialized", null), userId, CancellationToken.None));

        var ping = await server.HandleRequestAsync(new McpRequest("2.0", 2, "ping", null), userId, CancellationToken.None);
        Assert.NotNull(ping?.Result);

        var tools = toolProvider.ListTools();
        Assert.Single(tools);
        Assert.Equal("greet", tools[0].Name);

        var callParams = JsonDocument.Parse(JsonSerializer.Serialize(new { name = "greet", arguments = new { name = "Alice", projectId } })).RootElement;
        var callRes = await server.HandleRequestAsync(new McpRequest("2.0", 3, "tools/call", callParams), userId, CancellationToken.None);
        var toolResult = Assert.IsType<McpToolCallResult>(callRes!.Result);
        Assert.False(toolResult.IsError);
        Assert.Contains($"Hello Alice ({projectId})", toolResult.Content[0].Text);

        var missingToolParams = JsonDocument.Parse("""{"name":"unknown_tool"}""").RootElement;
        var missingToolRes = await server.HandleRequestAsync(new McpRequest("2.0", 4, "tools/call", missingToolParams), userId, CancellationToken.None);
        var missingToolResult = Assert.IsType<McpToolCallResult>(missingToolRes!.Result);
        Assert.True(missingToolResult.IsError);

        var badCall = await server.HandleRequestAsync(new McpRequest("2.0", 5, "tools/call", null), userId, CancellationToken.None);
        Assert.Equal(-32602, badCall!.Error!.Code);

        var resFound = await server.HandleRequestAsync(
            new McpRequest("2.0", 6, "resources/read", JsonDocument.Parse("""{"uri":"test://item/1"}""").RootElement),
            userId,
            CancellationToken.None);
        Assert.NotNull(resFound?.Result);

        var resMissing = await server.HandleRequestAsync(
            new McpRequest("2.0", 7, "resources/read", JsonDocument.Parse("""{"uri":"test://missing"}""").RootElement),
            userId,
            CancellationToken.None);
        Assert.Equal(-32002, resMissing!.Error!.Code);

        var unknownMethod = await server.HandleRequestAsync(new McpRequest("2.0", 8, "nope/method", null), userId, CancellationToken.None);
        Assert.Equal(-32601, unknownMethod!.Error!.Code);
    }

    [Fact]
    public void McpSessionManager_CreatesRetrievesAndCompletesSessions()
    {
        var manager = new McpSessionManager();
        var userId = Guid.NewGuid();
        var session = manager.CreateSession(userId);

        Assert.NotNull(manager.GetSession(session.SessionId));
        Assert.Equal(userId, manager.GetSession(session.SessionId)!.UserId);

        manager.RemoveSession(session.SessionId);
        Assert.Null(manager.GetSession(session.SessionId));
        Assert.True(session.OutgoingChannel.Reader.Completion.IsCompleted);
    }
}
