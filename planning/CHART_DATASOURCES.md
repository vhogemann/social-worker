# Chart Datasources (V1)

## Overview

Allows agents and chat tools to render statistical charts declaratively using verified open data sources without manually looking up, scraping, or copying raw arrays into `render_chart`.

## Implemented Providers (V1)

| Datasource ID | Upstream Provider | Keyless? | Cache TTL | Highlights |
|---|---|---|---|---|
| `stock_price` | Yahoo Finance `query2` v8 + NASDAQ Historical fallback | Yes | 10 min | Single ticker close series (`line`) or multi-ticker normalized `%` comparison |
| `fx_rate` | Frankfurter API (European Central Bank) | Yes | 10 min | Single currency pair or multi-target normalized `%` comparison |
| `world_bank` | World Bank Data360 (`WB_WDI`) | Yes | 60 min | Global country comparisons (`USA`, `BRA`, `DEU`, etc.), indicator aliases + raw WDI codes, `timeseries` or `latest_bar` |
| `owid_chart` | Our World in Data Grapher (CSV + `.metadata.json`) | Yes | 60 min | Global energy, climate, health, and tech charts with curated slug aliases, metadata citation, `timeseries` or `latest_bar` |

## Architecture

1. Fetching, input regex validation, in-memory TTL caching (`IMemoryCache`), downsampling (~14 readable points), and attribution live in `api/SocialWorker.Api/Features/Charts/Datasources/`.
2. `image-engine` remains a pure, deterministic offline renderer; `ChartRenderRequest.Datasource` is `[JsonIgnore]` when serialized to `image-engine`.
3. Exposed via existing `render_chart` (Chat tool + MCP) via an optional `datasource` object parameter, plus `list_chart_datasources` MCP discovery tool.
