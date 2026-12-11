using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record RestoreVideoRevisionArgs(
    int RevisionNumber,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class RestoreVideoRevisionTool : AgentToolBase<RestoreVideoRevisionArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["revisionNumber"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "revisionNumber": { "type": "integer", "minimum": 1, "description": "The prior revisionNumber from list_video_revisions to restore non-destructively as a new revision." }
      }
    }
    """);

    private readonly IVideoProjectService _projectService;
    private readonly IVideoVersionService? _versionService;

    public RestoreVideoRevisionTool(IVideoProjectService projectService, IVideoVersionService? versionService = null)
    {
        _projectService = projectService;
        _versionService = versionService;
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
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = _versionService is not null
            ? await _versionService.RestoreRevisionAsync(
                context.UserId,
                projectId,
                versionId,
                args.RevisionNumber,
                context.CancellationToken)
            : await _projectService.RestoreRevisionAsync(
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
