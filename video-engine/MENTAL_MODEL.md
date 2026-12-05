# MENTAL_MODEL.md — video-engine (FFmpeg / NVENC Video Processing Service)

## Purpose

This document details the architecture, media analysis pipeline, declarative EDL filtergraph compiler, and Docker test procedures for the Python `video-engine` microservice.

## Tech Stack

- **Runtime & Framework**: Python 3.11 with FastAPI and Uvicorn.
- **Validation**: Pydantic v2 strongly-typed EDL and pipeline contracts.
- **Media Engine**: `ffmpeg` and `ffprobe` with automatic `h264_nvenc` (NVIDIA GPU) probing and `libx264` CPU fallback.
- **Testing**: `pytest` + `httpx` (`TestClient`) with synthetic FFmpeg integration tests.

## Service Architecture & Layout

```text
video-engine/
├── Dockerfile                         # Python 3.11 slim image + ffmpeg
├── requirements.txt                   # Pinned Python dependencies
├── app/
│   ├── main.py                        # FastAPI endpoints (/health, /probe, /analyze, /render, /render/{jobId})
│   ├── models.py                      # Probe, Analyze, VideoEdl, Overlay, and RenderJobStatus contracts
│   ├── paths.py                       # Safe path confinement inside VIDEOS_DIR (/videos)
│   ├── encoder.py                     # Startup NVENC probe + CPU libx264 fallback
│   ├── probe_service.py               # ffprobe wrapper with Android displaymatrix rotation normalization
│   ├── analyze_service.py             # 16 kHz mono WAV extraction, silencedetect, waveform peaks, 720p fast-seek proxy
│   ├── filtergraph_builder.py         # Pure deterministic VideoEdl -> FFmpeg -filter_complex_script compiler
│   └── render_manager.py              # ThreadPoolExecutor render runner with live -progress pipe:1 percent tracking
└── tests/
    ├── test_filtergraph_builder.py    # Unit tests for EDL validation, layouts, jump-cut zoom, and path safety
    └── test_pipeline_integration.py   # End-to-end synthetic FFmpeg /probe -> /analyze -> /render tests
```

## Core Contracts & Behavior

- **Path Security**: All file paths are confined under `VIDEOS_DIR` (`/videos`).
- **Orientation Normalization**: `probe_video` reads `tags.rotate` / `side_data_list` displaymatrix and returns post-rotation width/height; FFmpeg auto-rotates pixels into the 720p proxy and final render.
- **Click-Free, Zero-Drift Cuts**: Audio segments apply short edge fades (`afade`) clamped to segment duration before `concat`, avoiding clicks and preventing cumulative A/V sync drift across hundreds of jump cuts.
- **Aspect Ratios & Framing**: Targets `16:9` (`1920x1080`) and `9:16` (`1080x1920`) with `crop` or `blur_pad` framing and optional alternating `1.04x` jump-cut zoom.
- **Overlay Layouts**: `fullscreen`, `pip_top_right`, `pip_bottom_right`, `split_top`, and `lower_third` with optional alpha fade in/out.

## Verification & Testing

```bash
# Run pytest unit & synthetic FFmpeg integration tests in Docker
docker compose --profile tooling run --rm --build video-engine-test

# Verify live health endpoint
curl -sf http://localhost:8104/health
```
