import json
import tempfile
import unittest
from pathlib import Path
from unittest.mock import MagicMock, patch
from fastapi.testclient import TestClient

import main as transcriber_main


class TranscribeFileTests(unittest.TestCase):
    def setUp(self) -> None:
        self._tmp = tempfile.TemporaryDirectory(prefix="transcriber-test-")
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

    def test_transcribe_file_rejects_path_traversal(self) -> None:
        resp = self.client.post(
            "/transcribe-file",
            json={"filePath": "../../etc/passwd", "outputPath": "out.json"},
        )
        self.assertEqual(resp.status_code, 400)

    def test_transcribe_file_returns_404_when_missing(self) -> None:
        resp = self.client.post(
            "/transcribe-file",
            json={"filePath": "projects/missing/audio.wav", "outputPath": "out.json"},
        )
        self.assertEqual(resp.status_code, 404)

    def test_transcribe_file_persists_word_level_timestamps(self) -> None:
        audio_path = self.videos_dir / "projects" / "p1" / "audio.wav"
        audio_path.parent.mkdir(parents=True, exist_ok=True)
        audio_path.write_bytes(b"RIFF0000WAVE")

        fake_model = MagicMock()
        fake_model.transcribe.return_value = {
            "text": "Hello world again",
            "language": "en",
            "segments": [
                {
                    "id": 0,
                    "start": 0.1,
                    "end": 1.4,
                    "text": " Hello world again ",
                    "words": [
                        {"word": "Hello", "start": 0.1, "end": 0.5, "probability": 0.98},
                        {"word": " world", "start": 0.55, "end": 0.95, "probability": 0.96},
                        {"word": " again", "start": 1.0, "end": 1.4, "probability": 0.95},
                    ],
                }
            ],
        }

        with patch.object(transcriber_main, "_get_model", return_value=fake_model), patch(
            "main.torch.cuda.is_available", return_value=False
        ):
            resp = self.client.post(
                "/transcribe-file",
                json={
                    "filePath": "projects/p1/audio.wav",
                    "outputPath": "videos/p1.json",
                    "wordTimestamps": True,
                },
            )

        self.assertEqual(resp.status_code, 200)
        body = resp.json()
        self.assertEqual(body["status"], "success")
        self.assertEqual(body["transcriptPath"], "videos/p1.json")
        self.assertEqual(body["duration"], 1.4)
        self.assertEqual(body["language"], "en")

        fake_model.transcribe.assert_called_once()
        _, kwargs = fake_model.transcribe.call_args
        self.assertTrue(kwargs["word_timestamps"])
        self.assertFalse(kwargs["fp16"])

        saved = json.loads((self.transcripts_dir / "videos" / "p1.json").read_text(encoding="utf-8"))
        self.assertEqual(saved["transcript"], "Hello world again")
        self.assertEqual(len(saved["segments"]), 1)
        self.assertEqual(len(saved["segments"][0]["words"]), 3)
        self.assertEqual(saved["segments"][0]["words"][0]["word"], "Hello")
        self.assertAlmostEqual(saved["segments"][0]["words"][1]["start"], 0.55)


if __name__ == "__main__":
    unittest.main()
