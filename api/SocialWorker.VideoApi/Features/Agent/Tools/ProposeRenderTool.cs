using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ProposeRenderArgs(string? Summary = null, Guid? ProjectId = null, Guid? VersionId = null);

public sealed class ProposeRenderTool : AgentToolBase<ProposeRenderArgs, RenderProposalDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "summary": { "type": "string", "description": "Short summary of the edit ready for final render." }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _validator;

    public ProposeRenderTool(VideoStudioDbContext db, IVideoEdlValidator validator)
    {
        _db = db;
        _validator = validator;
    }

    public override string Name => "propose_render";
    public override string Description => "Validates the active version EDL and returns a render readiness proposal requiring explicit user confirmation before queuing FFmpeg.";
    public override JsonElement Parameters => Schema;

    public override async Task<RenderProposalDto> ExecuteAsync(ProposeRenderArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken)
            ?? throw new InvalidOperationException($"Video project '{projectId}' not found.");

        var version = await VideoToolSchemaHelper.ResolveTargetVersionAsync(
            _db,
            project,
            args.VersionId,
            context,
            persistIfCreated: false,
            context.CancellationToken);

        if (string.IsNullOrWhiteSpace(version.CurrentEdlJson))
        {
            throw new InvalidOperationException("Version has no current EDL to propose for rendering.");
        }

        var edl = JsonSerializer.Deserialize<VideoEdl>(version.CurrentEdlJson, JsonOptions)
            ?? throw new InvalidOperationException("Failed deserializing version EDL.");

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_validator, edl, project, knownAssets);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("Current EDL is not render-ready: " + string.Join("; ", validation.Errors));
        }

        var summary = string.IsNullOrWhiteSpace(args.Summary)
            ? $"Version '{version.Title}' EDL revision {version.CurrentEdlRevision} validated ({validation.EstimatedDurationSeconds:F1}s, {edl.Segments.Count} segments, {edl.Overlays.Count} overlays). Ready for final render confirmation."
            : args.Summary.Trim();

        return new RenderProposalDto(
            project.Id,
            version.CurrentEdlRevision,
            validation.EstimatedDurationSeconds,
            edl.Segments.Count,
            edl.Overlays.Count,
            RequiresUserConfirmation: true,
            Summary: summary);
    }
}
