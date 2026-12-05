using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record AskUserQuestionsArgs(
    List<VideoAgentQuestion> Questions,
    string? ContextSummary = null,
    Guid? ProjectId = null);

public sealed class AskUserQuestionsTool : AgentToolBase<AskUserQuestionsArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["questions"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "contextSummary": { "type": "string", "description": "Short explanation of why these decisions matter for the edit." },
        "questions": {
          "type": "array",
          "items": {
            "type": "object",
            "required": ["id", "prompt"],
            "properties": {
              "id": { "type": "string" },
              "prompt": { "type": "string" },
              "multiSelect": { "type": "boolean" },
              "allowFreeText": { "type": "boolean" },
              "options": {
                "type": "array",
                "items": {
                  "type": "object",
                  "required": ["id", "label"],
                  "properties": {
                    "id": { "type": "string" },
                    "label": { "type": "string" },
                    "description": { "type": "string" }
                  }
                }
              }
            }
          }
        }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;

    public AskUserQuestionsTool(VideoStudioDbContext db)
    {
        _db = db;
    }

    public override string Name => "ask_user_questions";
    public override string Description => "Presents structured tap-friendly decision questions (retake preference, section cuts, aspect ratio, overlay placement) to the user in the UI.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(AskUserQuestionsArgs args, AgentToolContext context)
    {
        if (args.Questions is null || args.Questions.Count == 0)
        {
            throw new InvalidOperationException("At least one question is required.");
        }

        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var project = await _db.VideoProjects
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken)
            ?? throw new InvalidOperationException($"Video project '{projectId}' not found.");

        var batch = project.AddQuestionBatch(args.ContextSummary, args.Questions);
        await _db.SaveChangesAsync(context.CancellationToken);

        return new
        {
            projectId = project.Id,
            batchId = batch.BatchId,
            contextSummary = batch.ContextSummary,
            questions = batch.Questions
        };
    }
}
