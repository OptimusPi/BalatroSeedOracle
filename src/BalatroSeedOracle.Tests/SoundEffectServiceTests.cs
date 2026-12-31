using Xunit;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using BalatroSeedOracle.Services;

namespace BalatroSeedOracle.Tests;

public class SoundEffectServiceTests
{
    private static string SfxDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "BalatroSeedOracle", "Assets", "Audio", "SFX");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Assets/Audio/SFX not found above " + AppContext.BaseDirectory);
    }

    private static Stream OpenSfx(string name) => File.OpenRead(Path.Combine(SfxDir(), name));

    [Theory]
    [InlineData(SoundEffect.Button)]
    [InlineData(SoundEffect.Highlight)]
    [InlineData(SoundEffect.Paper)]
    public void Every_effect_decodes_to_stereo_mix_format_audio(SoundEffect effect)
    {
        using var stream = OpenSfx(SoundEffectService.FileNameOf(effect));
        var samples = SoundEffectService.Decode(stream);

        Assert.True(samples.Length > SoundEffectService.MixFormat.SampleRate / 20, "expected at least 50 ms of audio");
        Assert.Equal(0, samples.Length % 2);
        Assert.Contains(samples, s => Math.Abs(s) > 0.01f); // not silence
    }

    [Fact]
    public void Play_feeds_the_mixer_scaled_by_volume()
    {
        var volume = 0.5f;
        var service = new SoundEffectService(OpenSfx, () => volume);

        Assert.True(service.Play(SoundEffect.Paper));
        Assert.Equal(1, service.PlayCount);
        Assert.False(service.IsOutputRunning);

        var mixed = new float[SoundEffectService.MixFormat.SampleRate * 2];
        var read = service.Mixer!.Read((mixed).AsSpan(0, mixed.Length));
        Assert.Equal(mixed.Length, read);

        using var stream = OpenSfx("paper1.ogg");
        var source = SoundEffectService.Decode(stream);
        var peakSource = source.Max(Math.Abs);
        var peakMixed = mixed.Max(Math.Abs);
        Assert.InRange(peakMixed, peakSource * 0.49f, peakSource * 0.51f);
    }

    [Fact]
    public void Muted_or_zero_volume_plays_nothing()
    {
        var service = new SoundEffectService(OpenSfx, () => 0f);
        Assert.False(service.Play(SoundEffect.Button));
        Assert.Equal(0, service.PlayCount);
    }

    [Fact]
    public void Missing_asset_is_a_logged_no_op()
    {
        var service = new SoundEffectService(_ => throw new FileNotFoundException("gone"), () => 1f);
        Assert.False(service.Play(SoundEffect.Highlight));
        service.PlayCardDrop();
        service.PlayFilterSwitch();
    }

    /// <summary>A pair of headphones that can be pulled out.</summary>
    private sealed class FakeDevice : IWavePlayer
    {
        public PlaybackState PlaybackState { get; private set; }
        public bool Closed { get; private set; }
        public float Volume { get; set; } = 1f;
        public WaveFormat OutputWaveFormat => SoundEffectService.MixFormat;
        public event EventHandler<StoppedEventArgs>? PlaybackStopped;

        public void Init(IWaveProvider waveProvider) { }
        public void Play() => PlaybackState = PlaybackState.Playing;
        public void Pause() => PlaybackState = PlaybackState.Paused;
        public void Stop() => PlaybackState = PlaybackState.Stopped;
        public void Dispose() => Closed = true;

        public void Unplug()
        {
            PlaybackState = PlaybackState.Stopped;
            PlaybackStopped?.Invoke(this, new StoppedEventArgs(new IOException("no driver")));
        }
    }

    [Fact]
    public void Sound_comes_back_when_a_device_does()
    {
        var plugged = false;
        var devices = new List<FakeDevice>();
        IWavePlayer Open()
        {
            if (!Volatile.Read(ref plugged))
                throw new IOException("no device");
            var device = new FakeDevice();
            lock (devices)
                devices.Add(device);
            return device;
        }
        using var service = new SoundEffectService(OpenSfx, () => 1f, Open, TimeSpan.FromMilliseconds(20));
        int Waiting() => ((MixingSampleProvider)service.Mixer!).MixerInputs.Count();

        for (var i = 0; i < 5; i++)
            Assert.False(service.Play(SoundEffect.Button));
        Assert.Equal(0, Waiting()); // nothing piles up to sound all at once later

        Volatile.Write(ref plugged, true);
        Assert.True(SpinWait.SpinUntil(() => service.IsOutputRunning, 5000));
        Assert.True(service.Play(SoundEffect.Button));

        Volatile.Write(ref plugged, false);
        devices[0].Unplug();
        Assert.False(service.IsOutputRunning);
        Assert.False(service.Play(SoundEffect.Button));

        Volatile.Write(ref plugged, true);
        Assert.True(SpinWait.SpinUntil(() => service.IsOutputRunning, 5000));
        Assert.True(devices[0].Closed);
        Assert.Equal(2, devices.Count);

        service.Dispose();
        devices[1].Unplug();
        Thread.Sleep(100);
        Assert.Equal(2, devices.Count); // a closed app opens nothing
    }
}
