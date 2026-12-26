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
            if (await ProcessVideoProjectAsync(workflow, source, project.ProjectId, project.VersionId, project.IsPrimary, ct))
            {
                processedCount++;
            }
        }

        return processedCount;
    }

    public Task<bool> ProcessVideoProjectAsync(
        AutomationWorkflow workflow,
        AutomationWorkflowSource source,
        Guid videoProjectId,
        CancellationToken ct)
        => ProcessVideoProjectAsync(workflow, source, videoProjectId, null, true, ct);

    public async Task<bool> ProcessVideoProjectAsync(
        AutomationWorkflow workflow,
        AutomationWorkflowSource source,
        Guid videoProjectId,
        Guid? versionId,
        bool isPrimary,
        CancellationToken ct)
    {
        var referenceUri = BuildSourceReference(videoProjectId, versionId, isPrimary);

        var alreadyProcessed = await _db.Drafts
            .AsNoTracking()
            .Where(d => d.AutomationWorkflowId == workflow.Id)
            .AnyAsync(d => d.DraftSources.Any(ds => ds.Source.Reference == referenceUri), ct);

        if (alreadyProcessed)
        {
            _logger.LogInformation(
                "Video Studio project {VideoProjectId} version {VersionId} already processed for workflow {WorkflowId}.",
                videoProjectId,
                versionId,
                workflow.Id);
            return false;
        }

        var package = await _videoStudioClient.GetProjectPackageAsync(videoProjectId, versionId, ct);
        if (package is null)
        {
            _logger.LogWarning("Video Studio project {VideoProjectId} version {VersionId} package was not found.", videoProjectId, versionId);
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
                "Skipping Video Studio project {VideoProjectId} version {VersionId} for workflow {WorkflowId}: required tags did not match.",
                videoProjectId,
                versionId,
                workflow.Id);
            return false;
        }

        if (!MatchesAllowedFilter(package.AspectRatio, config.AllowedAspectRatios))
        {
            _logger.LogInformation(
                "Skipping Video Studio project {VideoProjectId} version {VersionId} for workflow {WorkflowId}: aspect ratio {AspectRatio} did not match.",
                videoProjectId,
                versionId,
                workflow.Id,
                package.AspectRatio);
            return false;
        }

        if (!MatchesAllowedFilter(package.VersionKind, config.AllowedVersionKinds))
        {
            _logger.LogInformation(
                "Skipping Video Studio project {VideoProjectId} version {VersionId} for workflow {WorkflowId}: version kind {VersionKind} did not match.",
                videoProjectId,
                versionId,
                workflow.Id,
                package.VersionKind);
            return false;
        }

        var draftTitle = package.IsPrimary || string.IsNullOrWhiteSpace(package.VersionTitle)
            ? package.Title
            : $"{package.Title} — {package.VersionTitle}";

        var canonicalDraft = Draft.Create(
            workflow.UserId,
            draftTitle,
            null,
            SocialPlatform.Bluesky,
            automationWorkflowId: workflow.Id,
            tags: package.Tags);

        _db.Drafts.Add(canonicalDraft);
        await _db.SaveChangesAsync(ct);

        var sourceEntity = Source.CreateUrl(referenceUri, draftTitle);
        sourceEntity.Content = BuildSourceContent(package);
        sourceEntity.Summary = BuildSourceSummary(package);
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

    public static string BuildSourceReference(Guid videoProjectId, Guid? versionId = null, bool isPrimary = true)
    {
        if (isPrimary || !versionId.HasValue || versionId.Value == Guid.Empty || versionId.Value == videoProjectId)
        {
            return $"videostudio://project/{videoProjectId:D}";
        }

        return $"videostudio://project/{videoProjectId:D}/version/{versionId.Value:D}";
    }

    private async Task TryAttachVisualAssetAsync(
        Guid userId,
        Guid draftId,
        VideoStudioPackageAssetDto asset,
        CancellationToken ct)
    {
        var isImage = string.IsNullOrWhiteSpace(asset.MimeType)
            || asset.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        var uploadPath = isImage ? asset.FilePath : asset.PosterFilePath;
        var uploadMime = isImage ? (string.IsNullOrWhiteSpace(asset.MimeType) ? "image/png" : asset.MimeType) : "image/png";
        var uploadExt = uploadMime.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".png"
        };

        if (string.IsNullOrWhiteSpace(uploadPath) || !File.Exists(uploadPath))
        {
            return;
        }

        try
        {
            await using var fs = File.OpenRead(uploadPath);
            await _mediaService!.UploadMediaAsync(
                new UploadMediaCommand(
                    userId,
                    draftId,
                    $"{asset.AssetId:D}{uploadExt}",
                    uploadMime,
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

    private static bool MatchesAllowedFilter(
        string? actualValue,
        List<string>? allowedValues)
    {
        if (allowedValues is null || allowedValues.Count == 0)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(actualValue))
        {
            return false;
        }

        var normalized = actualValue.Trim();
        return allowedValues
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Any(v => string.Equals(v.Trim(), normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static string BuildSourceContent(VideoStudioPackageDto package)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {package.Title}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(package.VersionTitle))
        {
            sb.AppendLine($"Version: {package.VersionTitle}");
        }
        if (!string.IsNullOrWhiteSpace(package.VersionKind))
        {
            sb.AppendLine($"Version Kind: {package.VersionKind}");
        }
        if (!string.IsNullOrWhiteSpace(package.AspectRatio))
        {
            sb.AppendLine($"Aspect Ratio: {package.AspectRatio}");
        }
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

        if (!string.IsNullOrWhiteSpace(package.Description))
        {
            sb.AppendLine();
            sb.AppendLine("## Description");
            sb.AppendLine(package.Description.Trim());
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

    private static string BuildSourceSummary(VideoStudioPackageDto package)
    {
        var baseSummary = $"Edited Video Studio episode ({package.OutputDurationSeconds?.ToString("F0") ?? "0"}s).";
        if (string.IsNullOrWhiteSpace(package.Description))
        {
            return baseSummary;
        }

        var firstLine = package.Description
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(firstLine))
        {
            return baseSummary;
        }

        var preview = firstLine.Length > 260 ? firstLine[..260].TrimEnd() + "..." : firstLine;
        return $"{baseSummary} {preview}";
    }
}
