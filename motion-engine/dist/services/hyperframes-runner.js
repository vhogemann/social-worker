import { execFile } from "node:child_process";
import fs from "node:fs/promises";
import os from "node:os";
import path from "node:path";
import { promisify } from "node:util";
import { createRenderJob, executeRenderJob } from "@hyperframes/producer";
import { buildPresetHtml } from "../presets/index.js";
import { resolveSafeVideoPath } from "./paths.js";
const execFileAsync = promisify(execFile);
class AsyncMutex {
    maxConcurrency;
    queue = [];
    active = 0;
    constructor(maxConcurrency) {
        this.maxConcurrency = maxConcurrency;
    }
    async run(fn) {
        if (this.active >= this.maxConcurrency) {
            await new Promise((resolve) => {
                this.queue.push(resolve);
            });
        }
        this.active++;
        try {
            return await fn();
        }
        finally {
            this.active--;
            const next = this.queue.shift();
            if (next)
                next();
        }
    }
}
async function resolveGsapScriptPath() {
    const candidates = [
        path.resolve(process.cwd(), "node_modules/gsap/dist/gsap.min.js"),
        path.resolve("/app/node_modules/gsap/dist/gsap.min.js"),
    ];
    for (const c of candidates) {
        try {
            await fs.access(c);
            return c;
        }
        catch {
        }
    }
    throw new Error("Bundled gsap.min.js not found in node_modules.");
}
async function probeMediaDuration(filePath, fallback) {
    try {
        const { stdout } = await execFileAsync("ffprobe", [
            "-v",
            "error",
            "-show_entries",
            "format=duration",
            "-of",
            "default=noprint_wrappers=1:nokey=1",
            filePath,
        ]);
        const parsed = Number.parseFloat(stdout.trim());
        return Number.isFinite(parsed) && parsed > 0 ? Math.round(parsed * 1000) / 1000 : fallback;
    }
    catch {
        return fallback;
    }
}
async function extractPosterPng(webmPath, posterPath, durationSeconds) {
    await fs.mkdir(path.dirname(posterPath), { recursive: true });
    const seekPoints = [
        Math.min(Math.max(0.4, durationSeconds * 0.55), Math.max(0.4, durationSeconds - 0.5)),
        0.5,
        0.0,
    ];
    for (const ss of seekPoints) {
        try {
            await execFileAsync("ffmpeg", [
                "-y",
                "-c:v",
                "libvpx-vp9",
                "-ss",
                ss.toFixed(2),
                "-i",
                webmPath,
                "-frames:v",
                "1",
                posterPath,
            ]);
            const stat = await fs.stat(posterPath);
            if (stat.size > 0) {
                return;
            }
        }
        catch {
        }
    }
    throw new Error("Failed extracting poster PNG from rendered WebM overlay.");
}
export class HyperFramesMotionRenderer {
    mutex;
    constructor(maxConcurrency = Math.max(1, Number.parseInt(process.env.MAX_CONCURRENT_RENDERS || "1", 10) || 1)) {
        this.mutex = new AsyncMutex(maxConcurrency);
    }
    async renderPreset(request) {
        const outputFullPath = resolveSafeVideoPath(request.outputRelativePath);
        const posterFullPath = resolveSafeVideoPath(request.posterRelativePath);
        const { html, width, height } = buildPresetHtml({
            presetId: request.presetId,
            aspectRatio: request.aspectRatio,
            durationSeconds: request.durationSeconds,
            theme: request.theme,
            accentColor: request.accentColor,
            props: request.props,
        });
        return this.mutex.run(async () => {
            const workDir = await fs.mkdtemp(path.join(os.tmpdir(), "motion-engine-"));
            try {
                const gsapSrc = await resolveGsapScriptPath();
                await fs.copyFile(gsapSrc, path.join(workDir, "gsap.min.js"));
                await fs.writeFile(path.join(workDir, "index.html"), html, "utf-8");
                const tempWebmPath = path.join(workDir, "overlay.webm");
                const job = createRenderJob({
                    fps: request.fps,
                    quality: "standard",
                    format: "webm",
                    workers: 1,
                    maxRenderMs: 90_000,
                    hdrMode: "force-sdr",
                    strictness: "best-effort",
                });
                await executeRenderJob(job, workDir, tempWebmPath);
                const actualDuration = await probeMediaDuration(tempWebmPath, request.durationSeconds);
                await fs.mkdir(path.dirname(outputFullPath), { recursive: true });
                await fs.copyFile(tempWebmPath, outputFullPath);
                await extractPosterPng(outputFullPath, posterFullPath, actualDuration);
                return {
                    outputPath: request.outputRelativePath,
                    posterPath: request.posterRelativePath,
                    width,
                    height,
                    durationSeconds: actualDuration,
                    mimeType: "video/webm",
                };
            }
            finally {
                await fs.rm(workDir, { recursive: true, force: true }).catch(() => undefined);
            }
        });
    }
}
