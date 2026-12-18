using NAudio.Wave;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Audio;

public static class WasapiFormatHelper
{
    public static AudioFormatInfo? TryConvertWaveFormat(WaveFormat? wf)
    {
        if (wf is null)
        {
            return null;
        }

        if (wf.Encoding == WaveFormatEncoding.IeeeFloat)
        {
            return new AudioFormatInfo(wf.SampleRate, wf.Channels, wf.BitsPerSample, IsIeeeFloat: true);
        }

        if (wf.Encoding == WaveFormatEncoding.Pcm)
        {
            return new AudioFormatInfo(wf.SampleRate, wf.Channels, wf.BitsPerSample, IsIeeeFloat: false);
        }

        if (wf is WaveFormatExtensible ext)
        {
            if (ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT)
            {
                return new AudioFormatInfo(wf.SampleRate, wf.Channels, wf.BitsPerSample, IsIeeeFloat: true);
            }

            if (ext.SubFormat == AudioMediaSubtypes.MEDIASUBTYPE_PCM)
            {
                return new AudioFormatInfo(wf.SampleRate, wf.Channels, wf.BitsPerSample, IsIeeeFloat: false);
            }
        }

        return null;
    }

    public static bool IsSupportedPcmOrFloat(AudioFormatInfo? info) =>
        info is not null &&
        info.SampleRate is >= 8000 and <= 192000 &&
        info.Channels is >= 1 and <= 8 &&
        ((info.IsIeeeFloat && info.BitsPerSample == 32) ||
         (!info.IsIeeeFloat && info.BitsPerSample is 16 or 24 or 32));
}
