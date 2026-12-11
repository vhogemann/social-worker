using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ListVideoRevisionsArgs(
    Guid? ProjectId = null,
    int Limit = 20,
    Guid? VersionId = null);

public sealed class ListVideoRevisionsTool : AgentToolBase<ListVideoRevisionsArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "limit": { "type": "integer", "minimum": 1, "maximum": 50, "default": 20 }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;

    public ListVideoRevisionsTool(VideoStudioDbContext db)
    {
        _db = db;
    }

    public override string Name => "list_video_revisions";
    public override string Description => "Lists EDL revision history for the video version so you can review prior edit states or restore an earlier revision.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ListVideoRevisionsArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var limit = Math.Clamp(args.Limit, 1, 50);

        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken);

        if (project is null)
        {
            throw new InvalidOperationException("Video project not found.");
        }

        var version = await VideoToolSchemaHelper.ResolveTargetVersionAsync(
            _db,
            project,
            args.VersionId,
            context,
            persistIfCreated: false,
            context.CancellationToken);

        var revisions = await _db.VideoEdlRevisions
            .AsNoTracking()
            .Where(r => r.ProjectId == projectId && (r.VersionId == version.Id || (version.IsPrimary && r.VersionId == null)))
            .OrderByDescending(r => r.RevisionNumber)
            .Take(limit)
            .Select(r => new
            {
                revisionNumber = r.RevisionNumber,
                author = r.Author.ToString(),
                summary = r.Summary,
                estimatedDurationSeconds = r.EstimatedDurationSeconds,
                createdAt = r.CreatedAt
            })
            .ToListAsync(context.CancellationToken);

        return new
        {
            projectId = project.Id,
            versionId = version.Id,
            currentEdlRevision = version.CurrentEdlRevision,
            revisions
        };
    }
}
