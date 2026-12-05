using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.VideoApi.Data;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Features.Agent;

public interface IVideoLlmCredentialsResolver
{
    Task<LlmCredentials> ResolveForUserAsync(Guid userId, CancellationToken ct = default);
    Task<string> ResolveOpenRouterApiKeyAsync(Guid userId, CancellationToken ct = default);
}

public sealed class VideoLlmCredentialsResolver : IVideoLlmCredentialsResolver
{
    private readonly VideoStudioDbContext _db;
    private readonly LlmOptions _llmOptions;
    private readonly VideoStudioOptions _studioOptions;
    private readonly ILogger<VideoLlmCredentialsResolver> _logger;

    public VideoLlmCredentialsResolver(
        VideoStudioDbContext db,
        IOptions<LlmOptions> llmOptions,
        IOptions<VideoStudioOptions> studioOptions,
        ILogger<VideoLlmCredentialsResolver> logger)
    {
        _db = db;
        _llmOptions = llmOptions.Value;
        _studioOptions = studioOptions.Value;
        _logger = logger;
    }

    public async Task<LlmCredentials> ResolveForUserAsync(Guid userId, CancellationToken ct = default)
    {
        try
        {
            var provider = await ResolveActiveProviderForUserAsync(userId, ct);
            provider ??= await _db.LlmProviders
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.IsDefault && p.IsActive, ct);
            provider ??= await _db.LlmProviders
                .AsNoTracking()
                .Where(p => p.IsActive)
                .OrderBy(p => p.Name)
                .FirstOrDefaultAsync(ct);

            if (provider is not null
                && !string.IsNullOrWhiteSpace(provider.BaseUrl)
                && !string.IsNullOrWhiteSpace(provider.Model))
            {
                return new LlmCredentials(
                    provider.BaseUrl.TrimEnd('/'),
                    provider.ApiKey,
                    provider.Model);
            }
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "Unable to query shared LlmProviders table for user {UserId}; falling back to static LLM options.", userId);
        }

        return new LlmCredentials(
            _llmOptions.BaseUrl.TrimEnd('/'),
            _llmOptions.ApiKey,
            _llmOptions.Model);
    }

    public async Task<string> ResolveOpenRouterApiKeyAsync(Guid userId, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(_studioOptions.OpenRouterApiKey))
        {
            return _studioOptions.OpenRouterApiKey;
        }

        try
        {
            var userProvider = await ResolveActiveProviderForUserAsync(userId, ct);
            if (userProvider is not null
                && string.Equals(userProvider.ProviderType, "OpenRouter", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(userProvider.ApiKey))
            {
                return userProvider.ApiKey;
            }

            var openRouterProvider = await _db.LlmProviders
                .AsNoTracking()
                .Where(p => p.IsActive && p.ProviderType == "OpenRouter" && p.ApiKey != "")
                .OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.Name)
                .FirstOrDefaultAsync(ct);

            if (openRouterProvider is not null)
            {
                return openRouterProvider.ApiKey;
            }
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "Unable to query OpenRouter key from shared LlmProviders table for user {UserId}; falling back to static LLM options.", userId);
        }

        return _llmOptions.ApiKey;
    }

    private async Task<SharedLlmProviderRecord?> ResolveActiveProviderForUserAsync(Guid userId, CancellationToken ct)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        var user = await _db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == userId && u.IsActive, ct);

        if (user?.PreferredProviderId is not { } preferredId)
        {
            return null;
        }

        return await _db.LlmProviders
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == preferredId && p.IsActive, ct);
    }
}
