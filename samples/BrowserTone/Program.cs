using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

using Spice86.Audio.Backend.Audio;
using Spice86.Audio.Backend.Audio.CrossPlatform.Browser;
using Spice86.Audio.Filters;

[assembly: SupportedOSPlatform("browser")]

/// <summary>Plays a 440 Hz sine wave. Called from wwwroot/tone.js.</summary>
internal static partial class Tone {
    private const double Frequency = 440.0;
    private const float Volume = 0.2f;
    private const int DefaultFramesPerBuffer = 1024;

    private static AudioPlayer? _player;
    private static bool _muted;

    private static void Main() {
    }

    [JSExport]
    internal static Task Initialize(int latencyMs, string? scriptBaseUrl) =>
        BrowserAudio.InitializeAsync(new BrowserAudioOptions { LatencyMs = latencyMs, ScriptBaseUrl = scriptBaseUrl });

    [JSExport]
    internal static void Start(int framesPerBuffer) {
        if (_player != null) {
            return;
        }
        if (framesPerBuffer <= 0) {
            framesPerBuffer = DefaultFramesPerBuffer;
        }
        _player = new AudioPlayerFactory(AudioEngine.CrossPlatform)
            .CreatePlayer(48000, framesPerBuffer, prebufferMs: 25, allowNegotiate: false);
        SetMuted(_muted);
        _player.Start();
        _ = RunMixerAsync(_player, framesPerBuffer);
    }

    [JSExport]
    internal static void Stop() {
        _player?.Dispose();
        _player = null;
    }

    [JSExport]
    internal static void SetMuted(bool muted) {
        _muted = muted;
        if (muted) {
            _player?.MuteOutput();
        } else {
            _player?.UnmuteOutput();
        }
    }

    [JSExport]
    internal static int GetUnderruns() => (_player as BrowserAudioPlayer)?.Underruns ?? 0;

    /// <summary>Takes the place of a mixer thread. Ends when the player is disposed.</summary>
    private static async Task RunMixerAsync(AudioPlayer player, int framesPerBuffer) {
        int channels = player.Format.Channels;
        double step = 2 * Math.PI * Frequency / player.Format.SampleRate;
        double phase = 0;
        float[] buffer = new float[framesPerBuffer * channels];

        try {
            while (await player.WaitForSpaceAsync(buffer.Length)) {
                for (int i = 0; i < buffer.Length; i += channels) {
                    buffer.AsSpan(i, channels).Fill((float)Math.Sin(phase) * Volume);
                    phase = (phase + step) % (2 * Math.PI);
                }
                player.TryWriteData(buffer);
            }
        } catch (InvalidOperationException e) {
            Console.Error.WriteLine(e.Message);
        }
    }
}
