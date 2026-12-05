using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SocialWorker.Api.Data;
using SocialWorker.Api.Data.Entities;
using SocialWorker.VisualClients.ImageEngine;

namespace SocialWorker.Api.Features.Media;

public sealed record MediaAssetDto(
    Guid Id,
    Guid? DraftId,
    string FileName,
    string MimeType,
    string? AltText,
    string FilePath,
    long SizeBytes,
    int Width,
    int Height
)
{
    public MediaAssetDto(MediaAsset asset)
        : this(asset.Id, asset.DraftId, asset.FileName, asset.MimeType, asset.AltText, asset.FilePath, asset.SizeBytes, asset.Width, asset.Height)
    {
    }
}

public sealed record UploadMediaCommand(
    Guid UserId,
    Guid DraftId,
    string FileName,
    string MimeType,
    Stream Stream,
    string? AltText = null,
    string? MarkdownLinkText = null);

public sealed record UploadMediaResult(Guid Id, string MarkdownTag);

public sealed class MediaService
{
    private const int MaxAltTextLength = 1000;

    private readonly AppDbContext _db;
    private readonly IImageEngineClient _imageEngine;
    private readonly FileStorageProvider _storage;

    public MediaService(AppDbContext db, IImageEngineClient imageEngine, FileStorageProvider storage)
    {
        _db = db;
        _imageEngine = imageEngine;
        _storage = storage;
    }

    public async Task<MediaAssetDto> UploadTemplateAssetAsync(
        Stream stream,
        string fileName,
        string mimeType,
        CancellationToken ct = default)
    {
        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        var imageBytes = buffer.ToArray();

        string shaHashStr;
        using (var hashStream = new MemoryStream(imageBytes))
        {
            var hashBytes = sha256.ComputeHash(hashStream);
            shaHashStr = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
        }

        var existing = await _db.MediaAssets.FirstOrDefaultAsync(m => m.Sha256 == shaHashStr, ct);
        if (existing != null)
        {
            return new MediaAssetDto(existing);
        }

        var mediaId = Guid.NewGuid();
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext))
        {
            ext = mimeType switch
            {
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                "image/svg+xml" => ".svg",
                _ => ".jpg"
            };
        }

        var relativePath = Path.Combine("templates", "assets", $"{mediaId}{ext}");

        var processStream = new MemoryStream(imageBytes);
        int width = 0;
        int height = 0;
        byte[] finalBytes = imageBytes;

        try
        {
            var processResult = await _imageEngine.ResizeImageAsync(processStream, mimeType, maxDimension: 2000, ct: ct);
            width = processResult.Width;
            height = processResult.Height;
            finalBytes = processResult.Data;
        }
        catch
        {
            // If image-engine resize fails, preserve original bytes
        }

        await _storage.WriteFileAsync(relativePath, finalBytes);

        var mediaAsset = new MediaAsset
        {
            Id = mediaId,
            DraftId = null,
            FileName = fileName,
            MimeType = mimeType,
            FilePath = relativePath,
            Sha256 = shaHashStr,
            SizeBytes = finalBytes.Length,
            Width = width,
            Height = height,
            CreatedAt = DateTime.UtcNow
        };

        _db.MediaAssets.Add(mediaAsset);
        await _db.SaveChangesAsync(ct);

        return new MediaAssetDto(mediaAsset);
    }

    public async Task<UploadMediaResult> UploadMediaAsync(
        UploadMediaCommand cmd,
        CancellationToken ct = default)
    {
        var normalizedAltText = NormalizeAltText(cmd.AltText);
        var normalizedMarkdownLinkText = NormalizeMarkdownLinkText(cmd.MarkdownLinkText);

        var draft = await _db.Drafts.FirstOrDefaultAsync(d => d.Id == cmd.DraftId && d.UserId == cmd.UserId && d.Status != DraftStatus.Deleted, ct)
            ?? throw new KeyNotFoundException("Draft not found or access denied.");

        using var sha256 = System.Security.Cryptography.SHA256.Create();
        var buffer = new MemoryStream();
        await cmd.Stream.CopyToAsync(buffer, ct);
        var imageBytes = buffer.ToArray();

        string shaHashStr;
        using (var hashStream = new MemoryStream(imageBytes))
        {
            var hashBytes = sha256.ComputeHash(hashStream);
            shaHashStr = BitConverter.ToString(hashBytes).Replace("-", "").ToLowerInvariant();
        }

        var processStream = new MemoryStream(imageBytes);

        var existing = await _db.MediaAssets.FirstOrDefaultAsync(m => m.Sha256 == shaHashStr, ct);
        if (existing != null)
        {
            var sharedAsset = new MediaAsset
            {
                Id = Guid.NewGuid(),
                DraftId = cmd.DraftId,
                FileName = cmd.FileName,
                MimeType = existing.MimeType,
                FilePath = existing.FilePath,
                Sha256 = shaHashStr,
                SizeBytes = existing.SizeBytes,
                Width = existing.Width,
                Height = existing.Height
            };

            if (!string.IsNullOrEmpty(normalizedAltText))
                sharedAsset.AltText = normalizedAltText;
            
            _db.MediaAssets.Add(sharedAsset);
            await _db.SaveChangesAsync(ct);

            var linkText = normalizedMarkdownLinkText ?? normalizedAltText ?? sharedAsset.FileName;
            return new UploadMediaResult(sharedAsset.Id, $"![{linkText}](media://{sharedAsset.Id})");
        }

        var mediaId = Guid.NewGuid();
        var ext = Path.GetExtension(cmd.FileName).ToLowerInvariant();
        if (string.IsNullOrEmpty(ext))
        {
            ext = cmd.MimeType switch
            {
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                _ => ".jpg"
            };
        }

        var relativePath = Path.Combine(cmd.DraftId.ToString(), $"{mediaId}{ext}");

        processStream.Position = 0;
        var processResult = await _imageEngine.ResizeImageAsync(processStream, cmd.MimeType, maxDimension: 1200, ct: ct);

        await _storage.WriteFileAsync(relativePath, processResult.Data);

        var mediaAsset = new MediaAsset
        {
            Id = mediaId,
            DraftId = cmd.DraftId,
            FileName = cmd.FileName,
            MimeType = cmd.MimeType,
            FilePath = relativePath,
            Sha256 = shaHashStr,
            SizeBytes = processResult.Data.Length,
            Width = processResult.Width,
            Height = processResult.Height,
            AltText = normalizedAltText
        };

        _db.MediaAssets.Add(mediaAsset);
        await _db.SaveChangesAsync(ct);

        var linkTextForTag = normalizedMarkdownLinkText ?? normalizedAltText ?? mediaAsset.FileName;
        return new UploadMediaResult(mediaAsset.Id, $"![{linkTextForTag}](media://{mediaAsset.Id})");
    }

    public async Task<(string FullPath, string MimeType)> GetMediaFileAsync(Guid id, CancellationToken ct)
    {
        var asset = await _db.MediaAssets.FindAsync(new object[] { id }, ct)
            ?? throw new KeyNotFoundException("Media asset not found.");

        if (!_storage.FileExists(asset.FilePath))
        {
            throw new FileNotFoundException("Physical media file not found on disk.");
        }

        return (_storage.GetFullPath(asset.FilePath), asset.MimeType);
    }

    public async Task<MediaAssetDto> UpdateMediaAltTextAsync(Guid userId, Guid id, string? altText, CancellationToken ct)
    {
        var asset = await _db.MediaAssets.Include(m => m.Draft).FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new KeyNotFoundException("Media asset not found.");

        if (asset.Draft != null && asset.Draft.UserId != userId)
        {
            throw new UnauthorizedAccessException("Access denied.");
        }

        asset.AltText = NormalizeAltText(altText);
        await _db.SaveChangesAsync(ct);

        return new MediaAssetDto(asset);
    }

    private static string? NormalizeAltText(string? altText)
    {
        if (string.IsNullOrWhiteSpace(altText))
        {
            return null;
        }

        var trimmed = altText.Trim();
        return trimmed.Length <= MaxAltTextLength
            ? trimmed
            : trimmed[..MaxAltTextLength];
    }

    private static string? NormalizeMarkdownLinkText(string? linkText)
    {
        if (string.IsNullOrWhiteSpace(linkText))
        {
            return null;
        }

        var normalized = linkText
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("[", "", StringComparison.Ordinal)
            .Replace("]", "", StringComparison.Ordinal)
            .Trim();

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    public async Task DeleteMediaAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var asset = await _db.MediaAssets.Include(m => m.Draft).FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new KeyNotFoundException("Media asset not found.");

        if (asset.Draft != null && asset.Draft.UserId != userId)
        {
            throw new UnauthorizedAccessException("Access denied.");
        }

        var isShared = await _db.MediaAssets.AnyAsync(m => m.Id != asset.Id && m.FilePath == asset.FilePath, ct);
        if (!isShared)
        {
            _storage.DeleteFileAndEmptyFolder(asset.FilePath);
        }

        _db.MediaAssets.Remove(asset);
        await _db.SaveChangesAsync(ct);
    }

    public async Task<UploadMediaResult> ImportMediaFromUrlAsync(
        Guid userId,
        Guid draftId,
        string url,
        HttpClient httpClient,
        CancellationToken ct,
        string? altText = null)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("A valid absolute image URL is required.", nameof(url));
        }

        using var response = await httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Failed to download image: {(int)response.StatusCode} {response.ReasonPhrase}");
        }

        var mimeType = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
        if (!mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"URL content is not an image (Content-Type: '{mimeType}').");
        }

        var fileName = Path.GetFileName(uri.LocalPath);
        if (string.IsNullOrWhiteSpace(fileName) || fileName == "/" || !fileName.Contains('.'))
        {
            var ext = mimeType switch
            {
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                _ => ".jpg"
            };
            fileName = $"downloaded_image{ext}";
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        var cmd = new UploadMediaCommand(userId, draftId, fileName, mimeType, stream, altText);
        return await UploadMediaAsync(cmd, ct);
    }
}
