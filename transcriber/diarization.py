import array
import logging
import os
import subprocess
import tarfile
import tempfile
import threading
import wave
from dataclasses import dataclass
from pathlib import Path
from typing import Optional

import requests

logger = logging.getLogger("transcriber.diarization")

DIARIZATION_ENGINE = os.getenv("DIARIZATION_ENGINE", "sherpa").strip().lower()
DIARIZATION_CACHE_DIR = Path(os.getenv("DIARIZATION_CACHE_DIR", "/root/.cache/whisper/diarization"))
DIARIZATION_CLUSTER_THRESHOLD = float(os.getenv("DIARIZATION_CLUSTER_THRESHOLD", "0.55"))
PYANNOTE_MODEL = os.getenv("PYANNOTE_MODEL", "pyannote/speaker-diarization-community-1").strip()
HF_TOKEN = os.getenv("HF_TOKEN", "").strip()

SHERPA_SEGMENTATION_URL = (
    "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
    "speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2"
)
SHERPA_SEGMENTATION_DIR = "sherpa-onnx-pyannote-segmentation-3-0"
SHERPA_SEGMENTATION_MODEL_REL = f"{SHERPA_SEGMENTATION_DIR}/model.onnx"

SHERPA_EMBEDDING_URL = (
    "https://github.com/k2-fsa/sherpa-onnx/releases/download/"
    "speaker-recongition-models/3dspeaker_speech_eres2net_base_sv_zh-cn_3dspeaker_16k.onnx"
)
SHERPA_EMBEDDING_FILENAME = "3dspeaker_speech_eres2net_base_sv_zh-cn_3dspeaker_16k.onnx"


@dataclass(frozen=True)
class SpeakerTurn:
    start: float
    end: float
    speaker: str


def get_active_engine() -> str:
    return os.getenv("DIARIZATION_ENGINE", DIARIZATION_ENGINE).strip().lower()


def _download_file(url: str, destination: Path) -> None:
    destination.parent.mkdir(parents=True, exist_ok=True)
    tmp_path = destination.with_suffix(destination.suffix + ".part")
    with requests.get(url, stream=True, timeout=300) as resp:
        resp.raise_for_status()
        with open(tmp_path, "wb") as handle:
            for chunk in resp.iter_content(chunk_size=1024 * 256):
                if chunk:
                    handle.write(chunk)
    tmp_path.replace(destination)


def _convert_to_16k_mono_wav(input_path: Path, output_path: Path) -> None:
    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-v",
            "error",
            "-i",
            str(input_path),
            "-ac",
            "1",
            "-ar",
            "16000",
            "-sample_fmt",
            "s16",
            "-f",
            "wav",
            str(output_path),
        ],
        check=True,
    )


def _read_pcm16_wav_as_float32(wav_path: Path) -> list[float]:
    with wave.open(str(wav_path), "rb") as wf:
        if wf.getsampwidth() != 2:
            raise ValueError(f"Expected 16-bit PCM WAV, got sample width {wf.getsampwidth()}.")
        raw = wf.readframes(wf.getnframes())
    pcm = array.array("h")
    pcm.frombytes(raw)
    if len(pcm) == 0:
        return []
    return [sample / 32768.0 for sample in pcm]


class SherpaOnnxDiarizer:
    def __init__(self, cache_dir: Optional[Path] = None, threshold: Optional[float] = None) -> None:
        self._cache_dir = cache_dir or DIARIZATION_CACHE_DIR
        self._default_threshold = threshold if threshold is not None else DIARIZATION_CLUSTER_THRESHOLD
        self._download_lock = threading.Lock()
        self._instance_lock = threading.Lock()
        self._instances: dict[tuple[int, float], object] = {}

    def _ensure_models(self) -> tuple[Path, Path]:
        seg_model = self._cache_dir / SHERPA_SEGMENTATION_MODEL_REL
        emb_model = self._cache_dir / SHERPA_EMBEDDING_FILENAME
        if seg_model.is_file() and emb_model.is_file():
            return seg_model, emb_model

        with self._download_lock:
            if not seg_model.is_file():
                self._cache_dir.mkdir(parents=True, exist_ok=True)
                archive_path = self._cache_dir / "pyannote-seg.tar.bz2"
                logger.info("Downloading sherpa-onnx segmentation model to %s", archive_path)
                _download_file(SHERPA_SEGMENTATION_URL, archive_path)
                try:
                    with tarfile.open(archive_path, "r:bz2") as tar:
                        tar.extractall(path=self._cache_dir)
                finally:
                    if archive_path.exists():
                        archive_path.unlink()

            if not emb_model.is_file():
                logger.info("Downloading sherpa-onnx embedding model to %s", emb_model)
                _download_file(SHERPA_EMBEDDING_URL, emb_model)

        if not seg_model.is_file() or not emb_model.is_file():
            raise RuntimeError("Failed to prepare sherpa-onnx diarization model files.")
        return seg_model, emb_model

    def _get_diarizer(self, num_speakers: Optional[int]) -> object:
        import sherpa_onnx

        num_clusters = int(num_speakers) if num_speakers and num_speakers > 0 else -1
        threshold = float(self._default_threshold)
        key = (num_clusters, round(threshold, 3))

        with self._instance_lock:
            cached = self._instances.get(key)
            if cached is not None:
                return cached

            seg_model, emb_model = self._ensure_models()
            config = sherpa_onnx.OfflineSpeakerDiarizationConfig(
                segmentation=sherpa_onnx.OfflineSpeakerSegmentationModelConfig(
                    pyannote=sherpa_onnx.OfflineSpeakerSegmentationPyannoteModelConfig(
                        model=str(seg_model)
                    )
                ),
                embedding=sherpa_onnx.SpeakerEmbeddingExtractorConfig(
                    model=str(emb_model)
                ),
                clustering=sherpa_onnx.FastClusteringConfig(
                    num_clusters=num_clusters,
                    threshold=threshold,
                ),
            )
            if not config.validate():
                raise ValueError(f"Invalid sherpa-onnx diarization configuration for key={key}.")

            diarizer = sherpa_onnx.OfflineSpeakerDiarization(config)
            self._instances[key] = diarizer
            return diarizer

    def diarize(self, audio_path: Path, num_speakers: Optional[int] = None) -> list[SpeakerTurn]:
        diarizer = self._get_diarizer(num_speakers)
        with tempfile.TemporaryDirectory(prefix="sw-diar-") as tmp_dir:
            wav_path = Path(tmp_dir) / "audio_16k.wav"
            _convert_to_16k_mono_wav(audio_path, wav_path)
            samples = _read_pcm16_wav_as_float32(wav_path)
            if not samples:
                return []
            raw_result = diarizer.process(samples)
            raw_segments = (
                raw_result.sort_by_start_time()
                if hasattr(raw_result, "sort_by_start_time")
                else raw_result
            )

        turns: list[SpeakerTurn] = []
        for seg in raw_segments:
            start = float(getattr(seg, "start", 0.0))
            end = float(getattr(seg, "end", start))
            speaker_idx = int(getattr(seg, "speaker", 0))
            if end > start:
                turns.append(SpeakerTurn(start=round(start, 3), end=round(end, 3), speaker=f"SPEAKER_{speaker_idx:02d}"))

        turns.sort(key=lambda t: (t.start, t.end))
        return turns


class PyannoteDiarizer:
    def __init__(self, model_id: Optional[str] = None, token: Optional[str] = None) -> None:
        self._model_id = model_id or PYANNOTE_MODEL
        self._token = token if token is not None else HF_TOKEN
        self._pipeline = None
        self._lock = threading.Lock()

    def _get_pipeline(self):
        if not self._token:
            raise RuntimeError("HF_TOKEN is required when DIARIZATION_ENGINE=pyannote.")

        with self._lock:
            if self._pipeline is None:
                import torch
                from pyannote.audio import Pipeline

                pipeline = Pipeline.from_pretrained(self._model_id, token=self._token)
                if torch.cuda.is_available():
                    pipeline.to(torch.device("cuda"))
                self._pipeline = pipeline
            return self._pipeline

    def diarize(self, audio_path: Path, num_speakers: Optional[int] = None) -> list[SpeakerTurn]:
        pipeline = self._get_pipeline()
        kwargs = {}
        if num_speakers and num_speakers > 0:
            kwargs["num_speakers"] = int(num_speakers)

        output = pipeline(str(audio_path), **kwargs)
        annotation = getattr(output, "exclusive_speaker_diarization", None)
        if annotation is None:
            annotation = getattr(output, "speaker_diarization", output)

        label_map: dict[str, str] = {}
        turns: list[SpeakerTurn] = []
        for turn, _, raw_label in annotation.itertracks(yield_label=True):
            start = float(turn.start)
            end = float(turn.end)
            if end <= start:
                continue
            label_key = str(raw_label)
            if label_key not in label_map:
                label_map[label_key] = f"SPEAKER_{len(label_map):02d}"
            turns.append(SpeakerTurn(start=round(start, 3), end=round(end, 3), speaker=label_map[label_key]))

        turns.sort(key=lambda t: (t.start, t.end))
        return turns


_sherpa_instance: Optional[SherpaOnnxDiarizer] = None
_pyannote_instance: Optional[PyannoteDiarizer] = None
_factory_lock = threading.Lock()


def _get_engine_instance(engine: str):
    global _sherpa_instance, _pyannote_instance
    with _factory_lock:
        if engine == "sherpa":
            if _sherpa_instance is None:
                _sherpa_instance = SherpaOnnxDiarizer()
            return _sherpa_instance
        if engine == "pyannote":
            if _pyannote_instance is None:
                _pyannote_instance = PyannoteDiarizer()
            return _pyannote_instance
    raise ValueError(f"Unsupported DIARIZATION_ENGINE: {engine}")


def diarize_audio(audio_path: Path, num_speakers: Optional[int] = None) -> list[SpeakerTurn]:
    engine = get_active_engine()
    if engine in {"disabled", "none", "off", ""}:
        return []

    try:
        diarizer = _get_engine_instance(engine)
        return diarizer.diarize(audio_path, num_speakers=num_speakers)
    except Exception as exc:
        logger.warning("Speaker diarization failed (%s); continuing without speaker labels: %s", engine, exc)
        return []


def _find_best_speaker(start: float, end: float, turns: list[SpeakerTurn], max_gap: float = 0.6) -> Optional[str]:
    if not turns:
        return None

    best_speaker: Optional[str] = None
    best_overlap = 0.0
    for turn in turns:
        overlap = min(end, turn.end) - max(start, turn.start)
        if overlap > best_overlap:
            best_overlap = overlap
            best_speaker = turn.speaker

    if best_speaker is not None:
        return best_speaker

    midpoint = (start + end) / 2.0
    nearest_speaker: Optional[str] = None
    nearest_distance = float("inf")
    for turn in turns:
        if turn.start <= midpoint <= turn.end:
            return turn.speaker
        dist = min(abs(midpoint - turn.start), abs(midpoint - turn.end))
        if dist < nearest_distance:
            nearest_distance = dist
            nearest_speaker = turn.speaker

    if nearest_speaker is not None and nearest_distance <= max_gap:
        return nearest_speaker
    return None


def _smooth_single_word_blips(speakers: list[Optional[str]]) -> list[Optional[str]]:
    if len(speakers) < 3:
        return speakers
    smoothed = list(speakers)
    for idx in range(1, len(smoothed) - 1):
        prev_sp = smoothed[idx - 1]
        cur_sp = smoothed[idx]
        next_sp = smoothed[idx + 1]
        if prev_sp and next_sp and prev_sp == next_sp and cur_sp != prev_sp:
            smoothed[idx] = prev_sp
    return smoothed


def assign_speakers_to_segments(segments: list[dict], turns: list[SpeakerTurn]) -> list[dict]:
    if not segments or not turns:
        return segments

    sorted_turns = sorted(turns, key=lambda t: (t.start, t.end))
    result: list[dict] = []

    for seg in segments:
        words = seg.get("words") or []
        seg_start = float(seg.get("start", 0.0))
        seg_end = float(seg.get("end", seg_start))
        seg_text = (seg.get("text") or "").strip()

        if not words:
            speaker = _find_best_speaker(seg_start, seg_end, sorted_turns)
            updated = dict(seg)
            updated["id"] = len(result)
            if speaker:
                updated["speaker"] = speaker
            result.append(updated)
            continue

        assigned_labels: list[Optional[str]] = []
        for word in words:
            w_start = float(word.get("start", seg_start))
            w_end = float(word.get("end", w_start))
            assigned_labels.append(_find_best_speaker(w_start, w_end, sorted_turns))

        smoothed_labels = _smooth_single_word_blips(assigned_labels)

        fallback_speaker = _find_best_speaker(seg_start, seg_end, sorted_turns)
        normalized_words: list[dict] = []
        for word, label in zip(words, smoothed_labels):
            word_copy = dict(word)
            effective_label = label or fallback_speaker
            if effective_label:
                word_copy["speaker"] = effective_label
            normalized_words.append(word_copy)

        groups: list[tuple[Optional[str], list[dict]]] = []
        for word_copy in normalized_words:
            sp = word_copy.get("speaker")
            if not groups or groups[-1][0] != sp:
                groups.append((sp, [word_copy]))
            else:
                groups[-1][1].append(word_copy)

        if len(groups) == 1:
            speaker = groups[0][0]
            updated = dict(seg)
            updated["id"] = len(result)
            updated["words"] = normalized_words
            if speaker:
                updated["speaker"] = speaker
            result.append(updated)
            continue

        for speaker, group_words in groups:
            joined = "".join(str(w.get("word", "")) for w in group_words).strip()
            if not joined:
                joined = seg_text
            entry = {
                "id": len(result),
                "start": float(group_words[0].get("start", seg_start)),
                "end": float(group_words[-1].get("end", seg_end)),
                "text": joined,
                "words": group_words,
            }
            if speaker:
                entry["speaker"] = speaker
            result.append(entry)

    return result


def extract_speaker_ids(segments: list[dict]) -> list[str]:
    seen: list[str] = []
    for seg in segments:
        speaker = seg.get("speaker")
        if speaker and speaker not in seen:
            seen.append(str(speaker))
    return seen


def format_diarized_transcript(segments: list[dict]) -> str:
    merged: list[tuple[Optional[str], list[str]]] = []
    for seg in segments:
        text = (seg.get("text") or "").strip()
        if not text:
            continue
        speaker = seg.get("speaker") or None
        if not merged or merged[-1][0] != speaker:
            merged.append((speaker, [text]))
        else:
            merged[-1][1].append(text)

    blocks: list[str] = []
    for speaker, parts in merged:
        content = " ".join(parts).strip()
        if not content:
            continue
        if speaker:
            blocks.append(f"[{speaker}]: {content}")
        else:
            blocks.append(content)
    return "\n\n".join(blocks)
