import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import MagicMock, patch
from fastapi.testclient import TestClient

import diarization
import main as transcriber_main


class DiarizationUnitTests(unittest.TestCase):
    def test_assign_speakers_splits_mid_segment_and_smooths_single_word_blip(self) -> None:
        segments = [
            {
                "id": 0,
                "start": 0.0,
                "end": 4.0,
                "text": "Hello welcome everyone yes thanks host",
                "words": [
                    {"word": "Hello", "start": 0.0, "end": 0.5, "probability": 0.9},
                    {"word": " welcome", "start": 0.5, "end": 1.0, "probability": 0.9},
                    {"word": " everyone", "start": 1.0, "end": 1.5, "probability": 0.9},
                    {"word": " yes", "start": 2.0, "end": 2.5, "probability": 0.9},
                    {"word": " thanks", "start": 2.5, "end": 3.0, "probability": 0.9},
                    {"word": " host", "start": 3.0, "end": 3.5, "probability": 0.9},
                ],
            }
        ]
        turns = [
            diarization.SpeakerTurn(0.0, 0.55, "SPEAKER_00"),
            diarization.SpeakerTurn(0.55, 0.95, "SPEAKER_01"),
            diarization.SpeakerTurn(0.95, 1.8, "SPEAKER_00"),
            diarization.SpeakerTurn(1.9, 3.8, "SPEAKER_01"),
        ]

        assigned = diarization.assign_speakers_to_segments(segments, turns)
        self.assertEqual(len(assigned), 2)
        self.assertEqual(assigned[0]["speaker"], "SPEAKER_00")
        self.assertEqual(assigned[0]["text"], "Hello welcome everyone")
        self.assertEqual(assigned[1]["speaker"], "SPEAKER_01")
        self.assertEqual(assigned[1]["text"], "yes thanks host")
        self.assertEqual(diarization.extract_speaker_ids(assigned), ["SPEAKER_00", "SPEAKER_01"])

    def test_assign_speakers_handles_wordless_segments_and_empty_turns(self) -> None:
        segments = [{"id": 0, "start": 0.0, "end": 2.0, "text": "Opening statement", "words": []}]
        self.assertEqual(diarization.assign_speakers_to_segments(segments, []), segments)

        turns = [diarization.SpeakerTurn(0.5, 2.5, "SPEAKER_01")]
        assigned = diarization.assign_speakers_to_segments(segments, turns)
        self.assertEqual(assigned[0]["speaker"], "SPEAKER_01")

    def test_format_diarized_transcript_merges_consecutive_turns(self) -> None:
        segments = [
            {"id": 0, "start": 0.0, "end": 1.0, "text": "First line.", "speaker": "SPEAKER_00"},
            {"id": 1, "start": 1.0, "end": 2.0, "text": "Second line.", "speaker": "SPEAKER_00"},
            {"id": 2, "start": 2.0, "end": 3.0, "text": "Reply here.", "speaker": "SPEAKER_01"},
        ]
        formatted = diarization.format_diarized_transcript(segments)
        self.assertEqual(formatted, "[SPEAKER_00]: First line. Second line.\n\n[SPEAKER_01]: Reply here.")

    def test_sherpa_diarizer_reads_non_iterable_result_via_sort_by_start_time(self) -> None:
        class FakeSegment:
            def __init__(self, start: float, end: float, speaker: int) -> None:
                self.start = start
                self.end = end
                self.speaker = speaker

        class FakeResult:
            def sort_by_start_time(self) -> list[FakeSegment]:
                return [FakeSegment(0.25, 1.5, 0), FakeSegment(1.6, 2.75, 1)]

        fake_diarizer = MagicMock()
        fake_diarizer.process.return_value = FakeResult()

        with tempfile.TemporaryDirectory(prefix="sw-sherpa-test-") as tmp_dir:
            wav_path = Path(tmp_dir) / "sample.wav"
            wav_path.write_bytes(b"RIFF0000WAVE")
            engine = diarization.SherpaOnnxDiarizer(cache_dir=Path(tmp_dir))
            with patch.object(engine, "_get_diarizer", return_value=fake_diarizer), patch.object(
                diarization, "_convert_to_16k_mono_wav"
            ), patch.object(
                diarization, "_read_pcm16_wav_as_float32", return_value=[0.0, 0.1, -0.1]
            ):
                turns = engine.diarize(wav_path)

        self.assertEqual(
            turns,
            [
                diarization.SpeakerTurn(start=0.25, end=1.5, speaker="SPEAKER_00"),
                diarization.SpeakerTurn(start=1.6, end=2.75, speaker="SPEAKER_01"),
            ],
        )


class TranscriberDiarizationEndpointTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory(prefix="transcriber-diar-test-")
        self.root = Path(self._tmp.name)
        self.videos_dir = self.root / "videos"
        self.transcripts_dir = self.root / "transcripts"
        self.videos_dir.mkdir(parents=True, exist_ok=True)
        self.transcripts_dir.mkdir(parents=True, exist_ok=True)

        self._orig_videos_dir = transcriber_main.VIDEOS_DIR
        self._orig_transcripts_dir = transcriber_main.TRANSCRIPTS_DIR
        transcriber_main.VIDEOS_DIR = self.videos_dir
        transcriber_main.TRANSCRIPTS_DIR = self.transcripts_dir
        self.client = TestClient(transcriber_main.app)

    def tearDown(self) -> None:
        transcriber_main.VIDEOS_DIR = self._orig_videos_dir
        transcriber_main.TRANSCRIPTS_DIR = self._orig_transcripts_dir
        self._tmp.cleanup()

    def test_transcribe_file_persists_speakers_and_splits_turns(self) -> None:
        audio_path = self.videos_dir / "projects" / "p1" / "audio.wav"
        audio_path.parent.mkdir(parents=True, exist_ok=True)
        audio_path.write_bytes(b"RIFF0000WAVE")

        fake_model = MagicMock()
        fake_model.transcribe.return_value = {
            "text": "Hi there hello back",
            "language": "en",
            "segments": [
                {
                    "id": 0,
                    "start": 0.0,
                    "end": 2.0,
                    "text": "Hi there hello back",
                    "words": [
                        {"word": "Hi", "start": 0.0, "end": 0.4, "probability": 0.99},
                        {"word": " there", "start": 0.4, "end": 0.8, "probability": 0.99},
                        {"word": " hello", "start": 1.1, "end": 1.5, "probability": 0.98},
                        {"word": " back", "start": 1.5, "end": 2.0, "probability": 0.98},
                    ],
                }
            ],
        }
        turns = [
            diarization.SpeakerTurn(0.0, 0.9, "SPEAKER_00"),
            diarization.SpeakerTurn(1.0, 2.1, "SPEAKER_01"),
        ]

        with patch.object(transcriber_main, "_get_model", return_value=fake_model), patch.object(
            transcriber_main, "diarize_audio", return_value=turns
        ), patch.object(transcriber_main, "get_active_engine", return_value="sherpa"), patch(
            "main.torch.cuda.is_available", return_value=False
        ):
            resp = self.client.post(
                "/transcribe-file",
                json={
                    "filePath": "projects/p1/audio.wav",
                    "outputPath": "videos/p1.json",
                    "wordTimestamps": True,
                    "diarize": True,
                    "numSpeakers": 2,
                },
            )

        self.assertEqual(resp.status_code, 200)
        body = resp.json()
        self.assertEqual(body["status"], "success")
        self.assertEqual(body["speakers"], ["SPEAKER_00", "SPEAKER_01"])

        saved = json.loads((self.transcripts_dir / "videos" / "p1.json").read_text(encoding="utf-8"))
        self.assertEqual(saved["speakers"], ["SPEAKER_00", "SPEAKER_01"])
        self.assertEqual(len(saved["segments"]), 2)
        self.assertEqual(saved["segments"][0]["speaker"], "SPEAKER_00")
        self.assertEqual(saved["segments"][1]["speaker"], "SPEAKER_01")

    def test_extract_transcript_diarize_true_bypasses_youtube_captions(self) -> None:
        def fake_download(_url: str, tmp_dir: Path) -> Path:
            dest = tmp_dir / "source.m4a"
            dest.write_bytes(b"0" * 20480)
            return dest

        fake_model = MagicMock()
        fake_model.transcribe.return_value = {
            "text": "Host question guest answer",
            "language": "en",
            "segments": [
                {
                    "id": 0,
                    "start": 0.0,
                    "end": 1.0,
                    "text": "Host question",
                    "words": [
                        {"word": "Host", "start": 0.0, "end": 0.5, "probability": 0.99},
                        {"word": " question", "start": 0.5, "end": 1.0, "probability": 0.99},
                    ],
                },
                {
                    "id": 1,
                    "start": 1.2,
                    "end": 2.2,
                    "text": "guest answer",
                    "words": [
                        {"word": "guest", "start": 1.2, "end": 1.7, "probability": 0.99},
                        {"word": " answer", "start": 1.7, "end": 2.2, "probability": 0.99},
                    ],
                },
            ],
        }
        turns = [
            diarization.SpeakerTurn(0.0, 1.1, "SPEAKER_00"),
            diarization.SpeakerTurn(1.1, 2.5, "SPEAKER_01"),
        ]

        with patch.object(transcriber_main, "_pace_youtube_request"), patch.object(
            transcriber_main, "_fetch_youtube_transcript"
        ) as yt_mock, patch.object(
            transcriber_main, "_download_audio", side_effect=fake_download
        ), patch.object(
            transcriber_main, "_get_model", return_value=fake_model
        ), patch.object(
            transcriber_main, "diarize_audio", return_value=turns
        ), patch.object(
            transcriber_main, "get_active_engine", return_value="sherpa"
        ), patch("main.torch.cuda.is_available", return_value=False):
            resp = self.client.post(
                "/extract-transcript",
                json={
                    "videoUrl": "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
                    "outputPath": "yt_diar.json",
                    "diarize": True,
                },
            )

        self.assertEqual(resp.status_code, 200)
        yt_mock.assert_not_called()
        body = resp.json()
        self.assertEqual(body["status"], "success")
        self.assertEqual(body["speakers"], ["SPEAKER_00", "SPEAKER_01"])

        saved = json.loads((self.transcripts_dir / "yt_diar.json").read_text(encoding="utf-8"))
        self.assertEqual(saved["transcript"], "[SPEAKER_00]: Host question\n\n[SPEAKER_01]: guest answer")
        self.assertEqual(saved["speakers"], ["SPEAKER_00", "SPEAKER_01"])

    def test_extract_transcript_degrades_gracefully_when_diarizer_fails(self) -> None:
        audio_path = self.root / "bad.wav"
        audio_path.write_bytes(b"RIFF0000WAVE")
        with patch.object(diarization, "get_active_engine", return_value="sherpa"), patch.object(
            diarization, "_get_engine_instance", side_effect=RuntimeError("model load failed")
        ):
            self.assertEqual(diarization.diarize_audio(audio_path), [])


if __name__ == "__main__":
    unittest.main()
