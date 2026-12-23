namespace Spice86.Audio.Backend.Audio;

using Spice86.Audio.Backend.Audio.CrossPlatform;
using Spice86.Audio.Backend.Audio.CrossPlatform.Browser;
using Spice86.Audio.Backend.Audio.DummyAudio;
using Spice86.Audio.Filters;

using System.Runtime.Versioning;

/// <summary>
/// Provides methods to create an audio player.
/// </summary>
public class AudioPlayerFactory {
    private readonly AudioEngine _audioEngine;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioPlayerFactory"/> class.
    /// </summary>
    /// <param name="audioEngine">Audio engine to use.</param>
    public AudioPlayerFactory(AudioEngine audioEngine) {
        _audioEngine = audioEngine;
    }

    /// <summary>
    /// Creates an instance of an <see cref="AudioPlayer"/> with the specified sample rate and frames per buffer.
    /// Uses SDL on all desktop platforms to keep audio behavior consistent, and Web Audio in the browser.
    /// Falls back to a dummy engine if the native backend cannot be initialized.
    /// </summary>
    /// <param name="sampleRate">The sample rate of the audio player, in Hz. Ignored in the browser, where every player
    /// runs at <see cref="BrowserAudioOptions.SampleRate"/>. Read the actual rate from <see cref="AudioPlayer.Format"/>.</param>
    /// <param name="framesPerBuffer">The number of frames per buffer, or 0 for the default value.</param>
    /// <param name="prebufferMs">Prebuffer duration in milliseconds.</param>
    /// <param name="allowNegotiate">Whether to allow blocksize negotiation by the OS driver.</param>
    /// <returns>An instance of an <see cref="AudioPlayer"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// In the browser, if <see cref="BrowserAudio.InitializeAsync"/> has not completed yet.
    /// </exception>
    public AudioPlayer CreatePlayer(int sampleRate, int framesPerBuffer, int prebufferMs, bool allowNegotiate) {
        if (_audioEngine == AudioEngine.CrossPlatform) {
            AudioPlayer? player = OperatingSystem.IsBrowser()
                ? TryCreateBrowserPlayer(sampleRate, framesPerBuffer, prebufferMs)
                : TryCreateCrossPlatformPlayer(sampleRate, framesPerBuffer, prebufferMs, allowNegotiate);
            if (player != null) {
                return player;
            }
        }

        return new DummyAudioPlayer(new AudioFormat(SampleRate: sampleRate, Channels: 2,
            SampleFormat: SampleFormat.IeeeFloat32));
    }

    [SupportedOSPlatform("browser")]
    private static BrowserAudioPlayer? TryCreateBrowserPlayer(int sampleRate, int framesPerBuffer, int prebufferMs) {
        if (BrowserAudio.InitializationFailed) {
            return null;
        }
        AudioFormat format = new AudioFormat(SampleRate: sampleRate, Channels: 2,
            SampleFormat: SampleFormat.IeeeFloat32);
        return new BrowserAudioPlayer(format, framesPerBuffer > 0 ? framesPerBuffer : 1024, prebufferMs);
    }

    private static CrossPlatformAudioPlayer? TryCreateCrossPlatformPlayer(int sampleRate, int framesPerBuffer, int prebufferMs, bool allowNegotiate) {
        try {
            IAudioBackend? backend = AudioBackendFactory.Create();
            if (backend == null) {
                return null;
            }

            int bufferFrames = framesPerBuffer > 0 ? framesPerBuffer : 1024;
            AudioFormat format = new AudioFormat(SampleRate: sampleRate, Channels: 2,
                SampleFormat: SampleFormat.IeeeFloat32);

            return new CrossPlatformAudioPlayer(format, backend, bufferFrames, prebufferMs, allowNegotiate);
        } catch (InvalidOperationException) {
            return null;
        }
    }
}
