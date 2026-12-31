import { apiFetch } from "./client";

export type VideoAspectRatio = "Auto" | "Landscape16x9" | "Portrait9x16";
export type VideoFramingMode = "Crop" | "BlurPad";
export type VideoProjectStatus =
  | "Uploading"
  | "Ingesting"
  | "Transcribed"
  | "Editing"
  | "ReadyForReview"
  | "Rendering"
  | "Rendered"
  | "Failed";
export type VideoUploadStatus = "Active" | "Assembling" | "Completed" | "Expired" | "Failed";
export type VideoSourceClipStatus = "Uploading" | "Ingesting" | "Ready" | "Failed";
export type VideoEdlRevisionAuthor = "Baseline" | "User" | "Agent";
export type VideoVersionKind = "Main" | "Short" | "Cutdown" | "Custom";
export type VideoVersionStatus =
  | "Draft"
  | "Editing"
  | "ReadyForReview"
  | "Rendering"
  | "Rendered"
  | "Failed";
export type VideoVisualAssetKind =
  | "Chart"
  | "Diagram"
  | "GeneratedImage"
  | "UploadedImage"
  | "TemplateCard"
  | "CodeBlock"
  | "LinkCard"
  | "MotionGraphic";
export type LinkCardLayout = "large" | "compact";
export type LinkCardTheme = "dark" | "light";
export type OverlayLayout = "fullscreen" | "fullscreen_transparent" | "pip_top_right" | "pip_bottom_right" | "split_top" | "lower_third";
export type OverlayTransition = "none" | "fade";
export type TextOverlayPreset = "title" | "callout" | "lower_third" | "badge";
export type TextOverlayPosition = "top" | "center" | "bottom" | "top_left" | "top_right" | "bottom_left" | "bottom_right";
export type CaptionStyle = "word_highlight" | "bold_outline" | "clean_bar";
export type CaptionPosition = "bottom" | "center" | "top";

export interface VideoEdlAudioSettings {
  normalizeLoudness: boolean;
  targetLufs: number;
  crossfadeMs: number;
}

export interface VideoEdlJumpCutSettings {
  enabled: boolean;
  alternatingZoomFactor: number;
}

export interface VideoEdlSegment {
  id: string;
  clipId?: string | null;
  sourceStart: number;
  sourceEnd: number;
  framingMode?: "crop" | "blur_pad" | null;
  label?: string | null;
  reason?: string | null;
}

export interface VideoEdlOverlay {
  id: string;
  mediaAssetId?: string | null;
  filePath?: string | null;
  kind?: string | null;
  title?: string | null;
  timelineStart: number;
  timelineEnd: number;
  layout: OverlayLayout;
  transition: OverlayTransition;
  transitionDurationMs: number;
}

export interface VideoEdlTextOverlay {
  id: string;
  text: string;
  subtitle?: string | null;
  timelineStart: number;
  timelineEnd: number;
  preset: TextOverlayPreset;
  position: TextOverlayPosition;
  fontScale: number;
  color: string;
  backgroundColor?: string | null;
  backgroundOpacity: number;
  transition: OverlayTransition;
  transitionDurationMs: number;
}

export interface VideoEdlCaptionCueOverride {
  index: number;
  text?: string | null;
  hidden: boolean;
}

export interface VideoEdlCaptionSettings {
  enabled: boolean;
  style: CaptionStyle;
  position: CaptionPosition;
  maxWordsPerCue: number;
  fontScale: number;
  uppercase: boolean;
  primaryColor: string;
  highlightColor: string;
  cueOverrides: VideoEdlCaptionCueOverride[];
}

export interface VideoCaptionWordDto {
  word: string;
  start: number;
  end: number;
}

export interface VideoCaptionCueDto {
  index: number;
  start: number;
  end: number;
  text: string;
  words: VideoCaptionWordDto[];
  isOverridden?: boolean;
  isHidden?: boolean;
}

export interface VideoEdl {
  schemaVersion: number;
  aspectRatio: "16:9" | "9:16";
  framingMode: "crop" | "blur_pad";
  targetDurationSeconds?: number | null;
  audio: VideoEdlAudioSettings;
  jumpCutSmoothing: VideoEdlJumpCutSettings;
  segments: VideoEdlSegment[];
  overlays: VideoEdlOverlay[];
  textOverlays?: VideoEdlTextOverlay[];
  captions?: VideoEdlCaptionSettings;
}

export interface SilenceIntervalDto {
  start: number;
  end: number;
  duration: number;
}

export interface TranscriptWordDto {
  word: string;
  start: number;
  end: number;
  probability: number;
  speaker?: string | null;
}

export interface TranscriptSegmentDto {
  id: number;
  start: number;
  end: number;
  text: string;
  words: TranscriptWordDto[];
  speaker?: string | null;
}

export interface TranscriptDocumentDto {
  filePath?: string | null;
  language?: string | null;
  duration?: number | null;
  transcript: string;
  segments: TranscriptSegmentDto[];
  speakers?: string[] | null;
}

export interface RetakeClusterHint {
  start: number;
  end: number;
  keptSegmentId: number;
  droppedSegmentIds: number[];
  similarity: number;
}

export interface VideoProjectSummaryDto {
  id: string;
  userId: string;
  title: string;
  description?: string | null;
  goalPrompt?: string | null;
  aspectRatio: VideoAspectRatio;
  framingMode: VideoFramingMode;
  targetDurationSeconds: number;
  language?: string | null;
  status: VideoProjectStatus;
  statusMessage?: string | null;
  errorMessage?: string | null;
  sourceDurationSeconds?: number | null;
  sourceWidth?: number | null;
  sourceHeight?: number | null;
  sourceFps?: number | null;
  outputDurationSeconds?: number | null;
  renderProgressPercent: number;
  renderEncoder?: string | null;
  currentEdlRevision: number;
  tags: string[];
  createdAt: string;
  updatedAt: string;
  completedAt?: string | null;
  versionCount?: number;
  renderedVersionCount?: number;
  hasActiveRender?: boolean;
}

export interface VideoVersionSummaryDto {
  id: string;
  projectId: string;
  sourceVersionId?: string | null;
  sourceEdlRevision?: number | null;
  parentUpdatedSinceFork: boolean;
  isPrimary: boolean;
  versionIndex: number;
  title: string;
  description?: string | null;
  kind: VideoVersionKind;
  goalPrompt?: string | null;
  aspectRatio: VideoAspectRatio;
  framingMode: VideoFramingMode;
  targetDurationSeconds: number;
  status: VideoVersionStatus;
  statusMessage?: string | null;
  errorMessage?: string | null;
  currentEdlRevision: number;
  renderedEdlRevision?: number | null;
  needsReRender: boolean;
  estimatedDurationSeconds: number;
  outputDurationSeconds?: number | null;
  renderProgressPercent: number;
  renderEncoder?: string | null;
  signedOutputUrl?: string | null;
  signedSubtitlesUrl?: string | null;
  tags: string[];
  createdAt: string;
  updatedAt: string;
  completedAt?: string | null;
}

export interface CreateVideoVersionRequest {
  title: string;
  kind?: VideoVersionKind;
  sourceVersionId?: string | null;
  aspectRatio?: VideoAspectRatio | null;
  framingMode?: VideoFramingMode | null;
  targetDurationSeconds?: number | null;
  goalPrompt?: string | null;
  tags?: string[] | null;
  segmentIds?: string[] | null;
  sourceTimelineStart?: number | null;
  sourceTimelineEnd?: number | null;
  explicitSegments?: VideoEdlSegment[] | null;
  includeOverlays?: boolean;
  includeTextOverlays?: boolean;
  enableWordHighlightCaptions?: boolean | null;
  initialAssistantNote?: string | null;
  description?: string | null;
}

export interface UpdateVideoVersionRequest {
  title?: string | null;
  kind?: VideoVersionKind | null;
  goalPrompt?: string | null;
  aspectRatio?: VideoAspectRatio | null;
  framingMode?: VideoFramingMode | null;
  targetDurationSeconds?: number | null;
  tags?: string[] | null;
  description?: string | null;
}

export interface BatchRenderRequest {
  versionIds?: string[] | null;
  includeUpToDate?: boolean;
}

export interface VersionRenderQueuedResponse {
  taskId: string;
  versionId: string;
  version: VideoVersionSummaryDto;
}

export interface BatchRenderResponse {
  queued: VersionRenderQueuedResponse[];
  skippedVersionIds: string[];
}

export interface VideoVisualAssetDto {
  id: string;
  kind: VideoVisualAssetKind;
  title: string;
  signedUrl: string;
  width: number;
  height: number;
  createdAt: string;
  mimeType?: string;
  durationSeconds?: number | null;
  posterSignedUrl?: string | null;
}

export interface VideoEdlRevisionDto {
  id: string;
  revisionNumber: number;
  author: VideoEdlRevisionAuthor;
  summary?: string | null;
  edl?: VideoEdl | null;
  estimatedDurationSeconds: number;
  createdAt: string;
}

export interface VideoSourceClipDto {
  id: string;
  clipIndex: number;
  title: string;
  status: VideoSourceClipStatus;
  statusMessage?: string | null;
  errorMessage?: string | null;
  durationSeconds?: number | null;
  width?: number | null;
  height?: number | null;
  fps?: number | null;
  signedProxyUrl?: string | null;
  silenceIntervals: SilenceIntervalDto[];
  waveformPeaks: number[];
  transcript?: TranscriptDocumentDto | null;
  retakeClusters: RetakeClusterHint[];
  createdAt: string;
}

export interface VideoProjectDetailDto {
  project: VideoProjectSummaryDto;
  currentEdl?: VideoEdl | null;
  silenceIntervals: SilenceIntervalDto[];
  waveformPeaks: number[];
  transcript?: TranscriptDocumentDto | null;
  retakeClusters: RetakeClusterHint[];
  signedProxyUrl?: string | null;
  signedOutputUrl?: string | null;
  visualAssets: VideoVisualAssetDto[];
  revisions: VideoEdlRevisionDto[];
  sourceClips?: VideoSourceClipDto[] | null;
  signedSubtitlesUrl?: string | null;
  activeVersionId?: string | null;
  versions?: VideoVersionSummaryDto[] | null;
  speakerNames?: Record<string, string> | null;
}

export interface UploadSessionResponse {
  id: string;
  projectId: string;
  clipId?: string | null;
  fileName: string;
  contentType?: string | null;
  totalSizeBytes: number;
  chunkSizeBytes: number;
  totalChunks: number;
  receivedChunks: number[];
  status: VideoUploadStatus;
  errorMessage?: string | null;
  createdAt: string;
  updatedAt: string;
  expiresAt: string;
}

export interface UploadChunkResult {
  session: UploadSessionResponse;
  chunkIndex: number;
  chunkBytesWritten: number;
}

export interface CompleteUploadResult {
  session: UploadSessionResponse;
  rawVideoPath: string;
  ingestTaskId: string;
  clipId?: string | null;
}

export interface VideoAgentMessage {
  id: string;
  role: string;
  content: string;
  createdAt: string;
}

export interface VideoAgentQuestionOption {
  id: string;
  label: string;
  description?: string | null;
}

export interface VideoAgentQuestion {
  id: string;
  prompt: string;
  multiSelect: boolean;
  options?: VideoAgentQuestionOption[] | null;
  allowFreeText: boolean;
}

export interface VideoAgentQuestionAnswer {
  questionId: string;
  selectedOptionIds?: string[] | null;
  freeText?: string | null;
}

export interface VideoAgentQuestionBatch {
  batchId: string;
  contextSummary?: string | null;
  questions: VideoAgentQuestion[];
  isAnswered: boolean;
  answers?: VideoAgentQuestionAnswer[] | null;
  createdAt: string;
  answeredAt?: string | null;
}

export interface VideoChatHistoryResponse {
  messages: VideoAgentMessage[];
  questionBatches: VideoAgentQuestionBatch[];
}

export interface RenderQueuedResponse {
  taskId: string;
  project: VideoProjectSummaryDto;
}

export interface CreateVideoProjectRequest {
  title: string;
  goalPrompt?: string | null;
  aspectRatio?: VideoAspectRatio;
  framingMode?: VideoFramingMode;
  targetDurationSeconds?: number;
  language?: string | null;
  tags?: string[] | null;
  description?: string | null;
}

export interface UpdateVideoProjectRequest {
  title?: string | null;
  goalPrompt?: string | null;
  aspectRatio?: VideoAspectRatio | null;
  framingMode?: VideoFramingMode | null;
  targetDurationSeconds?: number | null;
  language?: string | null;
  tags?: string[] | null;
  description?: string | null;
}

export interface RegenerateVideoMetadataRequest {
  includeTitle?: boolean;
  includeDescription?: boolean;
  instructions?: string | null;
}

export interface RegenerateVideoMetadataResponse {
  title: string;
  description?: string | null;
  versionId: string;
  isPrimary: boolean;
}

export interface StreamVideoChatCallbacks {
  onTextDelta?: (delta: string) => void;
  onToolCall?: (toolCallId: string, toolName: string, args: unknown) => void;
  onToolResult?: (toolCallId: string, result: unknown) => void;
  onDone?: () => void;
}

async function readErrorMessage(res: Response, fallback: string): Promise<string> {
  try {
    const body = await res.json();
    if (body && typeof body.error === "string" && body.error.trim()) {
      return body.error;
    }
  } catch {
  }
  return `${fallback} (${res.status})`;
}

export async function listVideoProjects(status?: VideoProjectStatus): Promise<VideoProjectSummaryDto[]> {
  const qs = status ? `?status=${encodeURIComponent(status)}` : "";
  const res = await apiFetch(`/api/videos/projects${qs}`);
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to list video projects"));
  return res.json();
}

export async function createVideoProject(req: CreateVideoProjectRequest): Promise<VideoProjectSummaryDto> {
  const res = await apiFetch("/api/videos/projects", {
    method: "POST",
    body: JSON.stringify(req),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to create video project"));
  return res.json();
}

export async function getVideoProject(
  projectId: string,
  versionId?: string | null
): Promise<VideoProjectDetailDto> {
  const qs = versionId ? `?versionId=${encodeURIComponent(versionId)}` : "";
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}${qs}`);
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to load video project"));
  return res.json();
}

export async function listVideoVersions(projectId: string): Promise<VideoVersionSummaryDto[]> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/versions`);
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to list video versions"));
  return res.json();
}

export async function createVideoVersion(
  projectId: string,
  req: CreateVideoVersionRequest
): Promise<VideoVersionSummaryDto> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/versions`, {
    method: "POST",
    body: JSON.stringify(req),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to create video version"));
  return res.json();
}

export async function updateVideoVersion(
  projectId: string,
  versionId: string,
  req: UpdateVideoVersionRequest
): Promise<VideoVersionSummaryDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}`,
    {
      method: "PATCH",
      body: JSON.stringify(req),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to update video version"));
  return res.json();
}

export async function deleteVideoVersion(projectId: string, versionId: string): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}`,
    { method: "DELETE" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to delete video version"));
}

export async function updateVideoProject(
  projectId: string,
  req: UpdateVideoProjectRequest
): Promise<VideoProjectSummaryDto> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}`, {
    method: "PATCH",
    body: JSON.stringify(req),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to update video project"));
  return res.json();
}

export async function regenerateVideoMetadata(
  projectId: string,
  req?: RegenerateVideoMetadataRequest
): Promise<RegenerateVideoMetadataResponse> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/generate-metadata`, {
    method: "POST",
    body: JSON.stringify(req ?? {}),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to generate video metadata"));
  return res.json();
}

export async function regenerateVersionMetadata(
  projectId: string,
  versionId: string,
  req?: RegenerateVideoMetadataRequest
): Promise<RegenerateVideoMetadataResponse> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/generate-metadata`,
    {
      method: "POST",
      body: JSON.stringify(req ?? {}),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to generate version metadata"));
  return res.json();
}

export async function deleteVideoProject(projectId: string): Promise<void> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}`, {
    method: "DELETE",
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to delete video project"));
}

export async function updateVideoEdl(
  projectId: string,
  edl: VideoEdl,
  summary?: string
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/edl`, {
    method: "POST",
    body: JSON.stringify({ edl, summary }),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to update EDL"));
  return res.json();
}

export async function restoreVideoEdlRevision(
  projectId: string,
  revisionNumber: number
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/revisions/${revisionNumber}/restore`,
    { method: "POST" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to restore EDL revision"));
  return res.json();
}

export interface RebuildBaselineRequest {
  minWordGapSeconds?: number;
  leadPadMs?: number;
  trailPadMs?: number;
}

export async function rebuildVideoBaselineEdl(
  projectId: string,
  req?: RebuildBaselineRequest
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/rebuild-baseline`,
    {
      method: "POST",
      body: JSON.stringify(req ?? {}),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to rebuild baseline rough cut"));
  return res.json();
}

export async function updateVersionEdl(
  projectId: string,
  versionId: string,
  edl: VideoEdl,
  summary?: string
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/edl`,
    {
      method: "POST",
      body: JSON.stringify({ edl, summary }),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to update version EDL"));
  return res.json();
}

export async function restoreVersionEdlRevision(
  projectId: string,
  versionId: string,
  revisionNumber: number
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/revisions/${revisionNumber}/restore`,
    { method: "POST" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to restore version EDL revision"));
  return res.json();
}

export async function rebuildVersionBaselineEdl(
  projectId: string,
  versionId: string,
  req?: RebuildBaselineRequest
): Promise<VideoEdlRevisionDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/rebuild-baseline`,
    {
      method: "POST",
      body: JSON.stringify(req ?? {}),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to rebuild version rough cut"));
  return res.json();
}

export async function triggerVideoRender(
  projectId: string,
  revisionNumber?: number
): Promise<RenderQueuedResponse> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/render`, {
    method: "POST",
    body: JSON.stringify({ revisionNumber: revisionNumber ?? null }),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to start render"));
  return res.json();
}

export async function triggerVersionRender(
  projectId: string,
  versionId: string,
  revisionNumber?: number
): Promise<VersionRenderQueuedResponse> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/render`,
    {
      method: "POST",
      body: JSON.stringify({ revisionNumber: revisionNumber ?? null }),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to start version render"));
  return res.json();
}

export async function triggerBatchVideoRender(
  projectId: string,
  req?: BatchRenderRequest
): Promise<BatchRenderResponse> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/render-batch`, {
    method: "POST",
    body: JSON.stringify(req ?? {}),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to start batch render"));
  return res.json();
}

export async function createUploadSession(
  projectId: string,
  fileName: string,
  contentType: string,
  totalSizeBytes: number,
  clipTitle?: string | null
): Promise<UploadSessionResponse> {
  const res = await apiFetch("/api/videos/uploads/sessions", {
    method: "POST",
    body: JSON.stringify({
      projectId,
      fileName,
      contentType,
      totalSizeBytes,
      ...(clipTitle ? { clipTitle } : {}),
    }),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to create upload session"));
  return res.json();
}

export async function renameVideoClip(
  projectId: string,
  clipId: string,
  title: string
): Promise<VideoSourceClipDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/clips/${encodeURIComponent(clipId)}`,
    {
      method: "PATCH",
      body: JSON.stringify({ title }),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to rename clip"));
  return res.json();
}

export async function deleteVideoClip(projectId: string, clipId: string): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/clips/${encodeURIComponent(clipId)}`,
    { method: "DELETE" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to delete clip"));
}

export async function retryVideoClipIngest(
  projectId: string,
  clipId: string
): Promise<VideoSourceClipDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/clips/${encodeURIComponent(clipId)}/retry-ingest`,
    { method: "POST" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to retry clip ingest"));
  return res.json();
}

export async function getUploadSession(sessionId: string): Promise<UploadSessionResponse> {
  const res = await apiFetch(`/api/videos/uploads/sessions/${encodeURIComponent(sessionId)}`);
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to fetch upload session"));
  return res.json();
}

export async function uploadVideoChunk(
  sessionId: string,
  chunkIndex: number,
  chunkBlob: Blob,
  signal?: AbortSignal
): Promise<UploadChunkResult> {
  const res = await apiFetch(
    `/api/videos/uploads/sessions/${encodeURIComponent(sessionId)}/chunks/${chunkIndex}`,
    {
      method: "PUT",
      headers: { "Content-Type": "application/octet-stream" },
      body: chunkBlob,
      signal,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, `Failed uploading chunk ${chunkIndex}`));
  return res.json();
}

export async function completeUploadSession(
  sessionId: string,
  signal?: AbortSignal
): Promise<CompleteUploadResult> {
  const res = await apiFetch(
    `/api/videos/uploads/sessions/${encodeURIComponent(sessionId)}/complete`,
    {
      method: "POST",
      signal,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to finalize upload"));
  return res.json();
}

export async function getVideoChatHistory(projectId: string): Promise<VideoChatHistoryResponse> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/chat`);
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to load chat history"));
  return res.json();
}

export async function getVersionChatHistory(
  projectId: string,
  versionId: string
): Promise<VideoChatHistoryResponse> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/chat`
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to load version chat history"));
  return res.json();
}

async function consumeChatDataStream(
  res: Response,
  callbacks: StreamVideoChatCallbacks
): Promise<void> {
  if (!res.body) {
    callbacks.onDone?.();
    return;
  }

  const reader = res.body.getReader();
  const decoder = new TextDecoder();
  let buffer = "";

  const processLine = (rawLine: string) => {
    const line = rawLine.trim();
    if (!line) return;
    const colonIdx = line.indexOf(":");
    if (colonIdx <= 0) return;
    const prefix = line.slice(0, colonIdx);
    const payloadStr = line.slice(colonIdx + 1);
    try {
      const parsed = JSON.parse(payloadStr);
      if (prefix === "0" && typeof parsed === "string") {
        callbacks.onTextDelta?.(parsed);
      } else if (prefix === "9" && parsed) {
        callbacks.onToolCall?.(parsed.toolCallId ?? "", parsed.toolName ?? "", parsed.args ?? {});
      } else if (prefix === "a" && parsed) {
        callbacks.onToolResult?.(parsed.toolCallId ?? "", parsed.result);
      } else if (prefix === "d") {
        callbacks.onDone?.();
      }
    } catch {
    }
  };

  while (true) {
    const { done, value } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    let newlineIdx = buffer.indexOf("\n");
    while (newlineIdx >= 0) {
      const line = buffer.slice(0, newlineIdx);
      buffer = buffer.slice(newlineIdx + 1);
      processLine(line);
      newlineIdx = buffer.indexOf("\n");
    }
  }

  if (buffer.trim()) {
    processLine(buffer);
  }
  callbacks.onDone?.();
}

export async function streamVideoChat(
  projectId: string,
  message: string,
  callbacks: StreamVideoChatCallbacks,
  signal?: AbortSignal
): Promise<void> {
  const res = await apiFetch(`/api/videos/projects/${encodeURIComponent(projectId)}/chat`, {
    method: "POST",
    body: JSON.stringify({ message }),
    signal,
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to send chat message"));
  await consumeChatDataStream(res, callbacks);
}

export async function streamVersionChat(
  projectId: string,
  versionId: string,
  message: string,
  callbacks: StreamVideoChatCallbacks,
  signal?: AbortSignal
): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/chat`,
    {
      method: "POST",
      body: JSON.stringify({ message }),
      signal,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to send chat message"));
  await consumeChatDataStream(res, callbacks);
}

export async function answerVideoQuestions(
  projectId: string,
  batchId: string,
  answers: VideoAgentQuestionAnswer[],
  callbacks: StreamVideoChatCallbacks,
  signal?: AbortSignal
): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/questions/answer`,
    {
      method: "POST",
      body: JSON.stringify({ batchId, answers }),
      signal,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to submit question answers"));
  await consumeChatDataStream(res, callbacks);
}

export async function answerVersionQuestions(
  projectId: string,
  versionId: string,
  batchId: string,
  answers: VideoAgentQuestionAnswer[],
  callbacks: StreamVideoChatCallbacks,
  signal?: AbortSignal
): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/versions/${encodeURIComponent(versionId)}/questions/answer`,
    {
      method: "POST",
      body: JSON.stringify({ batchId, answers }),
      signal,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to submit question answers"));
  await consumeChatDataStream(res, callbacks);
}

export interface LinkMetadataPreviewDto {
  url: string;
  domain: string;
  siteName?: string | null;
  title?: string | null;
  description?: string | null;
  imageUrl?: string | null;
  publishedDate?: string | null;
  fetchSucceeded: boolean;
  warning?: string | null;
}

export interface RenderVideoLinkCardRequest {
  url: string;
  headline?: string | null;
  excerpt?: string | null;
  highlightQuote?: string | null;
  siteName?: string | null;
  publishedDate?: string | null;
  badge?: string | null;
  imageUrl?: string | null;
  layout?: LinkCardLayout;
  theme?: LinkCardTheme;
  title?: string | null;
  versionId?: string | null;
}

export async function fetchLinkMetadataPreview(url: string): Promise<LinkMetadataPreviewDto> {
  const res = await apiFetch("/api/videos/link-preview/fetch", {
    method: "POST",
    body: JSON.stringify({ url }),
  });
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to fetch link preview metadata"));
  return res.json();
}

export async function createVideoLinkCardAsset(
  projectId: string,
  request: RenderVideoLinkCardRequest
): Promise<VideoVisualAssetDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/assets/link-card`,
    {
      method: "POST",
      body: JSON.stringify(request),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to create link preview card"));
  return res.json();
}

export async function uploadVideoVisualAsset(
  projectId: string,
  file: File,
  title?: string,
  versionId?: string | null
): Promise<VideoVisualAssetDto> {
  const formData = new FormData();
  formData.append("file", file);
  if (title && title.trim()) {
    formData.append("title", title.trim());
  }
  if (versionId) {
    formData.append("versionId", versionId);
  }

  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/assets/upload`,
    {
      method: "POST",
      body: formData,
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to upload visual asset"));
  return res.json();
}

export async function deleteVideoVisualAsset(
  projectId: string,
  assetId: string
): Promise<void> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/assets/${encodeURIComponent(assetId)}`,
    { method: "DELETE" }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to delete visual asset"));
}

export interface MotionPresetFieldDto {
  name: string;
  label: string;
  type: "text" | "textarea" | "number" | "string_array" | "bar_items";
  required: boolean;
  placeholder?: string;
  description?: string;
}

export interface MotionPresetDto {
  id: string;
  name: string;
  description: string;
  defaultDurationSeconds: number;
  recommendedLayout: OverlayLayout;
  fields: MotionPresetFieldDto[];
}

export interface RenderVideoMotionGraphicRequest {
  presetId: string;
  props: Record<string, unknown>;
  title?: string | null;
  durationSeconds?: number | null;
  theme?: "dark" | "light";
  accentColor?: string | null;
  aspectRatio?: "16:9" | "9:16" | null;
  versionId?: string | null;
}

export async function listMotionPresets(): Promise<MotionPresetDto[]> {
  const res = await apiFetch("/api/videos/motion-presets");
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to list motion presets"));
  return res.json();
}

export async function createVideoMotionGraphicAsset(
  projectId: string,
  request: RenderVideoMotionGraphicRequest
): Promise<VideoVisualAssetDto> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/assets/motion-graphic`,
    {
      method: "POST",
      body: JSON.stringify(request),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to create motion graphic overlay"));
  return res.json();
}

export async function updateVideoSpeakerNames(
  projectId: string,
  speakerNames: Record<string, string>
): Promise<Record<string, string>> {
  const res = await apiFetch(
    `/api/videos/projects/${encodeURIComponent(projectId)}/speakers`,
    {
      method: "PATCH",
      body: JSON.stringify({ speakerNames }),
    }
  );
  if (!res.ok) throw new Error(await readErrorMessage(res, "Failed to update speaker names"));
  return res.json();
}
