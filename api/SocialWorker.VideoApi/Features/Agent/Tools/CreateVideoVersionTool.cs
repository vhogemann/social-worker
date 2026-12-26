using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record CreateVideoVersionArgs(
    string Title,
    string Kind = "Short",
    Guid? ProjectId = null,
    Guid? SourceVersionId = null,
    string? AspectRatio = null,
    string? FramingMode = null,
    int? TargetDurationSeconds = null,
    string? GoalPrompt = null,
    List<string>? Tags = null,
    List<string>? SegmentIds = null,
    double? SourceTimelineStart = null,
    double? SourceTimelineEnd = null,
    List<VideoEdlSegment>? Segments = null,
    bool IncludeOverlays = true,
    bool IncludeTextOverlays = true,
    bool? EnableWordHighlightCaptions = null,
    string? InitialAssistantNote = null,
    string? Description = null);

public sealed class CreateVideoVersionTool : AgentToolBase<CreateVideoVersionArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["title"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "title": { "type": "string", "description": "Descriptive title for the new version (e.g. 'Short 1: Why Latency Matters')." },
        "kind": { "type": "string", "enum": ["Short", "Cutdown", "Custom"], "default": "Short" },
        "sourceVersionId": { "type": "string", "description": "Optional source version UUID to fork from (defaults to active version or Main Edit)." },
        "aspectRatio": { "type": "string", "enum": ["9:16", "16:9", "Portrait9x16", "Landscape16x9"] },
        "framingMode": { "type": "string", "enum": ["crop", "blur_pad", "Crop", "BlurPad"] },
        "targetDurationSeconds": { "type": "integer", "minimum": 5, "maximum": 14400 },
        "goalPrompt": { "type": "string" },
        "tags": { "type": "array", "items": { "type": "string" } },
        "segmentIds": { "type": "array", "items": { "type": "string" }, "description": "Optional subset of segment IDs from source version to keep." },
        "sourceTimelineStart": { "type": "number", "description": "Optional edited-timeline start seconds in the source version to slice from." },
        "sourceTimelineEnd": { "type": "number", "description": "Optional edited-timeline end seconds in the source version to slice to." },
        "segments": {
          "type": "array",
          "description": "Optional explicit cut segments (clipId + sourceStart/sourceEnd) for custom or non-contiguous Shorts.",
          "items": {
            "type": "object",
            "required": ["id", "sourceStart", "sourceEnd"],
            "properties": {
              "id": { "type": "string" },
              "clipId": { "type": "string" },
              "sourceStart": { "type": "number" },
              "sourceEnd": { "type": "number" },
              "framingMode": { "type": "string", "enum": ["crop", "blur_pad"] },
              "label": { "type": "string" },
              "reason": { "type": "string" }
            }
          }
        },
        "includeOverlays": { "type": "boolean", "default": true },
        "includeTextOverlays": { "type": "boolean", "default": true },
        "enableWordHighlightCaptions": { "type": "boolean", "description": "Defaults to true for 9:16 Shorts." },
        "initialAssistantNote": { "type": "string", "description": "Optional concise intro note seeded into the new version's chat thread summarizing its hook and angle." },
        "description": { "type": "string", "description": "Optional publish-ready description for this version." }
      }
    }
    """);

    private readonly IVideoVersionService _versionService;

    public CreateVideoVersionTool(IVideoVersionService versionService)
    {
        _versionService = versionService;
    }

    public override string Name => "create_video_version";
    public override string Description => "Creates a new independent version inside the video project (e.g., a 9:16 vertical Short sliced from the 16:9 Main Edit) with remapped overlays and optional word-highlight captions.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(CreateVideoVersionArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var sourceVersionId = args.SourceVersionId ?? VideoToolSchemaHelper.ResolveVersionId(null, context);

        var kind = ParseVersionKind(args.Kind);
        var aspect = ParseAspectRatio(args.AspectRatio);
        var framing = ParseFramingMode(args.FramingMode);

        var result = await _versionService.CreateAsync(
            context.UserId,
            projectId,
            new CreateVideoVersionRequest(
                Title: args.Title,
                Kind: kind,
                SourceVersionId: sourceVersionId,
                AspectRatio: aspect,
                FramingMode: framing,
                TargetDurationSeconds: args.TargetDurationSeconds,
                GoalPrompt: args.GoalPrompt,
                Tags: args.Tags,
                SegmentIds: args.SegmentIds,
                SourceTimelineStart: args.SourceTimelineStart,
                SourceTimelineEnd: args.SourceTimelineEnd,
                ExplicitSegments: args.Segments,
                IncludeOverlays: args.IncludeOverlays,
                IncludeTextOverlays: args.IncludeTextOverlays,
                EnableWordHighlightCaptions: args.EnableWordHighlightCaptions,
                InitialAssistantNote: args.InitialAssistantNote,
                Description: args.Description),
            context.CancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed creating video version.");
        }

        return result.Value;
    }

    private static VideoVersionKind ParseVersionKind(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return VideoVersionKind.Short;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "cutdown" => VideoVersionKind.Cutdown,
            "custom" => VideoVersionKind.Custom,
            "main" => VideoVersionKind.Main,
            _ => VideoVersionKind.Short
        };
    }

    private static VideoAspectRatio? ParseAspectRatio(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "9:16" or "portrait9x16" => VideoAspectRatio.Portrait9x16,
            "16:9" or "landscape16x9" => VideoAspectRatio.Landscape16x9,
            _ => null
        };
    }

    private static VideoFramingMode? ParseFramingMode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "blur_pad" or "blurpad" => VideoFramingMode.BlurPad,
            "crop" => VideoFramingMode.Crop,
            _ => null
        };
    }
}
