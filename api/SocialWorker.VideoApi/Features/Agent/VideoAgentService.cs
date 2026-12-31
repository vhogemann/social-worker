using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.AgentCore.Loop;
using SocialWorker.AgentCore.Streaming;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Agent;

public interface IVideoAgentService
{
    Task<VideoOperationResult<VideoChatHistoryResponse>> GetChatHistoryAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default);

    Task<VideoOperationResult<VideoChatHistoryResponse>> GetChatHistoryAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default);

    Task<VideoOperationResult<bool>> StreamChatAsync(
        Guid userId,
        Guid projectId,
        VideoChatRequest request,
        HttpResponse response,
        CancellationToken ct = default);

    Task<VideoOperationResult<bool>> StreamChatAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        VideoChatRequest request,
        HttpResponse response,
        CancellationToken ct = default);

    Task<VideoOperationResult<bool>> AnswerQuestionsAsync(
        Guid userId,
        Guid projectId,
        AnswerQuestionsRequest request,
        HttpResponse response,
        CancellationToken ct = default);

    Task<VideoOperationResult<bool>> AnswerQuestionsAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        AnswerQuestionsRequest request,
        HttpResponse response,
        CancellationToken ct = default);
}

public sealed class VideoAgentService : IVideoAgentService
{
    private const int MaxTranscriptPromptChars = 8000;
    private const int MaxHistoryMessages = 24;

    private readonly VideoStudioDbContext _db;
    private readonly IVideoPackageBuilder _packageBuilder;
    private readonly IVideoBaselineEdlBuilder _edlBuilder;
    private readonly IEnumerable<IAgentTool> _tools;
    private readonly AgentToolLoopRunner _loopRunner;
    private readonly ChatStreamWriter _streamWriter;
    private readonly IVideoLlmCredentialsResolver _credentialsResolver;
    private readonly VideoStudioOptions _studioOptions;
    private readonly ILogger<VideoAgentService> _logger;

    public VideoAgentService(
        VideoStudioDbContext db,
        IVideoPackageBuilder packageBuilder,
        IVideoBaselineEdlBuilder edlBuilder,
        IEnumerable<IAgentTool> tools,
        AgentToolLoopRunner loopRunner,
        ChatStreamWriter streamWriter,
        IVideoLlmCredentialsResolver credentialsResolver,
        IOptions<VideoStudioOptions> studioOptions,
        ILogger<VideoAgentService> logger)
    {
        _db = db;
        _packageBuilder = packageBuilder;
        _edlBuilder = edlBuilder;
        _tools = tools;
        _loopRunner = loopRunner;
        _streamWriter = streamWriter;
        _credentialsResolver = credentialsResolver;
        _studioOptions = studioOptions.Value;
        _logger = logger;
    }

    public Task<VideoOperationResult<VideoChatHistoryResponse>> GetChatHistoryAsync(
        Guid userId,
        Guid projectId,
        CancellationToken ct = default)
        => GetChatHistoryAsync(userId, projectId, null, ct);

    public async Task<VideoOperationResult<VideoChatHistoryResponse>> GetChatHistoryAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<VideoChatHistoryResponse>.NotFound("Video project not found.");
        }

        var version = ResolveVersionReadOnly(project, versionId);
        if (version is null)
        {
            return VideoOperationResult<VideoChatHistoryResponse>.NotFound("Video version not found.");
        }

        return VideoOperationResult<VideoChatHistoryResponse>.Ok(new VideoChatHistoryResponse(
            version.GetAgentMessages(),
            version.GetQuestionBatches()));
    }

    public Task<VideoOperationResult<bool>> StreamChatAsync(
        Guid userId,
        Guid projectId,
        VideoChatRequest request,
        HttpResponse response,
        CancellationToken ct = default)
        => StreamChatAsync(userId, projectId, null, request, response, ct);

    public async Task<VideoOperationResult<bool>> StreamChatAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        VideoChatRequest request,
        HttpResponse response,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return VideoOperationResult<bool>.Fail("Message cannot be empty.");
        }

        var project = await _db.VideoProjects
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<bool>.NotFound("Video project not found.");
        }

        var version = await ResolveOrEnsureVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<bool>.NotFound("Video version not found.");
        }

        version.AppendAgentMessage("user", request.Message);
        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }
        await _db.SaveChangesAsync(ct);

        var systemPrompt = await BuildSystemPromptAsync(project, version, ct);
        var messages = new List<OpenAiModels.OpenAiMessage>
        {
            new() { Role = "system", Content = systemPrompt }
        };

        var history = version.GetAgentMessages();
        foreach (var msg in history.TakeLast(MaxHistoryMessages))
        {
            messages.Add(new OpenAiModels.OpenAiMessage
            {
                Role = msg.Role,
                Content = msg.Content
            });
        }

        var openAiTools = _tools
            .Select(t => new OpenAiModels.OpenAiTool
            {
                Function = new OpenAiModels.OpenAiFunction
                {
                    Name = t.Name,
                    Description = t.Description,
                    Parameters = t.Parameters
                }
            })
            .ToList();

        var credentials = await _credentialsResolver.ResolveForUserAsync(userId, ct);

        var payload = new OpenAiModels.ChatCompletionRequest
        {
            Model = credentials.Model,
            Messages = messages,
            Tools = openAiTools,
            Stream = true,
            Temperature = 0.4
        };

        var toolMetadata = new Dictionary<string, object?> { ["versionId"] = version.Id };
        var toolContext = AgentToolContext.Create(userId, project.Id, toolMetadata, ct);
        var loopRequest = new AgentToolLoopRequest(
            payload,
            credentials,
            toolContext,
            Math.Max(1, _studioOptions.MaxAgentToolRounds),
            ForceSynthesisOnMaxRounds: true);

        response.ContentType = "text/event-stream";
        response.Headers["Cache-Control"] = "no-cache, no-transform";
        response.Headers["X-Accel-Buffering"] = "no";

        await WriteLineAsync(response, _streamWriter.MessageId(), ct);

        string accumulatedAssistantText = string.Empty;
        var executedToolsCount = 0;

        try
        {
            await foreach (var ev in _loopRunner.RunStreamAsync(loopRequest, ct))
            {
                if (ev.Kind == AgentToolLoopEventKind.StreamLine && ev.StreamLine is not null)
                {
                    await WriteLineAsync(response, ev.StreamLine, ct);
                }
                else if (ev.Kind == AgentToolLoopEventKind.ToolExecuted)
                {
                    executedToolsCount++;
                }
                else if (ev.Kind == AgentToolLoopEventKind.Completed)
                {
                    accumulatedAssistantText = ev.AccumulatedText ?? string.Empty;
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Video agent chat error on project {ProjectId} version {VersionId}.", projectId, version.Id);
            var errMsg = $"I encountered an error while editing: {ex.Message}";
            accumulatedAssistantText = string.IsNullOrWhiteSpace(accumulatedAssistantText)
                ? errMsg
                : accumulatedAssistantText + "\n\n" + errMsg;

            await WriteLineAsync(response, _streamWriter.TextDelta("\n\n" + errMsg), ct);
            await WriteLineAsync(response, _streamWriter.StepFinish("error", false), ct);
            await WriteLineAsync(response, _streamWriter.StreamDone(), ct);
        }

        if (string.IsNullOrWhiteSpace(accumulatedAssistantText) && executedToolsCount > 0)
        {
            accumulatedAssistantText = $"Completed {executedToolsCount} editing action(s).";
        }

        if (!string.IsNullOrWhiteSpace(accumulatedAssistantText))
        {
            version.AppendAgentMessage("assistant", accumulatedAssistantText);
            if (version.IsPrimary)
            {
                project.SyncFromPrimaryVersion(version);
            }
            await _db.SaveChangesAsync(ct);
        }

        return VideoOperationResult<bool>.Ok(true);
    }

    public Task<VideoOperationResult<bool>> AnswerQuestionsAsync(
        Guid userId,
        Guid projectId,
        AnswerQuestionsRequest request,
        HttpResponse response,
        CancellationToken ct = default)
        => AnswerQuestionsAsync(userId, projectId, null, request, response, ct);

    public async Task<VideoOperationResult<bool>> AnswerQuestionsAsync(
        Guid userId,
        Guid projectId,
        Guid? versionId,
        AnswerQuestionsRequest request,
        HttpResponse response,
        CancellationToken ct = default)
    {
        var project = await _db.VideoProjects
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId, ct);

        if (project is null)
        {
            return VideoOperationResult<bool>.NotFound("Video project not found.");
        }

        var version = await ResolveOrEnsureVersionAsync(project, versionId, ct);
        if (version is null)
        {
            return VideoOperationResult<bool>.NotFound("Video version not found.");
        }

        var updatedBatch = version.MarkQuestionBatchAnswered(request.BatchId, request.Answers);
        if (updatedBatch is null)
        {
            return VideoOperationResult<bool>.NotFound($"Question batch '{request.BatchId}' not found.");
        }

        if (version.IsPrimary)
        {
            project.SyncFromPrimaryVersion(version);
        }
        await _db.SaveChangesAsync(ct);

        var formatted = FormatBatchAnswersMessage(updatedBatch, request.Answers);
        return await StreamChatAsync(userId, projectId, version.Id, new VideoChatRequest(formatted), response, ct);
    }

    private VideoProjectVersion? ResolveVersionReadOnly(VideoProject project, Guid? versionId)
    {
        if (project.Versions.Count == 0)
        {
            var primary = VideoProjectVersion.CreatePrimaryFromProject(project);
            return !versionId.HasValue || versionId.Value == primary.Id ? primary : null;
        }

        return versionId.HasValue
            ? project.Versions.FirstOrDefault(v => v.Id == versionId.Value)
            : (project.Versions.FirstOrDefault(v => v.IsPrimary) ?? project.Versions.First());
    }

    private async Task<VideoProjectVersion?> ResolveOrEnsureVersionAsync(
        VideoProject project,
        Guid? versionId,
        CancellationToken ct)
    {
        var primary = project.Versions.FirstOrDefault(v => v.IsPrimary);
        if (primary is null)
        {
            primary = VideoProjectVersion.CreatePrimaryFromProject(project);
            _db.VideoProjectVersions.Add(primary);
            if (!project.Versions.Any(v => v.Id == primary.Id))
            {
                project.Versions.Add(primary);
            }
            await _db.SaveChangesAsync(ct);
        }

        return versionId.HasValue
            ? project.Versions.FirstOrDefault(v => v.Id == versionId.Value)
            : primary;
    }

    private async Task<string> BuildSystemPromptAsync(
        VideoProject project,
        VideoProjectVersion version,
        CancellationToken ct)
    {
        var sb = new StringBuilder();
        sb.AppendLine("You are the AI Video Editing Producer for SocialWorker Video Studio.");
        sb.AppendLine("Your job is to collaborate with the creator to cut raw talking-head footage down to the target duration, pick the best retakes, insert generated charts/diagrams/AI images onto the output timeline, spin off vertical Shorts or alternate versions, and validate edits cleanly before final rendering.");
        sb.AppendLine();
        sb.AppendLine($"Project Title: {project.Title}");
        sb.AppendLine($"Project ID: {project.Id:D}");
        sb.AppendLine($"Active Version: {version.Title} (versionId: {version.Id:D} | kind: {version.Kind} | isPrimary: {version.IsPrimary})");
        var activeDescription = version.Description ?? project.Description;
        if (!string.IsNullOrWhiteSpace(activeDescription))
        {
            sb.AppendLine($"Current Video Description: {activeDescription}");
        }
        if (version.SourceVersionId.HasValue)
        {
            sb.AppendLine($"Derived From Version: {version.SourceVersionId.Value:D} (at rev {version.SourceEdlRevision?.ToString() ?? "unknown"})");
        }
        var activeGoal = version.GoalPrompt ?? project.GoalPrompt;
        if (!string.IsNullOrWhiteSpace(activeGoal))
        {
            sb.AppendLine($"Creator Goal: {activeGoal}");
        }
        var aspectLabel = version.AspectRatio switch
        {
            VideoAspectRatio.Portrait9x16 => "9:16",
            VideoAspectRatio.Auto => "auto (pending source probe)",
            _ => "16:9"
        };
        sb.AppendLine($"Target Aspect Ratio: {aspectLabel} | Framing Mode: {(version.FramingMode == VideoFramingMode.BlurPad ? "blur_pad" : "crop")}");
        sb.AppendLine($"Target Duration: {version.TargetDurationSeconds}s | Source Duration: {project.SourceDurationSeconds?.ToString("F1") ?? "unknown"}s | Current Version EDL Revision: {version.CurrentEdlRevision}");

        if (project.Versions.Count > 1)
        {
            sb.AppendLine();
            sb.AppendLine("Project Versions:");
            foreach (var v in project.Versions.OrderBy(v => v.VersionIndex))
            {
                var marker = v.Id == version.Id ? " [ACTIVE]" : string.Empty;
                sb.AppendLine($"- {v.Title}{marker} | versionId={v.Id:D} | kind={v.Kind} | aspect={v.AspectRatio} | target={v.TargetDurationSeconds}s | status={v.Status} | rev={v.CurrentEdlRevision}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Rules:");
        sb.AppendLine("1. Segments in VideoEdl reference clipId + clip-local source timestamps (`sourceStart`, `sourceEnd`). Segments from different clips may be trimmed, interleaved, and reordered freely to craft a single coherent narrative (optionally setting segment `framingMode` to `crop` or `blur_pad`). Overlays reference edited output timeline timestamps (`timelineStart`, `timelineEnd`).");
        sb.AppendLine("2. Always use `get_video_state` first if you need exact current segments, timestamps, clips, versions, or retake clusters.");
        sb.AppendLine("3. Whenever you insert, cut, or reorder segments across clips in `update_video_edl`, also shift affected overlay timestamps (`timelineStart`, `timelineEnd`) in the same `update_video_edl` call so visuals stay aligned with the spoken narration.");
        sb.AppendLine("4. Use `list_video_templates` + `render_video_template` for branded social cards (quote cards, metric highlights, takeaways, checklists), `list_motion_presets` + `generate_motion_graphic` for animated transparent WebM overlays (lower thirds, stat counters, growing bar charts, kinetic callouts, line-by-line code reveals, chapter bumpers — place them with layout `fullscreen_transparent` and match duration), `render_link_preview_card` for social-media-style Open Graph URL / news link preview cards (pair with `web_search` when citing or illustrating news/websites referenced in the video; prefer `compact` for `lower_third` or `large` for `split_top`/`fullscreen`, and propose link cards during visual review without spamming unprompted), `render_video_code_block` for crisp syntax-highlighted code snippets, `generate_video_chart`, `generate_video_diagram`, `generate_video_image`, and `search_video_images` + `import_video_image_from_url` for real web photos or screenshots before placing `mediaAssetId` overlays via `update_video_edl`. If a site blocks scraping when calling `render_link_preview_card`, retry with `headline` and `excerpt` from `web_search` or user input.");
        sb.AppendLine("5. Use `web_search` to verify facts, statistics, documentation, or quotes before citing them in cards or narration edits.");
        sb.AppendLine("6. Use `view_video_asset` after generating, rendering, or importing a visual asset when you need to visually check legibility, framing, or contrast before placing it; use `delete_video_asset` to remove unused or rejected assets not referenced in any project version's EDL.");
        sb.AppendLine("7. Use `configure_captions` to turn burned-in auto-synced captions on/off, pick `word_highlight` (Reels/Shorts active word), `bold_outline`, or `clean_bar` presets, set colors/position/maxWordsPerCue, and fix misheard words or hide cues using `cueOverrides` indexed against `captionCues` from `get_video_state`.");
        sb.AppendLine("8. Use `manage_text_overlays` to add, update, or remove clean burned-in text overlays (`title`, `callout`, `lower_third`, `badge`) with optional `subtitle` and position without needing a separate image asset; when captions are enabled at `bottom`, keep callouts/badges at `top`, `top_left`, or `top_right` to avoid visual overlap.");
        sb.AppendLine("9. Use `list_video_revisions` and `restore_video_revision` to inspect prior EDL versions or non-destructively revert the active version to an earlier edit.");
        sb.AppendLine("10. Multi-version Shorts & spin-offs: use `list_video_versions`, `create_video_version`, `update_video_version`, and `delete_video_version` to spin off new versions (e.g., 9:16 vertical Shorts from a 16:9 Main Edit) without modifying the Main Edit. Unless the user explicitly commands immediate creation (e.g. 'create 3 shorts right now'), first pitch 3-5 candidate self-contained moments (hook, topic, and estimated 25-55s timestamp range) via `ask_user_questions` with `multiSelect: true`, then call `create_video_version` once per confirmed short with `aspectRatio: '9:16'`, `kind: 'Short'`, `enableWordHighlightCaptions: true`, tight `segments` or `sourceTimelineStart`/`sourceTimelineEnd`, and a concise `initialAssistantNote` describing the hook.");
        sb.AppendLine("11. If the creator has ambiguous preferences (e.g., which retake style, sections to cut to hit target duration, clip narrative order, caption style, or overlay layout), call `ask_user_questions` with concise tap-friendly options.");
        sb.AppendLine("12. Never trigger FFmpeg directly; call `propose_render` once the edit is ready so the creator can confirm.");
        sb.AppendLine("13. When transcript segments include speaker labels (e.g. `Speaker 1` or custom names), use them for speaker-aware edits such as cutting a specific speaker, isolating answers, or placing animated lower thirds when a new speaker first appears.");
        sb.AppendLine();
        sb.AppendLine(VideoOverlayLayoutGuide.BuildPromptLayoutGuide(version.AspectRatio));

        if (project.VisualAssets.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Existing Visual Assets:");
            foreach (var asset in project.VisualAssets.OrderBy(a => a.CreatedAt))
            {
                var hint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
                    asset.Width,
                    asset.Height,
                    asset.Kind,
                    version.AspectRatio);
                var recommended = string.Join(", ", hint.RecommendedLayouts);
                sb.AppendLine($"- assetId={asset.Id:D} | kind={asset.Kind} | source={asset.Width}x{asset.Height} ({hint.Orientation}) | title={asset.Title} | rendered(fullscreen={hint.Fullscreen}, split_top={hint.SplitTop}, pip={hint.Pip}) | recommended=[{recommended}]");
                if (!string.IsNullOrWhiteSpace(hint.VisibilityWarning))
                {
                    sb.AppendLine($"  warning: {hint.VisibilityWarning}");
                }
            }
        }

        var speakerNames = project.GetSpeakerNames();
        var orderedClips = project.SourceClips.OrderBy(c => c.ClipIndex).ToList();
        if (orderedClips.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Source Clips:");
            foreach (var clip in orderedClips)
            {
                var dims = clip.Width.HasValue && clip.Height.HasValue ? $"{clip.Width}x{clip.Height}" : "unknown";
                sb.AppendLine($"- Clip {clip.ClipIndex}: {clip.Title} | clipId={clip.Id:D} | status={clip.Status} | duration={clip.DurationSeconds?.ToString("F1") ?? "unknown"}s | resolution={dims}");
            }

            var readyClips = orderedClips.Where(c => !string.IsNullOrWhiteSpace(c.TranscriptPath)).ToList();
            var perClipBudget = readyClips.Count > 0
                ? Math.Max(1200, MaxTranscriptPromptChars / readyClips.Count)
                : MaxTranscriptPromptChars;

            foreach (var clip in readyClips)
            {
                var clipTranscript = await _packageBuilder.LoadTranscriptByPathAsync(clip.TranscriptPath, ct);
                if (clipTranscript?.Segments.Count is null or 0)
                {
                    continue;
                }

                var retakeClusters = _edlBuilder.DetectRetakeClusters(clipTranscript);
                if (retakeClusters.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine($"Detected Retake Clusters (Clip {clip.ClipIndex}: {clip.Title}):");
                    foreach (var hint in retakeClusters)
                    {
                        sb.AppendLine($"- [{hint.Start:F1}s-{hint.End:F1}s] kept segment #{hint.KeptSegmentId}, dropped=[{string.Join(",", hint.DroppedSegmentIds)}]");
                    }
                }

                sb.AppendLine();
                sb.AppendLine($"=== Clip {clip.ClipIndex}: {clip.Title} (clipId: {clip.Id:D}) ===");
                var written = 0;
                foreach (var seg in clipTranscript.Segments)
                {
                    var speakerLabel = VideoSpeakerHelper.ResolveDisplayName(seg.Speaker, speakerNames);
                    var speakerTag = string.IsNullOrWhiteSpace(speakerLabel) ? string.Empty : $" | {speakerLabel}";
                    var line = $"[{seg.Id} | {seg.Start:F2}-{seg.End:F2}{speakerTag}] {seg.Text.Trim()}";
                    if (written + line.Length > perClipBudget)
                    {
                        sb.AppendLine("...(clip transcript truncated; call get_video_state if needed)...");
                        break;
                    }

                    sb.AppendLine(line);
                    written += line.Length + 1;
                }
            }
        }
        else
        {
            var transcript = await _packageBuilder.LoadTranscriptAsync(project, ct);
            if (transcript?.Segments.Count > 0)
            {
                var retakeClusters = _edlBuilder.DetectRetakeClusters(transcript);
                if (retakeClusters.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Detected Retake Clusters:");
                    foreach (var hint in retakeClusters)
                    {
                        sb.AppendLine($"- [{hint.Start:F1}s-{hint.End:F1}s] kept segment #{hint.KeptSegmentId}, dropped=[{string.Join(",", hint.DroppedSegmentIds)}]");
                    }
                }

                sb.AppendLine();
                sb.AppendLine("Transcript Segments:");
                var transcriptLength = 0;
                foreach (var seg in transcript.Segments)
                {
                    var speakerLabel = VideoSpeakerHelper.ResolveDisplayName(seg.Speaker, speakerNames);
                    var speakerTag = string.IsNullOrWhiteSpace(speakerLabel) ? string.Empty : $" | {speakerLabel}";
                    var line = $"[{seg.Id} | {seg.Start:F2}-{seg.End:F2}{speakerTag}] {seg.Text.Trim()}";
                    if (transcriptLength + line.Length > MaxTranscriptPromptChars)
                    {
                        sb.AppendLine("...(transcript truncated; call get_video_state if needed)...");
                        break;
                    }

                    sb.AppendLine(line);
                    transcriptLength += line.Length + 1;
                }
            }
        }

        return sb.ToString();
    }

    private static string FormatBatchAnswersMessage(
        VideoAgentQuestionBatch batch,
        IReadOnlyList<VideoAgentQuestionAnswer> answers)
    {
        var answerMap = answers.ToDictionary(a => a.QuestionId, StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        sb.AppendLine($"[Answered decision questions for batch {batch.BatchId:D}]");

        foreach (var q in batch.Questions)
        {
            if (!answerMap.TryGetValue(q.Id, out var ans))
            {
                continue;
            }

            var optionLabels = (ans.SelectedOptionIds ?? [])
                .Select(optId => q.Options?.FirstOrDefault(o => o.Id == optId)?.Label ?? optId)
                .ToList();

            var parts = new List<string>();
            if (optionLabels.Count > 0)
            {
                parts.Add(string.Join(", ", optionLabels));
            }
            if (!string.IsNullOrWhiteSpace(ans.FreeText))
            {
                parts.Add(ans.FreeText.Trim());
            }

            var answerSummary = parts.Count > 0 ? string.Join(" — ", parts) : "(no selection)";
            sb.AppendLine($"- {q.Prompt}: {answerSummary}");
        }

        return sb.ToString();
    }

    private static async Task WriteLineAsync(HttpResponse response, string line, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(line);
        await response.Body.WriteAsync(bytes, ct);
        await response.Body.FlushAsync(ct);
    }
}
