using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialWorker.VisualClients.MotionEngine;

public sealed record MotionPresetFieldDescriptor(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("required")] bool Required,
    [property: JsonPropertyName("placeholder")] string? Placeholder = null,
    [property: JsonPropertyName("description")] string? Description = null);

public sealed record MotionPresetDescriptor(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("defaultDurationSeconds")] double DefaultDurationSeconds,
    [property: JsonPropertyName("recommendedLayout")] string RecommendedLayout,
    [property: JsonPropertyName("fields")] IReadOnlyList<MotionPresetFieldDescriptor> Fields);

public sealed record RenderMotionPresetRequest(
    [property: JsonPropertyName("presetId")] string PresetId,
    [property: JsonPropertyName("aspectRatio")] string AspectRatio,
    [property: JsonPropertyName("durationSeconds")] double DurationSeconds,
    [property: JsonPropertyName("fps")] int Fps,
    [property: JsonPropertyName("theme")] string Theme,
    [property: JsonPropertyName("accentColor")] string? AccentColor,
    [property: JsonPropertyName("props")] Dictionary<string, JsonElement> Props,
    [property: JsonPropertyName("outputRelativePath")] string OutputRelativePath,
    [property: JsonPropertyName("posterRelativePath")] string PosterRelativePath);

public sealed record MotionRenderResult(
    [property: JsonPropertyName("outputPath")] string OutputPath,
    [property: JsonPropertyName("posterPath")] string PosterPath,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("durationSeconds")] double DurationSeconds,
    [property: JsonPropertyName("mimeType")] string MimeType);
