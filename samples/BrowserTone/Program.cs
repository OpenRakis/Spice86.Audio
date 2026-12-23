using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

using Spice86.Audio.Backend.Audio.CrossPlatform;
using Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

[assembly: SupportedOSPlatform("browser")]

await BrowserAudio.InitializeAsync();

/// <summary>Plays a 440 Hz sine wave. Driven by the buttons in wwwroot/main.js.</summary>
internal static partial class Tone {
    private const double Frequency = 440.0;
    private const float Volume = 0.2f;

    private static readonly BrowserAudioBackend Backend = new();
    private static double _phase;

    [JSExport]
    internal static async Task Start() {
        if (!Backend.Open(new AudioSpec { Callback = Fill })) {
            throw new InvalidOperationException(Backend.LastError);
        }
        Backend.Start();
        await BrowserAudio.ResumeAsync();
    }

    [JSExport]
    internal static void Stop() => Backend.Close();

    [JSExport]
    internal static int GetUnderruns() => Backend.Underruns;

    private static void Fill(Span<float> buffer) {
        int channels = Backend.ObtainedSpec.Channels;
        double step = 2 * Math.PI * Frequency / Backend.ObtainedSpec.SampleRate;
        for (int i = 0; i < buffer.Length; i += channels) {
            buffer.Slice(i, channels).Fill((float)Math.Sin(_phase) * Volume);
            _phase = (_phase + step) % (2 * Math.PI);
        }
    }
}
