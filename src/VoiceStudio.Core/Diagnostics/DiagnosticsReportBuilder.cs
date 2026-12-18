using System.Security.Cryptography;
using System.Text;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Diagnostics;

/// <summary>
/// Builds an opt-in, local-only, privacy-redacted diagnostics summary text (docs/05_PERFORMANCE.md & docs/07_RELEASE.md).
/// Redacts hardware EndpointIds via truncated SHA-256 hashes and excludes all user file paths, names, or audio data.
/// </summary>
public static class DiagnosticsReportBuilder
{
    public static string BuildRedactedReport(
        string appVersion,
        AppSettings settings,
        EngineState engineState,
        RecordState recordState,
        AudioErrorCode lastError,
        MeterSnapshot meter,
        PitchTelemetry pitch,
        AudioFormatInfo? negotiatedIn,
        AudioFormatInfo? negotiatedMon,
        AudioFormatInfo? negotiatedCable,
        int captureCount,
        int renderCount,
        bool virtualCableDetected)
    {
        var sb = new StringBuilder(1024);
        sb.AppendLine("=== Voice Studio — Redacted Local Diagnostics Report ===");
        sb.AppendLine($"GeneratedUtc:      {DateTimeOffset.UtcNow:yyyy-MM-ddTHH:mm:ssZ}");
        sb.AppendLine($"AppVersion:        {appVersion}");
        sb.AppendLine($"OSVersion:         {Environment.OSVersion}");
        sb.AppendLine($"ProcessArch:       {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        sb.AppendLine($"DotNetRuntime:     {Environment.Version}");
        sb.AppendLine($"LogicalProcessors: {Environment.ProcessorCount}");
        sb.AppendLine();
        sb.AppendLine("--- Engine & Route State (Redacted IDs) ---");
        sb.AppendLine($"EngineState:       {engineState}");
        sb.AppendLine($"RecordState:       {recordState}");
        sb.AppendLine($"LastErrorCode:     {lastError.ToContractCode()}");
        sb.AppendLine($"QualityMode:       {settings.Quality}");
        sb.AppendLine($"Theme / Lang:      {settings.Theme} / {settings.Language}");
        sb.AppendLine($"MasterMute:        {settings.MasterMute}");
        sb.AppendLine($"MonitorEnabled:    {settings.MonitorEnabled}");
        sb.AppendLine($"VirtualRoute:      {settings.VirtualRouteEnabled}");
        sb.AppendLine($"VirtualCableFound: {virtualCableDetected}");
        sb.AppendLine($"EndpointsFound:    Capture={captureCount}, Render={renderCount}");
        sb.AppendLine($"InputEndpointHash: {RedactId(settings.InputEndpointId)}");
        sb.AppendLine($"MonitorEndptHash:  {RedactId(settings.MonitorEndpointId)}");
        sb.AppendLine($"VirtualEndptHash:  {RedactId(settings.VirtualRenderEndpointId)}");
        sb.AppendLine();
        sb.AppendLine("--- Negotiated Audio Formats ---");
        sb.AppendLine($"InputFormat:       {negotiatedIn?.ToString() ?? "inactive"}");
        sb.AppendLine($"MonitorFormat:     {negotiatedMon?.ToString() ?? "inactive"}");
        sb.AppendLine($"VirtualFormat:     {negotiatedCable?.ToString() ?? "inactive"}");
        sb.AppendLine();
        sb.AppendLine("--- Real-Time Counters & Levels ---");
        sb.AppendLine($"EstimatedLatency:  {meter.LatencyMs:F1} ms");
        sb.AppendLine($"InputPeak / RMS:   {meter.InputPeakDbfs:F1} / {meter.InputRmsDbfs:F1} dBFS");
        sb.AppendLine($"OutputPeak / RMS:  {meter.OutputPeakDbfs:F1} / {meter.OutputRmsDbfs:F1} dBFS");
        sb.AppendLine($"ClipCount:         {meter.ClipCount}");
        sb.AppendLine($"UnderrunCount:     {meter.UnderrunCount}");
        sb.AppendLine($"OverrunCount:      {meter.OverrunCount}");
        sb.AppendLine($"PitchVoiced:       {pitch.IsVoiced} (Shift={pitch.AppliedShiftSemitones:+0.00;-0.00;0.00} st)");
        sb.AppendLine();
        sb.AppendLine("Privacy Guarantee: No personal paths, usernames, presets, or audio samples are included.");
        return sb.ToString();
    }

    public static string RedactId(string? rawEndpointId)
    {
        if (string.IsNullOrWhiteSpace(rawEndpointId))
        {
            return "none";
        }

        var bytes = Encoding.UTF8.GetBytes(rawEndpointId.Trim());
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return $"ep_{Convert.ToHexString(hash[..4]).ToLowerInvariant()}";
    }
}
