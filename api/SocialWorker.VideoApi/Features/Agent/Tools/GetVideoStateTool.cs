using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Features.Edl.Models;
using SocialWorker.VideoApi.Features.Edl.Services;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record GetVideoStateArgs(
    Guid? ProjectId = null,
    bool IncludeTranscriptSegments = true,
    Guid? VersionId = null);

public sealed class GetVideoStateTool : AgentToolBase<GetVideoStateArgs, object>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "includeTranscriptSegments": { "type": "boolean", "description": "Whether to include timestamped transcript segments." }
      }
    }
    """);

    private readonly VideoStudioDbContext _db;
    private readonly IVideoPackageBuilder _packageBuilder;
    private readonly IVideoBaselineEdlBuilder _edlBuilder;
    private readonly IVideoCaptionBuilder _captionBuilder;
    private readonly ISignedMediaUrlService _signedUrlService;

    public GetVideoStateTool(
        VideoStudioDbContext db,
        IVideoPackageBuilder packageBuilder,
        IVideoBaselineEdlBuilder edlBuilder,
        ISignedMediaUrlService signedUrlService,
        IVideoCaptionBuilder? captionBuilder = null)
    {
        _db = db;
        _packageBuilder = packageBuilder;
        _edlBuilder = edlBuilder;
        _signedUrlService = signedUrlService;
        _captionBuilder = captionBuilder ?? new VideoCaptionBuilder();
    }

    public override string Name => "get_video_state";
    public override string Description => "Inspects the video project metadata, active version, sibling versions, source and target duration, current EDL, silence count, retake clusters, visual assets, pending user questions, and transcript segments.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(GetVideoStateArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);

        var project = await _db.VideoProjects
            .AsNoTracking()
            .Include(p => p.SourceClips)
            .Include(p => p.VisualAssets)
            .Include(p => p.Versions)
            .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == context.UserId, context.CancellationToken)
            ?? throw new InvalidOperationException($"Video project '{projectId}' not found.");

        var activeVersion = await VideoToolSchemaHelper.ResolveTargetVersionAsync(
            _db,
            project,
            args.VersionId,
            context,
            persistIfCreated: false,
            context.CancellationToken);

        var edl = string.IsNullOrWhiteSpace(activeVersion.CurrentEdlJson)
            ? null
            : JsonSerializer.Deserialize<VideoEdl>(activeVersion.CurrentEdlJson, JsonOptions);

        var silences = JsonSerializer.Deserialize<List<SilenceIntervalDto>>(project.SilenceIntervalsJson, JsonOptions) ?? [];
        var transcript = await _packageBuilder.LoadTranscriptAsync(project, context.CancellationToken);
        var speakerNames = project.GetSpeakerNames();
        var retakes = _edlBuilder.DetectRetakeClusters(transcript);

        var sourceClips = new List<object>();
        var clipTranscripts = new Dictionary<Guid, TranscriptDocumentDto>();
        foreach (var clip in project.SourceClips.OrderBy(c => c.ClipIndex))
        {
            var clipTranscript = await _packageBuilder.LoadTranscriptByPathAsync(clip.TranscriptPath, context.CancellationToken);
            if (clipTranscript is not null)
            {
                clipTranscripts[clip.Id] = clipTranscript;
            }

            var clipRetakes = _edlBuilder.DetectRetakeClusters(clipTranscript);
            sourceClips.Add(new
            {
                clipId = clip.Id,
                clipIndex = clip.ClipIndex,
                title = clip.Title,
                status = clip.Status.ToString(),
                durationSeconds = clip.DurationSeconds,
                width = clip.Width,
                height = clip.Height,
                retakeClusters = clipRetakes,
                transcriptSegments = args.IncludeTranscriptSegments
                    ? clipTranscript?.Segments.Select(s => new
                    {
                        s.Id,
                        s.Start,
                        s.End,
                        s.Text,
                        s.Speaker,
                        speakerName = VideoSpeakerHelper.ResolveDisplayName(s.Speaker, speakerNames)
                    }).ToList()
                    : null
            });
        }

        var defaultClipId = project.SourceClips
            .OrderBy(c => c.ClipIndex)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefault();
        var captionCues = edl is not null && (clipTranscripts.Count > 0 || transcript is not null)
            ? _captionBuilder.BuildCaptionCues(edl, clipTranscripts, defaultClipId, transcript)
            : [];

        var estimatedDuration = edl?.Segments.Sum(s => Math.Max(0, s.SourceEnd - s.SourceStart)) ?? 0;
        var (canvasW, canvasH) = VideoOverlayLayoutGuide.GetCanvasDimensions(activeVersion.AspectRatio);

        var versionsSummary = project.Versions
            .OrderBy(v => v.VersionIndex)
            .Select(v => new
            {
                versionId = v.Id,
                title = v.Title,
                description = v.Description,
                kind = v.Kind.ToString(),
                isPrimary = v.IsPrimary,
                aspectRatio = v.AspectRatio.ToString(),
                framingMode = v.FramingMode.ToString(),
                targetDurationSeconds = v.TargetDurationSeconds,
                status = v.Status.ToString(),
                currentEdlRevision = v.CurrentEdlRevision,
                renderedEdlRevision = v.RenderedEdlRevision,
                needsReRender = v.IsRenderStale(),
                outputDurationSeconds = v.OutputDurationSeconds
            })
            .ToList();

        return new
        {
            projectId = project.Id,
            title = project.Title,
            description = activeVersion.Description ?? project.Description,
            goalPrompt = activeVersion.GoalPrompt ?? project.GoalPrompt,
            status = project.Status.ToString(),
            activeVersionId = activeVersion.Id,
            activeVersionTitle = activeVersion.Title,
            activeVersionKind = activeVersion.Kind.ToString(),
            isPrimaryVersion = activeVersion.IsPrimary,
            aspectRatio = activeVersion.AspectRatio.ToString(),
            framingMode = activeVersion.FramingMode.ToString(),
            canvasDimensions = $"{canvasW}x{canvasH}",
            targetDurationSeconds = activeVersion.TargetDurationSeconds,
            sourceDurationSeconds = project.SourceDurationSeconds,
            currentEdlRevision = activeVersion.CurrentEdlRevision,
            renderedEdlRevision = activeVersion.RenderedEdlRevision,
            needsReRender = activeVersion.IsRenderStale(),
            estimatedEditedDurationSeconds = Math.Round(estimatedDuration, 3),
            currentEdl = edl,
            versions = versionsSummary,
            sourceClips,
            silenceIntervalCount = silences.Count,
            speakerNames,
            retakeClusters = retakes,
            visualAssets = project.VisualAssets
                .OrderBy(a => a.CreatedAt)
                .Select(a =>
                {
                    var dto = new VideoVisualAssetDto(a, _signedUrlService);
                    var displayHint = VideoOverlayLayoutGuide.ComputeAssetDisplayHint(
                        a.Width,
                        a.Height,
                        a.Kind,
                        activeVersion.AspectRatio);
                    return new
                    {
                        id = dto.Id,
                        kind = dto.Kind.ToString(),
                        title = dto.Title,
                        signedUrl = dto.SignedUrl,
                        width = dto.Width,
                        height = dto.Height,
                        createdAt = dto.CreatedAt,
                        displayHint
                    };
                })
                .ToList(),
            pendingQuestions = activeVersion.GetQuestionBatches().Where(b => !b.IsAnswered).ToList(),
            captionCueCount = captionCues.Count,
            captionCues = args.IncludeTranscriptSegments
                ? captionCues.Select(c => new { c.Index, c.Start, c.End, c.Text, c.IsOverridden, c.IsHidden }).ToList()
                : null,
            transcriptSegments = args.IncludeTranscriptSegments
                ? transcript?.Segments.Select(s => new
                {
                    s.Id,
                    s.Start,
                    s.End,
                    s.Text,
                    s.Speaker,
                    speakerName = VideoSpeakerHelper.ResolveDisplayName(s.Speaker, speakerNames)
                }).ToList()
                : null
        };
    }
}
