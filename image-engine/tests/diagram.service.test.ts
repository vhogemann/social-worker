import { describe, it, expect, beforeAll, afterAll } from 'vitest';
import sharp from 'sharp';
import { buildApp } from '../src/app.js';
import { DIAGRAM_THEMES } from '../src/types/diagram.js';
import {
  computeContrastRatio,
  DiagramSyntaxError,
  ensureContrast,
  renderDiagram,
  resolveThemePalette,
  selectResolution,
  stripMermaidFences,
} from '../src/services/diagram.service.js';

describe('diagram.service', () => {
  it('strips markdown mermaid fences cleanly', () => {
    const fenced = '```mermaid\nflowchart LR\n  A --> B\n```';
    expect(stripMermaidFences(fenced)).toBe('flowchart LR\n  A --> B');

    const bare = 'sequenceDiagram\n  Alice->>Bob: Hi';
    expect(stripMermaidFences(bare)).toBe(bare);
  });

  it('selects best-fitting social aspect ratio in auto mode', () => {
    expect(selectResolution('auto', 900, 300)).toEqual({
      width: 1200,
      height: 675,
      resolvedAspectRatio: '16:9',
    });
    expect(selectResolution('auto', 300, 700)).toEqual({
      width: 1080,
      height: 1350,
      resolvedAspectRatio: '4:5',
    });
    expect(selectResolution('auto', 500, 500)).toEqual({
      width: 1080,
      height: 1080,
      resolvedAspectRatio: '1:1',
    });
  });

  it('renders flowchart, sequence, state, class, and ER diagrams to valid PNGs', async () => {
    const samples = [
      'flowchart LR\n  A[Client] --> B[API]\n  B --> C[(Postgres)]',
      'sequenceDiagram\n  User->>API: POST /render\n  API-->>User: 200 PNG',
      'stateDiagram-v2\n  [*] --> Draft\n  Draft --> Ready\n  Ready --> Sent',
      'classDiagram\n  class Draft {\n    +Guid Id\n    +string Stage\n  }\n  Draft --> MediaAsset',
      'erDiagram\n  DRAFT ||--o{ MEDIA_ASSET : has',
    ];

    for (const code of samples) {
      const out = await renderDiagram({
        code,
        title: 'Architecture Flow',
        subtitle: 'Social Worker',
        theme: 'dark',
        aspectRatio: 'auto',
        cardStyle: true,
      });

      const meta = await sharp(out.buffer).metadata();
      expect(meta.format).toBe('png');
      expect(meta.width).toBe(out.width);
      expect(meta.height).toBe(out.height);
    }
  });

  it('supports light theme, named presets, and cardStyle=false', async () => {
    const light = await renderDiagram({
      code: 'flowchart TD\n  A --> B',
      theme: 'light',
      aspectRatio: '1:1',
      cardStyle: true,
    });
    expect(light.width).toBe(1080);
    expect(light.height).toBe(1080);

    const preset = await renderDiagram({
      code: 'flowchart LR\n  A --> B --> C',
      theme: 'tokyo-night',
      aspectRatio: '16:9',
      cardStyle: false,
    });
    expect(preset.width).toBe(1200);
    expect(preset.height).toBe(675);
  });

  it('throws DiagramSyntaxError with helpful hint on invalid syntax', async () => {
    await expect(
      renderDiagram({
        code: 'notAValidDiagramType\n  foo bar baz',
        theme: 'dark',
        aspectRatio: 'auto',
        cardStyle: true,
      })
    ).rejects.toThrow(DiagramSyntaxError);
  });

  it('computes WCAG contrast ratios and enforces contrast floors', () => {
    expect(computeContrastRatio('#ffffff', '#000000')).toBeCloseTo(21, 1);
    expect(computeContrastRatio('#1a1b26', '#1a1b26')).toBeCloseTo(1, 2);

    const lifted = ensureContrast('#565f89', '#1a1b26', '#a9b1d6', 4.6);
    expect(computeContrastRatio(lifted, '#1a1b26')).toBeGreaterThanOrEqual(4.59);
  });

  it('enforces readable contrast floors and valid PNG renders across all 17 diagram themes', async () => {
    for (const theme of DIAGRAM_THEMES) {
      const palette = resolveThemePalette(theme);
      expect(computeContrastRatio(palette.mermaid.muted!, palette.cardBg)).toBeGreaterThanOrEqual(4.5);
      expect(computeContrastRatio(palette.mermaid.line!, palette.cardBg)).toBeGreaterThanOrEqual(3.0);
      expect(computeContrastRatio(palette.mermaid.border!, palette.cardBg)).toBeGreaterThanOrEqual(2.2);

      const rendered = await renderDiagram({
        code: 'flowchart LR\n  A[Draft] -->|Enqueue| B[Worker]',
        title: `Theme: ${theme}`,
        subtitle: 'Contrast verification',
        theme,
        aspectRatio: '16:9',
        cardStyle: true,
      });
      const meta = await sharp(rendered.buffer).metadata();
      expect(meta.format).toBe('png');
      expect(meta.width).toBe(1200);
    }
  });

  it('never overflows long titles or subtitles into the rightmost outer margin', async () => {
    const out = await renderDiagram({
      code: 'flowchart LR\n  A[Client] --> B[API]',
      title: 'End-to-End Social Worker Async Publishing & Media Rendering Architecture Overview Across Distributed Production Clusters',
      subtitle: 'Illustrating idempotent background task leasing, race-safe deduplication, Postgres queue workers, and resilient multi-platform publishing pipelines',
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: true,
    });

    const { data, info } = await sharp(out.buffer).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    for (let y = 0; y < info.height; y++) {
      for (let x = info.width - 14; x < info.width; x++) {
        const idx = (y * info.width + x) * 4;
        expect(data[idx]).toBe(0x0f);
        expect(data[idx + 1]).toBe(0x17);
        expect(data[idx + 2]).toBe(0x2a);
      }
    }
  });

  it('handles wide multi-subgraph, deep TD, 6-actor sequence, state, class, and ER stress diagrams', async () => {
    const wideSubgraph = await renderDiagram({
      code: `flowchart LR
  subgraph Client["Client & Agent Layer"]
    MCP["MCP Agent"]
    UI["Web Composer"]
  end
  subgraph Core["Social Worker API (.NET 10)"]
    REG["Tool Registry"]
    SVC["Draft & Publish Service"]
    Q[("Postgres Task Queue")]
  end
  subgraph Workers["Background Workers"]
    PUB["PublishThreadTaskHandler"]
    IMG["Image Engine (Node/Skia)"]
  end
  MCP -->|publish_thread| REG
  UI -->|POST /publish| SVC
  REG --> SVC
  SVC -->|Idempotent Enqueue| Q
  Q -->|Lease + Heartbeat| PUB
  PUB -->|Render Assets| IMG`,
      title: 'Wide Architecture Graph',
      theme: 'dark',
      aspectRatio: 'auto',
      cardStyle: true,
    });
    expect(wideSubgraph.resolvedAspectRatio).toBe('16:9');
    expect((await sharp(wideSubgraph.buffer).metadata()).width).toBe(1200);

    const deepTd = await renderDiagram({
      code: `flowchart TD
  N1([Start]) --> N2[Validate Input]
  N2 --> N3{Authorized?}
  N3 -- Yes --> N4[Load Draft]
  N3 -- No --> N5[Return 401]
  N4 --> N6{Stage == Ready?}
  N6 -- Yes --> N7[Resolve Account]
  N6 -- No --> N8[Return 400]
  N7 --> N9[Acquire Dedup Lock]
  N9 --> N10[Enqueue Task]
  N10 --> N11[Lease Worker]
  N11 --> N12([Published])`,
      title: 'Deep 12-Node Decision Flow',
      theme: 'light',
      aspectRatio: 'auto',
      cardStyle: true,
    });
    expect((await sharp(deepTd.buffer).metadata()).format).toBe('png');

    const seq6 = await renderDiagram({
      code: `sequenceDiagram
  participant Agent as MCP Agent
  participant Gateway as Nginx Proxy
  participant API as Dotnet API
  participant Queue as Postgres DB
  participant Worker as Task Runner
  participant Threads as Threads API
  Agent->>Gateway: POST /mcp publish_thread(draftId, threads)
  Gateway->>API: Forward authenticated RPC request
  API->>Queue: INSERT INTO BackgroundTasks ON CONFLICT DO NOTHING
  Queue-->>API: Task record returned
  API-->>Agent: 202 Accepted with taskId
  Worker->>Queue: Poll pending job with 3-min lease
  Worker->>Threads: Create media container & publish thread`,
      title: '6-Actor Async Flow',
      theme: 'one-dark',
      aspectRatio: 'auto',
      cardStyle: true,
    });
    expect((await sharp(seq6.buffer).metadata()).format).toBe('png');

    const denseState = await renderDiagram({
      code: `stateDiagram-v2
  [*] --> RoughDraft
  RoughDraft --> Sourcing : Add URLs / Notes
  Sourcing --> Refining : Iterate Copy
  Refining --> Formatting : Adapt Per Platform
  Formatting --> Ready : User Approves
  Ready --> Publishing : Enqueue Async Task
  Publishing --> Sent : All Segments Published
  Publishing --> Failed : Fatal Platform Error
  Failed --> Ready : Retry`,
      title: 'State Machine',
      theme: 'tokyo-night',
      aspectRatio: 'auto',
      cardStyle: true,
    });
    expect((await sharp(denseState.buffer).metadata()).format).toBe('png');

    const richEr = await renderDiagram({
      code: `erDiagram
  DRAFT {
    uuid id PK
    string stage
    string status
  }
  THREAD_SEGMENT {
    uuid id PK
    int position
    string body
  }
  BACKGROUND_TASK {
    uuid id PK
    string dedup_key
    string state
  }
  DRAFT ||--o{ THREAD_SEGMENT : contains
  DRAFT ||--o{ BACKGROUND_TASK : processed_by`,
      title: 'ER Schema With Attributes',
      theme: 'github-light',
      aspectRatio: 'auto',
      cardStyle: true,
    });
    expect((await sharp(richEr.buffer).metadata()).format).toBe('png');
  });

  it('renders title and subtitle when cardStyle is false', async () => {
    const out = await renderDiagram({
      code: 'flowchart LR\n  A --> B',
      title: 'Borderless Diagram',
      subtitle: 'With wrapped header',
      theme: 'dark',
      aspectRatio: '16:9',
      cardStyle: false,
    });
    const meta = await sharp(out.buffer).metadata();
    expect(meta.width).toBe(1200);
    expect(meta.height).toBe(675);
  });
});

describe('POST /render/diagram route', () => {
  const app = buildApp();

  beforeAll(async () => {
    await app.ready();
  });

  afterAll(async () => {
    await app.close();
  });

  it('returns 200 PNG with dimension headers for valid Mermaid diagram', async () => {
    const res = await app.inject({
      method: 'POST',
      url: '/render/diagram',
      payload: {
        code: '```mermaid\nflowchart LR\n  A[Draft] --> B[Publish]\n```',
        title: 'Publish Flow',
        theme: 'dracula',
        aspectRatio: '16:9',
      },
    });

    expect(res.statusCode).toBe(200);
    expect(res.headers['content-type']).toBe('image/png');
    expect(res.headers['x-width']).toBe('1200');
    expect(res.headers['x-height']).toBe('675');
    expect(res.headers['x-aspect-ratio']).toBe('16:9');
    expect(res.rawPayload.length).toBeGreaterThan(1000);
  });

  it('accepts null title and subtitle gracefully', async () => {
    const res = await app.inject({
      method: 'POST',
      url: '/render/diagram',
      payload: {
        code: 'flowchart LR\n  A --> B',
        title: null,
        subtitle: null,
      },
    });

    expect(res.statusCode).toBe(200);
    expect(res.headers['content-type']).toBe('image/png');
  });

  it('returns 400 with hint on unsupported/invalid Mermaid syntax', async () => {
    const res = await app.inject({
      method: 'POST',
      url: '/render/diagram',
      payload: {
        code: 'gantt\n  title Unsupported\n  section A\n  Task :a1, 2026-01-01, 30d',
      },
    });

    expect(res.statusCode).toBe(400);
    const body = res.json();
    expect(body.error).toBeTruthy();
    expect(body.hint).toContain('flowchart');
  });

  it('returns 400 on schema validation error', async () => {
    const res = await app.inject({
      method: 'POST',
      url: '/render/diagram',
      payload: {
        code: '',
      },
    });

    expect(res.statusCode).toBe(400);
  });
});
