import os
from pathlib import Path
from fastapi import HTTPException


def get_videos_dir() -> Path:
    return Path(os.getenv("VIDEOS_DIR", "/videos"))


def resolve_video_path(raw_path: str, must_exist: bool = False) -> Path:
    cleaned = (raw_path or "").strip()
    if not cleaned:
        raise HTTPException(status_code=400, detail="File path is required.")

    base = get_videos_dir().resolve()
    candidate = Path(cleaned)
    if not candidate.is_absolute():
        candidate = base / candidate

    try:
        resolved = candidate.resolve()
        resolved.relative_to(base)
    except Exception as exc:
        raise HTTPException(status_code=400, detail=f"Invalid path outside videos directory: {exc}") from exc

    if must_exist and not resolved.is_file():
        raise HTTPException(status_code=404, detail=f"File not found: {raw_path}")

    return resolved


def relative_to_videos(path: Path) -> str:
    base = get_videos_dir().resolve()
    return str(path.resolve().relative_to(base)).replace("\\", "/")
