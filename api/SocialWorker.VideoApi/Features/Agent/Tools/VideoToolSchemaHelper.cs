using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

internal static class VideoToolSchemaHelper
{
    public static Guid ResolveProjectId(Guid? explicitProjectId, AgentToolContext context)
    {
        var projectId = explicitProjectId ?? context.ResourceId;
        if (!projectId.HasValue || projectId.Value == Guid.Empty)
        {
            throw new InvalidOperationException("projectId is required either as an argument or resource context.");
        }

        return projectId.Value;
    }

    public static Guid? ResolveVersionId(Guid? explicitVersionId, AgentToolContext context)
    {
        if (explicitVersionId.HasValue && explicitVersionId.Value != Guid.Empty)
        {
            return explicitVersionId.Value;
        }

        if (context.Metadata is not null && context.Metadata.TryGetValue("versionId", out var raw) && raw is not null)
        {
            if (raw is Guid g && g != Guid.Empty)
            {
                return g;
            }

            if (raw is string s && Guid.TryParse(s, out var parsed) && parsed != Guid.Empty)
            {
                return parsed;
            }
        }

        return null;
    }

    public static async Task<VideoProjectVersion> ResolveTargetVersionAsync(
        VideoStudioDbContext db,
        VideoProject project,
        Guid? explicitVersionId,
        AgentToolContext context,
        bool persistIfCreated = true,
        CancellationToken ct = default)
    {
        var primary = project.Versions.FirstOrDefault(v => v.IsPrimary);
        if (primary is null)
        {
            primary = await db.VideoProjectVersions
                .FirstOrDefaultAsync(v => v.ProjectId == project.Id && v.IsPrimary, ct);
            if (primary is null)
            {
                primary = VideoProjectVersion.CreatePrimaryFromProject(project);
                if (persistIfCreated)
                {
                    db.VideoProjectVersions.Add(primary);
                }
            }

            if (!project.Versions.Contains(primary))
            {
                project.Versions.Add(primary);
            }
        }

        var targetVersionId = ResolveVersionId(explicitVersionId, context);
        if (!targetVersionId.HasValue)
        {
            return primary;
        }

        var match = project.Versions.FirstOrDefault(v => v.Id == targetVersionId.Value)
            ?? await db.VideoProjectVersions.FirstOrDefaultAsync(v => v.ProjectId == project.Id && v.Id == targetVersionId.Value, ct);

        if (match is null)
        {
            throw new InvalidOperationException($"Video version '{targetVersionId.Value}' not found.");
        }

        if (!project.Versions.Contains(match))
        {
            project.Versions.Add(match);
        }

        return match;
    }

    public static async Task<int> GetNextVersionRevisionNumberAsync(
        VideoStudioDbContext db,
        VideoProjectVersion version,
        CancellationToken ct = default)
    {
        var maxRev = await db.VideoEdlRevisions
            .Where(r => r.VersionId == version.Id || (version.IsPrimary && r.VersionId == null && r.ProjectId == version.ProjectId))
            .Select(r => (int?)r.RevisionNumber)
            .MaxAsync(ct);

        return (maxRev ?? 0) + 1;
    }

    public static JsonElement ParseSchema(string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        return doc.RootElement.Clone();
    }

    public static object FormatAssetResult(VisualAssetOperationResult result, string fallbackError)
    {
        if (!result.IsSuccess || result.Asset is null)
        {
            throw new InvalidOperationException(result.Error ?? fallbackError);
        }

        var displayHint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
            result.Asset.Width,
            result.Asset.Height,
            result.Asset.Kind,
            result.ProjectAspectRatio);

        return new
        {
            assetId = result.Asset.Id,
            kind = result.Asset.Kind.ToString(),
            title = result.Asset.Title,
            signedUrl = result.Asset.SignedUrl,
            filePath = result.FilePath,
            width = result.Asset.Width,
            height = result.Asset.Height,
            mimeType = result.Asset.MimeType,
            durationSeconds = result.Asset.DurationSeconds,
            posterSignedUrl = result.Asset.PosterSignedUrl,
            renderedSizes = new
            {
                fullscreen = displayHint.Fullscreen,
                split_top = displayHint.SplitTop,
                pip = displayHint.Pip,
                lower_third = displayHint.LowerThird
            },
            recommendedLayouts = displayHint.RecommendedLayouts,
            visibilityWarning = displayHint.VisibilityWarning
        };
    }
}
