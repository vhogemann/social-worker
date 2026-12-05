using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Mcp.Services;

public sealed class McpServer
{
    private readonly IMcpToolProvider _toolRegistry;
    private readonly IMcpResourceProvider? _resourceRegistry;
    private readonly IMcpPromptProvider? _promptProvider;
    private readonly McpServerOptions _options;
    private readonly ILogger<McpServer>? _logger;

    [ActivatorUtilitiesConstructor]
    public McpServer(
        IMcpToolProvider toolRegistry,
        IMcpResourceProvider? resourceRegistry = null,
        IMcpPromptProvider? promptProvider = null,
        McpServerOptions? options = null,
        ILogger<McpServer>? logger = null)
    {
        _toolRegistry = toolRegistry;
        _resourceRegistry = resourceRegistry;
        _promptProvider = promptProvider;
        _options = options ?? new McpServerOptions();
        _logger = logger;
    }

    public async Task<McpResponse?> HandleRequestAsync(McpRequest request, Guid userId, CancellationToken ct)
    {
        try
        {
            switch (request.Method)
            {
                case "initialize":
                    _logger?.LogInformation("MCP initialize for user {UserId}", userId);
                    var initResult = new McpInitializeResult(
                        _options.ProtocolVersion,
                        new McpServerCapabilities(
                            new McpCapabilityTools(true),
                            _resourceRegistry != null ? new McpCapabilityResources(false, true) : null,
                            _promptProvider != null ? new McpCapabilityPrompts(false) : null),
                        new McpServerInfo(_options.ServerName, _options.ServerVersion));
                    return McpResponse.Success(request.Id, initResult);

                case "notifications/initialized":
                    return null;

                case "ping":
                    return McpResponse.Success(request.Id, new Dictionary<string, object>());

                case "tools/list":
                    _logger?.LogInformation("MCP tools/list requested by user {UserId}", userId);
                    var tools = _toolRegistry.ListTools();
                    return McpResponse.Success(request.Id, new { tools });

                case "tools/call":
                    if (!request.Params.HasValue)
                    {
                        return McpResponse.Fail(request.Id, -32602, "Invalid params: tools/call requires params object.");
                    }

                    var paramsEl = request.Params.Value;
                    if (!paramsEl.TryGetProperty("name", out var nameProp) || string.IsNullOrWhiteSpace(nameProp.GetString()))
                    {
                        return McpResponse.Fail(request.Id, -32602, "Missing 'name' in tools/call params.");
                    }

                    var toolName = nameProp.GetString()!;
                    JsonElement? args = paramsEl.TryGetProperty("arguments", out var a) ? a : null;

                    _logger?.LogInformation("MCP tools/call: tool={ToolName}, user={UserId}, args={Args}", toolName, userId, args?.GetRawText());
                    var callResult = await _toolRegistry.ExecuteToolAsync(toolName, args, userId, ct);
                    _logger?.LogInformation("MCP tools/call completed: tool={ToolName}, isError={IsError}", toolName, callResult.IsError);
                    return McpResponse.Success(request.Id, callResult);

                case "resources/list":
                    var resources = _resourceRegistry != null
                        ? await _resourceRegistry.ListResourcesAsync(userId, ct)
                        : (IReadOnlyList<McpResourceDefinition>)Array.Empty<McpResourceDefinition>();
                    return McpResponse.Success(request.Id, new { resources });

                case "resources/read":
                    if (!request.Params.HasValue || !request.Params.Value.TryGetProperty("uri", out var uriProp) || string.IsNullOrWhiteSpace(uriProp.GetString()))
                    {
                        return McpResponse.Fail(request.Id, -32602, "Missing 'uri' in resources/read params.");
                    }

                    var uri = uriProp.GetString()!;
                    var readResult = _resourceRegistry != null
                        ? await _resourceRegistry.ReadResourceAsync(uri, userId, ct)
                        : null;
                    if (readResult == null)
                    {
                        return McpResponse.Fail(request.Id, -32002, $"Resource not found: {uri}");
                    }

                    return McpResponse.Success(request.Id, readResult);

                case "prompts/list":
                    var prompts = _promptProvider != null
                        ? _promptProvider.ListPrompts()
                        : (IReadOnlyList<McpPromptDefinition>)Array.Empty<McpPromptDefinition>();
                    return McpResponse.Success(request.Id, new { prompts });

                default:
                    return McpResponse.Fail(request.Id, -32601, $"Method '{request.Method}' not found.");
            }
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "MCP request failed: method={Method}", request.Method);
            return McpResponse.Fail(request.Id, -32603, $"Internal server error: {ex.Message}");
        }
    }
}
