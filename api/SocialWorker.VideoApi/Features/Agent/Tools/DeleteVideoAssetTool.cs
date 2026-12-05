using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record DeleteVideoAssetArgs(
    Guid AssetId,
    Guid? ProjectId = null);

public sealed class DeleteVideoAssetTool : AgentToolBase<DeleteVideoAssetArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["assetId"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "assetId": { "type": "string", "description": "UUID of an unreferenced visual asset to delete from the project and disk." }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public DeleteVideoAssetTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "delete_video_asset";
    public override string Description => "Deletes an unused or rejected visual asset from the project database and disk. Fails if the asset is currently referenced by any overlay in the active EDL.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(DeleteVideoAssetArgs args, AgentToolContext context)
    {
        if (args.AssetId == Guid.Empty)
        {
            throw new ArgumentException("assetId is required.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var result = await _assetService.DeleteAssetAsync(
            context.UserId,
            projectId,
            args.AssetId,
            context.CancellationToken);

        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(result.Error ?? "Failed deleting visual asset.");
        }

        return new
        {
            deleted = true,
            projectId,
            assetId = args.AssetId
        };
    }
}
