import subprocess
import time
from pathlib import Path
from fastapi.testclient import TestClient
from app.main import app


def _generate_synthetic_media(videos_dir: Path) -> tuple[str, str]:
    raw_rel = "projects/test-proj/raw.mp4"
    overlay_rel = "projects/test-proj/assets/chart.png"
    raw_path = videos_dir / raw_rel
    overlay_path = videos_dir / overlay_rel
    raw_path.parent.mkdir(parents=True, exist_ok=True)
    overlay_path.parent.mkdir(parents=True, exist_ok=True)

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=5.0:size=640x360:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:duration=1.5",
            "-f",
            "lavfi",
            "-i",
            "anullsrc=r=16000:cl=mono:d=1.8",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=660:duration=1.7",
            "-filter_complex",
            "[1:a][2:a][3:a]concat=n=3:v=0:a=1[a]",
            "-map",
            "0:v",
            "-map",
            "[a]",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            str(raw_path),
        ],
        check=True,
        capture_output=True,
    )

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "color=c=dodgerblue:s=800x450",
            "-frames:v",
            "1",
            str(overlay_path),
        ],
        check=True,
        capture_output=True,
    )

    return raw_rel, overlay_rel


def _poll_until_done(client: TestClient, job_id: str, timeout_s: float = 60.0) -> dict:
    deadline = time.time() + timeout_s
    while time.time() < deadline:
        resp = client.get(f"/render/{job_id}")
        assert resp.status_code == 200
        body = resp.json()
        if body["status"] in ("completed", "failed"):
            return body
        time.sleep(0.25)
    raise AssertionError(f"Render job {job_id} timed out")


def test_probe_analyze_and_render_end_to_end(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    monkeypatch.setenv("FFMPEG_ENCODER", "cpu")

    raw_rel, overlay_rel = _generate_synthetic_media(tmp_path)
    client = TestClient(app)

    health = client.get("/health")
    assert health.status_code == 200
    assert health.json()["status"] == "ok"
    assert health.json()["encoder"] == "libx264"

    probe = client.post("/probe", json={"filePath": raw_rel})
    assert probe.status_code == 200
    probe_data = probe.json()
    assert probe_data["width"] == 640
    assert probe_data["height"] == 360
    assert probe_data["hasAudio"] is True
    assert 4.5 <= probe_data["duration"] <= 5.5

    analyze = client.post(
        "/analyze",
        json={
            "filePath": raw_rel,
            "audioOutputPath": "projects/test-proj/audio.wav",
            "proxyOutputPath": "projects/test-proj/proxy.mp4",
            "silenceNoiseDb": -35.0,
            "silenceMinDuration": 0.45,
        },
    )
    assert analyze.status_code == 200
    analyze_data = analyze.json()
    assert (tmp_path / analyze_data["audioPath"]).is_file()
    assert (tmp_path / analyze_data["proxyPath"]).is_file()
    assert len(analyze_data["waveformPeaks"]) >= 10
    assert any(iv["duration"] >= 1.0 for iv in analyze_data["silenceIntervals"])

    render_16_9 = client.post(
        "/render",
        json={
            "sourceFilePath": raw_rel,
            "outputFilePath": "projects/test-proj/final_16_9.mp4",
            "encoderOverride": "cpu",
            "edl": {
                "aspectRatio": "16:9",
                "framingMode": "crop",
                "audio": {"normalizeLoudness": True, "targetLufs": -14.0, "crossfadeMs": 25},
                "jumpCutSmoothing": {"enabled": True, "alternatingZoomFactor": 1.04},
                "segments": [
                    {"id": "s1", "sourceStart": 0.0, "sourceEnd": 1.4},
                    {"id": "s2", "sourceStart": 3.4, "sourceEnd": 4.9},
                ],
                "overlays": [
                    {
                        "id": "ov1",
                        "filePath": overlay_rel,
                        "timelineStart": 0.5,
                        "timelineEnd": 2.2,
                        "layout": "pip_top_right",
                        "transition": "fade",
                        "transitionDurationMs": 200,
                    }
                ],
            },
        },
    )
    assert render_16_9.status_code == 202
    job_16_9 = _poll_until_done(client, render_16_9.json()["jobId"])
    assert job_16_9["status"] == "completed", job_16_9
    assert job_16_9["progressPercent"] == 100
    assert 2.5 <= job_16_9["outputDurationSeconds"] <= 3.3

    out_probe = client.post("/probe", json={"filePath": "projects/test-proj/final_16_9.mp4"}).json()
    assert out_probe["width"] == 1920
    assert out_probe["height"] == 1080
    assert out_probe["hasAudio"] is True

    render_9_16 = client.post(
        "/render",
        json={
            "sourceFilePath": raw_rel,
            "outputFilePath": "projects/test-proj/final_9_16.mp4",
            "encoderOverride": "cpu",
            "edl": {
                "aspectRatio": "9:16",
                "framingMode": "blur_pad",
                "segments": [{"id": "s1", "sourceStart": 0.0, "sourceEnd": 1.5}],
                "overlays": [
                    {
                        "id": "ov1",
                        "filePath": overlay_rel,
                        "timelineStart": 0.2,
                        "timelineEnd": 1.2,
                        "layout": "split_top",
                        "transition": "none",
                    }
                ],
            },
        },
    )
    assert render_9_16.status_code == 202
    job_9_16 = _poll_until_done(client, render_9_16.json()["jobId"])
    assert job_9_16["status"] == "completed", job_9_16

    out_probe_vertical = client.post("/probe", json={"filePath": "projects/test-proj/final_9_16.mp4"}).json()
    assert out_probe_vertical["width"] == 1080
    assert out_probe_vertical["height"] == 1920


def test_detect_silences_isolates_voice_band_over_low_freq_hum(tmp_path):
    from app.analyze_service import detect_silences

    wav_path = tmp_path / "hum_test.wav"
    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:duration=1.5",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=55:duration=1.5:sample_rate=16000",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=550:duration=1.5",
            "-filter_complex",
            "[1:a]volume=-18dB[hum];[0:a][hum][2:a]concat=n=3:v=0:a=1,aresample=16000,aformat=channel_layouts=mono[a]",
            "-map",
            "[a]",
            str(wav_path),
        ],
        check=True,
        capture_output=True,
    )

    silences = detect_silences(wav_path, noise_db=-35.0, min_duration=0.45, total_duration=4.5)
    assert len(silences) == 1
    assert 1.3 <= silences[0].start <= 1.7
    assert 2.8 <= silences[0].end <= 3.2
    assert silences[0].duration >= 1.1


def test_multi_clip_interleaved_render_with_mismatched_sources_and_framing_override(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    monkeypatch.setenv("FFMPEG_ENCODER", "cpu")

    clip1_rel = "projects/multi-proj/clips/clip-1/raw.mp4"
    clip2_rel = "projects/multi-proj/clips/clip-2/raw.mp4"
    overlay_rel = "projects/multi-proj/assets/banner.png"
    output_rel = "projects/multi-proj/final.mp4"

    clip1_path = tmp_path / clip1_rel
    clip2_path = tmp_path / clip2_rel
    overlay_path = tmp_path / overlay_rel
    clip1_path.parent.mkdir(parents=True, exist_ok=True)
    clip2_path.parent.mkdir(parents=True, exist_ok=True)
    overlay_path.parent.mkdir(parents=True, exist_ok=True)

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=4.0:size=640x360:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:sample_rate=44100:duration=4.0",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            "-ac",
            "1",
            str(clip1_path),
        ],
        check=True,
        capture_output=True,
    )

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=3.0:size=360x640:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=660:sample_rate=48000:duration=3.0",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            "-ac",
            "2",
            str(clip2_path),
        ],
        check=True,
        capture_output=True,
    )

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "color=c=crimson:s=800x450",
            "-frames:v",
            "1",
            str(overlay_path),
        ],
        check=True,
        capture_output=True,
    )

    client = TestClient(app)
    render_resp = client.post(
        "/render",
        json={
            "sourceClips": {
                "clip-1": clip1_rel,
                "clip-2": clip2_rel,
            },
            "outputFilePath": output_rel,
            "encoderOverride": "cpu",
            "edl": {
                "aspectRatio": "16:9",
                "framingMode": "crop",
                "audio": {"normalizeLoudness": True, "targetLufs": -14.0, "crossfadeMs": 25},
                "jumpCutSmoothing": {"enabled": True, "alternatingZoomFactor": 1.04},
                "segments": [
                    {"id": "seg_01", "clipId": "clip-1", "sourceStart": 0.0, "sourceEnd": 1.5},
                    {"id": "seg_02", "clipId": "clip-2", "sourceStart": 0.0, "sourceEnd": 1.5, "framingMode": "blur_pad"},
                    {"id": "seg_03", "clipId": "clip-1", "sourceStart": 2.0, "sourceEnd": 3.5},
                ],
                "overlays": [
                    {
                        "id": "ov_01",
                        "filePath": overlay_rel,
                        "timelineStart": 1.2,
                        "timelineEnd": 2.8,
                        "layout": "pip_top_right",
                        "transition": "fade",
                        "transitionDurationMs": 250,
                    }
                ],
            },
        },
    )
    assert render_resp.status_code == 202, render_resp.text
    job = _poll_until_done(client, render_resp.json()["jobId"])
    assert job["status"] == "completed", job
    assert 4.0 <= job["outputDurationSeconds"] <= 5.0

    out_probe = client.post("/probe", json={"filePath": output_rel}).json()
    assert out_probe["width"] == 1920
    assert out_probe["height"] == 1080
    assert out_probe["hasAudio"] is True
    assert 4.0 <= out_probe["duration"] <= 5.0


def test_render_with_burned_in_word_highlight_captions_and_text_overlays(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    monkeypatch.setenv("FFMPEG_ENCODER", "cpu")

    clip_rel = "projects/caption-proj/raw.mp4"
    output_rel = "projects/caption-proj/captioned_9_16.mp4"
    clip_path = tmp_path / clip_rel
    clip_path.parent.mkdir(parents=True, exist_ok=True)

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=3.0:size=720x1280:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:sample_rate=48000:duration=3.0",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            str(clip_path),
        ],
        check=True,
        capture_output=True,
    )

    client = TestClient(app)
    render_resp = client.post(
        "/render",
        json={
            "sourceFilePath": clip_rel,
            "outputFilePath": output_rel,
            "encoderOverride": "cpu",
            "captionCues": [
                {
                    "index": 0,
                    "start": 0.1,
                    "end": 1.6,
                    "text": "Hello Social Worker",
                    "words": [
                        {"word": "Hello", "start": 0.1, "end": 0.55},
                        {"word": "Social", "start": 0.6, "end": 1.05},
                        {"word": "Worker", "start": 1.1, "end": 1.6},
                    ],
                },
                {
                    "index": 1,
                    "start": 1.7,
                    "end": 2.7,
                    "text": "Now with captions!",
                    "words": [
                        {"word": "Now", "start": 1.7, "end": 1.95},
                        {"word": "with", "start": 2.0, "end": 2.25},
                        {"word": "captions!", "start": 2.3, "end": 2.7},
                    ],
                },
            ],
            "edl": {
                "aspectRatio": "9:16",
                "framingMode": "crop",
                "segments": [{"id": "seg_01", "sourceStart": 0.0, "sourceEnd": 2.8}],
                "overlays": [],
                "textOverlays": [
                    {
                        "id": "txt_01",
                        "text": "Quick Tip",
                        "subtitle": "Part 1",
                        "timelineStart": 0.2,
                        "timelineEnd": 2.4,
                        "preset": "callout",
                        "position": "top",
                        "fontScale": 1.1,
                        "color": "#FFFFFF",
                        "backgroundColor": "#1E293B",
                        "backgroundOpacity": 0.85,
                        "transition": "fade",
                        "transitionDurationMs": 200,
                    }
                ],
                "captions": {
                    "enabled": True,
                    "style": "word_highlight",
                    "position": "bottom",
                    "maxWordsPerCue": 3,
                    "fontScale": 1.1,
                    "uppercase": False,
                    "primaryColor": "#FFFFFF",
                    "highlightColor": "#FACC15",
                },
            },
        },
    )
    assert render_resp.status_code == 202, render_resp.text
    job = _poll_until_done(client, render_resp.json()["jobId"])
    assert job["status"] == "completed", job
    assert 2.5 <= job["outputDurationSeconds"] <= 3.1

    out_probe = client.post("/probe", json={"filePath": output_rel}).json()
    assert out_probe["width"] == 1080
    assert out_probe["height"] == 1920
    assert out_probe["hasAudio"] is True


def test_multi_version_renders_from_same_source(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    monkeypatch.setenv("FFMPEG_ENCODER", "cpu")

    raw_rel = "projects/multi-ver/raw.mp4"
    main_out_rel = "projects/multi-ver/versions/main/output.mp4"
    short_out_rel = "projects/multi-ver/versions/short1/output.mp4"

    raw_path = tmp_path / raw_rel
    raw_path.parent.mkdir(parents=True, exist_ok=True)

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=5.0:size=640x360:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:sample_rate=44100:duration=5.0",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            str(raw_path),
        ],
        check=True,
        capture_output=True,
    )

    from app.main import app

    client = TestClient(app)

    main_resp = client.post(
        "/render",
        json={
            "sourceFilePath": raw_rel,
            "outputFilePath": main_out_rel,
            "jobId": "job-multi-main",
            "encoderOverride": "cpu",
            "edl": {
                "aspectRatio": "16:9",
                "framingMode": "crop",
                "segments": [{"id": "seg_01", "sourceStart": 0.0, "sourceEnd": 4.2}],
                "overlays": [],
            },
        },
    )
    assert main_resp.status_code == 202, main_resp.text

    short_resp = client.post(
        "/render",
        json={
            "sourceFilePath": raw_rel,
            "outputFilePath": short_out_rel,
            "jobId": "job-multi-short1",
            "encoderOverride": "cpu",
            "captionCues": [
                {
                    "index": 0,
                    "start": 0.1,
                    "end": 1.6,
                    "text": "Short Highlight",
                    "words": [
                        {"word": "Short", "start": 0.1, "end": 0.8},
                        {"word": "Highlight", "start": 0.9, "end": 1.6},
                    ],
                }
            ],
            "edl": {
                "aspectRatio": "9:16",
                "framingMode": "crop",
                "segments": [{"id": "seg_01", "sourceStart": 1.5, "sourceEnd": 3.5}],
                "overlays": [],
                "captions": {
                    "enabled": True,
                    "style": "word_highlight",
                    "position": "bottom",
                    "maxWordsPerCue": 3,
                },
            },
        },
    )
    assert short_resp.status_code == 202, short_resp.text

    main_job = _poll_until_done(client, main_resp.json()["jobId"])
    short_job = _poll_until_done(client, short_resp.json()["jobId"])
    assert main_job["status"] == "completed", main_job
    assert short_job["status"] == "completed", short_job

    assert (tmp_path / main_out_rel).exists()
    assert (tmp_path / short_out_rel).exists()

    main_probe = client.post("/probe", json={"filePath": main_out_rel}).json()
    assert main_probe["width"] == 1920
    assert main_probe["height"] == 1080
    assert 3.8 <= main_probe["duration"] <= 4.6

    short_probe = client.post("/probe", json={"filePath": short_out_rel}).json()
    assert short_probe["width"] == 1080
    assert short_probe["height"] == 1920
    assert 1.6 <= short_probe["duration"] <= 2.4


def test_render_with_transparent_vp9_webm_animated_overlay(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    monkeypatch.setenv("FFMPEG_ENCODER", "cpu")

    raw_rel = "projects/motion-proj/raw.mp4"
    webm_rel = "projects/motion-proj/assets/overlay.webm"
    out_rel = "projects/motion-proj/final.mp4"

    raw_path = tmp_path / raw_rel
    webm_path = tmp_path / webm_rel
    raw_path.parent.mkdir(parents=True, exist_ok=True)
    webm_path.parent.mkdir(parents=True, exist_ok=True)

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "testsrc2=duration=4.0:size=640x360:rate=30",
            "-f",
            "lavfi",
            "-i",
            "sine=frequency=440:sample_rate=48000:duration=4.0",
            "-c:v",
            "libx264",
            "-preset",
            "ultrafast",
            "-pix_fmt",
            "yuv420p",
            "-c:a",
            "aac",
            str(raw_path),
        ],
        check=True,
        capture_output=True,
    )

    subprocess.run(
        [
            "ffmpeg",
            "-y",
            "-f",
            "lavfi",
            "-i",
            "color=c=0x00ff88@0.85:s=640x180:d=1.5:r=30,format=yuva420p",
            "-c:v",
            "libvpx-vp9",
            "-pix_fmt",
            "yuva420p",
            "-auto-alt-ref",
            "0",
            "-an",
            str(webm_path),
        ],
        check=True,
        capture_output=True,
    )

    client = TestClient(app)
    resp = client.post(
        "/render",
        json={
            "sourceFilePath": raw_rel,
            "outputFilePath": out_rel,
            "encoderOverride": "cpu",
            "edl": {
                "aspectRatio": "16:9",
                "framingMode": "crop",
                "segments": [{"id": "seg_01", "sourceStart": 0.0, "sourceEnd": 3.5}],
                "overlays": [
                    {
                        "id": "ov_motion_01",
                        "filePath": webm_rel,
                        "timelineStart": 1.0,
                        "timelineEnd": 2.5,
                        "layout": "fullscreen_transparent",
                        "transition": "none",
                        "kind": "MotionGraphic",
                    }
                ],
            },
        },
    )
    assert resp.status_code == 202, resp.text
    job = _poll_until_done(client, resp.json()["jobId"])
    assert job["status"] == "completed", job
    assert 3.2 <= job["outputDurationSeconds"] <= 3.8

    out_probe = client.post("/probe", json={"filePath": out_rel}).json()
    assert out_probe["width"] == 1920
    assert out_probe["height"] == 1080
    assert out_probe["hasAudio"] is True
