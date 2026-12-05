using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SocialWorker.VisualClients.Charts.Datasources.Services;

public static class TimeSeriesSampler
{
    public static IReadOnlyList<T> Downsample<T>(IReadOnlyList<T> items, int maxPoints)
    {
        if (maxPoints <= 0)
        {
            return Array.Empty<T>();
        }

        if (items.Count <= maxPoints)
        {
            return items;
        }

        if (maxPoints == 1)
        {
            return new[] { items[^1] };
        }

        var result = new List<T>(maxPoints);
        var lastIndex = items.Count - 1;
        var previousSelected = -1;

        for (var i = 0; i < maxPoints; i++)
        {
            var rawIdx = i == maxPoints - 1
                ? lastIndex
                : (int)Math.Round(i * (double)lastIndex / (maxPoints - 1), MidpointRounding.AwayFromZero);

            if (rawIdx <= previousSelected)
            {
                rawIdx = previousSelected + 1;
            }

            if (rawIdx > lastIndex)
            {
                rawIdx = lastIndex;
            }

            result.Add(items[rawIdx]);
            previousSelected = rawIdx;
        }

        return result;
    }

    public static IReadOnlyList<double> NormalizeToPercentChange(IReadOnlyList<double> values)
    {
        if (values.Count == 0)
        {
            return Array.Empty<double>();
        }

        var baselineIdx = -1;
        var baseline = 0.0;
        for (var i = 0; i < values.Count; i++)
        {
            var v = values[i];
            if (double.IsFinite(v) && Math.Abs(v) > 1e-12)
            {
                baselineIdx = i;
                baseline = v;
                break;
            }
        }

        var result = new double[values.Count];
        if (baselineIdx < 0)
        {
            return result;
        }

        var denom = Math.Abs(baseline);
        for (var i = 0; i < values.Count; i++)
        {
            if (i < baselineIdx || !double.IsFinite(values[i]))
            {
                result[i] = 0.0;
            }
            else
            {
                result[i] = Math.Round(((values[i] - baseline) / denom) * 100.0, 2);
            }
        }

        return result;
    }

    public static string FormatDateLabel(DateOnly date, int totalSpanDays)
    {
        if (totalSpanDays <= 200)
        {
            return date.ToString("MMM dd", CultureInfo.InvariantCulture);
        }

        if (totalSpanDays <= 1200)
        {
            return date.ToString("MMM yyyy", CultureInfo.InvariantCulture);
        }

        return date.ToString("yyyy", CultureInfo.InvariantCulture);
    }

    public static IReadOnlyList<string> ParseCsvLine(string line)
    {
        if (line is null)
        {
            return Array.Empty<string>();
        }

        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(ch);
                }
            }
            else
            {
                if (ch == ',')
                {
                    fields.Add(current.ToString());
                    current.Clear();
                }
                else if (ch == '"' && current.Length == 0)
                {
                    inQuotes = true;
                }
                else
                {
                    current.Append(ch);
                }
            }
        }

        fields.Add(current.ToString());
        return fields;
    }

    public static DateOnly ResolveRangeStart(string? range, DateOnly today)
    {
        var normalized = (range ?? "6mo").Trim().ToLowerInvariant();
        return normalized switch
        {
            "1mo" => today.AddMonths(-1),
            "3mo" => today.AddMonths(-3),
            "6mo" => today.AddMonths(-6),
            "1y" => today.AddYears(-1),
            "2y" => today.AddYears(-2),
            "5y" => today.AddYears(-5),
            "ytd" => new DateOnly(today.Year, 1, 1),
            _ => today.AddMonths(-6),
        };
    }
}
