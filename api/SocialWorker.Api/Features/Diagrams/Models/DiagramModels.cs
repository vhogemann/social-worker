using System;

namespace SocialWorker.Api.Features.Diagrams.Models;

public sealed record DiagramResult(
    bool Success,
    Guid? MediaAssetId,
    string? MarkdownTag,
    string Message,
    string? Error = null)
{
    public static DiagramResult Ok(Guid mediaAssetId, string markdownTag, string message) =>
        new(true, mediaAssetId, markdownTag, message);

    public static DiagramResult Fail(string message, string? error = null) =>
        new(false, null, null, message, error ?? message);
}
