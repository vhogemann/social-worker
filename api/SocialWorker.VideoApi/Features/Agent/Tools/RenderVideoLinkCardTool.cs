using System.Text.Json;
using SocialWorker.AgentCore.Tools;
using SocialWorker.VideoApi.Features.Assets;

namespace SocialWorker.VideoApi.Features.Agent.Tools;

public sealed record RenderVideoLinkCardArgs(
    string Url,
    string? Headline = null,
    string? Excerpt = null,
    string? HighlightQuote = null,
    string? SiteName = null,
    string? PublishedDate = null,
    string? Badge = null,
    string? ImageUrl = null,
    string Layout = "large",
    string Theme = "dark",
    string? Title = null,
    Guid? ProjectId = null,
    Guid? VersionId = null);

public sealed class RenderVideoLinkCardTool : AgentToolBase<RenderVideoLinkCardArgs, object>
{
    private static readonly JsonElement Schema = VideoToolSchemaHelper.ParseSchema("""
    {
      "type": "object",
      "required": ["url"],
      "properties": {
        "projectId": { "type": "string", "description": "Optional video project UUID (defaults to current project context)." },
        "versionId": { "type": "string", "description": "Optional video version UUID (defaults to active version in chat context or primary Main Edit)." },
        "url": { "type": "string", "description": "Public http:// or https:// URL of the news article or website to render as a social preview card." },
        "layout": { "type": "string", "enum": ["large", "compact"], "default": "large", "description": "large (stacked hero card for split_top/fullscreen) or compact (wide horizontal news banner for lower_third/16:9 split_top)." },
        "theme": { "type": "string", "enum": ["dark", "light"], "default": "dark" },
        "headline": { "type": "string", "description": "Optional override (required if the site blocks scraping and Open Graph title cannot be fetched)." },
        "excerpt": { "type": "string", "description": "Optional short summary override." },
        "highlightQuote": { "type": "string", "description": "Optional accented key quote or fact callout shown inside the card." },
        "siteName": { "type": "string", "description": "Optional publication or site name override." },
        "publishedDate": { "type": "string", "description": "Optional publish date override (e.g. 'Dec 5, 2026')." },
        "badge": { "type": "string", "description": "Optional short pill badge (e.g. 'NEWS', 'REPORT', 'DOCS')." },
        "imageUrl": { "type": "string", "description": "Optional thumbnail image URL override when og:image is missing or blocked." },
        "title": { "type": "string", "description": "Optional short asset title in Video Studio." }
      }
    }
    """);

    private readonly IVideoVisualAssetService _assetService;

    public RenderVideoLinkCardTool(IVideoVisualAssetService assetService)
    {
        _assetService = assetService;
    }

    public override string Name => "render_link_preview_card";
    public override string Description => "Fetches Open Graph metadata for a URL (with optional manual overrides) and renders a social-media-style floating PNG link preview card for Video Studio.";
    public override JsonElement Parameters => Schema;

    public override async Task<object> ExecuteAsync(RenderVideoLinkCardArgs args, AgentToolContext context)
    {
        var projectId = VideoToolSchemaHelper.ResolveProjectId(args.ProjectId, context);
        var versionId = VideoToolSchemaHelper.ResolveVersionId(args.VersionId, context);

        var result = await _assetService.RenderLinkCardAsync(
            context.UserId,
            projectId,
            new RenderVideoLinkCardRequest(
                Url: args.Url,
                Headline: args.Headline,
                Excerpt: args.Excerpt,
                HighlightQuote: args.HighlightQuote,
                SiteName: args.SiteName,
                PublishedDate: args.PublishedDate,
                Badge: args.Badge,
                ImageUrl: args.ImageUrl,
                Layout: args.Layout,
                Theme: args.Theme,
                Title: args.Title,
                VersionId: versionId),
            context.CancellationToken);

        return VideoToolSchemaHelper.FormatAssetResult(result, "Failed rendering link preview card.");
    }
}
