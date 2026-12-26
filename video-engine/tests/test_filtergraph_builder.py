from pathlib import Path
import pytest
from fastapi import HTTPException
from app.filtergraph_builder import build_render_filtergraph
from app.models import EdlAudioSettings, EdlJumpCutSettings, EdlOverlay, EdlSegment, VideoEdl
from app.paths import resolve_video_path


def test_filtergraph_single_segment_no_overlays():
    edl = VideoEdl(
        aspectRatio="16:9",
        framingMode="crop",
        segments=[EdlSegment(id="seg_01", sourceStart=1.0, sourceEnd=5.5)],
    )

    script, duration = build_render_filtergraph(edl, has_audio=True, resolved_overlay_paths=[])

    assert duration == 4.5
    assert "[0:v]trim=start=1.000:end=5.500" in script
    assert "scale=1920:1080:force_original_aspect_ratio=increase" in script
    assert "loudnorm=I=-14.0:TP=-1.5:LRA=11[a_out]" in script
    assert "[vseg0]null[v_out]" in script


def test_filtergraph_multi_segment_jump_cut_and_audio_fades():
    segments = [
        EdlSegment(id=f"seg_{i}", sourceStart=float(i * 3), sourceEnd=float(i * 3 + 2))
        for i in range(5)
    ]
    edl = VideoEdl(
        aspectRatio="9:16",
        framingMode="blur_pad",
        audio=EdlAudioSettings(normalizeLoudness=False, crossfadeMs=30),
        jumpCutSmoothing=EdlJumpCutSettings(enabled=True, alternatingZoomFactor=1.04),
        segments=segments,
    )

    script, duration = build_render_filtergraph(edl, has_audio=True, resolved_overlay_paths=[])

    assert duration == 10.0
    assert "boxblur=24:2" in script
    assert "scale=1124:1998,crop=1080:1920" in script
    assert "concat=n=5:v=1:a=0[v_base]" in script
    assert "concat=n=5:v=0:a=1[a_joined]" in script
    assert "afade=t=in:st=0:d=0.0150" in script
    assert "[a_joined]anull[a_out]" in script


@pytest.mark.parametrize(
    "layout,expected_pos,expected_scale",
    [
        ("fullscreen", "overlay=0:0", "scale=1920:1080:force_original_aspect_ratio=decrease"),
        ("pip_top_right", "overlay=W-w-58:44", "scale=730:454:force_original_aspect_ratio=decrease"),
        ("pip_bottom_right", "overlay=W-w-58:H-h-54", "scale=730:454:force_original_aspect_ratio=decrease"),
        ("split_top", "overlay=0:0", "pad=1920:486"),
        ("lower_third", "overlay=(W-w)/2:H-h-54", "scale=1652:238:force_original_aspect_ratio=decrease"),
    ],
)
def test_filtergraph_overlay_layouts(layout, expected_pos, expected_scale):
    edl = VideoEdl(
        aspectRatio="16:9",
        segments=[EdlSegment(id="seg_01", sourceStart=0.0, sourceEnd=10.0)],
        overlays=[
            EdlOverlay(
                id="ov_01",
                filePath="assets/chart.png",
                timelineStart=2.0,
                timelineEnd=5.0,
                layout=layout,
                transition="fade",
                transitionDurationMs=300,
            )
        ],
    )

    script, duration = build_render_filtergraph(
        edl,
        has_audio=False,
        resolved_overlay_paths=[Path("/videos/assets/chart.png")],
    )

    assert duration == 10.0
    assert expected_pos in script
    assert expected_scale in script
    assert "enable='between(t,2.000,5.000)'" in script
    assert "fade=t=in:st=2.000:d=0.300:alpha=1" in script
    assert "[a_out]" not in script


@pytest.mark.parametrize(
    "layout,expected_pos,expected_scale",
    [
        ("fullscreen", "overlay=0:0", "scale=1080:1920:force_original_aspect_ratio=decrease"),
        ("pip_top_right", "overlay=W-w-44:58", "scale=498:576:force_original_aspect_ratio=decrease"),
        ("pip_bottom_right", "overlay=W-w-44:H-h-78", "scale=498:576:force_original_aspect_ratio=decrease"),
        ("split_top", "overlay=0:0", "pad=1080:864"),
        ("lower_third", "overlay=(W-w)/2:H-h-78", "scale=972:384:force_original_aspect_ratio=decrease"),
    ],
)
def test_filtergraph_portrait_overlay_layouts_respect_bounds(layout, expected_pos, expected_scale):
    edl = VideoEdl(
        aspectRatio="9:16",
        segments=[EdlSegment(id="seg_01", sourceStart=0.0, sourceEnd=10.0)],
        overlays=[
            EdlOverlay(
                id="ov_01",
                filePath="assets/diagram.png",
                timelineStart=1.0,
                timelineEnd=4.0,
                layout=layout,
                transition="none",
            )
        ],
    )

    script, duration = build_render_filtergraph(
        edl,
        has_audio=False,
        resolved_overlay_paths=[Path("/videos/assets/diagram.png")],
    )

    assert duration == 10.0
    assert expected_pos in script
    assert expected_scale in script


def test_filtergraph_rejects_empty_or_invalid_segments():
    with pytest.raises(ValueError, match="at least one segment"):
        build_render_filtergraph(VideoEdl(segments=[]), has_audio=True, resolved_overlay_paths=[])

    with pytest.raises(ValueError, match="Invalid segment"):
        build_render_filtergraph(
            VideoEdl(segments=[EdlSegment(id="bad", sourceStart=5.0, sourceEnd=2.0)]),
            has_audio=True,
            resolved_overlay_paths=[],
        )


def test_resolve_video_path_blocks_traversal(tmp_path, monkeypatch):
    monkeypatch.setenv("VIDEOS_DIR", str(tmp_path))
    with pytest.raises(HTTPException) as exc:
        resolve_video_path("../../etc/passwd")
    assert exc.value.status_code == 400


def test_filtergraph_webm_overlay_shifts_pts_and_uses_transparent_padding():
    edl = VideoEdl(
        aspectRatio="16:9",
        segments=[EdlSegment(id="seg_01", sourceStart=0.0, sourceEnd=10.0)],
        overlays=[
            EdlOverlay(
                id="ov_motion",
                filePath="assets/lower_third.webm",
                timelineStart=2.0,
                timelineEnd=6.5,
                layout="fullscreen_transparent",
                transition="none",
            )
        ],
    )

    script, duration = build_render_filtergraph(
        edl,
        has_audio=True,
        resolved_overlay_paths=[Path("/videos/assets/lower_third.webm")],
    )

    assert duration == 10.0
    assert "setpts=PTS-STARTPTS+2.000/TB,fps=30,format=rgba" in script
    assert "pad=1920:1080:(ow-iw)/2:(oh-ih)/2:color=0x00000000" in script
    assert "trim=duration=" not in script
    assert "shortest=0:eof_action=pass" in script
    assert "enable='between(t,2.000,6.500)'" in script
