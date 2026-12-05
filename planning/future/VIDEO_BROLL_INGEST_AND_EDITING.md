# B-Roll Footage Ingest & AI Editing

## Goal

Allow creators to upload supplementary B-roll video clips (screen recordings, over-the-shoulder hardware demos, walk-throughs, OS boots, UI interactions) into a Video Studio project alongside their main talking-head A-roll so the AI Video Producer can semantically inspect the footage, select exact sub-ranges and playback speeds, and edit B-roll clips into the EDL overlay timeline.

## Creator Workflow

```
Upload A-Roll (+ Auto Transcript/Cuts)
   -> Upload 1+ B-Roll clips in Studio ("Add B-Roll")
   -> video-engine extracts keyframes + builds contact sheets + 720p proxy
   -> Vision LLM indexes timestamped scene descriptions into SceneIndexJson
   -> AI Producer aligns B-roll ranges to A-roll narration and places VideoClip overlays in EDL
   -> Live dual-video preview & fine-tuning in EdlTimeline
   -> Final FFmpeg render in video-engine
```

## Architecture

### Phase 1: Visual Scene Indexing (`SocialWorker.VideoApi` & `video-engine`)

1. **Domain Model (`SocialWorker.VideoApi`)**
   - Add `VideoVisualAssetKind.VideoClip = 6`.
   - Extend `VideoVisualAsset` with nullable metadata fields (or structured JSON on the entity + migration): `DurationSeconds`, `ProxyPath`, `ContactSheetPath`, and `SceneIndexJson`.
   - Upload endpoint using existing `ResumableVideoUploader` (`POST /api/videos/projects/{id}/broll/uploads/...`) queuing a `VideoBrollIngestTask`.

2. **Keyframe & Contact Sheet Extraction (`video-engine`)**
   - New endpoint `POST /analyze-broll` running FFmpeg:
     - Generate lightweight 720p H.264 proxy for smooth browser playback.
     - Extract scene-change frames (`select='gt(scene,0.25)'`) merged with a uniform fallback (e.g., 1 frame every 1.5–2s) capped cleanly for long clips.
     - Burn exact timestamps (`00:02.5`, etc.) onto each frame and tile them into ~480px-wide contact sheet grid PNG(s).

3. **One-Shot Vision Indexing (`SocialWorker.VideoApi`)**
   - Send contact sheet image(s) + clip duration once to a vision-capable model (`LlmProvider` / configured producer model) using `OpenAiMessage` multimodal `image_url`.
   - Persist structured scenes in `SceneIndexJson`:
     ```json
     [
       { "start": 0.0, "end": 4.2, "description": "MacBook Air booting Linux kernel logs", "tags": ["boot", "terminal"], "quality": "sharp" },
       { "start": 11.0, "end": 16.5, "description": "Opening terminal and Firefox side-by-side on desktop", "tags": ["desktop", "apps"], "quality": "sharp" }
     ]
     ```

### Phase 2: EDL & FFmpeg Rendering (`SocialWorker.VideoApi` & `video-engine`)

1. **EDL Overlay Extension (`VideoEdlOverlay`)**
   - Add optional fields (backward compatible for existing image overlays):
     - `mediaType`: `"image" | "video"` (default `"image"`).
     - `sourceStart`: `number?` (seconds inside B-roll clip).
     - `sourceEnd`: `number?` (seconds inside B-roll clip).
     - `playbackRate`: `number?` (e.g., `1.0` default, up to `4.0` for timelapse/fast-forward of slow boots).
     - `muteAudio`: `boolean` (default `true` so talking-head A-roll voiceover stays uninterrupted).

2. **FFmpeg Filtergraph (`video-engine`)**
   - In `render_manager.py`: pass normal `-i <clip_path>` (without `-loop 1`) when `mediaType == "video"`.
   - In `filtergraph_builder.py`:
     - Trim `[input:v]` with `trim=start={sourceStart}:end={sourceEnd},setpts=PTS-STARTPTS`.
     - Apply `setpts=PTS/{playbackRate}` when `playbackRate != 1.0`.
     - Normalize frame rate (`fps=30`), apply existing `_overlay_layout_spec` (`fullscreen`, `split_top`, `pip_top_right`, `pip_bottom_right`, `lower_third`), shift `setpts=PTS+{timelineStart}/TB`, and composite with `overlay=...:enable='between(t,{timelineStart},{timelineEnd})':eof_action=pass`.

### Phase 3: Live Browser Preview & Timeline UI (`web`)

1. **Dual-Video Sync (`EdlPreviewPlayer.tsx`)**
   - When an active overlay has `mediaType === "video"`, render a muted `<video>` element playing the B-roll proxy inside the exact `getOverlayRenderSpec` container.
   - Synchronize secondary `<video>` play/pause/rate (`playbackRate`) and seek when time drift exceeds ~0.15s; preload B-roll proxies referenced in the active EDL.

2. **Timeline & B-Roll Upload UI (`VideoStudioPage.tsx`, `EdlTimeline.tsx`)**
   - Add an `"Add B-Roll Clip"` action using `ResumableVideoUploader` inside the Visuals tab / header.
   - Surface B-roll overlays identically on `EdlTimeline` (`V2` lanes) with extra inspector fields for `Source In/Out` and `Speed (playbackRate)`.

### Phase 4: AI Producer Tools (`SocialWorker.VideoApi`)

1. **System Prompt Context (`VideoAgentService.cs`)**
   - Include each `VideoClip` asset's ID, duration, dimensions, and indexed `SceneIndexJson` timeline summary in the `Existing Visual Assets` prompt block.

2. **On-Demand Frame Inspection Tool**
   - Add `view_broll_frames(assetId, startSeconds, endSeconds)` (`RequiresVision => true`) extracting 2–4 high-resolution frames across `[startSeconds, endSeconds]` so the agent can verify small UI/screen details before locking an overlay.

## Key Constraints & Mitigations

- **Vision Legibility on Screen Footage**: Small laptop screens or terminal text require ~480px contact-sheet tiles plus on-demand `view_broll_frames` zoom checks.
- **Duration Pacing Mismatch**: Supporting `playbackRate` (`1.0x`–`4.0x`) avoids awkward dead air or truncated clips when narration is shorter than raw screen footage.
- **Audio Mixing Scope**: Keep B-roll muted (`muteAudio = true`) in v1; multi-track audio ducking/mixing can follow in v2.
