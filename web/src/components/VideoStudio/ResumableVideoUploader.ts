import {
  completeUploadSession,
  createUploadSession,
  getUploadSession,
  uploadVideoChunk,
  type CompleteUploadResult,
  type UploadSessionResponse,
} from "../../api/videos";

const STORAGE_KEY = "sw_video_upload_resume_v1";
const DEFAULT_MAX_RETRIES = 3;
const DEFAULT_RETRY_DELAY_MS = 500;

interface StoredResumeEntry {
  sessionId: string;
  projectId: string;
}

export interface UploadProgressInfo {
  sessionId: string;
  uploadedChunks: number;
  totalChunks: number;
  uploadedBytes: number;
  totalBytes: number;
  percent: number;
}

export interface ResumableUploadClient {
  createUploadSession: typeof createUploadSession;
  getUploadSession: typeof getUploadSession;
  uploadVideoChunk: typeof uploadVideoChunk;
  completeUploadSession: typeof completeUploadSession;
}

export interface ResumableUploadOptions {
  projectId: string;
  file: File;
  clipTitle?: string;
  signal?: AbortSignal;
  retryBaseDelayMs?: number;
  maxRetries?: number;
  onProgress?: (progress: UploadProgressInfo) => void;
  client?: ResumableUploadClient;
}

function getFileSignature(file: File): string {
  return `${file.name}:${file.size}:${file.lastModified}`;
}

function readResumeMap(): Record<string, StoredResumeEntry> {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) return {};
    const parsed = JSON.parse(raw);
    return parsed && typeof parsed === "object" ? parsed : {};
  } catch {
    return {};
  }
}

function writeResumeEntry(signature: string, entry: StoredResumeEntry): void {
  try {
    const map = readResumeMap();
    map[signature] = entry;
    localStorage.setItem(STORAGE_KEY, JSON.stringify(map));
  } catch {
  }
}

function removeResumeEntry(signature: string): void {
  try {
    const map = readResumeMap();
    delete map[signature];
    localStorage.setItem(STORAGE_KEY, JSON.stringify(map));
  } catch {
  }
}

async function acquireWakeLock(): Promise<WakeLockSentinel | null> {
  try {
    if (typeof navigator !== "undefined" && navigator.wakeLock?.request) {
      return await navigator.wakeLock.request("screen");
    }
  } catch {
  }
  return null;
}

function sleep(ms: number, signal?: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(new DOMException("Aborted", "AbortError"));
      return;
    }
    const timer = setTimeout(() => {
      signal?.removeEventListener("abort", onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(new DOMException("Aborted", "AbortError"));
    };
    signal?.addEventListener("abort", onAbort, { once: true });
  });
}

export async function uploadVideoResumable(
  options: ResumableUploadOptions
): Promise<CompleteUploadResult> {
  const {
    projectId,
    file,
    clipTitle,
    signal,
    retryBaseDelayMs = DEFAULT_RETRY_DELAY_MS,
    maxRetries = DEFAULT_MAX_RETRIES,
    onProgress,
    client = {
      createUploadSession,
      getUploadSession,
      uploadVideoChunk,
      completeUploadSession,
    },
  } = options;

  const signature = getFileSignature(file);
  const existing = readResumeMap()[signature];

  let session: UploadSessionResponse | null = null;
  if (existing && existing.projectId === projectId) {
    try {
      const candidate = await client.getUploadSession(existing.sessionId);
      if (candidate.status === "Active") {
        session = candidate;
      }
    } catch {
      session = null;
    }
  }

  if (!session) {
    session = clipTitle
      ? await client.createUploadSession(
          projectId,
          file.name,
          file.type || "video/mp4",
          file.size,
          clipTitle
        )
      : await client.createUploadSession(
          projectId,
          file.name,
          file.type || "video/mp4",
          file.size
        );
    writeResumeEntry(signature, { sessionId: session.id, projectId });
  }

  const receivedSet = new Set<number>(session.receivedChunks || []);
  const chunkSize = session.chunkSizeBytes;
  const totalChunks = session.totalChunks;

  const emitProgress = () => {
    const uploadedChunks = receivedSet.size;
    const uploadedBytes = Math.min(file.size, uploadedChunks * chunkSize);
    const percent =
      totalChunks > 0 ? Math.min(100, Math.round((uploadedChunks / totalChunks) * 100)) : 100;
    onProgress?.({
      sessionId: session!.id,
      uploadedChunks,
      totalChunks,
      uploadedBytes,
      totalBytes: file.size,
      percent,
    });
  };

  emitProgress();

  const wakeLock = await acquireWakeLock();
  try {
    for (let idx = 0; idx < totalChunks; idx++) {
      if (receivedSet.has(idx)) {
        continue;
      }

      if (signal?.aborted) {
        throw new DOMException("Upload cancelled", "AbortError");
      }

      const start = idx * chunkSize;
      const end = Math.min(file.size, start + chunkSize);
      const blob = file.slice(start, end);

      let attempt = 0;
      while (true) {
        try {
          await client.uploadVideoChunk(session.id, idx, blob, signal);
          receivedSet.add(idx);
          emitProgress();
          break;
        } catch (err) {
          if (signal?.aborted || (err instanceof Error && err.name === "AbortError")) {
            throw err;
          }
          attempt++;
          if (attempt > maxRetries) {
            throw err;
          }
          await sleep(retryBaseDelayMs * Math.pow(2, attempt - 1), signal);
        }
      }
    }

    const result = await client.completeUploadSession(session.id, signal);
    removeResumeEntry(signature);
    return result;
  } finally {
    try {
      await wakeLock?.release();
    } catch {
    }
  }
}
