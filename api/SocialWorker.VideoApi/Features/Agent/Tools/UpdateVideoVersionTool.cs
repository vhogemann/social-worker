using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record UpdateVideoVersionArgs(
    Guid VersionId,
    Guid? ProjectId = null,
    string? Title = null,
    string? Kind = null,
    string? GoalPrompt = null,
    string? AspectRatio = null,
    string? FramingMode = null,
    int? TargetDurationSeconds = null,
    List<string>? Tags = null,
    string? Description = null);

public sealed class UpdateVideoVersionTool : AgentToolBase<UpdateVideoVersionArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["versionId"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "UUID of the version to update." },
        "title": { "type": "string" },
        "kind": { "type": "string", "enum": ["Short", "Cutdown", "Custom"] },
        "goalPrompt": { "type": "string" },
        "aspectRatio": { "type": "string", "enum": ["9:16", "16:9", "Portrait9x16", "Landscape16x9"] },
        "framingMode": { "type": "string", "enum": ["crop", "blur_pad", "Crop", "BlurPad"] },
        "targetDurationSeconds": { "type": "integer", "minimum": 5, "maximum": 14400 },
        "tags": { "type": "array", "items": { "type": "string" } },
        "description": { "type": "string", "description": "Optional updated publish-ready description for this version." }
      }
    }
    """);

    private readonly IVideoVersionService _versionService;

    public UpdateVideoVersionTool(IVideoVersionService versionService)
    {
        _versionService = versionService;
    }

    public override string Name => "update_video_version";
    public override string Description => "Updates metadata (title, description, kind, goalPrompt, aspectRatio, framingMode, targetDurationSeconds, tags) for a project version.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(UpdateVideoVersionArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        VideoVersionKind? kind = args.Kind?.Trim().ToLowerInvariant() switch
        {
            "short" => VideoVersionKind.Short,
            "cutdown" => VideoVersionKind.Cutdown,
            "custom" => VideoVersionKind.Custom,
            _ => null
        };

        VideoAspectRatio? aspect = args.AspectRatio?.Trim().ToLowerInvariant() switch
        {
            "9:16" or "portrait9x16" => VideoAspectRatio.Portrait9x16,
            "16:9" or "landscape16x9" => VideoAspectRatio.Landscape16x9,
            _ => null
        };

        VideoFramingMode? framing = args.FramingMode?.Trim().ToLowerInvariant() switch
        {
            "blur_pad" or "blurpad" => VideoFramingMode.BlurPad,
            "crop" => VideoFramingMode.Crop,
            _ => null
        };

        var result = await _versionService.UpdateMetadataAsync(
            context.UserId,
            projectId,
            args.VersionId,
            new UpdateVideoVersionRequest(
                Title: args.Title,
                Kind: kind,
                GoalPrompt: args.GoalPrompt,
                AspectRatio: aspect,
                FramingMode: framing,
                TargetDurationSeconds: args.TargetDurationSeconds,
                Tags: args.Tags,
                Description: args.Description),
            context.CancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            throw new InvalidOperationException(result.Error ?? "Failed updating video version.");
        }

        return result.Value;
    }
}
