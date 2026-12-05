# AI Video Editing Studio — Implementation Plan

## Goal Description

Add an end-to-end **AI Video Editing Studio** to `social-worker` that consumes raw, unedited talking-head recordings (from an Android phone or desktop), transcribes them with word-level precision, collaborates interactively with the user to remove silences, select the best take from repeated sections, trim to a target duration (e.g., 10 minutes), insert rich visuals (charts, Mermaid diagrams, AI images, templates), renders a polished final video in `16:9` (landscape) or `9:16` (vertical), and automatically feeds completed videos as a polymorphic source into `AutomationWorkflow`.

### Aligned Product & Architectural Choices
- **Decoupled Multi-Service Architecture**:
  - Extract 4 shared .NET 10 platform libraries under `api/SocialWorker.sln`: `SocialWorker.BackgroundTasks`, `SocialWorker.AgentCore`, `SocialWorker.Mcp`, and `SocialWorker.VisualClients`.
  - Run Video Editing Studio as an independent .NET 10 Minimal API service (`SocialWorker.VideoApi`, port `8105`) with its own `VideoStudioDbContext` and DbUp journal table (`"VideoStudioSchemaVersions"`), leaving `SocialWorker.Api` focused on social workflows, publishing, and reply agents.
  - Run FFmpeg/NVENC processing in a dedicated Python 3.11 + FastAPI sidecar (`video-engine/`, port `8104`) with automatic CPU (`libx264`) fallback.
  - Connect `SocialWorker.VideoApi` → `SocialWorker.Api` as a polymorphic workflow source (`WorkflowSourceKind.VideoStudio`, `VideoStudioWorkflowSourceHandler`, and `"workflow-video-ready"` queue event).
- **Mobile experience**: Mobile-first PWA inside `web/` (installable on Android home screen, native Android camera or gallery picker, Screen Wake Lock + 8 MB resumable chunked uploads, real-time proxy preview, and tap-to-answer agent Q&A).
- **Target formats**: Both `16:9` landscape (`1920x1080`) and `9:16` vertical (`1080x1920`).
- **Compute environment**: Local Docker Compose with NVIDIA GPU (`NVENC` + Whisper CUDA) and transparent CPU fallback.

---

## Architecture & System Topology

```mermaid
flowchart TB
    subgraph Shared["Shared Platform Libraries (api/SocialWorker.sln)"]
        BT["SocialWorker.BackgroundTasks<br/>(Postgres SKIP LOCKED queue & workers)"]
        AC["SocialWorker.AgentCore<br/>(LLM adapters, IAgentTool, SSE writer, tool loop, TextToolCallParser)"]
        MCP["SocialWorker.Mcp<br/>(JSON-RPC 2.0, SSE/HTTP endpoints, IMcp*Provider, AgentToolMcpAdapter)"]
        VC["SocialWorker.VisualClients<br/>(ImageEngineClient, OpenRouterImageClient, ChartDatasources)"]
    end

    subgraph Services["Independent .NET 10 Services"]
        API["SocialWorker.Api (:8101)<br/>Social, Drafts, Workflows, Publishing, Central OAuth 2.1"]
        VAPI["SocialWorker.VideoApi (:8105)<br/>Video Uploads, EDL, Editing Agent, Video MCP"]
    end

    PWA["Android / Web PWA (web/)"] -->|"Proxy /api/* & /api/videos/*"| NGINX["Nginx / Vite"]
    NGINX --> API
    NGINX --> VAPI

    API --> BT & AC & MCP & VC
    VAPI --> BT & AC & MCP & VC

    VAPI -->|"Probe / Proxy / Render"| VE["video-engine (:8104, FFmpeg/NVENC)"]
    VAPI -->|"Word-Level Whisper"| TR["transcriber (:8102)"]
    VAPI -->|"Charts & Diagrams"| IE["image-engine (:8103)"]

    VAPI ==>|"Enqueue 'workflow-video-ready'"| BT
    BT ==>|"Trigger matching workflows"| API
    API -->|"GET /api/videos/internal/projects/{id}/package"| VAPI
```

---

## Core Domain Contract: Declarative EDL (`VideoEdl`)

All edits live in a versioned, server-validated JSON timeline (`VideoEdl`) persisted in PostgreSQL (`VideoProjects.CurrentEdlJson` + `VideoEdlRevisions`). `segments` reference source video timestamps (`sourceStart`/`sourceEnd`), while `overlays` reference edited output timeline timestamps (`timelineStart`/`timelineEnd`) so both the browser `EdlPreviewPlayer` and FFmpeg filtergraph compiler compute the exact same virtual timeline:

```json
{
  "schemaVersion": 1,
  "aspectRatio": "16:9",
  "framingMode": "crop",
  "targetDurationSeconds": 600,
  "audio": {
    "normalizeLoudness": true,
    "targetLufs": -14.0,
    "crossfadeMs": 25
  },
  "jumpCutSmoothing": {
    "enabled": true,
    "alternatingZoomFactor": 1.04
  },
  "segments": [
    {
      "id": "seg_01",
      "sourceStart": 1.42,
      "sourceEnd": 48.95,
      "label": "Hook & Problem Statement",
      "reason": "Kept take 2 (tighter delivery)"
    }
  ],
  "overlays": [
    {
      "id": "ov_01",
      "mediaAssetId": "019f6089-eb3e-7caf-9be6-f434f6c55ef8",
      "kind": "chart",
      "title": "NVDA 1Y Performance",
      "timelineStart": 52.0,
      "timelineEnd": 60.5,
      "layout": "fullscreen",
      "transition": "fade",
      "transitionDurationMs": 300
    }
  ]
}
```

---

## Multi-Project Solution Layout

```text
social-worker/
├─ api/
│  ├─ SocialWorker.sln                       # Multi-project .NET 10 solution
│  ├─ SocialWorker.BackgroundTasks/          # Shared durable Postgres SKIP LOCKED queue + worker host
│  ├─ SocialWorker.BackgroundTasks.Tests/    # Queue & worker unit tests
│  ├─ SocialWorker.AgentCore/                # Shared LLM adapters, IAgentTool, SSE writer, tool loop
│  ├─ SocialWorker.AgentCore.Tests/          # Agent loop & parser tests
│  ├─ SocialWorker.Mcp/                      # Shared MCP JSON-RPC 2.0 + SSE/HTTP host + AgentToolMcpAdapter
│  ├─ SocialWorker.Mcp.Tests/                # MCP server & adapter tests
│  ├─ SocialWorker.VisualClients/            # Shared ImageEngineClient, OpenRouterImageClient, ChartDatasources
│  ├─ SocialWorker.VisualClients.Tests/      # Visual client & datasource tests
│  ├─ SocialWorker.Api/                      # Social workflows, publishing, reply agents, central OAuth 2.1
│  ├─ SocialWorker.Api.Tests/                # Core API unit & integration tests
│  ├─ SocialWorker.VideoApi/                 # Dedicated Video Editing Studio Minimal API (port 8105)
│  ├─ SocialWorker.VideoApi.Tests/           # Video Studio unit & integration tests
│  ├─ Dockerfile                             # SocialWorker.Api image
│  └─ Dockerfile.video-api                   # SocialWorker.VideoApi image
├─ video-engine/                             # Python 3.11 + FastAPI + FFmpeg/NVENC sidecar (port 8104)
├─ transcriber/                              # Whisper service (+ /transcribe-file with word_timestamps)
├─ image-engine/                             # Shared Chart.js, Mermaid, and template renderer
└─ web/                                      # Mobile-first Android PWA + Video Studio + Workflow UI
```

---

## Phased Rollout Milestones

### Milestone 0 — Shared Platform Libraries Extraction (Zero Behavior Change)
- Create `api/SocialWorker.sln`.
- Extract `SocialWorker.BackgroundTasks` (`IBackgroundTaskDbContext`, `AddPostgresBackgroundTasks<TDbContext>`) + unit tests.
- Extract `SocialWorker.AgentCore` (`ILlmProviderAdapter`, `OpenAiProviderAdapter`, `OpenAiModels`, `TextToolCallParser`, `IAgentTool`, `AgentToolBase`, `AgentToolExecutor`, `ChatStreamWriter`, `AgentToolLoopRunner`) + unit tests.
- Extract `SocialWorker.Mcp` (`McpJsonRpcModels`, `McpSessionManager`, `IMcpToolProvider`, `IMcpResourceProvider`, `IMcpPromptProvider`, `McpServer`, `McpEndpointRouteBuilderExtensions`, `AgentToolMcpAdapter`) + unit tests.
- Extract `SocialWorker.VisualClients` (`IImageEngineClient`, `ImageEngineClient`, `OpenRouterImageClient`, `ChartDatasources`, `VisualClientsServiceCollectionExtensions`) + unit tests.
- Update `SocialWorker.Api`, `SocialWorker.Api.Tests`, and `api/Dockerfile`; verify all 1,096 existing API tests and container boot.

### Milestone 1 — Media Engines & Infrastructure (`video-engine` + `transcriber` + Compose/Proxy)
- Build `video-engine/` (`Dockerfile`, `requirements.txt`, `MENTAL_MODEL.md`, `encoder.py`, `probe_service.py`, `analyze_service.py`, `filtergraph_builder.py`, `render_manager.py`):
  - `POST /probe` (Android displaymatrix rotation normalization).
  - `POST /analyze` (16 kHz mono WAV, `silencedetect`, waveform peaks, fast-seeking 720p H.264 proxy with `-g 15 -movflags +faststart`).
  - `POST /render` & `GET /render/{jobId}` (`-filter_complex_script`, binary-tree 25ms audio `acrossfade`, `16:9` / `9:16` `crop` or `blur_pad`, optional alternating `1.04x` jump-cut zoom, `loudnorm`, timed PNG overlays across `fullscreen`, `pip_top_right`, `pip_bottom_right`, `split_top`, `lower_third`, NVENC with automatic `libx264` fallback).
  - Pytest unit + synthetic FFmpeg integration tests.
- Upgrade `transcriber/main.py` with `POST /transcribe-file` (`VIDEOS_DIR=/videos`, `word_timestamps=True`, per-word timing JSON) + pytest tests.
- Wire `docker-compose.yml`, `docker-compose.gpu.yml` (`NVIDIA_DRIVER_CAPABILITIES: compute,utility,video`), `docker-compose.dev.yml`, `web/nginx.conf`, and `web/vite.config.ts` (`/api/videos/` proxy).

### Milestone 2 — `SocialWorker.VideoApi` Core (Upload, Ingest, EDL & Render)
- Create `SocialWorker.VideoApi`, `Dockerfile.video-api`, `VideoStudioDbContext : IBackgroundTaskDbContext`, and DbUp migration `0001_init_video_studio.sql` (`"VideoStudioSchemaVersions"`, `"VideoProjects"`, `"VideoUploadSessions"`, `"VideoEdlRevisions"`, `"VideoVisualAssets"`).
- Implement shared JWT validation (`Auth__JwtSecret`), `SignedMediaUrlService` (HMAC-SHA256 Range streaming), and internal service key auth (`/api/videos/internal/*`).
- Implement `VideoUploadService` (resumable 8 MB chunks, streaming assembly, 48h stale session cleanup), `VideoBaselineEdlBuilder` (padded `[60ms, 90ms]` silence trimming + lexical similarity retake-cluster hints), `VideoEdlValidator`, `VideoIngestTaskHandler`, `VideoRenderTaskHandler` (enqueues `"workflow-video-ready"` on render completion), and `VideoPackageBuilder`.
- Add `SocialWorker.VideoApi.Tests` xUnit suite.

### Milestone 3 — Interactive Video Editing Agent, Video MCP & Workflow Source Hook
- In `SocialWorker.VideoApi`:
  - `VideoVisualAssetService` (uses `SocialWorker.VisualClients` for charts, open datasources, diagrams, AI images saved to `/app/videos/projects/{projectId}/assets/`).
  - `VideoAgentService` (uses `SocialWorker.AgentCore`) + 7 tools (`get_video_state`, `update_video_edl`, `ask_user_questions`, `generate_video_chart`, `generate_video_diagram`, `generate_video_image`, `propose_render`) + SSE `/api/videos/{id}/chat` & `/api/videos/{id}/questions/answer`.
  - Expose `/api/videos/mcp` via `SocialWorker.Mcp` (`AgentToolMcpAdapter`).
- In `SocialWorker.Api`:
  - Add `WorkflowSourceKind.VideoStudio`, `IVideoStudioClient`, `VideoStudioWorkflowSourceHandler : IWorkflowSourceHandler`, `WorkflowVideoReadyTaskHandler`, and `WorkflowPortabilityService` support + xUnit tests.

### Milestone 4 — Mobile-First Android PWA, Workflow Source UI, Docs & Full Stack Verification
- Add PWA support (`web/public/manifest.webmanifest`, icons, `web/public/sw.js` bypassing `/api/*`, `web/index.html`).
- Add `/videos`, `/videos/new`, `/videos/:id` routes and `Videos` nav item.
- Implement `ResumableVideoUploader` (8 MB slices, `localStorage` resume state, `navigator.wakeLock`, chunk retry) + `VideoProjectsPage`, `VideoCapturePage`, real-time `EdlPreviewPlayer` + `edlTimelineMath.ts`, `AgentQuestionCards`, `TranscriptCutEditor`, `VideoStudioPage`, and `"Video Studio"` workflow source selector.
- Update `MENTAL_MODEL.md` files, add Vitest & Playwright (`e2e/tests/videos.spec.ts`) tests, and verify full Docker Compose GPU stack boot.

---

## Verification Commands (Docker-Only)

- `docker compose --profile tooling run --rm dotnet build ../SocialWorker.sln`
- `docker compose --profile tooling run --rm dotnet test ../SocialWorker.sln`
- `docker compose --profile tooling run --rm video-engine-test`
- `docker compose exec transcriber pytest tests/`
- `docker compose --profile tooling run --rm web-test`
- `docker compose --profile tooling run --rm web-test "npm run build && npm run typecheck"`
- `./scripts/run-e2e.sh tests/videos.spec.ts`
- `./scripts/redeploy.sh --gpu`
