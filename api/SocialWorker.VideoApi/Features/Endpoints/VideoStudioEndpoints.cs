using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Features.Assets;
using SocialWorker.VideoApi.Features.Metadata;
using SocialWorker.VideoApi.Features.Projects;
using SocialWorker.VideoApi.Features.Uploads;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Endpoints;

public static class VideoStudioEndpoints
{
    public static WebApplication MapVideoStudioEndpoints(this WebApplication app)
    {
        app.MapGet("/api/videos/health", () => Results.Ok(new
        {
            status = "ok",
            service = "SocialWorker.VideoApi",
            timestamp = DateTime.UtcNow
        })).AllowAnonymous();

        var authed = app.MapGroup("/api/videos").RequireAuthorization();

        authed.MapGet("/projects", async (
            HttpContext httpContext,
            VideoProjectStatus? status,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var items = await service.ListAsync(userId, status, ct);
            return Results.Ok(items);
        });

        authed.MapPost("/projects", async (
            HttpContext httpContext,
            CreateVideoProjectRequest request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.CreateAsync(userId, request, ct);
            return ToHttpResult(result, createdPath: $"/api/videos/projects/{result.Value?.Id}");
        });

        authed.MapGet("/projects/{id:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid? versionId,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.GetDetailAsync(userId, id, versionId, ct);
            return ToHttpResult(result);
        });

        authed.MapPatch("/projects/{id:guid}", async (
            HttpContext httpContext,
            Guid id,
            UpdateVideoProjectRequest request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.UpdateMetadataAsync(userId, id, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/generate-metadata", async (
            HttpContext httpContext,
            Guid id,
            RegenerateVideoMetadataRequest? request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RegenerateMetadataAsync(userId, id, null, request ?? new RegenerateVideoMetadataRequest(), ct);
            return ToHttpResult(result);
        });

        authed.MapPatch("/projects/{id:guid}/speakers", async (
            HttpContext httpContext,
            Guid id,
            UpdateSpeakerNamesRequest request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.UpdateSpeakerNamesAsync(userId, id, request, ct);
            return ToHttpResult(result);
        });

        authed.MapDelete("/projects/{id:guid}", async (
            HttpContext httpContext,
            Guid id,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.DeleteAsync(userId, id, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.NoContent();
        });

        authed.MapPost("/projects/{id:guid}/edl", async (
            HttpContext httpContext,
            Guid id,
            UpdateEdlRequest request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.UpdateEdlAsync(userId, id, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/revisions/{revisionNumber:int}/restore", async (
            HttpContext httpContext,
            Guid id,
            int revisionNumber,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RestoreRevisionAsync(userId, id, revisionNumber, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/rebuild-baseline", async (
            HttpContext httpContext,
            Guid id,
            RebuildBaselineRequest? request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RebuildBaselineEdlAsync(userId, id, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/render", async (
            HttpContext httpContext,
            Guid id,
            TriggerRenderRequest? request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.TriggerRenderAsync(userId, id, request ?? new TriggerRenderRequest(), ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Accepted($"/api/videos/projects/{id}", result.Value);
        });

        authed.MapGet("/projects/{id:guid}/versions", async (
            HttpContext httpContext,
            Guid id,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.ListAsync(userId, id, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions", async (
            HttpContext httpContext,
            Guid id,
            CreateVideoVersionRequest request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.CreateAsync(userId, id, request, ct);
            return ToHttpResult(result, createdPath: $"/api/videos/projects/{id}/versions/{result.Value?.Id}");
        });

        authed.MapGet("/projects/{id:guid}/versions/{versionId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.GetAsync(userId, id, versionId, ct);
            return ToHttpResult(result);
        });

        authed.MapPatch("/projects/{id:guid}/versions/{versionId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            UpdateVideoVersionRequest request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.UpdateMetadataAsync(userId, id, versionId, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/generate-metadata", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            RegenerateVideoMetadataRequest? request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RegenerateMetadataAsync(userId, id, versionId, request ?? new RegenerateVideoMetadataRequest(), ct);
            return ToHttpResult(result);
        });

        authed.MapDelete("/projects/{id:guid}/versions/{versionId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.DeleteAsync(userId, id, versionId, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.NoContent();
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/edl", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            UpdateEdlRequest request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.UpdateEdlAsync(userId, id, versionId, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/revisions/{revisionNumber:int}/restore", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            int revisionNumber,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.RestoreRevisionAsync(userId, id, versionId, revisionNumber, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/rebuild-baseline", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            RebuildBaselineRequest? request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.RebuildBaselineEdlAsync(userId, id, versionId, request, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/render", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            TriggerRenderRequest? request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.TriggerRenderAsync(userId, id, versionId, request ?? new TriggerRenderRequest(), ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Accepted($"/api/videos/projects/{id}/versions/{versionId}", result.Value);
        });

        authed.MapPost("/projects/{id:guid}/render-batch", async (
            HttpContext httpContext,
            Guid id,
            BatchRenderRequest? request,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await versionService.TriggerBatchRenderAsync(userId, id, request ?? new BatchRenderRequest(), ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Accepted($"/api/videos/projects/{id}/versions", result.Value);
        });

        authed.MapDelete("/projects/{id:guid}/assets/{assetId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid assetId,
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await assetService.DeleteAssetAsync(userId, id, assetId, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.NoContent();
        });

        authed.MapPost("/link-preview/fetch", async (
            HttpContext httpContext,
            PreviewLinkMetadataRequest request,
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out _))
            {
                return Results.Unauthorized();
            }

            var result = await assetService.PreviewLinkMetadataAsync(request.Url, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/assets/link-card", async (
            HttpContext httpContext,
            Guid id,
            RenderVideoLinkCardRequest request,
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await assetService.RenderLinkCardAsync(userId, id, request, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Ok(result.Asset);
        });

        authed.MapPost("/projects/{id:guid}/assets/upload", async (
            HttpContext httpContext,
            Guid id,
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            if (!httpContext.Request.HasFormContentType)
            {
                return Results.BadRequest(new { error = "Multipart form data is required." });
            }

            var form = await httpContext.Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null)
            {
                return Results.BadRequest(new { error = "Image file is required." });
            }

            var title = form["title"].FirstOrDefault();
            var versionIdRaw = form["versionId"].FirstOrDefault();
            Guid? parsedVersionId = Guid.TryParse(versionIdRaw, out var vid) ? vid : null;
            await using var stream = file.OpenReadStream();
            var result = await assetService.UploadImageAsync(
                userId,
                id,
                new UploadVideoImageCommand(stream, file.FileName, file.ContentType, file.Length, title, parsedVersionId),
                ct);

            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Ok(result.Asset);
        }).DisableAntiforgery();

        authed.MapPatch("/projects/{id:guid}/clips/{clipId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid clipId,
            UpdateVideoClipRequest request,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RenameClipAsync(userId, id, clipId, request, ct);
            return ToHttpResult(result);
        });

        authed.MapDelete("/projects/{id:guid}/clips/{clipId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid clipId,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.DeleteClipAsync(userId, id, clipId, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.NoContent();
        });

        authed.MapPost("/projects/{id:guid}/clips/{clipId:guid}/retry-ingest", async (
            HttpContext httpContext,
            Guid id,
            Guid clipId,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await service.RetryClipIngestAsync(userId, id, clipId, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/uploads/sessions", async (
            HttpContext httpContext,
            CreateUploadSessionRequest request,
            IVideoUploadService uploadService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await uploadService.CreateSessionAsync(userId, request, ct);
            return ToUploadHttpResult(result, createdPath: $"/api/videos/uploads/sessions/{result.Value?.Id}");
        });

        authed.MapGet("/uploads/sessions/{sessionId:guid}", async (
            HttpContext httpContext,
            Guid sessionId,
            IVideoUploadService uploadService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await uploadService.GetSessionAsync(userId, sessionId, ct);
            return ToUploadHttpResult(result);
        });

        authed.MapPut("/uploads/sessions/{sessionId:guid}/chunks/{chunkIndex:int}", async (
            HttpContext httpContext,
            Guid sessionId,
            int chunkIndex,
            IVideoUploadService uploadService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await uploadService.UploadChunkAsync(userId, sessionId, chunkIndex, httpContext.Request.Body, ct);
            return ToUploadHttpResult(result);
        }).DisableAntiforgery();

        authed.MapPost("/uploads/sessions/{sessionId:guid}/complete", async (
            HttpContext httpContext,
            Guid sessionId,
            IVideoUploadService uploadService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await uploadService.CompleteSessionAsync(userId, sessionId, ct);
            return ToUploadHttpResult(result);
        });

        authed.MapGet("/datasources", (IVideoVisualAssetService assetService) =>
        {
            return Results.Ok(assetService.ListChartDatasources());
        });

        authed.MapGet("/motion-presets", async (
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            return Results.Ok(await assetService.ListMotionPresetsAsync(ct));
        });

        authed.MapPost("/projects/{id:guid}/assets/motion-graphic", async (
            HttpContext httpContext,
            Guid id,
            RenderVideoMotionGraphicRequest request,
            IVideoVisualAssetService assetService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await assetService.GenerateMotionGraphicAsync(userId, id, request, ct);
            if (!result.IsSuccess)
            {
                return result.IsNotFound ? Results.NotFound(new { error = result.Error }) : Results.BadRequest(new { error = result.Error });
            }

            return Results.Ok(result.Asset);
        });

        authed.MapGet("/projects/{id:guid}/chat", async (
            HttpContext httpContext,
            Guid id,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.GetChatHistoryAsync(userId, id, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/chat", async (
            HttpContext httpContext,
            Guid id,
            VideoChatRequest request,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.StreamChatAsync(userId, id, request, httpContext.Response, ct);
            return result.IsSuccess ? Results.Empty : ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/questions/answer", async (
            HttpContext httpContext,
            Guid id,
            AnswerQuestionsRequest request,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.AnswerQuestionsAsync(userId, id, request, httpContext.Response, ct);
            return result.IsSuccess ? Results.Empty : ToHttpResult(result);
        });

        authed.MapGet("/projects/{id:guid}/versions/{versionId:guid}/chat", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.GetChatHistoryAsync(userId, id, versionId, ct);
            return ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/chat", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            VideoChatRequest request,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.StreamChatAsync(userId, id, versionId, request, httpContext.Response, ct);
            return result.IsSuccess ? Results.Empty : ToHttpResult(result);
        });

        authed.MapPost("/projects/{id:guid}/versions/{versionId:guid}/questions/answer", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            AnswerQuestionsRequest request,
            IVideoAgentService agentService,
            CancellationToken ct) =>
        {
            if (!httpContext.User.TryGetUserId(out var userId))
            {
                return Results.Unauthorized();
            }

            var result = await agentService.AnswerQuestionsAsync(userId, id, versionId, request, httpContext.Response, ct);
            return result.IsSuccess ? Results.Empty : ToHttpResult(result);
        });

        app.MapGet("/api/videos/{id:guid}/proxy", async (
            HttpContext httpContext,
            Guid id,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            return await StreamProtectedMediaAsync(httpContext, id, "proxy", null, expires, sig, urlService, db, service, ct);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/clips/{clipId:guid}/proxy", async (
            HttpContext httpContext,
            Guid id,
            Guid clipId,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            return await StreamProtectedMediaAsync(httpContext, id, "clip-proxy", clipId, expires, sig, urlService, db, service, ct);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/output", async (
            HttpContext httpContext,
            Guid id,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            return await StreamProtectedMediaAsync(httpContext, id, "output", null, expires, sig, urlService, db, service, ct);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/versions/{versionId:guid}/output", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            var authorized = false;

            if (expires.HasValue && !string.IsNullOrWhiteSpace(sig))
            {
                authorized = urlService.ValidateSignature(id, "version-output", versionId.ToString("D"), expires.Value, sig);
            }

            if (!authorized && httpContext.User.TryGetUserId(out var userId))
            {
                authorized = await db.VideoProjects
                    .AsNoTracking()
                    .AnyAsync(p => p.Id == id && p.UserId == userId, ct);
            }

            if (!authorized)
            {
                return Results.Unauthorized();
            }

            var media = await versionService.ResolveOutputFileAsync(id, versionId, ct);
            if (media is null)
            {
                return Results.NotFound();
            }

            return Results.File(media.Value.FullPath, contentType: media.Value.ContentType, enableRangeProcessing: true);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/assets/{assetId:guid}", async (
            HttpContext httpContext,
            Guid id,
            Guid assetId,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            return await StreamProtectedMediaAsync(httpContext, id, "asset", assetId, expires, sig, urlService, db, service, ct);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/assets/{assetId:guid}/poster", async (
            HttpContext httpContext,
            Guid id,
            Guid assetId,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            return await StreamProtectedMediaAsync(httpContext, id, "asset-poster", assetId, expires, sig, urlService, db, service, ct);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/subtitles.srt", async (
            HttpContext httpContext,
            Guid id,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            var authorized = false;

            if (expires.HasValue && !string.IsNullOrWhiteSpace(sig))
            {
                authorized = urlService.ValidateSignature(id, "subtitles", null, expires.Value, sig);
            }

            if (!authorized && httpContext.User.TryGetUserId(out var userId))
            {
                authorized = await db.VideoProjects
                    .AsNoTracking()
                    .AnyAsync(p => p.Id == id && p.UserId == userId, ct);
            }

            if (!authorized)
            {
                return Results.Unauthorized();
            }

            var srt = await service.BuildSubtitlesSrtAsync(id, ct);
            if (srt is null)
            {
                return Results.NotFound();
            }

            return Results.File(
                Encoding.UTF8.GetBytes(srt.Value.Content),
                contentType: "application/x-subrip; charset=utf-8",
                fileDownloadName: srt.Value.FileName);
        }).AllowAnonymous();

        app.MapGet("/api/videos/{id:guid}/versions/{versionId:guid}/subtitles.srt", async (
            HttpContext httpContext,
            Guid id,
            Guid versionId,
            long? expires,
            string? sig,
            ISignedMediaUrlService urlService,
            VideoStudioDbContext db,
            IVideoVersionService versionService,
            CancellationToken ct) =>
        {
            var authorized = false;

            if (expires.HasValue && !string.IsNullOrWhiteSpace(sig))
            {
                authorized = urlService.ValidateSignature(id, "version-subtitles", versionId.ToString("D"), expires.Value, sig);
            }

            if (!authorized && httpContext.User.TryGetUserId(out var userId))
            {
                authorized = await db.VideoProjects
                    .AsNoTracking()
                    .AnyAsync(p => p.Id == id && p.UserId == userId, ct);
            }

            if (!authorized)
            {
                return Results.Unauthorized();
            }

            var srt = await versionService.BuildSubtitlesSrtAsync(id, versionId, ct);
            if (srt is null)
            {
                return Results.NotFound();
            }

            return Results.File(
                Encoding.UTF8.GetBytes(srt.Value.Content),
                contentType: "application/x-subrip; charset=utf-8",
                fileDownloadName: srt.Value.FileName);
        }).AllowAnonymous();

        var internalGroup = app.MapGroup("/api/videos/internal").AllowAnonymous();

        internalGroup.MapGet("/projects/rendered", async (
            HttpContext httpContext,
            Guid? userId,
            IOptions<VideoStudioOptions> options,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!InternalServiceAuthHelper.IsAuthorizedInternalCall(httpContext, options.Value))
            {
                return Results.Unauthorized();
            }

            var items = await service.ListRenderedInternalAsync(userId, ct);
            return Results.Ok(items);
        });

        internalGroup.MapGet("/projects/{id:guid}/package", async (
            HttpContext httpContext,
            Guid id,
            Guid? versionId,
            IOptions<VideoStudioOptions> options,
            IVideoProjectService service,
            CancellationToken ct) =>
        {
            if (!InternalServiceAuthHelper.IsAuthorizedInternalCall(httpContext, options.Value))
            {
                return Results.Unauthorized();
            }

            var result = await service.GetPackageInternalAsync(id, versionId, ct);
            return ToHttpResult(result);
        });

        return app;
    }

    private static async Task<IResult> StreamProtectedMediaAsync(
        HttpContext httpContext,
        Guid projectId,
        string kind,
        Guid? assetId,
        long? expires,
        string? sig,
        ISignedMediaUrlService urlService,
        VideoStudioDbContext db,
        IVideoProjectService service,
        CancellationToken ct)
    {
        var authorized = false;

        if (expires.HasValue && !string.IsNullOrWhiteSpace(sig))
        {
            authorized = urlService.ValidateSignature(projectId, kind, assetId?.ToString("D"), expires.Value, sig);
        }

        if (!authorized && httpContext.User.TryGetUserId(out var userId))
        {
            authorized = await db.VideoProjects
                .AsNoTracking()
                .AnyAsync(p => p.Id == projectId && p.UserId == userId, ct);
        }

        if (!authorized)
        {
            return Results.Unauthorized();
        }

        var media = await service.ResolveMediaFileAsync(projectId, kind, assetId, ct);
        if (media is null)
        {
            return Results.NotFound();
        }

        return Results.File(media.Value.FullPath, contentType: media.Value.ContentType, enableRangeProcessing: true);
    }

    private static IResult ToHttpResult<T>(VideoOperationResult<T> result, string? createdPath = null)
    {
        if (!result.IsSuccess)
        {
            return result.IsNotFound
                ? Results.NotFound(new { error = result.Error })
                : Results.BadRequest(new { error = result.Error });
        }

        return !string.IsNullOrWhiteSpace(createdPath)
            ? Results.Created(createdPath, result.Value)
            : Results.Ok(result.Value);
    }

    private static IResult ToUploadHttpResult<T>(UploadOperationResult<T> result, string? createdPath = null)
    {
        if (!result.IsSuccess)
        {
            return result.IsNotFound
                ? Results.NotFound(new { error = result.Error })
                : Results.BadRequest(new { error = result.Error });
        }

        return !string.IsNullOrWhiteSpace(createdPath)
            ? Results.Created(createdPath, result.Value)
            : Results.Ok(result.Value);
    }
}
