# MENTAL_MODEL.md — motion-engine (HyperFrames Motion Overlay Service)

## Purpose

Renders curated, transparent VP9+alpha WebM (`yuva420p`) motion graphics overlays plus mid-animation poster PNGs using HeyGen HyperFrames (`@hyperframes/producer`), Chromium, GSAP, and FFmpeg.

## Tech Stack

- **Runtime & Framework**: Node.js 22 (`node:22-bookworm-slim`), Fastify 5 with `fastify-type-provider-zod`, TypeScript 5.7.
- **Rendering**: `@hyperframes/producer`, `gsap` (bundled offline), Debian `chromium`, `ffmpeg`/`ffprobe`.
- **Fonts**: Bundled `Inter` and `JetBrains Mono` registered via `fontconfig`.
- **Testing**: Vitest 3.

## Service Layout

```text
motion-engine/
├── Dockerfile
├── package.json
├── assets/fonts/
├── src/
│   ├── app.ts
│   ├── index.ts
│   ├── types/motion.ts
│   ├── presets/
│   │   ├── html-utils.ts
│   │   └── index.ts
│   ├── services/
│   │   ├── paths.ts
│   │   └── hyperframes-runner.ts
│   └── routes/
│       ├── health.ts
│       └── motion.ts
└── tests/
    ├── presets.test.ts
    └── routes.test.ts
```

## Endpoints

- `GET /health`
- `GET /presets`
- `POST /render/preset`

## Verification

```bash
docker compose --profile tooling run --rm motion-engine-test
curl -sf http://localhost:8106/health
```
