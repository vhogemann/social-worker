using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SocialWorker.Api.Data;
using SocialWorker.Api.Data.Entities;
using SocialWorker.Api.Features.Feeds;
using SocialWorker.Api.Features.Media;
using SocialWorker.Api.Features.Workflows.Abstractions;
using SocialWorker.Api.Features.Workflows.Models;

namespace SocialWorker.Api.Features.Workflows.Services;

public class VideoStudioWorkflowSourceHandler : IWorkflowSourceHandler
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly AppDbContext _db;
    private readonly IVideoStudioClient _videoStudioClient;
    private readonly FeedOrchestrationService _orchestrationService;
    private readonly MediaService? _mediaService;
    private readonly ILogger<VideoStudioWorkflowSourceHandler> _logger;

    public VideoStudioWorkflowSourceHandler(
        AppDbContext db,
        IVideoStudioClient videoStudioClient,
        FeedOrchestrationService orchestrationService,
        ILogger<VideoStudioWorkflowSourceHandler> logger,
        MediaService? mediaService = null)
    {
        _db = db;
        _videoStudioClient = videoStudioClient;
        _orchestrationService = orchestrationService;
        _logger = logger;
        _mediaService = mediaService;
    }

    public WorkflowSourceKind Kind => WorkflowSourceKind.VideoStudio;

    public async Task<int> ProcessAsync(AutomationWorkflow workflow, AutomationWorkflowSource source, CancellationToken ct)
    {
        var projects = await _videoStudioClient.ListRenderedProjectsAsync(workflow.UserId, ct);
        if (projects.Count == 0)
        {
            return 0;
        }

        var processedCount = 0;
        foreach (var project in projects)
        {
            if (await ProcessVideoProjectAsync(workflow, source, project.ProjectId, ct))
            {
                processedCount++;
            }
        }

        return processedCount;
    }

    public async Task<bool> ProcessVideoProjectAsync(
        AutomationWorkflow workflow,
        AutomationWorkflowSource source,
        Guid videoProjectId,
        CancellationToken ct)
    {
        var referenceUri = BuildSourceReference(videoProjectId);

        var alreadyProcessed = await _db.Drafts
            .AsNoTracking()
            .Where(d => d.AutomationWorkflowId == workflow.Id)
            .AnyAsync(d => d.DraftSources.Any(ds => ds.Source.Reference == referenceUri), ct);

        if (alreadyProcessed)
        {
            _logger.LogInformation(
                "Video Studio project {VideoProjectId} already processed for workflow {WorkflowId}.",
                videoProjectId,
                workflow.Id);
            return false;
        }

        var package = await _videoStudioClient.GetProjectPackageAsync(videoProjectId, ct);
        if (package is null)
        {
            _logger.LogWarning("Video Studio project {VideoProjectId} package was not found.", videoProjectId);
            return false;
        }

        if (package.UserId != workflow.UserId)
        {
            return false;
        }

        var config = ParseConfig(source.ConfigurationJson);
        if (!MatchesRequiredTags(package.Tags, config.RequiredTags))
        {
            _logger.LogInformation(
                "Skipping Video Studio project {VideoProjectId} for workflow {WorkflowId}: required tags did not match.",
                videoProjectId,
                workflow.Id);
            return false;
        }

        var canonicalDraft = Draft.Create(
            workflow.UserId,
            package.Title,
            null,
            SocialPlatform.Bluesky,
            automationWorkflowId: workflow.Id,
            tags: package.Tags);

        _db.Drafts.Add(canonicalDraft);
        await _db.SaveChangesAsync(ct);

        var sourceEntity = Source.CreateUrl(referenceUri, package.Title);
        sourceEntity.Content = BuildSourceContent(package);
        sourceEntity.Summary = $"Edited Video Studio episode ({package.OutputDurationSeconds?.ToString("F0") ?? "0"}s).";
        sourceEntity.ProcessingStatus = SourceProcessingStatus.Complete;

        _db.Sources.Add(sourceEntity);
        _db.DraftSources.Add(new DraftSource
        {
            DraftId = canonicalDraft.Id,
            SourceId = sourceEntity.Id,
            LinkedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        if (config.AttachVisualAssets && _mediaService is not null && package.VisualAssets.Count > 0)
        {
            foreach (var asset in package.VisualAssets)
            {
                await TryAttachVisualAssetAsync(workflow.UserId, canonicalDraft.Id, asset, ct);
            }
        }

        if (workflow.Destinations == null || workflow.Destinations.Count == 0)
        {
            await _db.Entry(workflow)
                .Collection(w => w.Destinations)
                .Query()
                .Include(d => d.Account)
                .Include(d => d.Schedule)
                .LoadAsync(ct);
        }

        await _orchestrationService.ProcessCanonicalDraftOrchestrationAsync(
            canonicalDraft,
            workflow,
            referenceUri,
            workflow.UserId,
            ct);

        return true;
    }

    public static string BuildSourceReference(Guid videoProjectId)
        => $"videostudio://project/{videoProjectId:D}";

    private async Task TryAttachVisualAssetAsync(
        Guid userId,
        Guid draftId,
        VideoStudioPackageAssetDto asset,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(asset.FilePath) || !File.Exists(asset.FilePath))
        {
            return;
        }

        try
        {
            await using var fs = File.OpenRead(asset.FilePath);
            await _mediaService!.UploadMediaAsync(
                new UploadMediaCommand(
                    userId,
                    draftId,
                    $"{asset.AssetId:D}.png",
                    "image/png",
                    fs,
                    asset.Title),
                ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed attaching Video Studio asset {AssetId} to draft {DraftId}.", asset.AssetId, draftId);
        }
    }

    private static VideoStudioSourceConfig ParseConfig(string? configurationJson)
    {
        if (string.IsNullOrWhiteSpace(configurationJson))
        {
            return new VideoStudioSourceConfig();
        }

        try
        {
            return JsonSerializer.Deserialize<VideoStudioSourceConfig>(configurationJson, JsonOptions)
                ?? new VideoStudioSourceConfig();
        }
        catch (JsonException)
        {
            return new VideoStudioSourceConfig();
        }
    }

    private static bool MatchesRequiredTags(
        IReadOnlyList<string> projectTags,
        List<string>? requiredTags)
    {
        if (requiredTags is null || requiredTags.Count == 0)
        {
            return true;
        }

        var normalizedProjectTags = projectTags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return requiredTags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .All(req => normalizedProjectTags.Contains(req.Trim().ToLowerInvariant()));
    }

    private static string BuildSourceContent(VideoStudioPackageDto package)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {package.Title}");
        sb.AppendLine();
        if (package.OutputDurationSeconds.HasValue)
        {
            sb.AppendLine($"Duration: {package.OutputDurationSeconds.Value:F1}s");
        }
        if (package.Tags.Count > 0)
        {
            sb.AppendLine($"Tags: {string.Join(", ", package.Tags)}");
        }
        if (!string.IsNullOrWhiteSpace(package.OutputVideoPath))
        {
            sb.AppendLine($"Rendered Video Path: {package.OutputVideoPath}");
        }

        if (package.VisualAssets.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Visual Inserts");
            foreach (var asset in package.VisualAssets)
            {
                sb.AppendLine($"- [{asset.Kind}] {asset.Title}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## Transcript");
        if (!string.IsNullOrWhiteSpace(package.TranscriptText))
        {
            sb.AppendLine(package.TranscriptText.Trim());
        }
        else if (package.TranscriptSegments.Count > 0)
        {
            foreach (var seg in package.TranscriptSegments)
            {
                sb.AppendLine($"[{seg.Start:F1}s - {seg.End:F1}s] {seg.Text.Trim()}");
            }
        }
        else
        {
            sb.AppendLine("(No transcript text available.)");
        }

        return sb.ToString();
    }
}
