using System.Text.Json.Serialization;

namespace SocialWorker.VisualClients.OpenRouter;

public sealed record OpenRouterImageRequest(
    [property: JsonPropertyName("prompt")] string Prompt,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("aspect_ratio"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? AspectRatio = null,
    [property: JsonPropertyName("n")] int N = 1);

public sealed record OpenRouterImageResponse(
    [property: JsonPropertyName("data")] OpenRouterImageData[]? Data);

public sealed record OpenRouterImageData(
    [property: JsonPropertyName("b64_json")] string? B64Json,
    [property: JsonPropertyName("url")] string? Url);
