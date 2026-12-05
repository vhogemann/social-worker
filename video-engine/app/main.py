from fastapi import FastAPI, HTTPException
from .analyze_service import analyze_video
from .encoder import detect_h264_encoder
from .models import (
    AnalyzeRequest,
    AnalyzeResponse,
    HealthResponse,
    ProbeRequest,
    ProbeResponse,
    RenderJobStatus,
    RenderRequest,
    RenderStartResponse,
)
from .paths import resolve_video_path
from .probe_service import probe_video
from .render_manager import RenderManager

app = FastAPI(title="social-worker-video-engine")
_render_manager = RenderManager()


@app.get("/health", response_model=HealthResponse)
@app.post("/health", response_model=HealthResponse)
def health() -> HealthResponse:
    return HealthResponse(status="ok", encoder=detect_h264_encoder(), version="1.0.0")


@app.post("/probe", response_model=ProbeResponse)
def probe(request: ProbeRequest) -> ProbeResponse:
    path = resolve_video_path(request.filePath, must_exist=True)
    try:
        return probe_video(path)
    except Exception as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc


@app.post("/analyze", response_model=AnalyzeResponse)
def analyze(request: AnalyzeRequest) -> AnalyzeResponse:
    try:
        return analyze_video(request)
    except HTTPException:
        raise
    except Exception as exc:
        raise HTTPException(status_code=422, detail=str(exc)) from exc


@app.post("/render", response_model=RenderStartResponse, status_code=202)
def start_render(request: RenderRequest) -> RenderStartResponse:
    try:
        return _render_manager.start_render(request)
    except HTTPException:
        raise
    except ValueError as exc:
        raise HTTPException(status_code=400, detail=str(exc)) from exc
    except Exception as exc:
        raise HTTPException(status_code=500, detail=str(exc)) from exc


@app.get("/render/{job_id}", response_model=RenderJobStatus)
def get_render_status(job_id: str) -> RenderJobStatus:
    status = _render_manager.get_status(job_id)
    if status is None:
        raise HTTPException(status_code=404, detail=f"Render job '{job_id}' not found.")
    return status
