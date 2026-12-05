using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialWorker.Api.Features.Chat.Models;

public static class ChatModels
{
    public sealed class ChatRequest
    {
        public List<UiMessage> Messages { get; set; } = new();
        public string? System { get; set; }
        public string? Editor { get; set; }
        public Guid? DraftId { get; set; }

        [JsonPropertyName("unstable_assistantMessageId")]
        public string? UnstableAssistantMessageId { get; set; }

        [JsonIgnore]
        public bool SkipHeuristicGates { get; set; }
    }

    public sealed class UiMessage
    {
        public string Role { get; set; } = "user";
        public List<UiPart> Content { get; set; } = new();
    }

    public sealed class UiPart
    {
        public string Type { get; set; } = "text";
        public string? Text { get; set; }
    }

    public sealed class ChatHistoryPayload
    {
        [JsonPropertyName("messages")]
        public List<StoredChatMessage> Messages { get; set; } = new();
    }

    public sealed class StoredChatMessage
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString();

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("content")]
        public List<StoredChatPart> Content { get; set; } = new();
    }

    public sealed class StoredChatPart
    {
        [JsonPropertyName("type")]
        public string Type { get; set; } = "text";

        [JsonPropertyName("text")]
        public string Text { get; set; } = "";
    }
}