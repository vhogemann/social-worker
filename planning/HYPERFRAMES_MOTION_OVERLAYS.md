# HyperFrames Animated Motion Overlays Integration Plan

## Goal

Add animated, alpha-channel motion graphics overlays (animated lower-thirds, stat counters, growing bar charts, kinetic callout cards, line-by-line code reveals, and chapter bumpers) to SocialWorker Video Studio by integrating **HeyGen HyperFrames** (`heygen-com/hyperframes`, Apache-2.0) as a dedicated **`motion-engine`** sidecar feeding transparent WebM (`VP9 + alpha`) clips into the existing FFmpeg/NVENC `video-engine` EDL pipeline.

## Architectural Rationale

- **Keep `video-engine` as the core timeline/rough-cut renderer.** Talking-head footage with dozens of silence/retake cuts, zero-drift `afade` + `concat`, `loudnorm`, ASS captions, and NVENC encoding runs orders of magnitude faster and more reliably in FFmpeg than in headless Chromium frame-stepping.
- **Keep `image-engine` lean and fast.** `image-engine` (`node:22-alpine`) handles fast synchronous Skia/Sharp requests for both social publishing and Video Studio. Folding Chromium + FFmpeg into it would force a glibc switch, bloat its footprint, and let 5–10s motion renders starve quick image/chart calls.
- **Add a dedicated `motion-engine/` sidecar (port `8106`).** Isolates `node:22-bookworm-slim` + Chromium + FFmpeg + HyperFrames + bundled GSAP and Inter/JetBrains Mono fonts, mounts the shared `./videos:/videos` volume, enforces `MAX_CONCURRENT_RENDERS=1`, and degrades gracefully when disabled.
- **Use transparent WebM (`VP9 + alpha`) + poster PNG.** FFmpeg in `video-engine` ships with `libvpx-vp9`, which decodes `yuva420p` alpha when explicitly requested (`-c:v libvpx-vp9 -i overlay.webm`). Unlike ProRes MOV, WebM VP9+alpha also plays natively with transparency inside browser `<video>` elements in `EdlPreviewPlayer` and is far smaller on disk.

## Target Architecture

```mermaid
flowchart LR
    UI["Video Studio UI (web/)<br/>AddMotionGraphicDialog + EdlPreviewPlayer"] --> VAPI["SocialWorker.VideoApi (:8105)"]
    AGENT["AI Video Producer / MCP<br/>list_motion_presets + generate_motion_graphic"] --> VAPI
    VAPI --> ME["motion-engine (:8106)<br/>Fastify + HyperFrames + Chromium + GSAP"]
    ME -->|"writes .webm + poster .png"| VOL["Shared Volume (/videos)"]
    VAPI -->|"RenderRequest (EDL)"| VE["video-engine (:8104)<br/>FFmpeg libvpx-vp9 + setpts + NVENC"]
    VOL --> VE
    VAPI -->|"VideoPackageDto (poster PNG)"| API["SocialWorker.Api (:8101)"]
```

## Data Model & Contracts

### Database (`SocialWorker.VideoApi`, migration `0005_add_visual_asset_media_fields.sql`)
- Add `VideoVisualAssetKind.MotionGraphic = 7`.
- Add columns to `"VideoVisualAssets"`:
  - `"MimeType"` (`character varying(100) NOT NULL DEFAULT 'image/png'`)
  - `"DurationSeconds"` (`double precision NULL`)
  - `"PosterFilePath"` (`character varying(500) NULL`)

### Media Serving & Workflow Compatibility
- `GET /api/videos/{id}/assets/{assetId}` serves `asset.FilePath` with `Content-Type` derived from `asset.MimeType` / extension (`.webm` → `video/webm`, Range-enabled).
- `GET /api/videos/{id}/assets/{assetId}/poster` serves `asset.PosterFilePath` as `image/png` (HMAC-signed `asset-poster` kind).
- `InspectAssetAsync` (`view_video_asset` tool) inspects `asset.PosterFilePath` for non-image assets.
- `VideoStudioWorkflowSourceHandler.TryAttachVisualAssetAsync` uploads `PosterFilePath` (or skips raw `.webm`) when attaching visuals to social drafts.

### Declarative EDL & FFmpeg Compositing (`video-engine`)
- Extend `OverlayLayout` with `"fullscreen_transparent"` (`pad=...:color=0x00000000` at `0:0`, no opaque `#09090b` backdrop).
- In `render_manager.py`: omit `-loop 1` for video overlays (`.webm`, `.mov`, `.mp4`), and pass `-c:v libvpx-vp9` before `-i` for `.webm` overlays so FFmpeg preserves the VP9 alpha plane.
- In `filtergraph_builder.py`: for video overlays, shift PTS so frame 0 plays at `ov.timelineStart`:
  `setpts=PTS-STARTPTS+{ov.timelineStart:.3f}/TB,fps=30,format=rgba,{scale_filter}`
  with `enable='between(t,{start},{end})':shortest=0:eof_action=pass`.

### Curated Motion Presets (`motion-engine/src/presets/`)
All presets render with `html, body { background: transparent; }`, bundled local `gsap.min.js`, bundled `Inter` / `JetBrains Mono` fonts, HTML-escaped user inputs, and automatic `16:9` (`1920x1080`) / `9:16` (`1080x1920`) layout adaptation:

1. `lower_third` — Animated speaker/topic banner with accent bar, title, and subtitle.
2. `stat_callout` — Animated KPI metric card with smooth number count-up, label, and optional delta pill.
3. `bar_chart` — Animated horizontal comparison bar chart (2–6 labeled items with staggered bar growth).
4. `callout_card` — Kinetic takeaway/quote card with badge, headline, and staggered bullet reveal.
5. `code_reveal` — Animated code block with title, language badge, and staggered line reveal.
6. `chapter_bumper` — Crisp section-title sting with accent rule, chapter tag, title, and subtitle.

## Security & Resource Guardrails

- Non-root execution inside `motion-engine` (`node` user).
- Shared `/videos` writes strictly confined via safe path resolution (traversal rejected).
- `shm_size: "1gb"` and `MAX_CONCURRENT_RENDERS=1` semaphore to bound Chromium RAM usage.
- Hard per-render timeout and duration cap (1.0s–15.0s, 24–30fps).
- All user/agent text strictly HTML-escaped in preset templates.
- Phase 3 custom HTML/GSAP compositions must additionally block all external/LAN network requests via Playwright route interception.

## Phased Rollout

- **Phase 1 — Animated Overlay Plumbing (in progress)**
  - `video-engine` support for transparent VP9 WebM overlays + `fullscreen_transparent` layout + PTS shifting + synthetic FFmpeg integration tests.
  - `SocialWorker.VideoApi` migration `0005`, `MotionGraphic` enum, MIME-aware asset streaming, poster signed URLs, workflow handler poster guard, EDL validator & layout guide updates.
- **Phase 2 — `motion-engine` Sidecar + Curated Presets + UI/Tools (in progress)**
  - Build `motion-engine/` Fastify service with HyperFrames + 6 curated presets + Vitest tests.
  - Wire `docker-compose.yml` (`motion-engine` on `8106`, `motion-engine-test` tooling profile, `MotionEngine__BaseUrl` on `video-api`).
  - Add `SocialWorker.VisualClients/MotionEngine/`, `VideoVisualAssetService.GenerateMotionGraphicAsync`, `GET /api/videos/motion-presets`, `POST /api/videos/projects/{id}/assets/motion-graphic`, and `list_motion_presets` / `generate_motion_graphic` agent/MCP tools.
  - Update `web/` (`EdlPreviewPlayer` synced `<video>` overlay preview, `AddMotionGraphicDialog`, Visuals tab poster cards, `EdlTimeline` `fullscreen_transparent` layout).
- **Phase 3 — Sandboxed Custom HTML/GSAP Escape Hatch (planned)**
  - Add `POST /render/custom` on `motion-engine` with HyperFrames `--strict` validation, Playwright network isolation blocking external/internal HTTP calls, strict resource caps, and optional brand theme injection.

## Verification Commands (Docker-Only)

- `docker compose --profile tooling run --rm --build video-engine-test`
- `docker compose --profile tooling run --rm motion-engine-test`
- `docker compose --profile tooling run --rm dotnet test ../SocialWorker.sln`
- `docker compose --profile tooling run --rm web-test`
- `docker compose --profile tooling run --rm web-test "npm run build && npm run typecheck"`
- `docker compose up -d --build motion-engine video-engine video-api api web`
