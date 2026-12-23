namespace Spice86.Audio.Tests.Backend;

using FluentAssertions;

using Spice86.Audio.Backend.Audio;
using Spice86.Audio.Backend.Audio.CrossPlatform;

using Xunit;

/// <summary>
/// Tests for the audio callback of <see cref="CrossPlatformAudioPlayer"/>.
/// The device calls it on the audio thread, so it must return without waiting for the producer.
/// </summary>
public class CrossPlatformAudioPlayerTest {
    private const int BufferFrames = 4;
    private static readonly TimeSpan CallbackTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Callback_WhenQueueIsEmpty_FillsWithSilence() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);

        float[] output = await backend.RequestAudio().WaitAsync(CallbackTimeout);

        output.Should().OnlyContain(sample => sample == 0f);
    }

    [Fact]
    public async Task Callback_WhenQueueIsPartlyFilled_PlaysQueuedSamplesThenSilence() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);
        player.WriteData(new float[] { 0.1f, 0.2f, 0.3f });

        float[] output = await backend.RequestAudio().WaitAsync(CallbackTimeout);

        output.Should().Equal(0.1f, 0.2f, 0.3f, 0f, 0f, 0f, 0f, 0f);
        player.QueuedSamples.Should().Be(0);
    }

    [Fact]
    public async Task Callback_AfterUnderrun_PlaysNewSamples() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);
        await backend.RequestAudio().WaitAsync(CallbackTimeout);
        player.WriteData(new float[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f });

        float[] output = await backend.RequestAudio().WaitAsync(CallbackTimeout);

        output.Should().Equal(1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f);
    }

    private static CrossPlatformAudioPlayer CreatePlayer(IAudioBackend backend) =>
        new(new AudioFormat(48000, 2, SampleFormat.IeeeFloat32), backend, BufferFrames, prebufferMs: 0,
            allowNegotiate: false);

    /// <summary>
    /// Backend without a device. The test decides when the callback runs.
    /// </summary>
    private sealed class FakeAudioBackend : IAudioBackend {
        public AudioSpec ObtainedSpec { get; private set; } = new();
        public AudioDeviceState State { get; private set; } = AudioDeviceState.Stopped;
        public string? LastError => null;

        public bool Open(AudioSpec desiredSpec) {
            ObtainedSpec = desiredSpec;
            return true;
        }

        public void Start() => State = AudioDeviceState.Playing;
        public void Pause() => State = AudioDeviceState.Stopped;
        public void Close() => State = AudioDeviceState.Stopped;
        public void Dispose() => Close();

        /// <summary>
        /// Runs the callback on another thread, on a buffer that holds garbage beforehand.
        /// </summary>
        public Task<float[]> RequestAudio() => Task.Run(() => {
            float[] buffer = new float[ObtainedSpec.BufferSamples];
            Array.Fill(buffer, 99f);
            ObtainedSpec.Callback!.Invoke(buffer);
            return buffer;
        });
    }
}
