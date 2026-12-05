using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SocialWorker.Api.Data;
using SocialWorker.Api.Features.BackgroundTasks.Services;
using SocialWorker.Api.Features.Drafts.Handlers;
using SocialWorker.Api.Features.Feeds.Handlers;
using SocialWorker.Api.Features.Publishing.Handlers;
using SocialWorker.Api.Features.ReplyAgents.Handlers;
using SocialWorker.Api.Features.Scheduling.Handlers;
using SocialWorker.Api.Features.Scheduling.Services;
using SocialWorker.Api.Features.Sources.Handlers;
using SocialWorker.Api.Features.Workflows.Handlers;
using SocialWorker.BackgroundTasks.Extensions;

namespace SocialWorker.Api.Infrastructure.Extensions;

static partial class ServiceCollectionExtensions
{
    internal static void AddBackgroundTasks(this IHostApplicationBuilder builder)
    {
        builder.Services.AddPostgresBackgroundTasks<AppDbContext>(tasks =>
        {
            tasks.AddHandler<SourceTranscriptionTaskHandler>("source-transcription", TimeSpan.FromMinutes(15));
            tasks.AddHandler<SourceScrapeTaskHandler>("source-scrape", TimeSpan.FromMinutes(3));
            tasks.AddHandler<DraftChatSummaryTaskHandler>("draft-chat-summary", TimeSpan.FromMinutes(3));
            tasks.AddHandler<FeedIngestionTaskHandler>("feed-ingestion", TimeSpan.FromMinutes(5));
            tasks.AddHandler<ScheduledPublishingTaskHandler>(ScheduledPublishingTaskHandler.TaskTypeName, TimeSpan.FromMinutes(5));
            tasks.AddHandler<PublishThreadTaskHandler>(PublishThreadTaskHandler.TaskTypeName, TimeSpan.FromMinutes(10));
            tasks.AddHandler<WorkflowDraftRetryTaskHandler>(WorkflowDraftRetryTaskHandler.TaskTypeName, TimeSpan.FromMinutes(5));
            tasks.AddHandler<WorkflowReplyCheckPostTaskHandler>("workflow-reply-check-post", TimeSpan.FromMinutes(5));
            tasks.AddHandler<ReplyThreadSummaryTaskHandler>("reply-thread-summary", TimeSpan.FromMinutes(5));
            tasks.AddHandler<WorkflowVideoReadyTaskHandler>(WorkflowVideoReadyTaskHandler.TaskTypeName, TimeSpan.FromMinutes(10));

            var generalTypes = new[]
            {
                "feed-ingestion",
                "source-scrape",
                "draft-chat-summary",
                "workflow-draft-retry",
                "scheduled-publishing",
                "publish-thread",
                "workflow-reply-check-post",
                "reply-thread-summary",
                "workflow-video-ready"
            };

            tasks.AddDefaultWorker("worker-transcription", "source-transcription");
            tasks.AddDefaultWorker("worker-general-1", generalTypes);
            tasks.AddDefaultWorker("worker-general-2", generalTypes);
            tasks.AddDefaultWorker("worker-general-3", generalTypes);
        });

        builder.Services.AddScoped<IScheduleQueueService, ScheduleQueueService>();
        builder.Services.AddScoped<ScheduleSlotEvaluatorService>();
        builder.Services.AddScoped<ICalendarProjectionService, CalendarProjectionService>();

        builder.Services.AddHostedService<BackgroundTaskRetentionService>();
        builder.Services.AddHostedService<ScheduleEvaluationHostedService>();
    }
}
