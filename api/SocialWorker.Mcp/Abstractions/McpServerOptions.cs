using System;
using System.Collections.Generic;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace SocialWorker.Mcp.Abstractions;

public sealed class McpServerOptions
{
    public string ServerName { get; set; } = "SocialWorker";
    public string ServerVersion { get; set; } = "1.0.0";
    public string ProtocolVersion { get; set; } = "2024-11-05";
    public IReadOnlyList<string> RoutePrefixes { get; set; } = new[] { "/api/mcp", "/mcp" };
    public Func<ClaimsPrincipal, Guid?>? UserIdResolver { get; set; }
    public Func<HttpContext, string>? BaseUrlResolver { get; set; }
    public Func<HttpContext, string, string>? ProtectedResourceMetadataUrlBuilder { get; set; }
}
