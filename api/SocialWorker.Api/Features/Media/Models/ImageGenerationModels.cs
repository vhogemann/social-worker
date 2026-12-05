using System;
using System.Collections.Generic;

namespace SocialWorker.Api.Features.Media.Models;

public sealed record GenerateImageRequest(
    Guid DraftId,
    string Prompt,
    string? AspectRatio = "1:1",
    string? Model = null,
    string? TemplateId = null,
    Dictionary<string, string>? TemplateSlots = null,
    string? AltText = null)
{
    public GenerateImageCommand ToCommand(Guid userId) => new(
        userId,
        DraftId,
        Prompt,
        AspectRatio ?? "1:1",
        Model,
        TemplateId,
        TemplateSlots,
        AltText);
}

public sealed record GenerateImageCommand(
    Guid UserId,
    Guid DraftId,
    string Prompt,
    string AspectRatio = "1:1",
    string? Model = null,
    string? TemplateId = null,
    Dictionary<string, string>? TemplateSlots = null,
    string? AltText = null);

public sealed record GeneratedImageResult(
    Guid MediaAssetId,
    string MarkdownTag,
    string Url,
    int Width,
    int Height,
    string MimeType);
