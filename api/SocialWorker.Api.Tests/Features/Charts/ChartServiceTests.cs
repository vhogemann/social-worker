using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SocialWorker.Api.Data.Entities;
using SocialWorker.VisualClients.Charts.Datasources.Models;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using SocialWorker.Api.Features.Charts.Models;
using SocialWorker.Api.Features.Charts.Services;
using SocialWorker.Api.Features.Media;
using SocialWorker.Api.Tests.Features.ImageEngine;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts;

public sealed class ChartServiceTests : SqliteTestBase
{
    [Fact]
    public async Task RenderAndAttachChartAsync_ValidRequest_RendersAndStoresMediaAsset()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var user = new AppUser { Id = Guid.NewGuid(), Username = "user", Email = "user@test.com", PasswordHash = "hash" };
        db.Users.Add(user);
        var draft = new Draft { Id = Guid.NewGuid(), Title = "Draft", Content = "Content", UserId = user.Id };
        db.Drafts.Add(draft);
        await db.SaveChangesAsync();

        var imageEngine = new FakeImageEngineClient();
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance);

        var request = new ChartRenderRequest(
            "bar",
            new List<string> { "Q1", "Q2", "Q3" },
            new List<ChartDataset> { new("Revenue", new List<double> { 10.5, 20.2, 35.0 }) },
            Title: "Quarterly Revenue",
            Subtitle: "Values in Millions USD",
            Theme: "dark",
            AspectRatio: "16:9",
            CardStyle: true);

        var result = await chartService.RenderAndAttachChartAsync(user.Id, draft.Id, request, CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(result.MediaAssetId);
        Assert.Contains($"media://{result.MediaAssetId}", result.MarkdownTag);
        Assert.Contains("Quarterly Revenue", result.MarkdownTag);

        var savedAsset = await db.MediaAssets.FindAsync(result.MediaAssetId.Value);
        Assert.NotNull(savedAsset);
        Assert.Equal("image/png", savedAsset.MimeType);
        Assert.Equal(draft.Id, savedAsset.DraftId);
        Assert.Contains("Chart: Quarterly Revenue - Values in Millions USD", savedAsset.AltText);
    }

    [Fact]
    public async Task RenderAndAttachChartAsync_MissingLabels_ReturnsFailure()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var imageEngine = new FakeImageEngineClient();
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance);

        var request = new ChartRenderRequest(
            "bar",
            new List<string>(),
            new List<ChartDataset> { new("Revenue", new List<double> { 10.0 }) });

        var result = await chartService.RenderAndAttachChartAsync(Guid.NewGuid(), Guid.NewGuid(), request, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("labels cannot be empty", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderAndAttachChartAsync_MissingDatasets_ReturnsFailure()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var imageEngine = new FakeImageEngineClient();
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance);

        var request = new ChartRenderRequest(
            "bar",
            new List<string> { "Jan", "Feb" },
            new List<ChartDataset>());

        var result = await chartService.RenderAndAttachChartAsync(Guid.NewGuid(), Guid.NewGuid(), request, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("datasets cannot be empty", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderAndAttachChartAsync_EngineThrows_ReturnsSafeErrorResult()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var imageEngine = new FakeImageEngineClient
        {
            RenderChartHandler = _ => throw new InvalidOperationException("Image engine service unavailable")
        };
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance);

        var request = new ChartRenderRequest(
            "line",
            new List<string> { "Jan", "Feb" },
            new List<ChartDataset> { new("Users", new List<double> { 100, 200 }) });

        var result = await chartService.RenderAndAttachChartAsync(Guid.NewGuid(), Guid.NewGuid(), request, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("Image engine service unavailable", result.Message);
    }

    private sealed class StubOrchestrator : IChartDatasourceOrchestrator
    {
        private readonly DatasourceResolutionResult _result;

        public StubOrchestrator(DatasourceResolutionResult result)
        {
            _result = result;
        }

        public IReadOnlyList<DatasourceDescriptor> ListDatasources() => Array.Empty<DatasourceDescriptor>();

        public Task<DatasourceResolutionResult> ResolveAsync(ChartDatasourceSpec spec, CancellationToken ct = default) =>
            Task.FromResult(_result);
    }

    [Fact]
    public async Task RenderAndAttachChartAsync_WithDatasource_ResolvesAndForwardsCleanRequestToImageEngine()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var user = new AppUser { Id = Guid.NewGuid(), Username = "user", Email = "u@test.com", PasswordHash = "h" };
        db.Users.Add(user);
        var draft = new Draft { Id = Guid.NewGuid(), Title = "Draft", Content = "Content", UserId = user.Id };
        db.Drafts.Add(draft);
        await db.SaveChangesAsync();

        ChartRenderRequest? forwardedRequest = null;
        var imageEngine = new FakeImageEngineClient
        {
            RenderChartHandler = req =>
            {
                forwardedRequest = req;
                return Task.FromResult(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            }
        };
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var orchestrator = new StubOrchestrator(DatasourceResolutionResult.Ok(new ResolvedChartData(
            "line",
            "NVDA Stock Price (6MO)",
            "USD • Source: Yahoo Finance",
            new[] { "Jan 02", "Jun 15" },
            new[] { new ChartDataset("NVDA", new[] { 120.0, 148.0 }) },
            "Yahoo Finance")));

        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance, orchestrator);

        var result = await chartService.RenderAndAttachChartAsync(
            user.Id,
            draft.Id,
            new ChartRenderRequest(
                Type: "area",
                Datasource: new ChartDatasourceSpec(Datasource: "stock_price", Ticker: "NVDA", Range: "6mo")),
            CancellationToken.None);

        Assert.True(result.Success);
        Assert.NotNull(forwardedRequest);
        Assert.Equal("area", forwardedRequest!.Type);
        Assert.Equal("NVDA Stock Price (6MO)", forwardedRequest.Title);
        Assert.Equal("USD • Source: Yahoo Finance", forwardedRequest.Subtitle);
        Assert.Null(forwardedRequest.Datasource);

        var serialized = JsonSerializer.Serialize(forwardedRequest);
        Assert.DoesNotContain("datasource", serialized, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderAndAttachChartAsync_DatasourceFailure_ReturnsErrorWithoutCallingImageEngine()
    {
        using var db = CreateDbContext();
        db.Database.EnsureCreated();

        var imageEngineCalled = false;
        var imageEngine = new FakeImageEngineClient
        {
            RenderChartHandler = _ =>
            {
                imageEngineCalled = true;
                return Task.FromResult(Array.Empty<byte>());
            }
        };
        var storage = new FileStorageProvider();
        var mediaService = new MediaService(db, imageEngine, storage);
        var orchestrator = new StubOrchestrator(DatasourceResolutionResult.Fail("Unknown ticker XYZ"));
        var chartService = new ChartService(imageEngine, mediaService, NullLogger<ChartService>.Instance, orchestrator);

        var result = await chartService.RenderAndAttachChartAsync(
            Guid.NewGuid(),
            Guid.NewGuid(),
            new ChartRenderRequest(Datasource: new ChartDatasourceSpec(Datasource: "stock_price", Ticker: "XYZ")),
            CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal("Unknown ticker XYZ", result.Message);
        Assert.False(imageEngineCalled);
    }
}
