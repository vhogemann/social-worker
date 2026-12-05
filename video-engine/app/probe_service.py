import json
import subprocess
from pathlib import Path
from typing import Optional
from .models import ProbeResponse


def _parse_fps(raw_fps: Optional[str]) -> float:
    if not raw_fps:
        return 30.0
    if "/" in raw_fps:
        num_s, den_s = raw_fps.split("/", 1)
        try:
            num = float(num_s)
            den = float(den_s)
            if den > 0:
                return round(num / den, 3)
        except ValueError:
            return 30.0
    try:
        val = float(raw_fps)
        return round(val, 3) if val > 0 else 30.0
    except ValueError:
        return 30.0


def _extract_rotation(video_stream: dict) -> int:
    tags = video_stream.get("tags") or {}
    raw_rotate = tags.get("rotate")
    if raw_rotate is not None:
        try:
            return int(round(float(raw_rotate)))
        except (ValueError, TypeError):
            pass

    for side_data in video_stream.get("side_data_list") or []:
        rot = side_data.get("rotation")
        if rot is not None:
            try:
                return int(round(float(rot)))
            except (ValueError, TypeError):
                pass

    return 0


def probe_video(file_path: Path) -> ProbeResponse:
    proc = subprocess.run(
        [
            "ffprobe",
            "-v",
            "quiet",
            "-print_format",
            "json",
            "-show_format",
            "-show_streams",
            str(file_path),
        ],
        capture_output=True,
        text=True,
        timeout=60,
        check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"ffprobe failed for {file_path.name}: {proc.stderr.strip()}")

    data = json.loads(proc.stdout or "{}")
    streams = data.get("streams") or []
    fmt = data.get("format") or {}

    video_stream = next((s for s in streams if s.get("codec_type") == "video"), None)
    if video_stream is None:
        raise RuntimeError(f"No video stream found in {file_path.name}")

    has_audio = any(s.get("codec_type") == "audio" for s in streams)

    raw_width = int(video_stream.get("width") or 0)
    raw_height = int(video_stream.get("height") or 0)
    rotation = _extract_rotation(video_stream)

    if abs(rotation) % 180 == 90:
        width, height = raw_height, raw_width
    else:
        width, height = raw_width, raw_height

    fps = _parse_fps(video_stream.get("avg_frame_rate") or video_stream.get("r_frame_rate"))

    duration_raw = fmt.get("duration") or video_stream.get("duration") or 0.0
    duration = round(float(duration_raw), 3)
    size_bytes = file_path.stat().st_size if file_path.exists() else int(fmt.get("size") or 0)

    return ProbeResponse(
        duration=duration,
        width=width,
        height=height,
        fps=fps,
        rotation=rotation,
        hasAudio=has_audio,
        codecName=video_stream.get("codec_name"),
        sizeBytes=size_bytes,
    )
