namespace VoiceStudio.Core.Interfaces;

/// <summary>
/// Optional real-time mono 48 kHz auxiliary audio source (e.g. Karaoke Backing or Soundboard) mixed by AudioSession.
/// Must NOT allocate or block inside ReadMono48k.
/// </summary>
public interface IAuxiliaryAudioSource
{
    bool IsActive { get; }
    int ReadMono48k(Span<float> destination);
}
