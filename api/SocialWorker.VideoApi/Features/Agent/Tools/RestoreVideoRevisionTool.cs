using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record RestoreVideoRevisionArgs(
    int RevisionNumber,
    Guid? ProjectId = null);

public sealed class RestoreVideoRevisionTool : AgentToolBase<RestoreVideoRevisionArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["revisionNumber"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "revisionNumber": { "type": "integer", "minimum": 1, "description": "The prior revisionNumber from list_video_revisions to restore non-destructively as a new revision." }
      }
    }
    """);

    private readonly IVideoProjectService _projectService;

    public RestoreVideoRevisionTool(IVideoProjectService projectService)
    {
        _projectService = projectService;
    }

    public override string Name => "restore_video_revision";
    public override string Description => "Non-destructively restores an earlier EDL revision by appending it as the new active revision without erasing revision history.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(RestoreVideoRevisionArgs args, AgentToolContext context)
    {
        if (args.RevisionNumber <= 0)
        {
            throw new ArgumentException("revisionNumber must be positive.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var result = await _projectService.RestoreRevisionAsync(
            context.UserId,
            projectId,
            args.RevisionNumber,
            context.CancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? $"Failed restoring EDL revision {args.RevisionNumber}.");
        }

        return new
        {
            restoredFromRevision = args.RevisionNumber,
            newRevisionNumber = result.Value.RevisionNumber,
            author = result.Value.Author.ToString(),
            summary = result.Value.Summary,
            estimatedDurationSeconds = result.Value.EstimatedDurationSeconds,
            edl = result.Value.Edl
        };
    }
}
