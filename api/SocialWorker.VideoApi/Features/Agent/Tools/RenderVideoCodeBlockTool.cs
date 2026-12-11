using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record RenderVideoCodeBlockArgs(
    string Code,
    string? Language = null,
    string? Title = null,
    string Theme = "Dark",
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class RenderVideoCodeBlockTool : AgentToolBase<RenderVideoCodeBlockArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["code"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "code": { "type": "string", "description": "Source code snippet to render as a clean syntax-highlighted PNG card." },
        "language": { "type": "string", "description": "Optional language hint such as csharp, typescript, python, json, bash, sql." },
        "title": { "type": "string", "description": "Optional card header title (e.g., filename or symbol name)." },
        "theme": { "type": "string", "enum": ["Dark", "Light"], "default": "Dark" }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public RenderVideoCodeBlockTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "render_video_code_block";
    public override string Description => "Renders a crisp, syntax-highlighted code snippet card PNG scaled for video legibility (best placed in fullscreen or split_top).";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(RenderVideoCodeBlockArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.RenderCodeBlockAsync(
            context.UserId,
            projectId,
            new RenderVideoCodeBlockRequest(
                Code: args.Code,
                Language: args.Language,
                Title: args.Title,
                Theme: args.Theme,
                VersionId: versionId),
            context.CancellationToken);

        return VideoToolSchemaHelper.FormatAssetResult(result, "Failed rendering code block.");
    }
}
