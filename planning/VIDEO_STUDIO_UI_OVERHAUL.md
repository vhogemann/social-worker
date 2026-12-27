# Video Studio UI Overhaul

## Goal

Streamline `/videos/:id` into a full-bleed, viewport-locked NLE editing studio so preview, transcript/visual tools, AI Producer/Inspector, and timeline stay visible and ergonomic together without outer page scrolling.

Route scope: `/videos/:id` only (`/videos` and `/videos/new` keep the standard application shell).

## Agreed Design

1. **Full-bleed viewport-locked shell**
   - `AppLayout` hides `AppSidebar` and `AppTopBar` on `/videos/:id` (`/^\/videos\/(?!new(?:\/|$))[^/]+(?:\/)?$/`), giving the studio `100dvw x 100dvh` with no double navigation chrome.
   - Follows the active Light/Dark theme while keeping a `#09090b` cinema stage behind the video canvas.
   - Falls back to stacked scrolling on narrow/mobile screens (`xs`/`sm`).

2. **Slim 3-zone top bar (~52px) — `StudioTopBar.tsx`**
   - **Left**: Back to `/videos`, clickable project title (opens `Details` drawer), and Version dropdown (`Main Edit · 16:9`) containing version rows, `New Version`, `Generate Shorts (AI)`, and `Render All`.
   - **Center**: Compact status/progress chip shown only when uploading, ingesting, rendering, failed (with inline Retry), or unsaved.
   - **Right**: `+ Add` menu (`Motion Graphic`, `Link Card`, `Upload Image`, `Add Clip`, `Record Clip`), Render / Export split button (primary = `Render` / `Save & Render`, caret = `Download MP4`, `Download SRT`, `Render All`), and `...` overflow menu (`Project Settings`, `Rebuild Rough Cut`, theme toggle).

3. **Left vertical icon rail + collapsible, drag-resizable drawer — `StudioLeftRail.tsx`**
   - Six drawers:
     - `Transcript` (`TranscriptPanel`)
     - `Visuals` (`StudioVisualsDrawer`: quick-create buttons, hover-to-play `.webm` previews, 1-click Place at Playhead, drag-and-drop onto V2 Overlays track)
     - `Captions` (`CaptionsPanel`)
     - `Clips` (`StudioClipsDrawer`: inline rename, retry ingest, jump, delete, add/record)
     - `Details` (`VideoMetadataPanel`: title/description edit, copy, AI regenerate)
     - `History` (`StudioHistoryDrawer`: `Versions` and `Revisions` sub-tabs)
   - Defaults to `Transcript` open on `>=1280px` and collapsed to the icon rail on narrower screens.

4. **Fluid center preview stage — `EdlPreviewPlayer.tsx` + `overlayLayout.ts`**
   - Uses CSS container queries (`container-type: size`, `100cqw`, `100cqh`) so both `16:9` and `9:16` canvases scale smoothly as surrounding panes are resized or toggled.
   - Single-row compact transport bar beneath the stage (`Play/Pause`, scrub slider, timecode, speed, mute, duration/count chip, `EDL Preview` / `Final Render` toggle).

5. **Right collapsible, drag-resizable pane — `StudioAiChatPane.tsx` + `TimelineInspector.tsx`**
   - Tabbed `AI Producer | Inspector`.
   - Selecting any segment, visual overlay, or text overlay on the timeline opens the right pane and auto-switches to `Inspector`.
   - Deselecting (empty timeline click or `Esc`) returns to `AI Producer`.

6. **Bottom docked, drag-resizable timeline — `EdlTimeline.tsx`**
   - Inline inspector extracted into `TimelineInspector.tsx` so timeline height stays stable (optional `renderInlineInspector` defaults to `true` when used uncontrolled in standalone tests).
   - Supports drag-and-drop from the Visuals drawer onto V2 Overlays track (`application/x-sw-visual-asset`).
   - Renders `posterSignedUrl` thumbnails for `MotionGraphic` / `video/*` overlays.

7. **Persistence, Undo/Redo, and Keyboard Shortcuts**
   - `useStudioLayout.ts`: persists `{ leftTab, leftWidth, rightOpen, rightWidth, timelineHeight }` in `localStorage` (`social-worker-video-studio-layout-v1`) with safe min/max clamps.
   - `useEdlHistory.ts`: local undo/redo stack (cap 50) tracking `base`, `past`, `present`, `future` with manual save (`Ctrl/Cmd+S` + Save button + auto-save on Render).
   - Shortcuts (suppressed inside inputs/textareas/selects/contentEditable/dialogs): `Space` play/pause, `Left/Right` seek (`Shift` +/-5s), `S` split cut at playhead, `Delete`/`Backspace` remove selected item, `Ctrl/Cmd+Z` undo, `Ctrl/Cmd+Shift+Z` / `Ctrl/Cmd+Y` redo, `Ctrl/Cmd+S` save, `Esc` deselect.
   - `StudioResizeHandle.tsx`: pointer-captured vertical and horizontal pane splitters (`role="separator"`).

## Verification Plan

- Update `AppLayout.test.tsx`, `overlayLayout.test.ts`, `VideoStudioComponents.test.tsx`, and `VideoVersionComponents.test.tsx`.
- Add `useEdlHistory.test.ts`, `useStudioLayout.test.ts`, and `VideoStudioWorkspace.test.tsx`.
- Run full `web-test` Vitest suite, `npm run build && npm run typecheck`, and `docker compose up -d --build web` inside Docker, then confirm `http://localhost:8100` serves HTTP 200.
