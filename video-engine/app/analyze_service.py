import array
import re
import subprocess
import wave
from pathlib import Path
from typing import Optional
from .encoder import build_video_encoder_args, detect_h264_encoder
from .models import AnalyzeRequest, AnalyzeResponse, SilenceInterval
from .paths import relative_to_videos, resolve_video_path
from .probe_service import probe_video

_SILENCE_START_RE = re.compile(r"silence_start:\s*([0-9.eE+-]+)")
_SILENCE_END_RE = re.compile(r"silence_end:\s*([0-9.eE+-]+)\s*\|\s*silence_duration:\s*([0-9.eE+-]+)")


def extract_audio_wav(source: Path, dest: Path) -> None:
    dest.parent.mkdir(parents=True, exist_ok=True)
    proc = subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-i",
            str(source),
            "-vn",
            "-ac",
            "1",
            "-ar",
            "16000",
            "-c:a",
            "pcm_s16le",
            str(dest),
        ],
        capture_output=True,
        text=True,
        timeout=600,
        check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"Audio extraction failed: {proc.stderr[-500:]}")


def detect_silences(
    audio_path: Path,
    noise_db: float,
    min_duration: float,
    total_duration: float,
) -> list[SilenceInterval]:
    proc = subprocess.run(
        [
            "ffmpeg",
            "-i",
            str(audio_path),
            "-af",
            f"highpass=f=140,highpass=f=140,lowpass=f=3400,afftdn=nr=16:nf=-32,silencedetect=noise={noise_db}dB:d={min_duration}",
            "-f",
            "null",
            "-",
        ],
        capture_output=True,
        text=True,
        timeout=300,
        check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"Silence detection failed: {proc.stderr[-500:]}")

    intervals: list[SilenceInterval] = []
    open_start: Optional[float] = None

    for line in proc.stderr.splitlines():
        start_match = _SILENCE_START_RE.search(line)
        if start_match:
            open_start = float(start_match.group(1))
            continue

        end_match = _SILENCE_END_RE.search(line)
        if end_match:
            end_val = float(end_match.group(1))
            dur_val = float(end_match.group(2))
            start_val = open_start if open_start is not None else max(0.0, end_val - dur_val)
            intervals.append(
                SilenceInterval(
                    start=round(start_val, 3),
                    end=round(end_val, 3),
                    duration=round(dur_val, 3),
                )
            )
            open_start = None

    if open_start is not None and total_duration > open_start:
        intervals.append(
            SilenceInterval(
                start=round(open_start, 3),
                end=round(total_duration, 3),
                duration=round(total_duration - open_start, 3),
            )
        )

    return intervals


def compute_waveform_peaks(wav_path: Path, samples_per_second: int) -> list[float]:
    if not wav_path.exists():
        return []

    with wave.open(str(wav_path), "rb") as wav_file:
        sample_rate = wav_file.getframerate()
        n_channels = wav_file.getnchannels()
        sampwidth = wav_file.getsampwidth()
        total_frames = wav_file.getnframes()

        if total_frames == 0 or sample_rate <= 0 or sampwidth != 2:
            return []

        bucket_frames = max(1, int(sample_rate / samples_per_second))
        peaks: list[float] = []

        while True:
            raw = wav_file.readframes(bucket_frames)
            if not raw:
                break
            samples = array.array("h")
            samples.frombytes(raw)
            if n_channels > 1:
                samples = samples[::n_channels]
            peak = max((abs(s) for s in samples), default=0)
            peaks.append(round(min(1.0, peak / 32768.0), 3))

        return peaks


def generate_proxy(
    source: Path,
    dest: Path,
    has_audio: bool,
    max_height: int,
    encoder: str,
) -> None:
    dest.parent.mkdir(parents=True, exist_ok=True)
    vf = f"scale=-2:'min(ih,{max_height})',pad=ceil(iw/2)*2:ceil(ih/2)*2"

    def _run(selected_encoder: str) -> subprocess.CompletedProcess[str]:
        cmd = [
            "ffmpeg",
            "-y",
            "-i",
            str(source),
            "-vf",
            vf,
            *build_video_encoder_args(selected_encoder, is_proxy=True),
            "-g",
            "15",
            "-keyint_min",
            "15",
            "-movflags",
            "+faststart",
        ]
        if has_audio:
            cmd.extend(["-c:a", "aac", "-b:a", "128k"])
        else:
            cmd.append("-an")
        cmd.append(str(dest))
        return subprocess.run(cmd, capture_output=True, text=True, timeout=1800, check=False)

    proc = _run(encoder)
    if proc.returncode != 0 and encoder == "h264_nvenc":
        proc = _run("libx264")
    if proc.returncode != 0:
        raise RuntimeError(f"Proxy generation failed: {proc.stderr[-500:]}")


def analyze_video(request: AnalyzeRequest) -> AnalyzeResponse:
    source_path = resolve_video_path(request.filePath, must_exist=True)
    audio_path = resolve_video_path(request.audioOutputPath, must_exist=False)
    proxy_path = resolve_video_path(request.proxyOutputPath, must_exist=False)

    probe = probe_video(source_path)
    encoder = detect_h264_encoder()

    generate_proxy(source_path, proxy_path, probe.hasAudio, request.proxyMaxHeight, encoder)

    silence_intervals: list[SilenceInterval] = []
    waveform_peaks: list[float] = []

    if probe.hasAudio:
        extract_audio_wav(source_path, audio_path)
        silence_intervals = detect_silences(
            audio_path,
            request.silenceNoiseDb,
            request.silenceMinDuration,
            probe.duration,
        )
        waveform_peaks = compute_waveform_peaks(audio_path, request.waveformSamplesPerSecond)

    return AnalyzeResponse(
        probe=probe,
        audioPath=relative_to_videos(audio_path) if audio_path.exists() else "",
        proxyPath=relative_to_videos(proxy_path),
        silenceIntervals=silence_intervals,
        waveformPeaks=waveform_peaks,
    )
