import { describe, it, expect, vi, beforeEach } from "vitest";
import { uploadVideoResumable, type ResumableUploadClient } from "./ResumableVideoUploader";

describe("ResumableVideoUploader", () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it("uploads chunks with retry and clears resume state on completion", async () => {
    const data = new Uint8Array(25);
    const file = new File([data], "take1.mp4", { type: "video/mp4", lastModified: 12345 });

    let chunk1Attempts = 0;
    const client: ResumableUploadClient = {
      createUploadSession: vi.fn().mockResolvedValue({
        id: "sess-1",
        projectId: "proj-1",
        fileName: "take1.mp4",
        contentType: "video/mp4",
        totalSizeBytes: 25,
        chunkSizeBytes: 10,
        totalChunks: 3,
        receivedChunks: [],
        status: "Active",
        createdAt: "",
        updatedAt: "",
        expiresAt: "",
      }),
      getUploadSession: vi.fn(),
      uploadVideoChunk: vi.fn().mockImplementation(async (_sid, idx) => {
        if (idx === 1 && chunk1Attempts === 0) {
          chunk1Attempts++;
          throw new Error("Transient 502");
        }
        return { session: {} as never, chunkIndex: idx, chunkBytesWritten: 10 };
      }),
      completeUploadSession: vi.fn().mockResolvedValue({
        session: {} as never,
        rawVideoPath: "projects/proj-1/raw.mp4",
        ingestTaskId: "task-1",
      }),
    };

    const progressPercents: number[] = [];
    const res = await uploadVideoResumable({
      projectId: "proj-1",
      file,
      retryBaseDelayMs: 1,
      onProgress: (p) => progressPercents.push(p.percent),
      client,
    });

    expect(res.ingestTaskId).toBe("task-1");
    expect(client.uploadVideoChunk).toHaveBeenCalledTimes(4);
    expect(progressPercents[progressPercents.length - 1]).toBe(100);
    const resumeMap = JSON.parse(localStorage.getItem("sw_video_upload_resume_v1") || "{}");
    expect(Object.keys(resumeMap)).toHaveLength(0);
  });

  it("resumes an active session and skips already uploaded chunks", async () => {
    const file = new File([new Uint8Array(25)], "resume.mp4", { type: "video/mp4", lastModified: 999 });
    localStorage.setItem(
      "sw_video_upload_resume_v1",
      JSON.stringify({
        [`resume.mp4:25:999`]: { sessionId: "sess-resumed", projectId: "proj-2" },
      })
    );

    const uploadedIndices: number[] = [];
    const client: ResumableUploadClient = {
      createUploadSession: vi.fn(),
      getUploadSession: vi.fn().mockResolvedValue({
        id: "sess-resumed",
        projectId: "proj-2",
        fileName: "resume.mp4",
        contentType: "video/mp4",
        totalSizeBytes: 25,
        chunkSizeBytes: 10,
        totalChunks: 3,
        receivedChunks: [0, 1],
        status: "Active",
        createdAt: "",
        updatedAt: "",
        expiresAt: "",
      }),
      uploadVideoChunk: vi.fn().mockImplementation(async (_sid, idx) => {
        uploadedIndices.push(idx);
        return { session: {} as never, chunkIndex: idx, chunkBytesWritten: 5 };
      }),
      completeUploadSession: vi.fn().mockResolvedValue({
        session: {} as never,
        rawVideoPath: "projects/proj-2/raw.mp4",
        ingestTaskId: "task-2",
      }),
    };

    await uploadVideoResumable({
      projectId: "proj-2",
      file,
      retryBaseDelayMs: 1,
      client,
    });

    expect(client.createUploadSession).not.toHaveBeenCalled();
    expect(uploadedIndices).toEqual([2]);
    expect(client.completeUploadSession).toHaveBeenCalledWith("sess-resumed", undefined);
  });
});
