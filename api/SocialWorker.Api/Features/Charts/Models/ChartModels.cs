using System;

namespace SocialWorker.Api.Features.Charts.Models;

public sealed record ChartResult(
    bool Success,
    Guid? MediaAssetId,
    string? MarkdownTag,
    string Message,
    string? Error = null);
