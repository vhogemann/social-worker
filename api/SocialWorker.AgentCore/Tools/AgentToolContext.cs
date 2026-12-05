using System;
using System.Collections.Generic;
using System.Threading;

namespace SocialWorker.AgentCore.Tools;

public sealed record AgentToolContext(
    Guid UserId,
    Guid? ResourceId = null,
    IReadOnlyDictionary<string, object?>? Metadata = null,
    CancellationToken CancellationToken = default)
{
    public static AgentToolContext Create(
        Guid userId,
        Guid? resourceId = null,
        IReadOnlyDictionary<string, object?>? metadata = null,
        CancellationToken cancellationToken = default)
        => new(userId, resourceId, metadata, cancellationToken);
}
