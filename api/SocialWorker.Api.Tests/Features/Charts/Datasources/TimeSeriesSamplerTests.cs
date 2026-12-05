using System;
using System.Collections.Generic;
using SocialWorker.VisualClients.Charts.Datasources.Services;
using Xunit;

namespace SocialWorker.Api.Tests.Features.Charts.Datasources;

public sealed class TimeSeriesSamplerTests
{
    [Fact]
    public void Downsample_ReturnsOriginalWhenUnderLimit_AndPreservesEndsWhenOverLimit()
    {
        var small = new[] { 10, 20, 30 };
        Assert.Same(small, TimeSeriesSampler.Downsample(small, 5));

        var large = new List<int>();
        for (var i = 0; i < 100; i++)
        {
            large.Add(i);
        }

        var sampled = TimeSeriesSampler.Downsample(large, 14);

        Assert.Equal(14, sampled.Count);
        Assert.Equal(0, sampled[0]);
        Assert.Equal(99, sampled[^1]);
        for (var i = 1; i < sampled.Count; i++)
        {
            Assert.True(sampled[i] > sampled[i - 1]);
        }
    }

    [Fact]
    public void NormalizeToPercentChange_ComputesRelativePercentFromFirstNonZeroBaseline()
    {
        var values = new[] { 100.0, 125.0, 90.0, 150.0 };
        var pct = TimeSeriesSampler.NormalizeToPercentChange(values);

        Assert.Equal(new[] { 0.0, 25.0, -10.0, 50.0 }, pct);

        var leadingZero = new[] { 0.0, 50.0, 75.0 };
        var pctLeadingZero = TimeSeriesSampler.NormalizeToPercentChange(leadingZero);
        Assert.Equal(new[] { 0.0, 0.0, 50.0 }, pctLeadingZero);

        var allZeros = new[] { 0.0, 0.0 };
        Assert.Equal(new[] { 0.0, 0.0 }, TimeSeriesSampler.NormalizeToPercentChange(allZeros));
    }

    [Fact]
    public void FormatDateLabel_AdaptsToTotalSpanDays()
    {
        var date = new DateOnly(2026, 6, 15);
        Assert.Equal("Jun 15", TimeSeriesSampler.FormatDateLabel(date, 90));
        Assert.Equal("Jun 2026", TimeSeriesSampler.FormatDateLabel(date, 400));
        Assert.Equal("2026", TimeSeriesSampler.FormatDateLabel(date, 1800));
    }

    [Fact]
    public void ParseCsvLine_HandlesQuotedCommasAndEscapedQuotes()
    {
        var line = "\"United States, The\",USA,2024,\"12,345.67\",\"Quoted \"\"val\"\"\"";
        var cols = TimeSeriesSampler.ParseCsvLine(line);

        Assert.Equal(5, cols.Count);
        Assert.Equal("United States, The", cols[0]);
        Assert.Equal("USA", cols[1]);
        Assert.Equal("2024", cols[2]);
        Assert.Equal("12,345.67", cols[3]);
        Assert.Equal("Quoted \"val\"", cols[4]);
    }

    [Fact]
    public void ResolveRangeStart_SupportsAllStandardRanges()
    {
        var today = new DateOnly(2026, 6, 15);

        Assert.Equal(new DateOnly(2026, 5, 15), TimeSeriesSampler.ResolveRangeStart("1mo", today));
        Assert.Equal(new DateOnly(2026, 3, 15), TimeSeriesSampler.ResolveRangeStart("3mo", today));
        Assert.Equal(new DateOnly(2025, 12, 15), TimeSeriesSampler.ResolveRangeStart("6mo", today));
        Assert.Equal(new DateOnly(2025, 12, 15), TimeSeriesSampler.ResolveRangeStart(null, today));
        Assert.Equal(new DateOnly(2025, 6, 15), TimeSeriesSampler.ResolveRangeStart("1y", today));
        Assert.Equal(new DateOnly(2024, 6, 15), TimeSeriesSampler.ResolveRangeStart("2y", today));
        Assert.Equal(new DateOnly(2021, 6, 15), TimeSeriesSampler.ResolveRangeStart("5y", today));
        Assert.Equal(new DateOnly(2026, 1, 1), TimeSeriesSampler.ResolveRangeStart("ytd", today));
    }
}
