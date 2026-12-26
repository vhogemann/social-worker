from typing import Literal, Optional
from pydantic import BaseModel, Field


class HealthResponse(BaseModel):
    status: str
    encoder: str
    version: str = "1.0.0"


class ProbeRequest(BaseModel):
    filePath: str = Field(min_length=1)


class ProbeResponse(BaseModel):
    duration: float
    width: int
    height: int
    fps: float
    rotation: int
    hasAudio: bool
    codecName: Optional[str] = None
    sizeBytes: int


class SilenceInterval(BaseModel):
    start: float
    end: float
    duration: float


class AnalyzeRequest(BaseModel):
    filePath: str = Field(min_length=1)
    audioOutputPath: str = Field(min_length=1)
    proxyOutputPath: str = Field(min_length=1)
    silenceNoiseDb: float = -35.0
    silenceMinDuration: float = Field(default=0.45, ge=0.1, le=10.0)
    waveformSamplesPerSecond: int = Field(default=4, ge=1, le=20)
    proxyMaxHeight: int = Field(default=720, ge=240, le=1080)


class AnalyzeResponse(BaseModel):
    probe: ProbeResponse
    audioPath: str
    proxyPath: str
    silenceIntervals: list[SilenceInterval]
    waveformPeaks: list[float]


class EdlAudioSettings(BaseModel):
    normalizeLoudness: bool = True
    targetLufs: float = -14.0
    crossfadeMs: int = Field(default=25, ge=0, le=200)


class EdlJumpCutSettings(BaseModel):
    enabled: bool = True
    alternatingZoomFactor: float = Field(default=1.04, ge=1.0, le=1.25)


class EdlSegment(BaseModel):
    id: str = Field(min_length=1)
    clipId: Optional[str] = None
    sourceStart: float = Field(ge=0.0)
    sourceEnd: float = Field(gt=0.0)
    framingMode: Optional[Literal["crop", "blur_pad"]] = None
    label: Optional[str] = None
    reason: Optional[str] = None


OverlayLayout = Literal["fullscreen", "fullscreen_transparent", "pip_top_right", "pip_bottom_right", "split_top", "lower_third"]
OverlayTransition = Literal["none", "fade"]
TextOverlayPreset = Literal["title", "callout", "lower_third", "badge"]
TextOverlayPosition = Literal["top", "center", "bottom", "top_left", "top_right", "bottom_left", "bottom_right"]
CaptionStyle = Literal["word_highlight", "bold_outline", "clean_bar"]
CaptionPosition = Literal["bottom", "center", "top"]


class EdlOverlay(BaseModel):
    id: str = Field(min_length=1)
    filePath: str = Field(min_length=1)
    timelineStart: float = Field(ge=0.0)
    timelineEnd: float = Field(gt=0.0)
    layout: OverlayLayout = "fullscreen"
    transition: OverlayTransition = "fade"
    transitionDurationMs: int = Field(default=300, ge=0, le=2000)
    kind: Optional[str] = None
    title: Optional[str] = None


class EdlTextOverlay(BaseModel):
    id: str = Field(min_length=1)
    text: str = Field(min_length=1)
    subtitle: Optional[str] = None
    timelineStart: float = Field(ge=0.0)
    timelineEnd: float = Field(gt=0.0)
    preset: TextOverlayPreset = "callout"
    position: TextOverlayPosition = "top"
    fontScale: float = Field(default=1.0, ge=0.6, le=2.0)
    color: str = "#FFFFFF"
    backgroundColor: Optional[str] = "#09090B"
    backgroundOpacity: float = Field(default=0.78, ge=0.0, le=1.0)
    transition: OverlayTransition = "fade"
    transitionDurationMs: int = Field(default=250, ge=0, le=2000)


class EdlCaptionCueOverride(BaseModel):
    index: int = Field(ge=0)
    text: Optional[str] = None
    hidden: bool = False


class EdlCaptionSettings(BaseModel):
    enabled: bool = False
    style: CaptionStyle = "word_highlight"
    position: CaptionPosition = "bottom"
    maxWordsPerCue: int = Field(default=4, ge=1, le=10)
    fontScale: float = Field(default=1.0, ge=0.7, le=1.8)
    uppercase: bool = False
    primaryColor: str = "#FFFFFF"
    highlightColor: str = "#FACC15"
    cueOverrides: list[EdlCaptionCueOverride] = Field(default_factory=list)


class CaptionWord(BaseModel):
    word: str
    start: float
    end: float


class CaptionCue(BaseModel):
    index: int
    start: float
    end: float
    text: str
    words: list[CaptionWord] = Field(default_factory=list)


class VideoEdl(BaseModel):
    schemaVersion: int = 1
    aspectRatio: Literal["16:9", "9:16"] = "16:9"
    framingMode: Literal["crop", "blur_pad"] = "crop"
    targetDurationSeconds: Optional[int] = None
    audio: EdlAudioSettings = Field(default_factory=EdlAudioSettings)
    jumpCutSmoothing: EdlJumpCutSettings = Field(default_factory=EdlJumpCutSettings)
    segments: list[EdlSegment] = Field(default_factory=list)
    overlays: list[EdlOverlay] = Field(default_factory=list)
    textOverlays: list[EdlTextOverlay] = Field(default_factory=list)
    captions: EdlCaptionSettings = Field(default_factory=EdlCaptionSettings)


class RenderRequest(BaseModel):
    sourceFilePath: Optional[str] = None
    outputFilePath: str = Field(min_length=1)
    edl: VideoEdl
    sourceClips: dict[str, str] = Field(default_factory=dict)
    captionCues: list[CaptionCue] = Field(default_factory=list)
    jobId: Optional[str] = None
    encoderOverride: Optional[Literal["auto", "nvenc", "cpu"]] = None


class RenderStartResponse(BaseModel):
    jobId: str
    status: str
    encoder: str


class RenderJobStatus(BaseModel):
    jobId: str
    status: Literal["queued", "running", "completed", "failed"]
    progressPercent: int
    encoder: str
    outputPath: Optional[str] = None
    outputDurationSeconds: Optional[float] = None
    error: Optional[str] = None
