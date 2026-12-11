using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record ConfigureCaptionsArgs(
    Guid? ProjectId = null,
    bool? Enabled = null,
    string? Style = null,
    string? Position = null,
    int? MaxWordsPerCue = null,
    double? FontScale = null,
    bool? Uppercase = null,
    string? PrimaryColor = null,
    string? HighlightColor = null,
    List<VideoEdlCaptionCueOverride>? CueOverrides = null,
    bool ClearCueOverrides = false,
    string? Summary = null,
    Guid? VersionId = null);

public sealed class ConfigureCaptionsTool : AgentToolBase<ConfigureCaptionsArgs, object>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "enabled": { "type": "boolean", "description": "Enable or disable burned-in captions on the video." },
        "style": { "type": "string", "enum": ["word_highlight", "bold_outline", "clean_bar"], "description": "Caption visual style preset." },
        "position": { "type": "string", "enum": ["bottom", "center", "top"], "description": "Vertical placement of burned-in captions." },
        "maxWordsPerCue": { "type": "integer", "minimum": 1, "maximum": 10, "description": "Max spoken words grouped per caption cue (3-5 recommended for Reels/Shorts)." },
        "fontScale": { "type": "number", "minimum": 0.7, "maximum": 1.8, "description": "Font size multiplier (default 1.0)." },
        "uppercase": { "type": "boolean", "description": "Render caption text in uppercase." },
        "primaryColor": { "type": "string", "description": "Hex color #RRGGBB for caption text (default #FFFFFF)." },
        "highlightColor": { "type": "string", "description": "Hex color #RRGGBB for the active word in word_highlight style (default #FACC15)." },
        "cueOverrides": {
          "type": "array",
          "description": "Optional list of caption cue text fixes or hides merged by cue index.",
          "items": {
            "type": "object",
            "required": ["index"],
            "properties": {
              "index": { "type": "integer", "minimum": 0 },
              "text": { "type": "string" },
              "hidden": { "type": "boolean" }
            }
          }
        },
        "clearCueOverrides": { "type": "boolean", "description": "Clear all previous cue text overrides before applying any new ones." },
        "summary": { "type": "string" }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoEdlValidator _validator;

    public ConfigureCaptionsTool(VideoStudioDbContext db, IVideoEdlValidator validator)
    {
        _db = db;
        _validator = validator;
    }

    public override string Name => "configure_captions";
    public override string Description => "Enables or styles auto-synced burned-in captions (word_highlight, bold_outline, clean_bar) and optionally overrides/hides specific caption cues by index.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(ConfigureCaptionsArgs args, AgentToolContext context)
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

        var currentCaptions = existingEdl.Captions ?? new VideoEdlCaptionSettings();
        var mergedOverrides = args.ClearCueOverrides
            ? new Dictionary<int, VideoEdlCaptionCueOverride>()
            : (currentCaptions.CueOverrides ?? []).ToDictionary(o => o.Index);

        if (args.CueOverrides is not null)
        {
            foreach (var incoming in args.CueOverrides)
            {
                if (string.IsNullOrWhiteSpace(incoming.Text) && !incoming.Hidden)
                {
                    mergedOverrides.Remove(incoming.Index);
                }
                else
                {
                    mergedOverrides[incoming.Index] = new VideoEdlCaptionCueOverride
                    {
                        Index = incoming.Index,
                        Text = string.IsNullOrWhiteSpace(incoming.Text) ? null : incoming.Text.Trim(),
                        Hidden = incoming.Hidden
                    };
                }
            }
        }

        var nextCaptions = new VideoEdlCaptionSettings
        {
            Enabled = args.Enabled ?? currentCaptions.Enabled,
            Style = args.Style ?? currentCaptions.Style,
            Position = args.Position ?? currentCaptions.Position,
            MaxWordsPerCue = args.MaxWordsPerCue ?? currentCaptions.MaxWordsPerCue,
            FontScale = args.FontScale ?? currentCaptions.FontScale,
            Uppercase = args.Uppercase ?? currentCaptions.Uppercase,
            PrimaryColor = args.PrimaryColor ?? currentCaptions.PrimaryColor,
            HighlightColor = args.HighlightColor ?? currentCaptions.HighlightColor,
            CueOverrides = mergedOverrides.Values.OrderBy(o => o.Index).ToList()
        };

        var updatedEdl = existingEdl with { Captions = nextCaptions };
        var knownAssets = project.VisualAssets.Select(a => a.Id).ToHashSet();
        var validation = VideoClipEdlHelper.ValidateEdlForProject(_validator, updatedEdl, project, knownAssets);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException("Caption configuration failed validation: " + string.Join("; ", validation.Errors));
        }

        var nextRevision = await VideoToolSchemaHelper.GetNextVersionRevisionNumberAsync(_db, version, context.CancellationToken);
        var edlJson = JsonSerializer.Serialize(updatedEdl, JsonOptions);
        var summary = string.IsNullOrWhiteSpace(args.Summary)
            ? (nextCaptions.Enabled ? $"Enabled {nextCaptions.Style} captions" : "Updated caption settings")
            : args.Summary.Trim();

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
            captions = nextCaptions,
            summary
        };
    }
}
