using System.Text.Json.Serialization;

namespace SocialWorker.VideoApi.Features.Edl.Models;

public sealed record VideoEdl
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("aspectRatio")]
    public string AspectRatio { get; init; } = "16:9";

    [JsonPropertyName("framingMode")]
    public string FramingMode { get; init; } = "crop";

    [JsonPropertyName("targetDurationSeconds")]
    public int? TargetDurationSeconds { get; init; } = 600;

    [JsonPropertyName("audio")]
    public VideoEdlAudioSettings Audio { get; init; } = new();

    [JsonPropertyName("jumpCutSmoothing")]
    public VideoEdlJumpCutSettings JumpCutSmoothing { get; init; } = new();

    [JsonPropertyName("segments")]
    public List<VideoEdlSegment> Segments { get; init; } = [];

    [JsonPropertyName("overlays")]
    public List<VideoEdlOverlay> Overlays { get; init; } = [];

    [JsonPropertyName("textOverlays")]
    public List<VideoEdlTextOverlay> TextOverlays { get; init; } = [];

    [JsonPropertyName("captions")]
    public VideoEdlCaptionSettings Captions { get; init; } = new();
}

public sealed record VideoEdlAudioSettings
{
    [JsonPropertyName("normalizeLoudness")]
    public bool NormalizeLoudness { get; init; } = true;

    [JsonPropertyName("targetLufs")]
    public double TargetLufs { get; init; } = -14.0;

    [JsonPropertyName("crossfadeMs")]
    public int CrossfadeMs { get; init; } = 25;
}

public sealed record VideoEdlJumpCutSettings
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    [JsonPropertyName("alternatingZoomFactor")]
    public double AlternatingZoomFactor { get; init; } = 1.04;
}

public sealed record VideoEdlSegment
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("clipId")]
    public Guid? ClipId { get; init; }

    [JsonPropertyName("sourceStart")]
    public double SourceStart { get; init; }

    [JsonPropertyName("sourceEnd")]
    public double SourceEnd { get; init; }

    [JsonPropertyName("framingMode")]
    public string? FramingMode { get; init; }

    [JsonPropertyName("label")]
    public string? Label { get; init; }

    [JsonPropertyName("reason")]
    public string? Reason { get; init; }
}

public sealed record VideoEdlOverlay
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("mediaAssetId")]
    public Guid? MediaAssetId { get; init; }

    [JsonPropertyName("filePath")]
    public string? FilePath { get; init; }

    [JsonPropertyName("kind")]
    public string? Kind { get; init; }

    [JsonPropertyName("title")]
    public string? Title { get; init; }

    [JsonPropertyName("timelineStart")]
    public double TimelineStart { get; init; }

    [JsonPropertyName("timelineEnd")]
    public double TimelineEnd { get; init; }

    [JsonPropertyName("layout")]
    public string Layout { get; init; } = "fullscreen";

    [JsonPropertyName("transition")]
    public string Transition { get; init; } = "fade";

    [JsonPropertyName("transitionDurationMs")]
    public int TransitionDurationMs { get; init; } = 300;
}

public sealed record VideoEdlTextOverlay
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("text")]
    public string Text { get; init; } = string.Empty;

    [JsonPropertyName("subtitle")]
    public string? Subtitle { get; init; }

    [JsonPropertyName("timelineStart")]
    public double TimelineStart { get; init; }

    [JsonPropertyName("timelineEnd")]
    public double TimelineEnd { get; init; }

    [JsonPropertyName("preset")]
    public string Preset { get; init; } = "callout";

    [JsonPropertyName("position")]
    public string Position { get; init; } = "top";

    [JsonPropertyName("fontScale")]
    public double FontScale { get; init; } = 1.0;

    [JsonPropertyName("color")]
    public string Color { get; init; } = "#FFFFFF";

    [JsonPropertyName("backgroundColor")]
    public string? BackgroundColor { get; init; } = "#09090B";

    [JsonPropertyName("backgroundOpacity")]
    public double BackgroundOpacity { get; init; } = 0.78;

    [JsonPropertyName("transition")]
    public string Transition { get; init; } = "fade";

    [JsonPropertyName("transitionDurationMs")]
    public int TransitionDurationMs { get; init; } = 250;
}

public sealed record VideoEdlCaptionCueOverride
{
    [JsonPropertyName("index")]
    public int Index { get; init; }

    [JsonPropertyName("text")]
    public string? Text { get; init; }

    [JsonPropertyName("hidden")]
    public bool Hidden { get; init; }
}

public sealed record VideoEdlCaptionSettings
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    [JsonPropertyName("style")]
    public string Style { get; init; } = "word_highlight";

    [JsonPropertyName("position")]
    public string Position { get; init; } = "bottom";

    [JsonPropertyName("maxWordsPerCue")]
    public int MaxWordsPerCue { get; init; } = 4;

    [JsonPropertyName("fontScale")]
    public double FontScale { get; init; } = 1.0;

    [JsonPropertyName("uppercase")]
    public bool Uppercase { get; init; }

    [JsonPropertyName("primaryColor")]
    public string PrimaryColor { get; init; } = "#FFFFFF";

    [JsonPropertyName("highlightColor")]
    public string HighlightColor { get; init; } = "#FACC15";

    [JsonPropertyName("cueOverrides")]
    public List<VideoEdlCaptionCueOverride> CueOverrides { get; init; } = [];
}

public sealed record VideoCaptionWordDto(
    [property: JsonPropertyName("word")] string Word,
    [property: JsonPropertyName("start")] double Start,
    [property: JsonPropertyName("end")] double End);

public sealed record VideoCaptionCueDto(
    [property: JsonPropertyName("index")] int Index,
    [property: JsonPropertyName("start")] double Start,
    [property: JsonPropertyName("end")] double End,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("words")] List<VideoCaptionWordDto> Words,
    [property: JsonPropertyName("isOverridden")] bool IsOverridden = false,
    [property: JsonPropertyName("isHidden")] bool IsHidden = false);

public sealed record SilenceIntervalDto(
    [property: JsonPropertyName("start")] double Start,
    [property: JsonPropertyName("end")] double End,
    [property: JsonPropertyName("duration")] double Duration);

public sealed record TranscriptWordDto(
    [property: JsonPropertyName("word")] string Word,
    [property: JsonPropertyName("start")] double Start,
    [property: JsonPropertyName("end")] double End,
    [property: JsonPropertyName("probability")] double Probability,
    [property: JsonPropertyName("speaker")] string? Speaker = null);

public sealed record TranscriptSegmentDto(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("start")] double Start,
    [property: JsonPropertyName("end")] double End,
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("words")] List<TranscriptWordDto> Words,
    [property: JsonPropertyName("speaker")] string? Speaker = null);

public sealed record TranscriptDocumentDto(
    [property: JsonPropertyName("filePath")] string? FilePath,
    [property: JsonPropertyName("language")] string? Language,
    [property: JsonPropertyName("duration")] double? Duration,
    [property: JsonPropertyName("transcript")] string Transcript,
    [property: JsonPropertyName("segments")] List<TranscriptSegmentDto> Segments,
    [property: JsonPropertyName("speakers")] List<string>? Speakers = null);

public sealed record RetakeClusterHint(
    double Start,
    double End,
    int KeptSegmentId,
    List<int> DroppedSegmentIds,
    double Similarity);

public sealed record EdlValidationResult
{
    private EdlValidationResult(bool isValid, double estimatedDurationSeconds, IReadOnlyList<string> errors)
    {
        IsValid = isValid;
        EstimatedDurationSeconds = estimatedDurationSeconds;
        Errors = errors;
    }

    public bool IsValid { get; }
    public double EstimatedDurationSeconds { get; }
    public IReadOnlyList<string> Errors { get; }

    public static EdlValidationResult Success(double estimatedDurationSeconds)
        => new(true, estimatedDurationSeconds, []);

    public static EdlValidationResult Failure(IEnumerable<string> errors)
        => new(false, 0, errors.ToList());
}
