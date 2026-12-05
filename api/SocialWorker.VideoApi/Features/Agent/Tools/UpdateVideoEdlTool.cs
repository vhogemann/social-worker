using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record UpdateVideoEdlArgs(
    VideoEdl Edl,
    string? Summary = null,
    Guid? ProjectId = null);

public sealed class UpdateVideoEdlTool : AgentToolBase<UpdateVideoEdlArgs, object>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["edl"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "summary": { "type": "string", "description": "Short summary of what this EDL revision changes." },
        "edl": {
          "type": "object",
          "required": ["segments"],
          "properties": {
            "schemaVersion": { "type": "integer", "default": 1 },
            "aspectRatio": { "type": "string", "enum": ["16:9", "9:16"] },
            "framingMode": { "type": "string", "enum": ["crop", "blur_pad"] },
            "targetDurationSeconds": { "type": "integer" },
            "segments": {
              "type": "array",
              "items": {
                "type": "object",
                "required": ["id", "sourceStart", "sourceEnd"],
                "properties": {
                  "id": { "type": "string" },
                  "clipId": { "type": "string", "description": "Source clip UUID from get_video_state (defaults to primary clip)." },
                  "sourceStart": { "type": "number" },
                  "sourceEnd": { "type": "number" },
                  "framingMode": { "type": "string", "enum": ["crop", "blur_pad"], "description": "Optional per-segment framing override." },
                  "label": { "type": "string" },
                  "reason": { "type": "string" }
                }
              }
            },
            "overlays": {
              "type": "array",
              "items": {
                "type": "object",
                "required": ["id", "mediaAssetId", "timelineStart", "timelineEnd"],
                "properties": {
                  "id": { "type": "string" },
                  "mediaAssetId": { "type": "string" },
                  "kind": { "type": "string" },
                  "title": { "type": "string" },
                  "timelineStart": { "type": "number" },
                  "timelineEnd": { "type": "number" },
                  "layout": {
                    "type": "string",
                    "enum": ["fullscreen", "split_top", "pip_top_right", "pip_bottom_right", "lower_third"],
                    "description": "Anchor mode: fullscreen (100% canvas with dark backdrop, best for detailed charts/diagrams/illustrations), split_top (full width top 45%, keeps speaker visible below), pip_top_right / pip_bottom_right (compact corner <=46%x30% on 9:16 or <=38%x42% on 16:9, only for simple icons/bold visuals), lower_third (wide short bottom banner, <=90%x20% on 9:16 or <=86%x22% on 16:9)."
                  },
                  "transition": { "type": "string", "enum": ["none", "fade"] },
                  "transitionDurationMs": { "type": "integer" }
                }
              }
            }
          }
        }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _validator;

    public UpdateVideoEdlTool(VideoStudioDbContext db, IVideoEdlValidator validator)
    {
        _db = db;
        _validator = validator;
    }

    public override string Name => "update_video_edl";
    public override string Description => "Validates and persists a new EDL revision containing speech cut segments (sourceStart/sourceEnd) and visual overlays (timelineStart/timelineEnd).";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(UpdateVideoEdlArgs args, AgentToolContext context)
    {
        if (args.Edl is null)
        {
            throw new InvalidOperationException("edl is required.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken)
            ?? throw new InvalidOperationException($"Video project '{projectId}' not found.");

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_validator, args.Edl, project, knownAssets);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("EDL validation failed: " + string.Join("; ", validation.Errors));
        }

        var maxRev = await _db.VideoEdlRevisions
            .Where(r => r.ProjectId == project.Id)
            .Select(r => (int?)r.RevisionNumber)
            .MaxAsync(context.CancellationToken);

        var nextRevision = (maxRev ?? 0) + 1;
        var edlJson = JsonSerializer.Serialize(args.Edl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(args.Summary) ? "Agent EDL refinement" : args.Summary.Trim();

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevision,
            VideoEdlRevisionAuthor.Agent,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds);

        _db.VideoEdlRevisions.Add(revision);
        project.ApplyEdlRevision(edlJson, nextRevision);
        await _db.SaveChangesAsync(context.CancellationToken);

        var targetDelta = project.TargetDurationSeconds > 0
            ? Math.Round(validation.EstimatedDurationSeconds - project.TargetDurationSeconds, 3)
            : 0;

        return new
        {
            projectId = project.Id,
            revisionNumber = nextRevision,
            estimatedDurationSeconds = validation.EstimatedDurationSeconds,
            targetDurationSeconds = project.TargetDurationSeconds,
            deltaFromTargetSeconds = targetDelta,
            segmentCount = args.Edl.Segments.Count,
            overlayCount = args.Edl.Overlays.Count,
            summary
        };
    }
}
