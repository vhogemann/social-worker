using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.Edl.Services;

public interface IVideoEdlValidator
{
    EdlValidationResult Validate(
        VideoEdl edl,
        double? sourceDurationSeconds,
        ISet<Guid>? knownAssetIds = null);

    EdlValidationResult Validate(
        VideoEdl edl,
        IReadOnlyDictionary<Guid, double> clipDurationsById,
        Guid? defaultClipId = null,
        ISet<Guid>? knownAssetIds = null);
}

public sealed class VideoEdlValidator : IVideoEdlValidator
{
    private static readonly HashSet<string> AllowedAspectRatios = new(StringComparer.Ordinal) { "16:9", "9:16" };
    private static readonly HashSet<string> AllowedFramingModes = new(StringComparer.Ordinal) { "crop", "blur_pad" };
    private static readonly HashSet<string> AllowedOverlayLayouts = new(StringComparer.Ordinal)
    {
        "fullscreen",
        "pip_top_right",
        "pip_bottom_right",
        "split_top",
        "lower_third"
    };
    private static readonly HashSet<string> AllowedOverlayTransitions = new(StringComparer.Ordinal) { "none", "fade" };

    public EdlValidationResult Validate(
        VideoEdl edl,
        double? sourceDurationSeconds,
        ISet<Guid>? knownAssetIds = null)
    {
        return ValidateInternal(edl, sourceDurationSeconds, null, null, knownAssetIds);
    }

    public EdlValidationResult Validate(
        VideoEdl edl,
        IReadOnlyDictionary<Guid, double> clipDurationsById,
        Guid? defaultClipId = null,
        ISet<Guid>? knownAssetIds = null)
    {
        ArgumentNullException.ThrowIfNull(clipDurationsById);
        return ValidateInternal(edl, null, clipDurationsById, defaultClipId, knownAssetIds);
    }

    private static EdlValidationResult ValidateInternal(
        VideoEdl edl,
        double? sourceDurationSeconds,
        IReadOnlyDictionary<Guid, double>? clipDurationsById,
        Guid? defaultClipId,
        ISet<Guid>? knownAssetIds)
    {
        ArgumentNullException.ThrowIfNull(edl);

        var errors = new List<string>();

        if (edl.SchemaVersion != 1)
        {
            errors.Add($"Unsupported EDL schemaVersion {edl.SchemaVersion}. Expected 1.");
        }

        if (!AllowedAspectRatios.Contains(edl.AspectRatio))
        {
            errors.Add($"Invalid aspectRatio '{edl.AspectRatio}'. Must be '16:9' or '9:16'.");
        }

        if (!AllowedFramingModes.Contains(edl.FramingMode))
        {
            errors.Add($"Invalid framingMode '{edl.FramingMode}'. Must be 'crop' or 'blur_pad'.");
        }

        if (edl.TargetDurationSeconds.HasValue && (edl.TargetDurationSeconds.Value < 5 || edl.TargetDurationSeconds.Value > 14400))
        {
            errors.Add("targetDurationSeconds must be between 5 and 14400.");
        }

        if (edl.Audio.TargetLufs < -30.0 || edl.Audio.TargetLufs > -5.0)
        {
            errors.Add("audio.targetLufs must be between -30.0 and -5.0.");
        }

        if (edl.Audio.CrossfadeMs < 0 || edl.Audio.CrossfadeMs > 200)
        {
            errors.Add("audio.crossfadeMs must be between 0 and 200.");
        }

        if (edl.JumpCutSmoothing.AlternatingZoomFactor < 1.0 || edl.JumpCutSmoothing.AlternatingZoomFactor > 1.25)
        {
            errors.Add("jumpCutSmoothing.alternatingZoomFactor must be between 1.0 and 1.25.");
        }

        if (edl.Segments.Count == 0)
        {
            errors.Add("EDL must contain at least one segment.");
            return EdlValidationResult.Failure(errors);
        }

        var segmentIds = new HashSet<string>(StringComparer.Ordinal);
        double estimatedDuration = 0;

        foreach (var seg in edl.Segments)
        {
            if (string.IsNullOrWhiteSpace(seg.Id))
            {
                errors.Add("Every EDL segment must have a non-empty id.");
            }
            else if (!segmentIds.Add(seg.Id))
            {
                errors.Add($"Duplicate segment id '{seg.Id}'.");
            }

            if (seg.SourceStart < 0)
            {
                errors.Add($"Segment '{seg.Id}' has negative sourceStart {seg.SourceStart}.");
            }

            if (seg.SourceEnd <= seg.SourceStart + 0.05)
            {
                errors.Add($"Segment '{seg.Id}' must have duration > 0.05s.");
            }

            if (!string.IsNullOrWhiteSpace(seg.FramingMode) && !AllowedFramingModes.Contains(seg.FramingMode))
            {
                errors.Add($"Segment '{seg.Id}' has invalid framingMode '{seg.FramingMode}'. Must be 'crop' or 'blur_pad'.");
            }

            if (clipDurationsById is not null && clipDurationsById.Count > 0)
            {
                var resolvedClipId = seg.ClipId ?? defaultClipId;
                if (!resolvedClipId.HasValue || !clipDurationsById.TryGetValue(resolvedClipId.Value, out var clipDuration))
                {
                    errors.Add($"Segment '{seg.Id}' references unknown or unready clipId '{seg.ClipId}'.");
                }
                else if (clipDuration > 0 && seg.SourceEnd > clipDuration + 0.05)
                {
                    errors.Add($"Segment '{seg.Id}' sourceEnd ({seg.SourceEnd:F2}s) exceeds clip duration ({clipDuration:F2}s).");
                }
            }
            else if (sourceDurationSeconds.HasValue && sourceDurationSeconds.Value > 0 && seg.SourceEnd > sourceDurationSeconds.Value + 0.05)
            {
                errors.Add($"Segment '{seg.Id}' sourceEnd ({seg.SourceEnd:F2}s) exceeds source duration ({sourceDurationSeconds.Value:F2}s).");
            }

            estimatedDuration += Math.Max(0, seg.SourceEnd - seg.SourceStart);
        }

        if (estimatedDuration <= 0.1)
        {
            errors.Add("Total EDL duration must exceed 0.1 seconds.");
        }

        var overlayIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var overlay in edl.Overlays)
        {
            if (string.IsNullOrWhiteSpace(overlay.Id))
            {
                errors.Add("Every EDL overlay must have a non-empty id.");
            }
            else if (!overlayIds.Add(overlay.Id))
            {
                errors.Add($"Duplicate overlay id '{overlay.Id}'.");
            }

            if (!AllowedOverlayLayouts.Contains(overlay.Layout))
            {
                errors.Add($"Overlay '{overlay.Id}' has invalid layout '{overlay.Layout}'.");
            }

            if (!AllowedOverlayTransitions.Contains(overlay.Transition))
            {
                errors.Add($"Overlay '{overlay.Id}' has invalid transition '{overlay.Transition}'.");
            }

            if (overlay.TransitionDurationMs < 0 || overlay.TransitionDurationMs > 2000)
            {
                errors.Add($"Overlay '{overlay.Id}' transitionDurationMs must be between 0 and 2000.");
            }

            if (overlay.TimelineStart < 0)
            {
                errors.Add($"Overlay '{overlay.Id}' timelineStart cannot be negative.");
            }

            if (overlay.TimelineEnd <= overlay.TimelineStart + 0.1)
            {
                errors.Add($"Overlay '{overlay.Id}' duration must exceed 0.1s.");
            }

            if (overlay.TimelineEnd > estimatedDuration + 0.05)
            {
                errors.Add($"Overlay '{overlay.Id}' timelineEnd ({overlay.TimelineEnd:F2}s) exceeds edited timeline duration ({estimatedDuration:F2}s).");
            }

            if (overlay.MediaAssetId.HasValue)
            {
                if (knownAssetIds is not null && !knownAssetIds.Contains(overlay.MediaAssetId.Value))
                {
                    errors.Add($"Overlay '{overlay.Id}' references unknown mediaAssetId '{overlay.MediaAssetId}'.");
                }
            }
            else if (string.IsNullOrWhiteSpace(overlay.FilePath))
            {
                errors.Add($"Overlay '{overlay.Id}' must specify either mediaAssetId or filePath.");
            }
        }

        return errors.Count == 0
            ? EdlValidationResult.Success(Math.Round(estimatedDuration, 3))
            : EdlValidationResult.Failure(errors);
    }
}
