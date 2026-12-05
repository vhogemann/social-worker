using SocialWorker.VideoApi.Features.Projects;

namespace SocialWorker.VideoApi.Features.Agent;

public sealed record VideoAgentMessage(
    string Id,
    string Role,
    string Content,
    DateTime CreatedAt);

public sealed record VideoAgentQuestionOption(
    string Id,
    string Label,
    string? Description = null);

public sealed record VideoAgentQuestion(
    string Id,
    string Prompt,
    bool MultiSelect = false,
    IReadOnlyList<VideoAgentQuestionOption>? Options = null,
    bool AllowFreeText = true);

public sealed record VideoAgentQuestionAnswer(
    string QuestionId,
    IReadOnlyList<string>? SelectedOptionIds = null,
    string? FreeText = null);

public sealed record VideoAgentQuestionBatch(
    Guid BatchId,
    string? ContextSummary,
    IReadOnlyList<VideoAgentQuestion> Questions,
    bool IsAnswered,
    IReadOnlyList<VideoAgentQuestionAnswer>? Answers,
    DateTime CreatedAt,
    DateTime? AnsweredAt);

public sealed record VideoChatRequest(string Message);

public sealed record AnswerQuestionsRequest(
    Guid BatchId,
    IReadOnlyList<VideoAgentQuestionAnswer> Answers);

public sealed record VideoChatHistoryResponse(
    IReadOnlyList<VideoAgentMessage> Messages,
    IReadOnlyList<VideoAgentQuestionBatch> QuestionBatches);

public sealed record RenderProposalDto(
    Guid ProjectId,
    int EdlRevision,
    double EstimatedDurationSeconds,
    int SegmentCount,
    int OverlayCount,
    bool RequiresUserConfirmation,
    string Summary);
