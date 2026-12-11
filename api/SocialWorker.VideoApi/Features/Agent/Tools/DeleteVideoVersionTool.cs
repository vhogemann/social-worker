using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record DeleteVideoVersionArgs(
    Guid VersionId,
    Guid? ProjectId = null);

public sealed class DeleteVideoVersionTool : AgentToolBase<DeleteVideoVersionArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["versionId"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "UUID of the non-primary version to delete." }
      }
    }
    """);

    private readonly IVideoVersionService _versionService;

    public DeleteVideoVersionTool(IVideoVersionService versionService)
    {
        _versionService = versionService;
    }

    public override string Name => "delete_video_version";
    public override string Description => "Deletes a non-primary video version and its rendered output files (the primary Main Edit cannot be deleted).";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(DeleteVideoVersionArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var result = await _versionService.DeleteAsync(
            context.UserId,
            projectId,
            args.VersionId,
            context.CancellationToken);

        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(result.Error ?? "Failed deleting video version.");
        }

        return new
        {
            projectId,
            versionId = args.VersionId,
            deleted = true
        };
    }
}
