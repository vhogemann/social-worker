using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record UpdateVideoMetadataArgs(
    Guid? ProjectId = null,
    Guid? VersionId = null,
    string? Title = null,
    string? Description = null);

public sealed class UpdateVideoMetadataTool : AgentToolBase<UpdateVideoMetadataArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "title": { "type": "string", "description": "Updated video title (updates project title when targeting Main Edit, or version title for secondary versions)." },
        "description": { "type": "string", "description": "Updated publish-ready video description." }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoProjectService _projectService;
    private readonly IVideoVersionService _versionService;

    public UpdateVideoMetadataTool(
        VideoStudioDbContext db,
        IVideoProjectService projectService,
        IVideoVersionService versionService)
    {
        _db = db;
        _projectService = projectService;
        _versionService = versionService;
    }

    public override string Name => "update_video_metadata";
    public override string Description => "Updates the publish-ready title and/or description for the active video project or version.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(UpdateVideoMetadataArgs args, AgentToolContext context)
    {
        if (args.Title is null && args.Description is null)
        {
            throw new InvalidOperationException("Provide at least one of title or description.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken)
            ?? throw new InvalidOperationException($"Video project '{projectId}' not found.");

        var targetVersion = await VideoToolSchemaHelper.ResolveTargetVersionAsync(
            _db,
            project,
            args.VersionId,
            context,
            persistIfCreated: false,
            context.CancellationToken);

        if (targetVersion.IsPrimary)
        {
            var result = await _projectService.UpdateMetadataAsync(
                context.UserId,
                projectId,
                new UpdateVideoProjectRequest(
                    Title: args.Title,
                    Description: args.Description),
                context.CancellationToken);

            if (!result.IsSuccess || result.Value is null)
            {
                throw new InvalidOperationException(result.Error ?? "Failed updating video metadata.");
            }

            return new
            {
                projectId = result.Value.Id,
                versionId = targetVersion.Id,
                isPrimary = true,
                title = result.Value.Title,
                description = result.Value.Description
            };
        }

        var versionResult = await _versionService.UpdateMetadataAsync(
            context.UserId,
            projectId,
            targetVersion.Id,
            new UpdateVideoVersionRequest(
                Title: args.Title,
                Description: args.Description),
            context.CancellationToken);

        if (!versionResult.IsSuccess || versionResult.Value is null)
        {
            throw new InvalidOperationException(versionResult.Error ?? "Failed updating version metadata.");
        }

        return new
        {
            projectId,
            versionId = versionResult.Value.Id,
            isPrimary = false,
            title = versionResult.Value.Title,
            description = versionResult.Value.Description
        };
    }
}
