using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ListVideoVersionsArgs(Guid? ProjectId = null);

public sealed class ListVideoVersionsTool : AgentToolBase<ListVideoVersionsArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." }
      }
    }
    """);

    private readonly IVideoVersionService _versionService;

    public ListVideoVersionsTool(IVideoVersionService versionService)
    {
        _versionService = versionService;
    }

    public override string Name => "list_video_versions";
    public override string Description => "Lists all editable/renderable versions (Main Edit, vertical Shorts, cutdowns, custom edits) inside the video project.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ListVideoVersionsArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var result = await _versionService.ListAsync(context.UserId, projectId, context.CancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed listing video versions.");
        }

        return new
        {
            projectId,
            activeVersionId = VideoToolSchemaHelper.ResolveVersionId(null, context),
            versions = result.Value
        };
    }
}
