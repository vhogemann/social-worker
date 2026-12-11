using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record TextOverlayInputArgs(
    string? Id = null,
    string? Text = null,
    string? Subtitle = null,
    double? TimelineStart = null,
    double? TimelineEnd = null,
    string? Preset = null,
    string? Position = null,
    double? FontScale = null,
    string? Color = null,
    string? BackgroundColor = null,
    double? BackgroundOpacity = null,
    string? Transition = null,
    int? TransitionDurationMs = null);

public sealed record ManageTextOverlaysArgs(
    string Action,
    Guid? ProjectId = null,
    string? OverlayId = null,
    TextOverlayInputArgs? Overlay = null,
    string? Summary = null,
    Guid? VersionId = null);

public sealed class ManageTextOverlaysTool : AgentToolBase<ManageTextOverlaysArgs, object>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["action"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "action": { "type": "string", "enum": ["add", "update", "remove", "clear"], "description": "Operation to perform on custom text overlays." },
        "overlayId": { "type": "string", "description": "Target text overlay ID for update/remove actions." },
        "overlay": {
          "type": "object",
          "properties": {
            "id": { "type": "string" },
            "text": { "type": "string", "description": "Primary text to render on screen." },
            "subtitle": { "type": "string", "description": "Optional smaller secondary line (great for titles or lower thirds)." },
            "timelineStart": { "type": "number" },
            "timelineEnd": { "type": "number" },
            "preset": { "type": "string", "enum": ["title", "callout", "lower_third", "badge"] },
            "position": { "type": "string", "enum": ["top", "center", "bottom", "top_left", "top_right", "bottom_left", "bottom_right"] },
            "fontScale": { "type": "number", "minimum": 0.6, "maximum": 2.0 },
            "color": { "type": "string", "description": "#RRGGBB hex text color (default #FFFFFF)." },
            "backgroundColor": { "type": "string", "description": "#RRGGBB hex background pill color or 'transparent'." },
            "backgroundOpacity": { "type": "number", "minimum": 0.0, "maximum": 1.0 },
            "transition": { "type": "string", "enum": ["none", "fade"] },
            "transitionDurationMs": { "type": "integer", "minimum": 0, "maximum": 2000 }
          }
        },
        "summary": { "type": "string" }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _validator;

    public ManageTextOverlaysTool(VideoStudioDbContext db, IVideoEdlValidator validator)
    {
        _db = db;
        _validator = validator;
    }

    public override string Name => "manage_text_overlays";
    public override string Description => "Adds, updates, removes, or clears custom on-screen text overlays (titles, callouts, lower thirds, badges) on the video timeline.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ManageTextOverlaysArgs args, AgentToolContext context)
    {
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

        if (string.IsNullOrWhiteSpace(version.CurrentEdlJson))
        {
            throw new InvalidOperationException("Version does not have an active EDL yet.");
        }

        var existingEdl = JsonSerializer.Deserialize<VideoEdl>(version.CurrentEdlJson, JsonOptions)
            ?? throw new InvalidOperationException("Current EDL could not be deserialized.");

        var list = (existingEdl.TextOverlays ?? []).ToList();
        var action = (args.Action ?? string.Empty).Trim().ToLowerInvariant();
        string defaultSummary;

        switch (action)
        {
            case "add":
            {
                if (args.Overlay is null || string.IsNullOrWhiteSpace(args.Overlay.Text))
                {
                    throw new InvalidOperationException("overlay with non-empty text is required for 'add'.");
                }

                var nextId = !string.IsNullOrWhiteSpace(args.Overlay.Id)
                    ? args.Overlay.Id.Trim()
                    : GenerateNextTextId(list);

                var preset = args.Overlay.Preset ?? "callout";
                var defaultPos = preset switch
                {
                    "lower_third" => "bottom",
                    "badge" => "top_right",
                    "title" => "center",
                    _ => "top"
                };

                var item = new VideoEdlTextOverlay
                {
                    Id = nextId,
                    Text = args.Overlay.Text.Trim(),
                    Subtitle = string.IsNullOrWhiteSpace(args.Overlay.Subtitle) ? null : args.Overlay.Subtitle.Trim(),
                    TimelineStart = args.Overlay.TimelineStart ?? 0,
                    TimelineEnd = args.Overlay.TimelineEnd ?? ((args.Overlay.TimelineStart ?? 0) + 3.0),
                    Preset = preset,
                    Position = args.Overlay.Position ?? defaultPos,
                    FontScale = args.Overlay.FontScale ?? 1.0,
                    Color = args.Overlay.Color ?? "#FFFFFF",
                    BackgroundColor = args.Overlay.BackgroundColor ?? (preset == "title" ? "transparent" : "#09090B"),
                    BackgroundOpacity = args.Overlay.BackgroundOpacity ?? (preset == "title" ? 0.0 : 0.78),
                    Transition = args.Overlay.Transition ?? "fade",
                    TransitionDurationMs = args.Overlay.TransitionDurationMs ?? 250
                };

                list.Add(item);
                defaultSummary = $"Added text overlay '{item.Text}'";
                break;
            }
            case "update":
            {
                var targetId = args.OverlayId ?? args.Overlay?.Id;
                if (string.IsNullOrWhiteSpace(targetId) || args.Overlay is null)
                {
                    throw new InvalidOperationException("overlayId and overlay fields are required for 'update'.");
                }

                var idx = list.FindIndex(t => string.Equals(t.Id, targetId, StringComparison.Ordinal));
                if (idx < 0)
                {
                    throw new InvalidOperationException($"Text overlay '{targetId}' not found.");
                }

                var prev = list[idx];
                list[idx] = prev with
                {
                    Text = string.IsNullOrWhiteSpace(args.Overlay.Text) ? prev.Text : args.Overlay.Text.Trim(),
                    Subtitle = args.Overlay.Subtitle is null ? prev.Subtitle : (string.IsNullOrWhiteSpace(args.Overlay.Subtitle) ? null : args.Overlay.Subtitle.Trim()),
                    TimelineStart = args.Overlay.TimelineStart ?? prev.TimelineStart,
                    TimelineEnd = args.Overlay.TimelineEnd ?? prev.TimelineEnd,
                    Preset = args.Overlay.Preset ?? prev.Preset,
                    Position = args.Overlay.Position ?? prev.Position,
                    FontScale = args.Overlay.FontScale ?? prev.FontScale,
                    Color = args.Overlay.Color ?? prev.Color,
                    BackgroundColor = args.Overlay.BackgroundColor ?? prev.BackgroundColor,
                    BackgroundOpacity = args.Overlay.BackgroundOpacity ?? prev.BackgroundOpacity,
                    Transition = args.Overlay.Transition ?? prev.Transition,
                    TransitionDurationMs = args.Overlay.TransitionDurationMs ?? prev.TransitionDurationMs
                };
                defaultSummary = $"Updated text overlay '{targetId}'";
                break;
            }
            case "remove":
            {
                var targetId = args.OverlayId ?? args.Overlay?.Id;
                if (string.IsNullOrWhiteSpace(targetId))
                {
                    throw new InvalidOperationException("overlayId is required for 'remove'.");
                }

                var removed = list.RemoveAll(t => string.Equals(t.Id, targetId, StringComparison.Ordinal));
                if (removed == 0)
                {
                    throw new InvalidOperationException($"Text overlay '{targetId}' not found.");
                }

                defaultSummary = $"Removed text overlay '{targetId}'";
                break;
            }
            case "clear":
            {
                list.Clear();
                defaultSummary = "Cleared all text overlays";
                break;
            }
            default:
                throw new InvalidOperationException($"Unsupported action '{args.Action}'. Use add, update, remove, or clear.");
        }

        var updatedEdl = existingEdl with { TextOverlays = list };
        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_validator, updatedEdl, project, knownAssets);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("Text overlay failed validation: " + string.Join("; ", validation.Errors));
        }

        var nextRevision = await VideoToolSchemaHelper.GetNextVersionRevisionNumberAsync(_db, version, context.CancellationToken);
        var edlJson = JsonSerializer.Serialize(updatedEdl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(args.Summary) ? defaultSummary : args.Summary.Trim();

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

        return new
        {
            projectId = project.Id,
            versionId = version.Id,
            revisionNumber = nextRevision,
            textOverlayCount = list.Count,
            textOverlays = list,
            summary
        };
    }

    private static string GenerateNextTextId(List<VideoEdlTextOverlay> existing)
    {
        var maxNum = 0;
        foreach (var item in existing)
        {
            if (item.Id.StartsWith("txt_", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(item.Id[4..], out var num)
                && num > maxNum)
            {
                maxNum = num;
            }
        }

        return $"txt_{maxNum + 1:00}";
    }
}
