using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record UpdateVideoEdlArgs(
    JsonElement Edl,
    string? Summary = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class UpdateVideoEdlTool : AgentToolBase<UpdateVideoEdlArgs, object>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["edl"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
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
            },
            "textOverlays": {
              "type": "array",
              "description": "Optional burned-in text overlays (titles, callouts, lower thirds, badges) on the output timeline. Omit to preserve existing textOverlays.",
              "items": {
                "type": "object",
                "required": ["id", "text", "timelineStart", "timelineEnd"],
                "properties": {
                  "id": { "type": "string" },
                  "text": { "type": "string" },
                  "subtitle": { "type": "string" },
                  "timelineStart": { "type": "number" },
                  "timelineEnd": { "type": "number" },
                  "preset": { "type": "string", "enum": ["title", "callout", "lower_third", "badge"] },
                  "position": { "type": "string", "enum": ["top", "center", "bottom", "top_left", "top_right", "bottom_left", "bottom_right"] },
                  "fontScale": { "type": "number" },
                  "color": { "type": "string" },
                  "backgroundColor": { "type": "string" },
                  "backgroundOpacity": { "type": "number" },
                  "transition": { "type": "string", "enum": ["none", "fade"] },
                  "transitionDurationMs": { "type": "integer" }
                }
              }
            },
            "captions": {
              "type": "object",
              "description": "Optional auto-synced caption styling & cue overrides. Omit to preserve existing caption settings."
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
    public override string Description => "Validates and persists a new EDL revision containing speech cut segments (sourceStart/sourceEnd), visual overlays, optional textOverlays, and captions.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(UpdateVideoEdlArgs args, AgentToolContext context)
    {
        if (args.Edl.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("edl object is required.");
        }

        var parsedEdl = JsonSerializer.Deserialize<VideoEdl>(args.Edl.GetRawText(), JsonOptions)
            ?? throw new InvalidOperationException("edl could not be parsed.");

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var project = await _db.VideoProjects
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
            persistIfCreated: true,
            context.CancellationToken);

        if (!string.IsNullOrWhiteSpace(version.CurrentEdlJson))
        {
            var existing = JsonSerializer.Deserialize<VideoEdl>(version.CurrentEdlJson, JsonOptions);
            if (existing is not null)
            {
                var hasTextOverlaysProp = args.Edl.TryGetProperty("textOverlays", out _);
                var hasCaptionsProp = args.Edl.TryGetProperty("captions", out _);
                if (!hasTextOverlaysProp || !hasCaptionsProp)
                {
                    parsedEdl = parsedEdl with
                    {
                        TextOverlays = hasTextOverlaysProp ? parsedEdl.TextOverlays : existing.TextOverlays,
                        Captions = hasCaptionsProp ? parsedEdl.Captions : existing.Captions
                    };
                }
            }
        }

        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_validator, parsedEdl, project, knownAssets);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("EDL validation failed: " + string.Join("; ", validation.Errors));
        }

        var nextRevision = await VideoToolSchemaHelper.GetNextVersionRevisionNumberAsync(_db, version, context.CancellationToken);
        var edlJson = JsonSerializer.Serialize(parsedEdl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(args.Summary) ? "Agent EDL refinement" : args.Summary.Trim();

        var revision = VideoEdlRevision.Create(
            project.Id,
            nextRevision,
            VideoEdlRevisionAuthor.Agent,
            summary,
            edlJson,
            validation.EstimatedDurationSeconds,
            version.Id);

        _db.VideoEdlRevisions.Add(revision);
        version.ApplyEdlRevision(edlJson, nextRevision);
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }
        await _db.SaveChangesAsync(context.CancellationToken);

        var targetDelta = version.TargetDurationSeconds > 0
            ? Math.Round(validation.EstimatedDurationSeconds - version.TargetDurationSeconds, 3)
            : 0;

        return new
        {
            projectId = project.Id,
            versionId = version.Id,
            revisionNumber = nextRevision,
            estimatedDurationSeconds = validation.EstimatedDurationSeconds,
            targetDurationSeconds = version.TargetDurationSeconds,
            deltaFromTargetSeconds = targetDelta,
            segmentCount = parsedEdl.Segments.Count,
            overlayCount = parsedEdl.Overlays.Count,
            textOverlayCount = parsedEdl.TextOverlays.Count,
            captionsEnabled = parsedEdl.Captions.Enabled,
            summary
        };
    }
}
