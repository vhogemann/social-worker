from pathlib import Path
from typing import Optional
from .models import EdlOverlay, VideoEdl


def _round_even(val: float) -> int:
    n = int(round(val))
    return n if n % 2 == 0 else n + 1


def _is_video_overlay(path: Path) -> bool:
    return path.suffix.lower() in {".webm", ".mov", ".mp4"}


def _canvas_dimensions(aspect_ratio: str) -> tuple[int, int]:
    if aspect_ratio == "9:16":
        return 1080, 1920
    return 1920, 1080


def _build_framing_filter(
    framing_mode: str,
    width: int,
    height: int,
    seg_idx: int,
    zoom_factor: float,
) -> str:
    if framing_mode == "blur_pad":
        base_chain = (
            f"split=2[bg_raw_{seg_idx}][fg_raw_{seg_idx}];"
            f"[bg_raw_{seg_idx}]scale={width}:{height}:force_original_aspect_ratio=increase,"
            f"crop={width}:{height},boxblur=24:2[bg_{seg_idx}];"
            f"[fg_raw_{seg_idx}]scale={width}:{height}:force_original_aspect_ratio=decrease,"
            f"scale=trunc(iw/2)*2:trunc(ih/2)*2[fg_{seg_idx}];"
            f"[bg_{seg_idx}][fg_{seg_idx}]overlay=(W-w)/2:(H-h)/2"
        )
    else:
        base_chain = (
            f"scale={width}:{height}:force_original_aspect_ratio=increase,"
            f"crop={width}:{height}:(iw-{width})/2:(ih-{height})/2"
        )

    if zoom_factor > 1.001:
        zw = _round_even(width * zoom_factor)
        zh = _round_even(height * zoom_factor)
        base_chain += f",scale={zw}:{zh},crop={width}:{height}:(iw-{width})/2:(ih-{height})/2"

    return base_chain


def _overlay_layout_spec(layout: str, width: int, height: int) -> tuple[str, str, str]:
    is_portrait = height > width
    if layout == "pip_top_right":
        pip_w = _round_even(width * (0.46 if is_portrait else 0.38))
        pip_h = _round_even(height * (0.30 if is_portrait else 0.42))
        margin_x = _round_even(width * (0.04 if is_portrait else 0.03))
        margin_y = _round_even(height * (0.03 if is_portrait else 0.04))
        return (
            f"scale={pip_w}:{pip_h}:force_original_aspect_ratio=decrease,"
            f"scale=trunc(iw/2)*2:trunc(ih/2)*2",
            f"W-w-{margin_x}",
            f"{margin_y}",
        )
    if layout == "pip_bottom_right":
        pip_w = _round_even(width * (0.46 if is_portrait else 0.38))
        pip_h = _round_even(height * (0.30 if is_portrait else 0.42))
        margin_x = _round_even(width * (0.04 if is_portrait else 0.03))
        margin_y = _round_even(height * (0.04 if is_portrait else 0.05))
        return (
            f"scale={pip_w}:{pip_h}:force_original_aspect_ratio=decrease,"
            f"scale=trunc(iw/2)*2:trunc(ih/2)*2",
            f"W-w-{margin_x}",
            f"H-h-{margin_y}",
        )
    if layout == "split_top":
        split_h = _round_even(height * 0.45)
        return (
            f"scale={width}:{split_h}:force_original_aspect_ratio=decrease,"
            f"pad={width}:{split_h}:(ow-iw)/2:(oh-ih)/2:color=#09090b@1",
            "0",
            "0",
        )
    if layout == "lower_third":
        lt_w = _round_even(width * (0.90 if is_portrait else 0.86))
        lt_h = _round_even(height * (0.20 if is_portrait else 0.22))
        margin_y = _round_even(height * (0.04 if is_portrait else 0.05))
        return (
            f"scale={lt_w}:{lt_h}:force_original_aspect_ratio=decrease,"
            f"scale=trunc(iw/2)*2:trunc(ih/2)*2",
            "(W-w)/2",
            f"H-h-{margin_y}",
        )
    if layout == "fullscreen_transparent":
        return (
            f"scale={width}:{height}:force_original_aspect_ratio=decrease,"
            f"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=0x00000000",
            "0",
            "0",
        )
    return (
        f"scale={width}:{height}:force_original_aspect_ratio=decrease,"
        f"pad={width}:{height}:(ow-iw)/2:(oh-ih)/2:color=#09090b@1",
        "0",
        "0",
    )


def _escape_ffmpeg_filter_path(path: Path) -> str:
    raw = str(path)
    return raw.replace("\\", "\\\\").replace(":", "\\:").replace("'", "\\'")


def build_render_filtergraph(
    edl: VideoEdl,
    has_audio: bool,
    resolved_overlay_paths: list[Path],
    source_clips: Optional[list[tuple[str, bool]]] = None,
    subtitle_ass_path: Optional[Path] = None,
) -> tuple[str, float]:
    if not edl.segments:
        raise ValueError("EDL must contain at least one segment.")
    if len(resolved_overlay_paths) != len(edl.overlays):
        raise ValueError("Overlay path count does not match EDL overlay count.")

    clip_list = source_clips if source_clips else [("__default__", has_audio)]
    clip_input_map = {cid: idx for idx, (cid, _) in enumerate(clip_list)}
    clip_has_audio = [ha for _, ha in clip_list]
    any_audio = any(clip_has_audio)

    width, height = _canvas_dimensions(edl.aspectRatio)
    lines: list[str] = []
    segment_durations: list[float] = []
    segment_clip_indices: list[int] = []

    for idx, seg in enumerate(edl.segments):
        if seg.sourceStart < 0 or seg.sourceEnd <= seg.sourceStart:
            raise ValueError(f"Invalid segment '{seg.id}' range: {seg.sourceStart}..{seg.sourceEnd}")
        seg_dur = seg.sourceEnd - seg.sourceStart
        segment_durations.append(seg_dur)

        if seg.clipId and seg.clipId in clip_input_map:
            src_idx = clip_input_map[seg.clipId]
        elif "__default__" in clip_input_map:
            src_idx = clip_input_map["__default__"]
        elif len(clip_list) == 1:
            src_idx = 0
        else:
            raise ValueError(f"Segment '{seg.id}' references unknown clipId '{seg.clipId}'.")
        segment_clip_indices.append(src_idx)

        zoom = (
            edl.jumpCutSmoothing.alternatingZoomFactor
            if (edl.jumpCutSmoothing.enabled and idx % 2 == 1)
            else 1.0
        )
        seg_framing = seg.framingMode or edl.framingMode
        framing = _build_framing_filter(seg_framing, width, height, idx, zoom)
        lines.append(
            f"[{src_idx}:v]trim=start={seg.sourceStart:.3f}:end={seg.sourceEnd:.3f},"
            f"setpts=PTS-STARTPTS,{framing},setsar=1,fps=30[vseg{idx}];"
        )

    total_duration = round(sum(segment_durations), 3)

    if len(edl.segments) == 1:
        current_video_label = "vseg0"
    else:
        concat_inputs = "".join(f"[vseg{i}]" for i in range(len(edl.segments)))
        lines.append(f"{concat_inputs}concat=n={len(edl.segments)}:v=1:a=0[v_base];")
        current_video_label = "v_base"

    if any_audio:
        fade_sec = edl.audio.crossfadeMs / 2000.0
        is_multi_clip_normalized = len(clip_list) > 1 and edl.audio.normalizeLoudness

        seg_audio_input: dict[int, str] = {}
        if is_multi_clip_normalized:
            usage_by_src: dict[int, list[int]] = {}
            for idx, src_idx in enumerate(segment_clip_indices):
                if clip_has_audio[src_idx]:
                    usage_by_src.setdefault(src_idx, []).append(idx)

            for src_idx, seg_indices in usage_by_src.items():
                norm_chain = (
                    f"[{src_idx}:a]aresample=48000,"
                    f"aformat=sample_fmts=fltp:channel_layouts=stereo,"
                    f"loudnorm=I={edl.audio.targetLufs:.1f}:TP=-1.5:LRA=11"
                )
                if len(seg_indices) == 1:
                    label = f"ac_{src_idx}_0"
                    lines.append(f"{norm_chain}[{label}];")
                    seg_audio_input[seg_indices[0]] = label
                else:
                    split_labels = []
                    for k, seg_i in enumerate(seg_indices):
                        lbl = f"ac_{src_idx}_{k}"
                        split_labels.append(f"[{lbl}]")
                        seg_audio_input[seg_i] = lbl
                    lines.append(f"{norm_chain},asplit={len(seg_indices)}{''.join(split_labels)};")

        for idx, seg in enumerate(edl.segments):
            seg_dur = segment_durations[idx]
            src_idx = segment_clip_indices[idx]
            if not clip_has_audio[src_idx]:
                lines.append(f"anullsrc=r=48000:cl=stereo:d={seg_dur:.3f}[aseg{idx}];")
                continue

            audio_filters = [
                f"atrim=start={seg.sourceStart:.3f}:end={seg.sourceEnd:.3f}",
                "asetpts=PTS-STARTPTS",
            ]
            if not is_multi_clip_normalized:
                audio_filters.append("aresample=48000")
                audio_filters.append("aformat=sample_fmts=fltp:channel_layouts=stereo")

            if len(edl.segments) > 1 and fade_sec > 0 and seg_dur >= 0.05:
                clamped_fade = min(fade_sec, seg_dur * 0.35)
                if idx > 0:
                    audio_filters.append(f"afade=t=in:st=0:d={clamped_fade:.4f}")
                if idx < len(edl.segments) - 1:
                    fade_out_start = max(0.0, seg_dur - clamped_fade)
                    audio_filters.append(f"afade=t=out:st={fade_out_start:.4f}:d={clamped_fade:.4f}")

            in_label = seg_audio_input.get(idx, f"{src_idx}:a")
            lines.append(f"[{in_label}]{','.join(audio_filters)}[aseg{idx}];")

        if len(edl.segments) == 1:
            audio_source_label = "aseg0"
        else:
            aconcat_inputs = "".join(f"[aseg{i}]" for i in range(len(edl.segments)))
            lines.append(f"{aconcat_inputs}concat=n={len(edl.segments)}:v=0:a=1[a_joined];")
            audio_source_label = "a_joined"

        if edl.audio.normalizeLoudness and not is_multi_clip_normalized:
            lines.append(
                f"[{audio_source_label}]loudnorm=I={edl.audio.targetLufs:.1f}:TP=-1.5:LRA=11[a_out];"
            )
        else:
            lines.append(f"[{audio_source_label}]anull[a_out];")

    overlay_input_offset = len(clip_list)
    for ov_idx, ov in enumerate(edl.overlays):
        if ov.timelineStart < 0 or ov.timelineEnd <= ov.timelineStart:
            raise ValueError(f"Invalid overlay '{ov.id}' timeline range: {ov.timelineStart}..{ov.timelineEnd}")

        input_index = overlay_input_offset + ov_idx
        scale_filter, pos_x, pos_y = _overlay_layout_spec(ov.layout, width, height)
        ov_dur = ov.timelineEnd - ov.timelineStart
        is_video = _is_video_overlay(resolved_overlay_paths[ov_idx])

        if is_video:
            ov_chain = [
                f"setpts=PTS-STARTPTS+{ov.timelineStart:.3f}/TB",
                "fps=30",
                "format=rgba",
                scale_filter,
            ]
        else:
            ov_chain = [
                f"trim=duration={ov.timelineEnd + 0.1:.3f}",
                "setpts=PTS-STARTPTS",
                "format=rgba",
                scale_filter,
            ]
        if ov.transition == "fade" and ov.transitionDurationMs > 0:
            fade_s = min(ov.transitionDurationMs / 1000.0, ov_dur * 0.4)
            if fade_s > 0.01:
                ov_chain.append(f"fade=t=in:st={ov.timelineStart:.3f}:d={fade_s:.3f}:alpha=1")
                ov_chain.append(f"fade=t=out:st={ov.timelineEnd - fade_s:.3f}:d={fade_s:.3f}:alpha=1")

        ov_label = f"ov{ov_idx}"
        next_video_label = f"v_ov_{ov_idx}"
        lines.append(f"[{input_index}:v]{','.join(ov_chain)}[{ov_label}];")
        overlay_opts = f"enable='between(t,{ov.timelineStart:.3f},{ov.timelineEnd:.3f})':shortest=0:eof_action=pass"
        lines.append(
            f"[{current_video_label}][{ov_label}]overlay={pos_x}:{pos_y}:{overlay_opts}[{next_video_label}];"
        )
        current_video_label = next_video_label

    if subtitle_ass_path is not None:
        escaped_ass = _escape_ffmpeg_filter_path(subtitle_ass_path)
        lines.append(f"[{current_video_label}]ass='{escaped_ass}'[v_sub];")
        current_video_label = "v_sub"

    if current_video_label != "v_out":
        lines.append(f"[{current_video_label}]null[v_out]")

    script = "\n".join(lines)
    if script.endswith(";"):
        script = script[:-1]
    return script, total_duration
