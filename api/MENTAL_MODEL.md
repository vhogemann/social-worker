# MENTAL_MODEL.md — api (SocialWorker.Api & Tests)

## Purpose

This document provides the technical architecture, directory ownership map, and verification guidelines for the backend Web API service (`SocialWorker.Api`) and its test suite (`SocialWorker.Api.Tests`).

## Tech Stack

- **Runtime & SDK**: .NET 10.0 (C# 13 / C# 14 preview features, Nullable Reference Types enabled, Global Usings).
- **Framework**: ASP.NET Core Minimal APIs.
- **ORM & Database**: Entity Framework Core 10 with `Npgsql.EntityFrameworkCore.PostgreSQL`, PostgreSQL 16.
- **Markdown AST**: `Markdig` CommonMark parser for segment splitting (`---`), link extraction, and facet detection.
- **AI & LLM**: `OpenAI` .NET SDK with configurable `BaseUrl` supporting OpenAI, OpenRouter, and Ollama.
- **Scheduling**: `Cronos` for cron-based recurrence pattern parsing.
- **Graphics & Formatting**: `SkiaSharp` (native Linux assets) and `ColorCode.Core` for code image generation.
- **Validation**: `FluentValidation` for request contract enforcement.
- **Testing**: xUnit with `Microsoft.AspNetCore.Mvc.Testing` and in-memory/isolated SQLite or PostgreSQL test harness.

## System Topology & Entrypoints

```
api/
├── Dockerfile                         # Production multi-stage build for SocialWorker.Api
├── Dockerfile.video-api               # Production multi-stage build for SocialWorker.VideoApi
├── SocialWorker.sln                   # Multi-project .NET 10 solution
├── SocialWorker.BackgroundTasks/      # Shared durable PostgreSQL SKIP LOCKED queue & worker host
├── SocialWorker.AgentCore/            # Shared OpenAI-compatible LLM adapter, IAgentTool, SSE writer & tool loop
├── SocialWorker.Mcp/                  # Shared MCP JSON-RPC 2.0 + SSE/HTTP host & AgentToolMcpAdapter
├── SocialWorker.VisualClients/        # Shared ImageEngineClient, OpenRouterImageClient & ChartDatasources
├── SocialWorker.Api/                  # Main social workflows, publishing, reply agents, central OAuth 2.1
│   ├── Program.cs                     # WebApplication builder, DI container configuration, middleware pipeline
│   ├── Data/
│   │   ├── AppDbContext.cs            # EF Core DbContext implementing IBackgroundTaskDbContext
│   │   ├── Entities/                  # Core domain entities (Draft, Source, Post, Account, Schedule, etc.)
│   │   └── Migrations/                # Version-controlled EF Core SQL migrations
│   ├── Features/                      # Vertical slice feature folders
│   └── Infrastructure/                # Cross-cutting concerns (Auth, Llm, Markdown, Platforms, Security, Services)
├── SocialWorker.VideoApi/             # Dedicated Video Editing Studio Minimal API (port 8105)
│   ├── Program.cs                     # JWT Bearer auth, DbUp ("VideoStudioSchemaVersions"), worker "worker-video", MCP `/api/videos/mcp`
│   ├── Data/                          # VideoStudioDbContext : IBackgroundTaskDbContext & 0001..0003 migrations (`VideoProjectVersions`, `VideoSourceClips`)
│   └── Features/                      # Resumable uploads, EDL builder/validator/deriver, VideoVersionService (multi-version & batch render), media pipeline, visual assets, per-version AI agent & version tools (`list_video_versions`, `create_video_version`, `update_video_version`, `delete_video_version`)
└── SocialWorker.*.Tests/              # Unit & integration test suites (1188 tests total)
```

### Entry & Startup Sequence

1. **`Program.cs`**:
   - Loads configuration: `appsettings.json`, environment variables, and optional mounted overrides (`/app/config/appsettings.json:ro`).
   - Configures Data Protection keys persisted to disk (`/root/.aspnet/DataProtection-Keys`).
   - Registers core services: Postgres DB Context (`Npgsql`), Background Task queue, Publishers, MCP Registry, and LLM adapters.
2. **`Infrastructure/Extensions/AppStartupExtensions.cs`**:
   - Maps Minimal API route groups: `/api/auth`, `/api/accounts`, `/api/drafts`, `/api/sources`, `/api/media`, `/api/publishing`, `/api/feeds`, `/api/workflows`, `/api/schedules`, `/api/outbox`, `/api/templates`, `/api/mcp`, and `/api/background-tasks`.
   - Automatic database migration and baseline data seeding during container bootstrap.

## Core Architectural Patterns

### 1. Vertical Feature Slices

Endpoints and domain logic are structured into vertical feature folders under `Features/`:
- **`Drafts/`**: Draft lifecycle management, thread stage transitions (`RoughDraft -> Sourcing -> Refining -> Formatting -> Ready -> Sent`), segment ordering, AST content updates, in-chat previews, and rich HTML preview rendering with real embeds (`DraftPreviewHtmlRenderer`).
- **`Publishing/`**: Multi-platform publishing engine implementing `IPublisher`:
  - `BlueskyPublisher`: Chained post threads, facets, single/multiple image blobs.
  - `LinkedInPublisher`: Personal profile and organization company page authoring.
  - `MetaThreadsPublisher`: Multi-post threads, carousel containers, media container status polling, and token refreshing.
  - `TwitterPublisher`: OAuth 2.0 PKCE, tweet thread replies, 280 weighted-char limits, and media upload.
  - `MastodonPublisher`: Federated dynamic OAuth 2.0 (`/api/v1/apps`) + access token fallback, public root / unlisted reply threads, 500-char / 23-char URL validation, media `202` polling, and `Idempotency-Key` support.
  - `GitHubBlogPublisher`: Long-form static blog publisher (Jekyll preset) via GitHub Git Data API atomic single-commit workflow, `GitHubBlogDocumentBuilder` (hybrid YAML frontmatter, leading `# H1` promotion/stripping, local `/api/media/{id}` asset rewriting, YouTube thumbnail links, configurable permalinks, and collision suffixing), and `GitHubBlogDraftValidator`.
  - `Resilience/PublishResumePlanner`: Checkpoints publishing progress per segment; allows resuming failed multi-post threads without duplicating already-posted segments.
- **`Sources/` & `Sources/Instagram/`**: Source ingestion for URLs, uploaded files, and social profiles.
  - `InstagramBusinessDiscoveryClient`: Queries Meta Graph API for public business/creator profiles, reels, and media.
  - `InstagramOAuthService`: Handles user access token retrieval and caller Instagram Business Account ID discovery.
  - `SourceTranscriptionService`: Submits media to the Python `transcriber` service and stores Whisper transcript results.
- **`Feeds/`**: RSS/Atom, YouTube channel/playlist, and multi-platform social feeds (Instagram, X, Telegram, Reddit, TikTok, Bluesky, YouTube playlists) resolved deterministically to RSSHub routes or fallback via `RssHubRouteResolver` and `RssHubFeedDiscoveryService`. Manages subscription, playlist-aware polling, draft deduplication, media extraction, and workflow trigger dispatch.
- **`Workflows/`**: Automated source-to-draft generation pipeline. Implements `IWorkflowSourceHandler` (e.g. `FeedWorkflowSourceHandler`, `DigestWorkflowSourceHandler`) to process feed items into formatted thread drafts using prompt templates.
- **`ReplyAgents/`**: Autonomous reply agent library (`ReplyAgent`, `WorkflowCommentThread`, `WorkflowCommentAudit`).
  - Many-to-one workflow assignment: Workflows point to `ReplyAgentId` (nullable FK).
  - `IReplyPlatformAdapter`: Multi-platform abstraction for fetching post reply trees and publishing comments (implements `BlueskyReplyAdapter`, `MetaThreadsReplyAdapter`, `TwitterReplyAdapter`, `MastodonReplyAdapter`, LinkedIn stub).
  - `CommentEnrichmentService`: Pre-fetches context for links (via `WebScraperService`) and images (via vision LLM).
  - `CommentRankingService`: Two-phase evaluation, scoring 1-10, intent classification, and terminal closure detection.
  - `ReplyGenerationService`: Persona-prompted reply synthesis.
  - `CommentThreadSummarizer`: Rolling thread summary cache preventing redundant comment retrieval.
  - Hard stop criteria: Branch depth limits, per-user limits, bot self-reply prevention, terminal sentiment closure detection.
  - Background tasks: `"workflow-reply-check-post"` and `"reply-thread-summary"` queued by `ReplyAgentPollingHostedService`.
  - Minimal API endpoints at `/api/reply-agents` (CRUD) and `/api/workflows/{workflowId}/reply-agent` (assignment & workflow audits).
- **`Scheduling/`**: Content calendar engine.
  - `ScheduleEvaluationHostedService`: Recurring background hosted service (running every 15 min) that invokes `ScheduleSlotEvaluatorService` to re-score decay and continuously fill upcoming slots.
  - `ScheduleSlotEvaluatorService`: Core engine matching queued drafts with available schedule slot windows calculated via `SlotWindowCalculator` and `Cronos`, handling level-2 time decay and cascading preemption.
  - `ScheduleQueueService`: Priority-decayed draft queue management with idempotent enqueueing and active item unique constraint.
  - Review Outbox: Human-in-the-loop triage before post dispatch.
- **`BackgroundTasks/`**: Robust asynchronous work orchestration.
  - `PostgresBackgroundTaskQueue`: Uses PostgreSQL 16 `FOR UPDATE SKIP LOCKED` for concurrency-safe, durable queueing across container restarts.
  - `BackgroundTaskHostedService`: Worker pool executing transcriptions, web scraping, feed syncs, AI summarization, reply checks, and thread compaction with lease heartbeat tracking and failure retries.
  - `BackgroundTaskRetentionService`: Prunes task logs, dead runs, and succeeded/expired schedule queue items older than 7 days.
- **`Charts/` & `Charts/Datasources/`**: Statistical chart generation (`ChartService`) delegating rendering to `image-engine`, plus open datasource orchestration (`ChartDatasourceOrchestrator`, `IMemoryCache` caching, and providers for `stock_price`, `fx_rate`, `world_bank` Data360, and `owid_chart`).
- **`Mcp/`**: Model Context Protocol integration.
  - Stateless JSON-RPC 2.0 at `POST /api/mcp` and streaming Server-Sent Events at `GET /api/mcp/sse`.
  - Exposes 82 tools across 9 domains covering drafts (including in-chat visual preview `preview_draft`), platform variants, media assets/templates (`create_template`, `update_template`, `delete_template`, `preview_template`, `render_template`, `generate_template`), AI image generation (`generate_image`), charts & datasources (`list_chart_datasources`, `render_chart`), sources (including full-text search `search_sources`), image inspection (`view_image`), video transcription, feeds, workflows, schedules, calendar events, accounts, reply agents, and monitored posts.

### 2. Static Entity Factories & Invariant Protection

Domain models enforce valid states through static factory methods (e.g., `Draft.Create`, `Source.CreateUrl`, `Source.CreateFile`, `LlmProvider.Create`, `FeedSubscription.Create`, `ReplyAgent.Create`). Direct invalid instantiation is disallowed.

### 3. Markdown AST & CommonMark Thread Segmentation

Threads are authored as CommonMark documents where posts are separated by horizontal rules (`---`). The `ThreadDocumentParser` in `Infrastructure/Markdown/` decomposes text into structured segments, extracts inline hyperlinks and media, and computes character budgeting per target platform.

## Database & Migrations

- Migrations are version-controlled SQL scripts residing in `Data/Migrations/`.
- `DbUp` automatically discovers and applies unapplied SQL migrations on application startup in `Program.cs` / `AppStartupExtensions.cs`.

## Verification & Testing

All commands must be executed within Docker containers via the `tooling` profile:

```bash
# Build entire .NET solution (API + shared platform libraries)
docker compose --profile tooling run --rm dotnet build ../SocialWorker.sln

# Run full solution test suite (1126 tests)
docker compose --profile tooling run --rm dotnet test ../SocialWorker.sln

# Run single test class or filter
docker compose --profile tooling run --rm dotnet test ../SocialWorker.Api.Tests/SocialWorker.Api.Tests.csproj --filter "FullyQualifiedName~ReplyAgents"
```
