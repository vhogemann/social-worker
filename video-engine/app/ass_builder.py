import re
from typing import Optional
from .models import CaptionCue, EdlTextOverlay, VideoEdl

_HEX_RE = re.compile(r"^#[0-9a-fA-F]{6}$")

_POSITION_TO_ASS_ALIGN = {
    "bottom_left": 1,
    "bottom": 2,
    "bottom_right": 3,
    "center": 5,
    "top_left": 7,
    "top": 8,
    "top_right": 9,
}

_CAPTION_POS_TO_ALIGN = {
    "bottom": 2,
    "center": 5,
    "top": 8,
}


def _hex_to_ass_color(hex_color: Optional[str], alpha_0_to_1: float = 1.0, fallback: str = "#FFFFFF") -> str:
    candidate = (hex_color or "").strip()
    if not _HEX_RE.match(candidate):
        candidate = fallback
    r = int(candidate[1:3], 16)
    g = int(candidate[3:5], 16)
    b = int(candidate[5:7], 16)
    clamped = max(0.0, min(1.0, float(alpha_0_to_1)))
    ass_alpha = int(round((1.0 - clamped) * 255))
    return f"&H{ass_alpha:02X}{b:02X}{g:02X}{r:02X}"


def _hex_to_ass_bgr(hex_color: Optional[str], fallback: str = "#FFFFFF") -> str:
    candidate = (hex_color or "").strip()
    if not _HEX_RE.match(candidate):
        candidate = fallback
    r = int(candidate[1:3], 16)
    g = int(candidate[3:5], 16)
    b = int(candidate[5:7], 16)
    return f"&H{b:02X}{g:02X}{r:02X}&"


def _ass_alpha_tag(alpha_0_to_1: float) -> str:
    clamped = max(0.0, min(1.0, float(alpha_0_to_1)))
    ass_alpha = int(round((1.0 - clamped) * 255))
    return f"&H{ass_alpha:02X}&"


def _escape_ass_text(text: str) -> str:
    escaped = text.replace("\\", "\\\\").replace("{", "\\{").replace("}", "\\}")
    return escaped.replace("\r\n", "\n").replace("\r", "\n").replace("\n", "\\N")


def _format_ass_time(seconds: float) -> str:
    safe = max(0.0, float(seconds))
    total_cs = int(round(safe * 100.0))
    cs = total_cs % 100
    total_secs = total_cs // 100
    secs = total_secs % 60
    total_mins = total_secs // 60
    mins = total_mins % 60
    hours = total_mins // 60
    return f"{hours}:{mins:02d}:{secs:02d}.{cs:02d}"


def _canvas_dimensions(aspect_ratio: str) -> tuple[int, int]:
    if aspect_ratio == "9:16":
        return 1080, 1920
    return 1920, 1080


def _build_text_overlay_event(
    tov: EdlTextOverlay,
    is_portrait: bool,
) -> str:
    align = _POSITION_TO_ASS_ALIGN.get(tov.position, 8)
    preset_base_size = {
        "title": 84 if is_portrait else 76,
        "callout": 56 if is_portrait else 50,
        "lower_third": 48 if is_portrait else 44,
        "badge": 42 if is_portrait else 38,
    }.get(tov.preset, 52)
    font_size = max(22, int(round(preset_base_size * tov.fontScale)))
    sub_size = max(18, int(round(font_size * 0.64)))

    text_color = _hex_to_ass_bgr(tov.color, "#FFFFFF")
    bg_raw = (tov.backgroundColor or "").strip().lower()
    has_bg = bg_raw != "" and bg_raw != "transparent" and tov.backgroundOpacity > 0.01

    tags = [f"\\an{align}", f"\\fs{font_size}", f"\\c{text_color}"]
    if has_bg:
        bg_bgr = _hex_to_ass_bgr(tov.backgroundColor, "#09090B")
        bg_alpha = _ass_alpha_tag(tov.backgroundOpacity)
        tags.extend(["\\bord14", "\\shad0", f"\\3c{bg_bgr}", f"\\3a{bg_alpha}"])
    else:
        tags.extend(["\\bord4", "\\shad2", "\\3c&H000000&", "\\3a&H00&"])

    dur = max(0.0, tov.timelineEnd - tov.timelineStart)
    if tov.transition == "fade" and tov.transitionDurationMs > 0 and dur > 0.05:
        fade_ms = min(tov.transitionDurationMs, int(dur * 400))
        if fade_ms > 0:
            tags.append(f"\\fad({fade_ms},{fade_ms})")

    style_name = {
        "title": "TextTitle",
        "callout": "TextCallout",
        "lower_third": "TextLowerThird",
        "badge": "TextBadge",
    }.get(tov.preset, "TextCallout")

    if has_bg and tov.preset in ("callout", "lower_third", "badge"):
        style_name = f"{style_name}Box"

    body = _escape_ass_text(tov.text)
    if tov.subtitle and tov.subtitle.strip():
        body += f"\\N{{\\fs{sub_size}\\b0}}{_escape_ass_text(tov.subtitle.strip())}"

    return (
        f"Dialogue: 2,{_format_ass_time(tov.timelineStart)},{_format_ass_time(tov.timelineEnd)},"
        f"{style_name},,0,0,0,,{{{''.join(tags)}}}{body}"
    )


def _render_word_highlight_line(
    words: list[tuple[str, float, float]],
    active_idx: Optional[int],
    pri_color: str,
    hi_color: str,
    uppercase: bool,
) -> str:
    parts: list[str] = []
    for idx, (word_text, _, _) in enumerate(words):
        display_word = word_text.upper() if uppercase else word_text
        escaped = _escape_ass_text(display_word)
        if active_idx is not None and idx == active_idx:
            parts.append(f"{{\\c{hi_color}\\fscx106\\fscy106}}{escaped}{{\\c{pri_color}\\fscx100\\fscy100}}")
        else:
            parts.append(escaped)
    return " ".join(parts)


def _build_caption_events(edl: VideoEdl, cues: list[CaptionCue]) -> list[str]:
    captions = edl.captions
    pri_color = _hex_to_ass_bgr(captions.primaryColor, "#FFFFFF")
    hi_color = _hex_to_ass_bgr(captions.highlightColor, "#FACC15")
    events: list[str] = []

    for cue in cues:
        if cue.end <= cue.start + 0.01:
            continue

        text_value = cue.text.strip()
        if not text_value:
            continue

        if captions.style == "word_highlight" and cue.words:
            normalized_words = [
                (
                    w.word,
                    max(cue.start, min(cue.end, w.start)),
                    max(cue.start, min(cue.end, max(w.start + 0.02, w.end))),
                )
                for w in cue.words
                if w.word.strip()
            ]
            if normalized_words:
                slices: list[tuple[float, float, Optional[int]]] = []
                cursor = cue.start
                for w_idx, (_, w_start, w_end) in enumerate(normalized_words):
                    if w_start > cursor + 0.015:
                        slices.append((cursor, w_start, None))
                    seg_start = max(cursor, w_start)
                    seg_end = max(seg_start, w_end)
                    if seg_end > seg_start + 0.01:
                        slices.append((seg_start, seg_end, w_idx))
                        cursor = seg_end
                if cue.end > cursor + 0.015:
                    slices.append((cursor, cue.end, None))
                elif not slices:
                    slices.append((cue.start, cue.end, 0))

                for s_start, s_end, active_idx in slices:
                    rendered = _render_word_highlight_line(
                        normalized_words,
                        active_idx,
                        pri_color,
                        hi_color,
                        captions.uppercase,
                    )
                    events.append(
                        f"Dialogue: 3,{_format_ass_time(s_start)},{_format_ass_time(s_end)},"
                        f"CaptionBase,,0,0,0,,{rendered}"
                    )
                continue

        display_text = text_value.upper() if captions.uppercase else text_value
        events.append(
            f"Dialogue: 3,{_format_ass_time(cue.start)},{_format_ass_time(cue.end)},"
            f"CaptionBase,,0,0,0,,{_escape_ass_text(display_text)}"
        )

    return events


def build_ass_document(edl: VideoEdl, caption_cues: list[CaptionCue]) -> Optional[str]:
    has_captions = bool(edl.captions.enabled and caption_cues)
    has_text = bool(edl.textOverlays)
    if not has_captions and not has_text:
        return None

    width, height = _canvas_dimensions(edl.aspectRatio)
    is_portrait = height > width

    cap = edl.captions
    cap_base_fs = max(24, int(round((66 if is_portrait else 56) * cap.fontScale)))
    cap_align = _CAPTION_POS_TO_ALIGN.get(cap.position, 2)
    cap_margin_lr = 72 if is_portrait else 120
    cap_margin_v = (240 if is_portrait else 80) if cap.position == "bottom" else (120 if is_portrait else 70)

    cap_pri = _hex_to_ass_color(cap.primaryColor, 1.0, "#FFFFFF")
    cap_sec = _hex_to_ass_color(cap.highlightColor, 1.0, "#FACC15")
    if cap.style == "clean_bar":
        cap_border_style = 3
        cap_outline = 14
        cap_shadow = 0
        cap_outline_col = "&H3809090B"
        cap_back_col = "&H3809090B"
    elif cap.style == "bold_outline":
        cap_border_style = 1
        cap_outline = 7
        cap_shadow = 3
        cap_outline_col = "&H00000000"
        cap_back_col = "&HAA000000"
    else:
        cap_border_style = 1
        cap_outline = 6
        cap_shadow = 2
        cap_outline_col = "&H00000000"
        cap_back_col = "&H99000000"

    txt_margin_lr = 72 if is_portrait else 110
    txt_margin_v = 110 if is_portrait else 70
    lt_margin_v = 200 if is_portrait else 80

    lines = [
        "[Script Info]",
        "ScriptType: v4.00+",
        f"PlayResX: {width}",
        f"PlayResY: {height}",
        "WrapStyle: 2",
        "ScaledBorderAndShadow: yes",
        "",
        "[V4+ Styles]",
        "Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding",
        f"Style: CaptionBase,DejaVu Sans,{cap_base_fs},{cap_pri},{cap_sec},{cap_outline_col},{cap_back_col},-1,0,0,0,100,100,0,0,{cap_border_style},{cap_outline},{cap_shadow},{cap_align},{cap_margin_lr},{cap_margin_lr},{cap_margin_v},1",
        f"Style: TextTitle,DejaVu Sans,{84 if is_portrait else 76},&H00FFFFFF,&H00FFFFFF,&H00000000,&H99000000,-1,0,0,0,100,100,0,0,1,5,2,8,{txt_margin_lr},{txt_margin_lr},{txt_margin_v},1",
        f"Style: TextCallout,DejaVu Sans,{56 if is_portrait else 50},&H00FFFFFF,&H00FFFFFF,&H00000000,&H99000000,-1,0,0,0,100,100,0,0,1,4,2,8,{txt_margin_lr},{txt_margin_lr},{txt_margin_v},1",
        f"Style: TextCalloutBox,DejaVu Sans,{56 if is_portrait else 50},&H00FFFFFF,&H00FFFFFF,&H3809090B,&H3809090B,-1,0,0,0,100,100,0,0,3,14,0,8,{txt_margin_lr},{txt_margin_lr},{txt_margin_v},1",
        f"Style: TextLowerThird,DejaVu Sans,{48 if is_portrait else 44},&H00FFFFFF,&H00FFFFFF,&H00000000,&H99000000,-1,0,0,0,100,100,0,0,1,4,2,2,{txt_margin_lr},{txt_margin_lr},{lt_margin_v},1",
        f"Style: TextLowerThirdBox,DejaVu Sans,{48 if is_portrait else 44},&H00FFFFFF,&H00FFFFFF,&H3809090B,&H3809090B,-1,0,0,0,100,100,0,0,3,14,0,2,{txt_margin_lr},{txt_margin_lr},{lt_margin_v},1",
        f"Style: TextBadge,DejaVu Sans,{42 if is_portrait else 38},&H00FFFFFF,&H00FFFFFF,&H00000000,&H99000000,-1,0,0,0,100,100,0,0,1,4,2,9,{txt_margin_lr},{txt_margin_lr},{txt_margin_v},1",
        f"Style: TextBadgeBox,DejaVu Sans,{42 if is_portrait else 38},&H00FFFFFF,&H00FFFFFF,&H3809090B,&H3809090B,-1,0,0,0,100,100,0,0,3,14,0,9,{txt_margin_lr},{txt_margin_lr},{txt_margin_v},1",
        "",
        "[Events]",
        "Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text",
    ]

    for tov in edl.textOverlays:
        if tov.timelineEnd > tov.timelineStart + 0.01:
            lines.append(_build_text_overlay_event(tov, is_portrait))

    if has_captions:
        lines.extend(_build_caption_events(edl, caption_cues))

    return "\n".join(lines) + "\n"
