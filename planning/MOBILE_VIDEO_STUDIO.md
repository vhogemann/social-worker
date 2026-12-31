# Mobile Video Studio Plan & Progress Tracker

## Goal

Ship a dedicated, touch-native Mobile Video Studio (`VideoStudioMobile`) tailored for one-handed phone editing inside the existing full-bleed `/videos/:id` shell, sharing all state, API wiring, SSE AI streaming, versioning, and EDL undo/redo with the desktop NLE (`VideoStudioDesktop`) through a shared `useVideoStudioController` hook.

## Architecture Decisions

- **Shared controller, separate views**: Extract state, polling, SSE streaming, uploads, versioning, and EDL mutations out of `VideoStudioPage.tsx` into `useVideoStudioController.ts`. Render `VideoStudioMobile` or `VideoStudioDesktop` based on `useStudioViewportMode()` (auto breakpoint `< md` / 900px, with explicit `Switch to Desktop View` / `Switch to Mobile Studio` override persisted in `localStorage`).
- **Locked 3-zone mobile canvas (`100dvh`)**: Slim safe-area-padded top bar, pinned preview stage (auto-compacts on AI tab / text input focus), swappable lower workspace (`Timeline | Transcript | AI | Overlays | More`), and a thumb-zone bottom dock that swaps into a contextual action bar on timeline selection.
- **CapCut-style center-playhead touch timeline**: Removes the desktop `104px` track-label column, adds a fixed center playhead with smooth `touch-action: pan-x` filmstrip scrubbing, large tappable segment/overlay/text pills, waveform preview, zoom cycle (`1x / 2x / 4x`), and quick-action bar (`Undo`, `Redo`, `Split`, `+ Text`, `+ Overlay`).
- **1-tap edit-by-text in Transcript**: Adds `cutSourceRangeFromEdl` in `edlTimelineMath.ts` and a compact scissors icon button (`aria-label="Cut line from edit"`) on kept transcript lines so unwanted lines/retakes can be removed in one tap on a phone.
- **Mobile-native sheets & full-screen dialogs**: Bottom sheets for Inspector, Version Switcher, Quick Add, and More/Export; full-screen MUI dialogs with safe-area bottom padding on small screens for `ProjectSettingsDialog`, `CreateVersionDialog`, `AddLinkCardDialog`, and `AddMotionGraphicDialog`.
- **Accessibility & touch ergonomics**: Every interactive mobile control targets at least `44x44px` hit area, icon-only buttons carry `aria-label`, scrollable timeline exposes `role="region"` and `tabIndex={0}`, and top/bottom/sheet chrome respects `env(safe-area-inset-*)`.

## Component Tree

```
VideoStudioPage.tsx
├─ useVideoStudioController.ts
├─ useStudioViewportMode.ts
├─ VideoStudioDesktop.tsx
└─ mobile/
   ├─ VideoStudioMobile.tsx
   ├─ MobileTopBar.tsx
   ├─ MobileTouchTimeline.tsx
   ├─ MobileSelectionActionBar.tsx
   ├─ MobileBottomDock.tsx
   └─ MobileBottomSheet.tsx
```

## Progress Tracker

### Phase 0: Planning & Baseline
- [x] Create `planning/MOBILE_VIDEO_STUDIO.md` and link in `PLAN.md`
- [x] Pass baseline `VideoStudio` Vitest suite in Docker

### Phase 1: Pure EDL Math & Viewport Mode Hook
- [x] Add `cutSourceRangeFromEdl` to `edlTimelineMath.ts`
- [x] Add unit tests in `edlTimelineMath.test.ts`
- [x] Create `useStudioViewportMode.ts`

### Phase 2: Shared Controller & Desktop View Extraction
- [x] Extract `useVideoStudioController.ts` from `VideoStudioPage.tsx`
- [x] Create `VideoStudioDesktop.tsx` preserving all existing `data-testid`s and shortcuts
- [x] Add optional `onSwitchToMobile` item to `StudioTopBar.tsx` More menu

### Phase 3: Shared Component Mobile Enhancements
- [x] Add `mobileMode` and `compactMobile` props to `EdlPreviewPlayer.tsx`
- [x] Add optional `onCutSourceRange` scissors icon button to `TranscriptPanel.tsx`
- [x] Add full-screen small-screen mode + safe-area padding to `ProjectSettingsDialog`, `CreateVersionDialog`, `AddLinkCardDialog`, `AddMotionGraphicDialog`
- [x] Add `.mobile-timeline-strip` styles to `web/src/index.css`

### Phase 4: Dedicated Mobile Video Studio
- [x] Create `MobileBottomSheet.tsx`
- [x] Create `MobileTopBar.tsx`
- [x] Create `MobileTouchTimeline.tsx`
- [x] Create `MobileSelectionActionBar.tsx`
- [x] Create `MobileBottomDock.tsx`
- [x] Create `VideoStudioMobile.tsx`
- [x] Wire `VideoStudioPage.tsx` as thin coordinator

### Phase 5: Tests, Docs & Live Verification
- [x] Create `mobile/VideoStudioMobile.test.tsx`
- [x] Pass `npx vitest run src/components/VideoStudio/ && npm run build && npm run typecheck` in Docker
- [x] Update `MENTAL_MODEL.md`
- [x] Rebuild and restart `web` container and verify `http://localhost:8100` returns HTTP 200
