namespace SocialWorker.VideoApi.Features.Projects;

public static class VideoSpeakerHelper
{
    public static string? ResolveDisplayName(
        string? speakerId,
        IReadOnlyDictionary<string, string>? speakerNames)
    {
        if (string.IsNullOrWhiteSpace(speakerId))
        {
            return null;
        }

        var trimmed = speakerId.Trim();
        if (speakerNames is not null
            && speakerNames.TryGetValue(trimmed, out var customName)
            && !string.IsNullOrWhiteSpace(customName))
        {
            return customName.Trim();
        }

        if (trimmed.StartsWith("SPEAKER_", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(trimmed["SPEAKER_".Length..], out var index)
            && index >= 0)
        {
            return $"Speaker {index + 1}";
        }

        return trimmed;
    }

    public static string FormatPrefixedLine(
        string text,
        string? speakerId,
        IReadOnlyDictionary<string, string>? speakerNames)
    {
        var label = ResolveDisplayName(speakerId, speakerNames);
        return string.IsNullOrWhiteSpace(label) ? text : $"[{label}]: {text}";
    }
}
