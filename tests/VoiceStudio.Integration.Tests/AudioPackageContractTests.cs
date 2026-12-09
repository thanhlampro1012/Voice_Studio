using VoiceStudio.Audio;
using Xunit;

namespace VoiceStudio.Integration.Tests;

public sealed class AudioPackageContractTests
{
    [Fact]
    public void PinnedNAudioWasapi_LoadsRequiredTypesWithoutActivatingDevices()
    {
        var wasapiInfo = WasapiCapabilityMarker.GetPinnedWasapiAssemblyVersion();
        var coreInfo = WasapiCapabilityMarker.GetPinnedCoreAssemblyVersion();
        var types = WasapiCapabilityMarker.GetRequiredContractTypes();

        Assert.Contains("NAudio.Wasapi", wasapiInfo, StringComparison.Ordinal);
        Assert.Contains("NAudio.Core", coreInfo, StringComparison.Ordinal);
        Assert.Equal(8, types.Count);
        Assert.All(types, t => Assert.NotNull(t.AssemblyQualifiedName));
    }

    [Fact]
    public async Task NullAudioSession_RemainsOff_AndStopsIdempotently()
    {
        using var session = new NullAudioSession();
        var started = await session.StartAsync(new VoiceStudio.Core.Contracts.AppSettings(), CancellationToken.None);

        Assert.False(started);
        Assert.Equal(VoiceStudio.Core.Contracts.EngineState.Off, session.State);

        await session.StopAsync(CancellationToken.None);
        Assert.Equal(VoiceStudio.Core.Contracts.EngineState.Off, session.State);
    }
}
