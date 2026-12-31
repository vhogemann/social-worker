using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SocialWorker.Api.Data;
using SocialWorker.Api.Data.Entities;
using SocialWorker.BackgroundTasks.Abstractions;
using SocialWorker.BackgroundTasks.Models;

namespace SocialWorker.Api.Features.Sources.Handlers;

public sealed record SourceTranscriptionPayload(Guid SourceId, Guid DraftId, string? MediaUrl = null, bool Diarize = false);

public sealed class SourceTranscriptionTaskHandler : BackgroundTaskHandlerBase<SourceTranscriptionPayload>
{
    private readonly AppDbContext _db;
    private readonly ITranscriptExtractionService _transcriber;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<SourceTranscriptionTaskHandler> _logger;

    public override string TaskType => "source-transcription";
    public override TimeSpan DefaultLeaseTimeout => TimeSpan.FromMinutes(15);
    public override int DefaultMaxAttempts => 3;

    public SourceTranscriptionTaskHandler(
        AppDbContext db,
        ITranscriptExtractionService transcriber,
        IServiceProvider serviceProvider,
        ILogger<SourceTranscriptionTaskHandler> logger)
    {
        _db = db;
        _transcriber = transcriber;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public override async Task<TaskResult> ExecuteAsync(
        SourceTranscriptionPayload payload,
        ITaskExecutionContext context,
        CancellationToken ct)
    {
        var source = await _db.Sources.FirstOrDefaultAsync(s => s.Id == payload.SourceId, ct);
        if (source == null)
        {
            return TaskResult.Fatal($"Source {payload.SourceId} not found");
        }

        source.ProcessingStatus = SourceProcessingStatus.Processing;
        await _db.SaveChangesAsync(ct);

        var videoUrl = !string.IsNullOrWhiteSpace(payload.MediaUrl)
            ? payload.MediaUrl
            : source.Reference;

        try
        {
            var result = await _transcriber.ExtractAsync(
                videoUrl,
                $"{source.Id}.json",
                ct,
                diarize: payload.Diarize ? true : null);
            if (!result.Success || string.IsNullOrWhiteSpace(result.TranscriptPath))
            {
                source.ProcessingStatus = SourceProcessingStatus.Failed;
                source.Summary = result.Error;
                if (context.AttemptCount >= context.MaxAttempts)
                {
                    var draft = await _db.Drafts.FindAsync(new object[] { payload.DraftId }, ct);
                    if (draft != null && draft.AutomationWorkflowId.HasValue)
                    {
                        draft.Status = DraftStatus.Failed;
                        draft.Title = $"[Failed Ingestion] {draft.Title}";
                    }
                }
                await _db.SaveChangesAsync(ct);
                var retryDelay = CalculateRetryDelay(result.Error, context.AttemptCount);
                return TaskResult.Retry(retryDelay, result.Error ?? "Transcription extraction returned failure");
            }

            source.TranscriptPath = result.TranscriptPath;

            var transcript = await _transcriber.ReadTranscriptAsync(result.TranscriptPath, ct);
            string? text = transcript?.Transcript;
            if (!string.IsNullOrWhiteSpace(text))
            {
                if (!string.IsNullOrWhiteSpace(payload.MediaUrl) && !string.IsNullOrWhiteSpace(source.Content) && !source.Content.Contains(text))
                {
                    source.Content = $"{source.Content.Trim()}\n\n[Transcrição do Vídeo (Whisper)]:\n{text.Trim()}";
                }
                else
                {
                    source.Content = text;
                }

                var summarizer = _serviceProvider.GetService<SummarizationService>();
                if (summarizer != null)
                {
                    try
                    {
                        source.Summary = await summarizer.SummarizeAsync(source.Content, ct);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Summarization failed for source {SourceId}", source.Id);
                    }
                }
            }

            source.ProcessingStatus = SourceProcessingStatus.Complete;

            var targetDraft = await _db.Drafts.FindAsync(new object[] { payload.DraftId }, ct);
            if (targetDraft != null)
            {
                targetDraft.UpdatedAt = DateTime.UtcNow;
            }

            var waitingDrafts = await _db.DraftSources
                .Where(ds => ds.SourceId == source.Id)
                .Select(ds => ds.Draft)
                .Where(d => d != null && d.AutomationWorkflowId.HasValue && (d.Status == DraftStatus.Editing || string.IsNullOrWhiteSpace(d.Content)))
                .ToListAsync(ct);

            if (targetDraft != null && targetDraft.AutomationWorkflowId.HasValue &&
                (targetDraft.Status == DraftStatus.Editing || string.IsNullOrWhiteSpace(targetDraft.Content)) &&
                waitingDrafts.All(d => d.Id != targetDraft.Id))
            {
                waitingDrafts.Add(targetDraft);
            }

            await _db.SaveChangesAsync(ct);

            if (waitingDrafts.Count > 0)
            {
                var orchestrator = _serviceProvider.GetService<SocialWorker.Api.Features.Feeds.FeedOrchestrationService>();
                if (orchestrator != null)
                {
                    foreach (var draft in waitingDrafts)
                    {
                        try
                        {
                            await orchestrator.ContinueWorkflowDraftAfterTranscriptionAsync(draft.Id, ct);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Downstream workflow orchestration failed for draft {DraftId} after transcription", draft.Id);
                        }
                    }
                }
            }

            return TaskResult.Success();
        }
        catch (Exception ex)
        {
            source.ProcessingStatus = SourceProcessingStatus.Failed;
            source.Summary = ex.Message;
            if (context.AttemptCount >= context.MaxAttempts)
            {
                var draft = await _db.Drafts.FindAsync(new object[] { payload.DraftId }, ct);
                if (draft != null && draft.AutomationWorkflowId.HasValue)
                {
                    draft.Status = DraftStatus.Failed;
                    draft.Title = $"[Failed Ingestion] {draft.Title}";
                }
            }
            await _db.SaveChangesAsync(ct);
            var retryDelay = CalculateRetryDelay(ex.Message, context.AttemptCount);
            return TaskResult.Retry(retryDelay, ex.Message);
        }
    }

    private static TimeSpan CalculateRetryDelay(string? errorMessage, int attemptCount)
    {
        var isRateLimit = !string.IsNullOrWhiteSpace(errorMessage) &&
            (errorMessage.Contains("429", StringComparison.OrdinalIgnoreCase) ||
             errorMessage.Contains("too many requests", StringComparison.OrdinalIgnoreCase) ||
             errorMessage.Contains("blocking requests", StringComparison.OrdinalIgnoreCase) ||
             errorMessage.Contains("IP has been blocked", StringComparison.OrdinalIgnoreCase) ||
             errorMessage.Contains("temporarily unavailable", StringComparison.OrdinalIgnoreCase));

        if (isRateLimit)
        {
            return attemptCount switch
            {
                <= 1 => TimeSpan.FromMinutes(2),
                2 => TimeSpan.FromMinutes(5),
                _ => TimeSpan.FromMinutes(15)
            };
        }

        return TimeSpan.FromSeconds(30);
    }
}
