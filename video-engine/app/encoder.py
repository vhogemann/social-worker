import os
import subprocess
from functools import lru_cache
from typing import Optional


@lru_cache(maxsize=1)
def _probe_nvenc_usable() -> bool:
    try:
        encoders_proc = subprocess.run(
            ["ffmpeg", "-hide_banner", "-encoders"],
            capture_output=True,
            text=True,
            timeout=10,
            check=False,
        )
        if encoders_proc.returncode != 0 or "h264_nvenc" not in encoders_proc.stdout:
            return False

        test_proc = subprocess.run(
            [
                "ffmpeg",
                "-y",
                "-f",
                "lavfi",
                "-i",
                "testsrc=duration=0.1:size=320x240:rate=10",
                "-c:v",
                "h264_nvenc",
                "-f",
                "null",
                "-",
            ],
            capture_output=True,
            text=True,
            timeout=15,
            check=False,
        )
        return test_proc.returncode == 0
    except Exception:
        return False


def detect_h264_encoder(preferred: Optional[str] = None) -> str:
    mode = (preferred or os.getenv("FFMPEG_ENCODER", "auto")).strip().lower()
    if mode == "cpu":
        return "libx264"
    if _probe_nvenc_usable():
        return "h264_nvenc"
    return "libx264"


def build_video_encoder_args(encoder: str, is_proxy: bool = False) -> list[str]:
    if encoder == "h264_nvenc":
        if is_proxy:
            return ["-c:v", "h264_nvenc", "-preset", "p2", "-cq", "28", "-pix_fmt", "yuv420p"]
        return ["-c:v", "h264_nvenc", "-preset", "p4", "-cq", "23", "-pix_fmt", "yuv420p"]

    if is_proxy:
        return ["-c:v", "libx264", "-preset", "veryfast", "-crf", "26", "-pix_fmt", "yuv420p"]
    return ["-c:v", "libx264", "-preset", "medium", "-crf", "20", "-pix_fmt", "yuv420p"]
