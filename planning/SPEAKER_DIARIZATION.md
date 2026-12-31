# Speaker Diarization Plan & Progress Tracker

## Goal

Add pluggable local speaker diarization across the `transcriber` microservice, `SocialWorker.VideoApi`, `SocialWorker.Api` (YouTube/source transcription workflow), and the Video Studio UI so recordings can be edited by speaker and YouTube transcripts gain optional speaker attribution.

## Architecture Decisions

- **Default engine**: `sherpa-onnx` (`OfflineSpeakerDiarization` using `pyannote-segmentation-3-0` + `3dspeaker_speech_eres2net_base_sv_zh-cn_3dspeaker_16k.onnx`).
  - Zero tokens required (Apache 2.0, ungated direct downloads cached under `/root/.cache/whisper/diarization`).
  - Fast on both CPU-only and GPU Compose stacks (~60-100 MB models).
- **Optional high-accuracy engine**: `pyannote.audio` (`pyannote/speaker-diarization-community-1`), lazy-imported only when `DIARIZATION_ENGINE=pyannote` and `HF_TOKEN` is configured.
- **Word-level turn alignment**: After Whisper produces word timestamps, assign each word the speaker turn with maximum overlap (smoothing isolated single-word blips) and split multi-speaker segments at speaker transitions.
- **Graceful degradation**: Any diarization error logs a warning and returns empty turns so transcription never fails because of diarization.
- **YouTube workflow default**: Keep text-only `youtube-transcript-api` captions fast by default (`YOUTUBE_DIARIZE_DEFAULT=false`). When `diarize: true` is passed (per request/tool call or via env default), bypass text-only captions, download audio via `yt-dlp`, run Whisper + diarization, and format `transcript` with `[SPEAKER_00]: ...` labels. Whenever `/extract-transcript` already falls back to Whisper audio transcription, run diarization automatically when enabled.
- **Dynamic speaker naming in Video Studio**: Keep raw `SPEAKER_00` IDs in segment JSON and persist user-defined names in `VideoProjects.SpeakerNamesJson` (editable inline via `PATCH /api/videos/projects/{id}/speakers`). Resolve friendly names across `TranscriptPanel`, `get_video_state`, `VideoAgentService`, `VideoMetadataGenerator`, and `VideoPackageBuilder`.

## Environment Variables (`transcriber`)

| Variable | Default | Purpose |
|---|---|---|
| `DIARIZATION_ENGINE` | `sherpa` | `sherpa`, `pyannote`, or `disabled` |
| `DIARIZATION_CACHE_DIR` | `/root/.cache/whisper/diarization` | Persistent model cache path (mounted inside `whisper-cache`) |
| `DIARIZATION_CLUSTER_THRESHOLD` | `0.55` | Clustering sensitivity when `numSpeakers` is not specified |
| `YOUTUBE_DIARIZE_DEFAULT` | `false` | Force audio download + diarization on `/extract-transcript` when `diarize` is omitted |
| `PYANNOTE_MODEL` | `pyannote/speaker-diarization-community-1` | Hugging Face pipeline ID for `DIARIZATION_ENGINE=pyannote` |
| `HF_TOKEN` | _(empty)_ | Required only when `DIARIZATION_ENGINE=pyannote` |

## API Contracts

- **`GET /health` (`transcriber`)**: adds `diarizationEngine`.
- **`POST /transcribe-file` (`transcriber`)**: accepts `diarize: bool = true`, `numSpeakers?: int`; returns `speakers?: string[]`; transcript JSON stores `speakers` plus `speaker` on segments and words.
- **`POST /extract-transcript` (`transcriber`)**: accepts `diarize?: bool`, `numSpeakers?: int`; returns `speakers?: string[]`; formats `transcript` as `[SPEAKER_00]: ...` when Whisper + diarization run.
- **`PATCH /api/videos/projects/{id}/speakers` (`SocialWorker.VideoApi`)**: body `{ speakerNames: Record<string, string> }`, persists and returns normalized speaker name mapping.

## Progress Tracker

### Phase 0: Planning & Baselines
- [x] Create `planning/SPEAKER_DIARIZATION.md` and link in `PLAN.md`
- [x] Verify baseline Docker tests (`transcriber-test`, `VideoApi.Tests`, `VideoStudio` Vitest)

### Phase 1: `transcriber` Diarization Engine
- [x] Create `transcriber/diarization.py` (`SherpaOnnxDiarizer`, `PyannoteDiarizer`, turn alignment, blip smoothing, speaker splitting, transcript formatting)
- [x] Add `sherpa-onnx` to `transcriber/requirements.txt` and copy `diarization.py` in `transcriber/Dockerfile`
- [x] Update `transcriber/main.py` (`/health`, `/transcribe-file`, `/extract-transcript`)
- [x] Wire env vars and `transcriber-test` volume in `docker-compose.yml`

### Phase 2: `SocialWorker.VideoApi` Plumbing & AI Awareness
- [x] Add migration `0006_add_video_speaker_names.sql`
- [x] Add `SpeakerNamesJson`, `GetSpeakerNames()`, and `UpdateSpeakerNames()` to `VideoProject` + `VideoStudioDbContext`
- [x] Create `VideoSpeakerHelper.cs`
- [x] Add `Speaker` / `Speakers` to `VideoEdlModels.cs`, `TranscriberModels.cs`, and pass `Diarize: true` in `VideoIngestTaskHandler.cs`
- [x] Add `PATCH /api/videos/projects/{id}/speakers` and expose `SpeakerNames` on `VideoProjectDetailDto`
- [x] Update `VideoPackageBuilder.cs`, `GetVideoStateTool.cs`, `VideoAgentService.cs`, and `VideoMetadataGenerator.cs`

### Phase 3: `SocialWorker.Api` YouTube / Source Workflow
- [x] Update `TranscriptExtractionService.cs` with optional `diarize`, `numSpeakers`, and `Speakers`
- [x] Update `SourceTranscriptionTaskHandler.cs` and `SourceTranscriptionService.cs`
- [x] Update `TranscribeVideoTool.cs` and `McpToolRegistry.cs` (`transcribe_video`)

### Phase 4: Video Studio UI (`web/`)
- [x] Update `web/src/api/videos.ts` types and `updateVideoSpeakerNames`
- [x] Add speaker color badges, speaker filter chips, search by speaker name, and inline rename to `TranscriptPanel.tsx`
- [x] Wire `speakerNames` and `onUpdateSpeakerNames` in `VideoStudioPage.tsx`

### Phase 5: Tests & Docs
- [x] Create `transcriber/tests/test_diarization.py`
- [x] Create `api/SocialWorker.VideoApi.Tests/VideoSpeakerDiarizationTests.cs`
- [x] Add `SocialWorker.Api.Tests` coverage for `TranscriptExtractionService` and `TranscribeVideoTool`
- [x] Add `TranscriptPanel` speaker UI test in `VideoStudioComponents.test.tsx`
- [x] Update `MENTAL_MODEL.md` and `transcriber/MENTAL_MODEL.md`
- [x] Pass all 4 Docker verification suites (`transcriber-test`, `SocialWorker.sln`, `web-test`, `web build && typecheck`)

### Phase 6: Container Rebuild & Live Smoke Test
- [x] Rebuild and restart `transcriber`, `video-api`, `api`, `web`
- [x] Confirm migration `0006_add_video_speaker_names.sql` applied and all health endpoints return HTTP 200
- [x] Run live `sherpa-onnx` model download + `diarize_audio` smoke test inside `transcriber` container
