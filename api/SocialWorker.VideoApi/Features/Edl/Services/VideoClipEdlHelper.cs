using System.Text.Json;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Edl.Services;

internal static class VideoClipEdlHelper
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static (IReadOnlyDictionary<Guid, double> DurationsById, Guid? DefaultClipId) BuildClipDurationMap(VideoProject project)
    {
        var ordered = project.SourceClips
            .OrderBy(c => c.ClipIndex)
            .ToList();

        var durations = new Dictionary<Guid, double>();
        foreach (var clip in ordered)
        {
            if (clip.DurationSeconds.HasValue && clip.DurationSeconds.Value > 0)
            {
                durations[clip.Id] = clip.DurationSeconds.Value;
            }
        }

        Guid? defaultClipId = ordered.FirstOrDefault()?.Id;
        return (durations, defaultClipId);
    }

    public static EdlValidationResult ValidateEdlForProject(
        IVideoEdlValidator validator,
        VideoEdl edl,
        VideoProject project,
        ISet<Guid>? knownAssetIds = null)
    {
        var (durations, defaultClipId) = BuildClipDurationMap(project);
        if (durations.Count > 0)
        {
            return validator.Validate(edl, durations, defaultClipId, knownAssetIds);
        }

        return validator.Validate(edl, project.SourceDurationSeconds, knownAssetIds);
    }

    public static int ResolveNextSegmentNumber(VideoEdl edl)
    {
        var maxNum = edl.Segments.Count;
        foreach (var seg in edl.Segments)
        {
            if (seg.Id.StartsWith("seg_", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(seg.Id.AsSpan(4), out var parsed) &&
                parsed > maxNum)
            {
                maxNum = parsed;
            }
        }

        return maxNum + 1;
    }

    public static bool ProjectUsesClip(VideoEdl? edl, VideoProject project, Guid clipId)
    {
        if (edl is null || edl.Segments.Count == 0)
        {
            return false;
        }

        var defaultClipId = project.SourceClips
            .OrderBy(c => c.ClipIndex)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefault();

        return edl.Segments.Any(s => (s.ClipId ?? defaultClipId) == clipId);
    }

    public static bool AnyVersionUsesClip(VideoProject project, Guid clipId)
    {
        var edls = CollectAllEdls(project);
        return edls.Any(edl => ProjectUsesClip(edl, project, clipId));
    }

    public static bool AnyVersionUsesAsset(VideoProject project, Guid assetId)
    {
        var edls = CollectAllEdls(project);
        return edls.Any(edl => edl.Overlays.Any(o => o.MediaAssetId == assetId));
    }

    private static IEnumerable<VideoEdl> CollectAllEdls(VideoProject project)
    {
        if (project.Versions.Count > 0)
        {
            foreach (var version in project.Versions)
            {
                var parsed = TryDeserializeEdl(version.CurrentEdlJson);
                if (parsed is not null)
                {
                    yield return parsed;
                }
            }
        }
        else
        {
            var parsed = TryDeserializeEdl(project.CurrentEdlJson);
            if (parsed is not null)
            {
                yield return parsed;
            }
        }
    }

    private static VideoEdl? TryDeserializeEdl(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<VideoEdl>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
