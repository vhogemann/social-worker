using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SocialWorker.Mcp.Models;

namespace SocialWorker.Mcp.Abstractions;

public interface IMcpResourceProvider
{
    Task<IReadOnlyList<McpResourceDefinition>> ListResourcesAsync(Guid userId, CancellationToken ct);
    Task<McpResourceReadResult?> ReadResourceAsync(string uri, Guid userId, CancellationToken ct);
}
