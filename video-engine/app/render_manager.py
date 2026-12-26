import os
import subprocess
import tempfile
import threading
import uuid
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from typing import Optional
from .ass_builder import build_ass_document
from .encoder import build_video_encoder_args, detect_h264_encoder
from .filtergraph_builder import build_render_filtergraph
from .models import RenderJobStatus, RenderRequest, RenderStartResponse
from .paths import relative_to_videos, resolve_video_path
from .probe_service import probe_video


def _is_video_overlay(path: Path) -> bool:
    return path.suffix.lower() in {".webm", ".mov", ".mp4"}


class RenderManager:
    def __init__(self) -> None:
        max_workers = max(1, int(os.getenv("MAX_CONCURRENT_RENDERS", "1")))
        self._executor = ThreadPoolExecutor(max_workers=max_workers)
        self._lock = threading.Lock()
        self._jobs: dict[str, RenderJobStatus] = {}

    def start_render(self, request: RenderRequest) -> RenderStartResponse:
        output_path = resolve_video_path(request.outputFilePath, must_exist=False)
        overlay_paths = [resolve_video_path(ov.filePath, must_exist=True) for ov in request.edl.overlays]

        source_paths: list[Path] = []
        source_clips_meta: list[tuple[str, bool]] = []
        seen_clip_ids: dict[str, int] = {}

        for seg in request.edl.segments:
            cid = seg.clipId or "__default__"
            if cid in seen_clip_ids:
                continue

            rel_path = request.sourceClips.get(cid) or request.sourceFilePath
            if not rel_path:
                raise ValueError(f"Missing source path for clip '{cid}'.")

            resolved = resolve_video_path(rel_path, must_exist=True)
            probe = probe_video(resolved)
            seen_clip_ids[cid] = len(source_paths)
            source_paths.append(resolved)
            source_clips_meta.append((cid, probe.hasAudio))

        any_has_audio = any(ha for _, ha in source_clips_meta)
        ass_content = build_ass_document(request.edl, request.captionCues)
        ass_path: Optional[Path] = None
        if ass_content is not None:
            with tempfile.NamedTemporaryFile(
                "w",
                prefix="sw_sub_",
                suffix=".ass",
                delete=False,
                encoding="utf-8",
            ) as tmp_ass:
                tmp_ass.write(ass_content)
                ass_path = Path(tmp_ass.name)

        try:
            filter_script, expected_duration = build_render_filtergraph(
                request.edl,
                any_has_audio,
                overlay_paths,
                source_clips=source_clips_meta,
                subtitle_ass_path=ass_path,
            )
            encoder = detect_h264_encoder(request.encoderOverride)
        except Exception:
            if ass_path is not None:
                ass_path.unlink(missing_ok=True)
            raise

        job_id = (request.jobId or "").strip() or uuid.uuid4().hex
        initial_status = RenderJobStatus(
            jobId=job_id,
            status="queued",
            progressPercent=0,
            encoder=encoder,
            outputPath=relative_to_videos(output_path),
        )
        with self._lock:
            self._jobs[job_id] = initial_status

        self._executor.submit(
            self._execute_render,
            job_id,
            source_paths,
            output_path,
            overlay_paths,
            filter_script,
            expected_duration,
            any_has_audio,
            encoder,
            request.encoderOverride,
            ass_path,
        )

        return RenderStartResponse(jobId=job_id, status="queued", encoder=encoder)

    def get_status(self, job_id: str) -> Optional[RenderJobStatus]:
        with self._lock:
            return self._jobs.get(job_id)

    def _update_job(self, job_id: str, **updates: object) -> None:
        with self._lock:
            current = self._jobs.get(job_id)
            if current is not None:
                self._jobs[job_id] = current.model_copy(update=updates)

    def _run_ffmpeg(
        self,
        job_id: str,
        source_paths: list[Path],
        output_path: Path,
        overlay_paths: list[Path],
        script_path: Path,
        expected_duration: float,
        has_audio: bool,
        encoder: str,
    ) -> tuple[int, str]:
        output_path.parent.mkdir(parents=True, exist_ok=True)
        cmd: list[str] = ["ffmpeg", "-y"]
        for src_path in source_paths:
            cmd.extend(["-i", str(src_path)])
        for ov_path in overlay_paths:
            if ov_path.suffix.lower() == ".webm":
                cmd.extend(["-c:v", "libvpx-vp9", "-i", str(ov_path)])
            elif _is_video_overlay(ov_path):
                cmd.extend(["-i", str(ov_path)])
            else:
                cmd.extend(["-loop", "1", "-i", str(ov_path)])

        cmd.extend(["-filter_complex_script", str(script_path), "-map", "[v_out]"])
        if has_audio:
            cmd.extend(["-map", "[a_out]"])

        cmd.extend(build_video_encoder_args(encoder, is_proxy=False))
        if has_audio:
            cmd.extend(["-c:a", "aac", "-b:a", "192k"])
        else:
            cmd.append("-an")

        cmd.extend(["-movflags", "+faststart", "-progress", "pipe:1", "-nostats", str(output_path)])

        proc = subprocess.Popen(
            cmd,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
        )

        if proc.stdout is not None:
            for line in proc.stdout:
                cleaned = line.strip()
                if cleaned.startswith("out_time_us=") and expected_duration > 0:
                    try:
                        us = int(cleaned.split("=", 1)[1])
                        pct = min(99, max(0, int((us / 1_000_000.0) / expected_duration * 100)))
                        self._update_job(job_id, progressPercent=pct)
                    except ValueError:
                        pass

        stderr_output = proc.stderr.read() if proc.stderr is not None else ""
        returncode = proc.wait()
        return returncode, stderr_output

    def _execute_render(
        self,
        job_id: str,
        source_paths: list[Path],
        output_path: Path,
        overlay_paths: list[Path],
        filter_script: str,
        expected_duration: float,
        has_audio: bool,
        encoder: str,
        encoder_override: Optional[str],
        ass_path: Optional[Path] = None,
    ) -> None:
        self._update_job(job_id, status="running", progressPercent=1)
        try:
            with tempfile.NamedTemporaryFile("w", suffix=".ffscript", delete=False, encoding="utf-8") as tmp:
                tmp.write(filter_script)
                script_path = Path(tmp.name)

            try:
                rc, stderr = self._run_ffmpeg(
                    job_id,
                    source_paths,
                    output_path,
                    overlay_paths,
                    script_path,
                    expected_duration,
                    has_audio,
                    encoder,
                )
                if rc != 0 and encoder == "h264_nvenc" and encoder_override != "nvenc":
                    self._update_job(job_id, encoder="libx264", progressPercent=1)
                    rc, stderr = self._run_ffmpeg(
                        job_id,
                        source_paths,
                        output_path,
                        overlay_paths,
                        script_path,
                        expected_duration,
                        has_audio,
                        "libx264",
                    )

                if rc != 0:
                    raise RuntimeError(f"FFmpeg render failed (exit {rc}): {stderr[-600:]}")
            finally:
                script_path.unlink(missing_ok=True)
                if ass_path is not None:
                    ass_path.unlink(missing_ok=True)

            out_probe = probe_video(output_path)
            self._update_job(
                job_id,
                status="completed",
                progressPercent=100,
                outputDurationSeconds=out_probe.duration,
            )
        except Exception as exc:
            self._update_job(job_id, status="failed", error=str(exc))
