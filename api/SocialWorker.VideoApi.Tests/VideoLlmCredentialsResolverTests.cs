using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SocialWorker.AgentCore.Llm;
using SocialWorker.VideoApi.Data.Entities;
using SocialWorker.VideoApi.Features.Agent;
using SocialWorker.VideoApi.Infrastructure;

namespace SocialWorker.VideoApi.Tests;

public class VideoLlmCredentialsResolverTests
{
    [Fact]
    public async Task ResolveForUserAsync_PrefersUsersActivePreferredProviderOverDefaultAndOptions()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();

        var defaultProvider = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Default OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1/",
            ApiKey = "default-key",
            Model = "auto",
            IsDefault = true,
            IsActive = true
        };
        var preferredProvider = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Local Ollama",
            ProviderType = "Ollama",
            BaseUrl = "http://ollama:11434/v1/",
            ApiKey = "ollama-key",
            Model = "llama3.1",
            IsDefault = false,
            IsActive = true
        };
        var userId = Guid.NewGuid();
        testDb.Db.LlmProviders.AddRange(defaultProvider, preferredProvider);
        testDb.Db.Users.Add(new SharedUserRecord
        {
            Id = userId,
            IsActive = true,
            PreferredProviderId = preferredProvider.Id
        });
        await testDb.Db.SaveChangesAsync();

        var resolver = CreateResolver(testDb);
        var credentials = await resolver.ResolveForUserAsync(userId);

        Assert.Equal("http://ollama:11434/v1", credentials.BaseUrl);
        Assert.Equal("ollama-key", credentials.ApiKey);
        Assert.Equal("llama3.1", credentials.Model);
    }

    [Fact]
    public async Task ResolveForUserAsync_FallsBackToDefaultWhenPreferredProviderIsInactive()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();

        var defaultProvider = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "default-key",
            Model = "auto",
            IsDefault = true,
            IsActive = true
        };
        var inactivePreferred = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Disabled Provider",
            ProviderType = "Ollama",
            BaseUrl = "http://disabled:11434/v1",
            ApiKey = "",
            Model = "disabled-model",
            IsDefault = false,
            IsActive = false
        };
        var userId = Guid.NewGuid();
        testDb.Db.LlmProviders.AddRange(defaultProvider, inactivePreferred);
        testDb.Db.Users.Add(new SharedUserRecord
        {
            Id = userId,
            IsActive = true,
            PreferredProviderId = inactivePreferred.Id
        });
        await testDb.Db.SaveChangesAsync();

        var resolver = CreateResolver(testDb);
        var credentials = await resolver.ResolveForUserAsync(userId);

        Assert.Equal("https://openrouter.ai/api/v1", credentials.BaseUrl);
        Assert.Equal("default-key", credentials.ApiKey);
        Assert.Equal("auto", credentials.Model);
    }

    [Fact]
    public async Task ResolveForUserAsync_FallsBackToLlmOptionsWhenNoProvidersExist()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();

        var resolver = CreateResolver(testDb);
        var credentials = await resolver.ResolveForUserAsync(Guid.NewGuid());

        Assert.Equal("http://fallback:11434/v1", credentials.BaseUrl);
        Assert.Equal("fallback-key", credentials.ApiKey);
        Assert.Equal("fallback-model", credentials.Model);
    }

    [Fact]
    public async Task ResolveForUserAsync_FallsBackToLlmOptionsWhenSharedTablesMissing()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();
        await testDb.Db.Database.ExecuteSqlRawAsync("""
            DROP TABLE "Users";
            DROP TABLE "LlmProviders";
            """);

        var resolver = CreateResolver(testDb);
        var credentials = await resolver.ResolveForUserAsync(Guid.NewGuid());

        Assert.Equal("http://fallback:11434/v1", credentials.BaseUrl);
        Assert.Equal("fallback-key", credentials.ApiKey);
        Assert.Equal("fallback-model", credentials.Model);
    }

    [Fact]
    public async Task ResolveOpenRouterApiKeyAsync_FollowsExpectedPrecedence()
    {
        await using var testDb = await SqliteTestDb.CreateAsync();

        var activeDefaultOpenRouter = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Default OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "default-or-key",
            Model = "auto",
            IsDefault = true,
            IsActive = true
        };
        var userOpenRouter = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Custom OpenRouter",
            ProviderType = "OpenRouter",
            BaseUrl = "https://openrouter.ai/api/v1",
            ApiKey = "user-or-key",
            Model = "anthropic/claude-3.5-sonnet",
            IsDefault = false,
            IsActive = true
        };
        var ollamaPreferred = new SharedLlmProviderRecord
        {
            Id = Guid.NewGuid(),
            Name = "Ollama",
            ProviderType = "Ollama",
            BaseUrl = "http://ollama:11434/v1",
            ApiKey = "ollama-key",
            Model = "llama3.1",
            IsDefault = false,
            IsActive = true
        };

        var userWithOpenRouter = Guid.NewGuid();
        var userWithOllama = Guid.NewGuid();
        testDb.Db.LlmProviders.AddRange(activeDefaultOpenRouter, userOpenRouter, ollamaPreferred);
        testDb.Db.Users.AddRange(
            new SharedUserRecord { Id = userWithOpenRouter, IsActive = true, PreferredProviderId = userOpenRouter.Id },
            new SharedUserRecord { Id = userWithOllama, IsActive = true, PreferredProviderId = ollamaPreferred.Id });
        await testDb.Db.SaveChangesAsync();

        var studioOverrideResolver = CreateResolver(testDb, studioOpenRouterKey: "studio-override-key");
        Assert.Equal("studio-override-key", await studioOverrideResolver.ResolveOpenRouterApiKeyAsync(userWithOpenRouter));

        var dbResolver = CreateResolver(testDb, studioOpenRouterKey: string.Empty);
        Assert.Equal("user-or-key", await dbResolver.ResolveOpenRouterApiKeyAsync(userWithOpenRouter));
        Assert.Equal("default-or-key", await dbResolver.ResolveOpenRouterApiKeyAsync(userWithOllama));
        Assert.Equal("default-or-key", await dbResolver.ResolveOpenRouterApiKeyAsync(Guid.NewGuid()));
    }

    private static VideoLlmCredentialsResolver CreateResolver(
        SqliteTestDb testDb,
        string studioOpenRouterKey = "")
    {
        var llmOptions = Options.Create(new LlmOptions
        {
            BaseUrl = "http://fallback:11434/v1/",
            ApiKey = "fallback-key",
            Model = "fallback-model"
        });
        var studioOptions = Options.Create(new VideoStudioOptions
        {
            OpenRouterApiKey = studioOpenRouterKey
        });

        return new VideoLlmCredentialsResolver(
            testDb.Db,
            llmOptions,
            studioOptions,
            NullLogger<VideoLlmCredentialsResolver>.Instance);
    }
}
