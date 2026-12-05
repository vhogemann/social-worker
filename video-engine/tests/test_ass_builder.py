from app.ass_builder import build_ass_document
from app.models import (
    CaptionCue,
    CaptionWord,
    EdlCaptionSettings,
    EdlSegment,
    EdlTextOverlay,
    VideoEdl,
)


def _sample_edl() -> VideoEdl:
    return VideoEdl(
        aspectRatio="9:16",
        segments=[EdlSegment(id="seg_01", sourceStart=0.0, sourceEnd=5.0)],
    )


def test_build_ass_document_returns_none_when_no_captions_or_text_overlays():
    edl = _sample_edl()
    assert build_ass_document(edl, []) is None
    assert (
        build_ass_document(
            edl,
            [CaptionCue(index=0, start=0.2, end=1.4, text="Hello world", words=[])],
        )
        is None
    )


def test_build_ass_document_renders_word_highlight_slices_and_uppercase():
    edl = _sample_edl().model_copy(
        update={
            "captions": EdlCaptionSettings(
                enabled=True,
                style="word_highlight",
                position="bottom",
                uppercase=True,
                primaryColor="#FFFFFF",
                highlightColor="#FACC15",
            )
        }
    )
    cues = [
        CaptionCue(
            index=0,
            start=0.5,
            end=2.0,
            text="Ship {fast} today",
            words=[
                CaptionWord(word="Ship", start=0.5, end=0.9),
                CaptionWord(word="{fast}", start=0.95, end=1.4),
                CaptionWord(word="today", start=1.45, end=1.95),
            ],
        )
    ]

    ass = build_ass_document(edl, cues)
    assert ass is not None
    assert "PlayResX: 1080" in ass
    assert "PlayResY: 1920" in ass
    assert "Style: CaptionBase,DejaVu Sans," in ass
    assert "\\fscx106\\fscy106}SHIP{\\c&HFFFFFF&\\fscx100\\fscy100} \\{FAST\\} TODAY" in ass
    assert "\\fscx106\\fscy106}\\{FAST\\}{\\c&HFFFFFF&\\fscx100\\fscy100}" in ass


def test_build_ass_document_supports_bold_outline_clean_bar_and_text_overlays():
    edl = VideoEdl(
        aspectRatio="16:9",
        segments=[EdlSegment(id="seg_01", sourceStart=0.0, sourceEnd=6.0)],
        captions=EdlCaptionSettings(
            enabled=True,
            style="clean_bar",
            position="top",
            uppercase=False,
        ),
        textOverlays=[
            EdlTextOverlay(
                id="txt_01",
                text="Linux on MacBook Air",
                subtitle="Step 1: USB Boot",
                timelineStart=0.2,
                timelineEnd=3.0,
                preset="lower_third",
                position="bottom_left",
                color="#10B981",
                backgroundColor="#111827",
                backgroundOpacity=0.85,
                transition="fade",
                transitionDurationMs=300,
            )
        ],
    )
    cues = [
        CaptionCue(index=0, start=0.0, end=2.0, text="Welcome back", words=[]),
    ]

    ass = build_ass_document(edl, cues)
    assert ass is not None
    assert "PlayResX: 1920" in ass
    assert "PlayResY: 1080" in ass
    assert ",3,14,0,8," in ass
    assert "TextLowerThirdBox" in ass
    assert "\\an1" in ass
    assert "\\fad(300,300)" in ass
    assert "Linux on MacBook Air\\N{\\fs" in ass
    assert "Step 1: USB Boot" in ass
    assert "Dialogue: 3,0:00:00.00,0:00:02.00,CaptionBase,,0,0,0,,Welcome back" in ass

    edl_bold = edl.model_copy(
        update={
            "captions": EdlCaptionSettings(enabled=True, style="bold_outline", position="center")
        }
    )
    ass_bold = build_ass_document(edl_bold, cues)
    assert ass_bold is not None
    assert ",1,7,3,5," in ass_bold
