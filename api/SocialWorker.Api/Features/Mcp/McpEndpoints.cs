using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using SocialWorker.Api.Infrastructure;
using SocialWorker.Mcp.Abstractions;
using SocialWorker.Mcp.Endpoints;

namespace SocialWorker.Api.Features.Mcp;

public static class McpEndpoints
{
    public static void MapMcpEndpoints(this WebApplication app)
    {
        app.MapMcpServer(new McpServerOptions
        {
            ServerName = "SocialWorker",
            ServerVersion = "1.0.0",
            ProtocolVersion = "2024-11-05",
            RoutePrefixes = new[] { "/api/mcp", "/mcp" },
            UserIdResolver = principal => principal.GetUserId(),
            BaseUrlResolver = GetBaseUrl
        });
    }

    public static string GetBaseUrl(HttpContext ctx) => Auth.McpOAuthEndpoints.GetBaseUrl(ctx);
}
