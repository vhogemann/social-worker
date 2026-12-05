using System;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Models;
using SocialWorker.Mcp.Services;

namespace SocialWorker.Mcp.Endpoints;

public static class McpEndpointRouteBuilderExtensions
{
    public sealed record McpErrorResponse(string Error);

    public static IEndpointRouteBuilder MapMcpServer(this IEndpointRouteBuilder app, McpServerOptions? options = null)
    {
        var effectiveOptions = options ?? new McpServerOptions();

        foreach (var prefix in effectiveOptions.RoutePrefixes)
        {
            var group = app.MapGroup(prefix).RequireAuthorization();

            async Task HandleSse(
                HttpContext ctx,
                ClaimsPrincipal principal,
                McpSessionManager sessionManager,
                CancellationToken ct)
            {
                var baseUrl = ResolveBaseUrl(ctx, effectiveOptions);
                var userId = ResolveUserId(principal, effectiveOptions);
                if (userId is null)
                {
                    ctx.Response.StatusCode = 401;
                    ctx.Response.Headers.Append("WWW-Authenticate",
                        $"Bearer realm=\"mcp\", resource_metadata=\"{ResolveMetadataUrl(ctx, baseUrl, prefix, effectiveOptions)}\"");
                    return;
                }

                ctx.Response.ContentType = "text/event-stream";
                ctx.Response.Headers["Cache-Control"] = "no-cache, no-transform";
                ctx.Response.Headers["X-Accel-Buffering"] = "no";
                await ctx.Response.StartAsync(ct);

                var session = sessionManager.CreateSession(userId.Value);
                var endpointMessage = $"event: endpoint\ndata: {baseUrl}{prefix}/message?sessionId={session.SessionId}\n\n";
                await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(endpointMessage), ct);
                await ctx.Response.Body.FlushAsync(ct);

                try
                {
                    while (!ct.IsCancellationRequested)
                    {
                        var response = await session.OutgoingChannel.Reader.ReadAsync(ct);
                        var json = JsonSerializer.Serialize(response);
                        var msg = $"event: message\ndata: {json}\n\n";
                        await ctx.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(msg), ct);
                        await ctx.Response.Body.FlushAsync(ct);
                    }
                }
                catch (OperationCanceledException) { }
                finally
                {
                    sessionManager.RemoveSession(session.SessionId);
                }
            }

            group.MapGet("/sse", HandleSse);
            group.MapGet("/", HandleSse);
            group.MapMethods("/sse", new[] { "HEAD" }, () => Results.Ok());
            group.MapMethods("/", new[] { "HEAD" }, () => Results.Ok());
            group.MapMethods("/sse", new[] { "OPTIONS" }, () => Results.NoContent());
            group.MapMethods("/", new[] { "OPTIONS" }, () => Results.NoContent());

            group.MapPost("/message", async (
                HttpContext ctx,
                McpSessionManager sessionManager,
                McpServer mcpServer,
                CancellationToken ct) =>
            {
                if (!ctx.Request.Query.TryGetValue("sessionId", out var sessionIdVal) || string.IsNullOrWhiteSpace(sessionIdVal))
                {
                    return Results.BadRequest(new McpErrorResponse("Missing 'sessionId' query parameter."));
                }

                var session = sessionManager.GetSession(sessionIdVal.ToString());
                if (session == null)
                {
                    return Results.NotFound(new McpErrorResponse("Session not found or expired."));
                }

                var request = await ctx.Request.ReadFromJsonAsync<McpRequest>(cancellationToken: ct);
                if (request == null)
                {
                    return Results.BadRequest(new McpErrorResponse("Invalid JSON-RPC request."));
                }

                var response = await mcpServer.HandleRequestAsync(request, session.UserId, ct);
                if (response != null)
                {
                    await session.OutgoingChannel.Writer.WriteAsync(response, ct);
                }

                return Results.Accepted();
            }).AllowAnonymous();

            group.MapPost("/sse", async (
                HttpContext ctx,
                ClaimsPrincipal principal,
                McpSessionManager sessionManager,
                McpServer mcpServer,
                CancellationToken ct) =>
            {
                if (ctx.Request.Query.TryGetValue("sessionId", out var sessionIdVal) && !string.IsNullOrWhiteSpace(sessionIdVal))
                {
                    var session = sessionManager.GetSession(sessionIdVal.ToString());
                    if (session == null)
                    {
                        return Results.NotFound(new McpErrorResponse("Session not found or expired."));
                    }

                    var request = await ctx.Request.ReadFromJsonAsync<McpRequest>(cancellationToken: ct);
                    if (request == null) return Results.BadRequest(new McpErrorResponse("Invalid JSON-RPC request."));

                    var response = await mcpServer.HandleRequestAsync(request, session.UserId, ct);
                    if (response != null)
                    {
                        await session.OutgoingChannel.Writer.WriteAsync(response, ct);
                    }

                    return Results.Accepted();
                }

                var userId = ResolveUserId(principal, effectiveOptions);
                if (userId is null)
                {
                    var baseUrl = ResolveBaseUrl(ctx, effectiveOptions);
                    ctx.Response.Headers.Append("WWW-Authenticate",
                        $"Bearer realm=\"mcp\", resource_metadata=\"{ResolveMetadataUrl(ctx, baseUrl, prefix, effectiveOptions)}\"");
                    return Results.Unauthorized();
                }

                var directReq = await ctx.Request.ReadFromJsonAsync<McpRequest>(cancellationToken: ct);
                if (directReq == null) return Results.BadRequest(new McpErrorResponse("Invalid JSON-RPC request."));

                var directRes = await mcpServer.HandleRequestAsync(directReq, userId.Value, ct);
                return directRes != null ? Results.Ok(directRes) : Results.NoContent();
            }).AllowAnonymous();

            async Task<IResult> HandleDirectJsonRpc(
                HttpContext ctx,
                ClaimsPrincipal principal,
                McpServer mcpServer,
                CancellationToken ct)
            {
                var userId = ResolveUserId(principal, effectiveOptions);
                if (userId is null)
                {
                    var baseUrl = ResolveBaseUrl(ctx, effectiveOptions);
                    ctx.Response.Headers.Append("WWW-Authenticate",
                        $"Bearer realm=\"mcp\", resource_metadata=\"{ResolveMetadataUrl(ctx, baseUrl, prefix, effectiveOptions)}\"");
                    return Results.Unauthorized();
                }

                if (ctx.Request.ContentLength == 0)
                {
                    return Results.Ok();
                }

                McpRequest? request;
                try
                {
                    request = await ctx.Request.ReadFromJsonAsync<McpRequest>(cancellationToken: ct);
                }
                catch
                {
                    return Results.BadRequest(new McpErrorResponse("Invalid JSON-RPC request."));
                }

                if (request == null)
                {
                    return Results.BadRequest(new McpErrorResponse("Invalid JSON-RPC request."));
                }

                var response = await mcpServer.HandleRequestAsync(request, userId.Value, ct);
                return response != null ? Results.Ok(response) : Results.NoContent();
            }

            group.MapPost("/", HandleDirectJsonRpc);
        }

        return app;
    }

    private static Guid? ResolveUserId(ClaimsPrincipal principal, McpServerOptions options)
    {
        if (options.UserIdResolver != null)
        {
            return options.UserIdResolver(principal);
        }

        var idClaim = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value
                      ?? principal.FindFirst("sub")?.Value;
        return Guid.TryParse(idClaim, out var id) ? id : null;
    }

    private static string ResolveBaseUrl(HttpContext ctx, McpServerOptions options)
    {
        if (options.BaseUrlResolver != null)
        {
            return options.BaseUrlResolver(ctx);
        }

        return GetDefaultBaseUrl(ctx);
    }

    private static string ResolveMetadataUrl(HttpContext ctx, string baseUrl, string prefix, McpServerOptions options)
    {
        if (options.ProtectedResourceMetadataUrlBuilder != null)
        {
            return options.ProtectedResourceMetadataUrlBuilder(ctx, baseUrl);
        }

        return $"{baseUrl}{prefix}/.well-known/oauth-protected-resource";
    }

    public static string GetDefaultBaseUrl(HttpContext ctx)
    {
        var scheme = ctx.Request.Headers["X-Forwarded-Proto"].ToString();
        scheme = !string.IsNullOrWhiteSpace(scheme)
            ? scheme.Split(',')[0].Trim()
            : ctx.Request.Scheme;

        var host = ctx.Request.Headers["X-Forwarded-Host"].ToString();
        host = !string.IsNullOrWhiteSpace(host)
            ? host.Split(',')[0].Trim()
            : ctx.Request.Host.Value;

        if (!host.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) &&
            !host.StartsWith("127.0.0.1", StringComparison.OrdinalIgnoreCase) &&
            !host.StartsWith("api:", StringComparison.OrdinalIgnoreCase) &&
            !host.StartsWith("web:", StringComparison.OrdinalIgnoreCase))
        {
            scheme = "https";
        }

        return $"{scheme}://{host}";
    }
}
