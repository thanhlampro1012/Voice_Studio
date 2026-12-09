using System.Reflection;

namespace VoiceStudio.Audio;

/// <summary>
/// Compile-time and reflection metadata marker for pinned NAudio packages.
/// Does NOT instantiate any audio devices or WASAPI handles.
/// </summary>
public static class WasapiCapabilityMarker
{
    public static string GetPinnedWasapiAssemblyVersion()
    {
        var wasapiAsm = typeof(NAudio.CoreAudioApi.MMDeviceEnumerator).Assembly.GetName();
        return $"{wasapiAsm.Name} {wasapiAsm.Version}";
    }

    public static string GetPinnedCoreAssemblyVersion()
    {
        var coreAsm = typeof(NAudio.Wave.WaveFormat).Assembly.GetName();
        return $"{coreAsm.Name} {coreAsm.Version}";
    }

    public static IReadOnlyList<Type> GetRequiredContractTypes() =>
    [
        typeof(NAudio.CoreAudioApi.MMDeviceEnumerator),
        typeof(NAudio.Wave.WasapiRecorderBuilder),
        typeof(NAudio.Wave.WasapiRecorder),
        typeof(NAudio.Wave.WasapiPlayerBuilder),
        typeof(NAudio.Wave.WasapiPlayer),
        typeof(NAudio.Wave.MediaFoundationReader),
        typeof(NAudio.Wave.WaveFileWriter),
        typeof(NAudio.Wave.SampleProviders.SmbPitchShiftingSampleProvider)
    ];
}
