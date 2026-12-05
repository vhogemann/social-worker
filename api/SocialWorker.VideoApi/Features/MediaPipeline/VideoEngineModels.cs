using System.Text.Json.Serialization;
using SocialWorker.VideoApi.Features.Edl.Models;

namespace SocialWorker.VideoApi.Features.MediaPipeline;

public sealed record VideoEngineProbeRequest(
    [property: JsonPropertyName("filePath")] string FilePath);

public sealed record VideoEngineProbeResponse(
    [property: JsonPropertyName("duration")] double Duration,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("fps")] double Fps,
    [property: JsonPropertyName("rotation")] int Rotation,
    [property: JsonPropertyName("hasAudio")] bool HasAudio,
    [property: JsonPropertyName("codecName")] string? CodecName,
    [property: JsonPropertyName("sizeBytes")] long SizeBytes);

public sealed record VideoEngineAnalyzeRequest(
    [property: JsonPropertyName("filePath")] string FilePath,
    [property: JsonPropertyName("audioOutputPath")] string AudioOutputPath,
    [property: JsonPropertyName("proxyOutputPath")] string ProxyOutputPath,
    [property: JsonPropertyName("silenceNoiseDb")] double SilenceNoiseDb = -35.0,
    [property: JsonPropertyName("silenceMinDuration")] double SilenceMinDuration = 0.45,
    [property: JsonPropertyName("waveformSamplesPerSecond")] int WaveformSamplesPerSecond = 4,
    [property: JsonPropertyName("proxyMaxHeight")] int ProxyMaxHeight = 720);

public sealed record VideoEngineAnalyzeResponse(
    [property: JsonPropertyName("probe")] VideoEngineProbeResponse Probe,
    [property: JsonPropertyName("audioPath")] string AudioPath,
    [property: JsonPropertyName("proxyPath")] string ProxyPath,
    [property: JsonPropertyName("silenceIntervals")] List<SilenceIntervalDto> SilenceIntervals,
    [property: JsonPropertyName("waveformPeaks")] List<double> WaveformPeaks);

public sealed record VideoEngineRenderRequest(
    [property: JsonPropertyName("sourceFilePath")] string? SourceFilePath,
    [property: JsonPropertyName("outputFilePath")] string OutputFilePath,
    [property: JsonPropertyName("edl")] VideoEdl Edl,
    [property: JsonPropertyName("jobId")] string? JobId = null,
    [property: JsonPropertyName("encoderOverride")] string? EncoderOverride = null,
    [property: JsonPropertyName("sourceClips")] Dictionary<string, string>? SourceClips = null,
    [property: JsonPropertyName("captionCues")] List<VideoCaptionCueDto>? CaptionCues = null);

public sealed record VideoEngineRenderStartResponse(
    [property: JsonPropertyName("jobId")] string JobId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("encoder")] string Encoder);

public sealed record VideoEngineRenderStatusResponse(
    [property: JsonPropertyName("jobId")] string JobId,
    [property: JsonPropertyName("status")] string Status,
    [property: JsonPropertyName("progressPercent")] int ProgressPercent,
    [property: JsonPropertyName("encoder")] string Encoder,
    [property: JsonPropertyName("outputPath")] string? OutputPath,
    [property: JsonPropertyName("outputDurationSeconds")] double? OutputDurationSeconds,
    [property: JsonPropertyName("error")] string? Error);
