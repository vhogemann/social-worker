using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Edl.Services;

internal static class VideoClipEdlHelper
{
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
}
