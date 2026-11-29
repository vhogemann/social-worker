# MENTAL_MODEL.md — image-engine (Image Composition & Template Service)

## Purpose

This document provides the architecture, layer rendering engine, transformation pipeline, and verification guidelines for the Node.js `image-engine` microservice.

## Tech Stack

- **Runtime & Framework**: Node.js 22 (ES modules), Fastify 5 with `fastify-type-provider-zod`.
- **Language**: TypeScript 5.7.
- **Image Processing**: `sharp` v0.33 for native libvips raster transformations.
- **Canvas Rendering**: `@napi-rs/canvas` v0.1.65 (Skia-backed hardware-accelerated 2D canvas).
- **Validation**: `zod` for strongly-typed request contracts.
- **Typography**: `@fontsource/inter` and `@fontsource/jetbrains-mono` pre-registered for canvas text rendering.
- **Testing**: Vitest 3.

## Service Architecture & Layout

```
image-engine/
├── Dockerfile                         # Node 22 Alpine production image
├── package.json                       # Scripts and dependencies
├── src/
│   ├── app.ts                         # Fastify server instance, CORS, multipart, and routes registration
│   ├── index.ts                       # Server bootstrap listening on port 8000
│   ├── routes/
│   │   ├── health.ts                  # GET /health
│   │   ├── render.ts                  # POST /render (declarative layer tree rendering)
│   │   ├── chart.ts                   # POST /render/chart (Chart.js statistical charts)
│   │   ├── diagram.ts                 # POST /render/diagram (Mermaid diagrams via beautiful-mermaid)
│   │   └── transform.ts               # POST /transform (Sharp pipeline operations)
│   ├── services/
│   │   ├── template.service.ts        # Canvas drawing for backgrounds, shapes, text, and images
│   │   ├── card-layout.service.ts     # Shared social card framing, wrapped headers, and content box calculation
│   │   ├── chart.service.ts           # Chart.js social card chart rendering with data labels and compact scales
│   │   ├── diagram.service.ts         # beautiful-mermaid SVG rendering, contrast floors, adaptive layout, Sharp/Canvas framing
│   │   ├── svg-css-resolver.ts        # Resolves CSS custom properties, color-mix(), font stacks, and thin stroke boosts
│   │   └── transform.service.ts       # Sharp pipeline execution (resize, crop, format, composite)
│   └── types/
│       ├── schema.ts                  # Zod validation schemas for templates and transforms
│       ├── chart.ts                   # Zod schemas for statistical chart rendering
│       └── diagram.ts                 # Zod schemas for Mermaid diagram rendering
└── tests/                             # Vitest unit & integration tests (52 tests in 7 files)
```

## Core Pipelines

### 1. Template Rendering Engine (`POST /render`)

Renders declarative JSON layer trees onto a Skia canvas:
- **Layer Types**:
  - `background`: Solid fill or multi-stop linear/radial gradient.
  - `rectangle`: Filled or bordered box with border-radius and opacity.
  - `text`: Wrapped text supporting font family (`Inter`, `JetBrains Mono`), weight, size, line-height, text alignment, and bounding-box clipping.
  - `image`: URL or base64 image layer with fit modes (`cover`, `contain`, `stretch`).
- Returns output as an optimized `image/png`, `image/jpeg`, or `image/webp` binary buffer.

### 2. Image Transformation Pipeline (`POST /transform`)

Processes input images through Sharp libvips operations:
- Operations include: resize (width, height, fit, position), crop, format conversion, and watermark compositing.

### 3. Statistical Charts (`POST /render/chart`)

Renders Chart.js v4 social cards (`bar`, `horizontal_bar`, `line`, `area`, `doughnut`, `pie`) using `@napi-rs/canvas` and shared `drawSocialCard` headers with compact number formatting, wrapped category ticks, WCAG-checked slice/bar direct value labels, smart legend placement, and optional transparent `cardStyle: false` mode.

### 4. Mermaid Diagrams (`POST /render/diagram`)

Renders Mermaid diagrams (`flowchart`, `sequenceDiagram`, `stateDiagram-v2`, `classDiagram`, `erDiagram`) via `beautiful-mermaid` + `svg-css-resolver` + Sharp SVG rasterization into `16:9` / `1:1` / `4:5` (or `auto`) social cards, enforcing WCAG contrast floors across all 17 themes, two-pass compact layout when downscaled, and bundled `Inter` / `JetBrains Mono` system fonts via fontconfig.

## API Contracts

### `GET /health`
```json
{
  "status": "ok",
  "version": "1.0.0"
}
```

### `POST /render`
Request payload:
```json
{
  "width": 1200,
  "height": 675,
  "format": "png",
  "layers": [
    {
      "type": "background",
      "color": "#18181b"
    },
    {
      "type": "text",
      "text": "Announcing Social Worker v1",
      "fontFamily": "Inter",
      "fontSize": 48,
      "color": "#ffffff",
      "x": 60,
      "y": 100,
      "maxWidth": 1080
    }
  ]
}
```
Response: Binary image stream (`Content-Type: image/png`).

## Verification & Testing

Tests run via Docker Compose with the `tooling` profile:

```bash
# Run full Vitest suite (52 tests in 7 files)
docker compose --profile tooling run --rm image-engine-test

# Typecheck + build
docker compose --profile tooling run --rm image-engine-test "npm run build && npm test"

# Run single test file
docker compose --profile tooling run --rm image-engine-test "npx vitest run tests/render.test.ts"
```
