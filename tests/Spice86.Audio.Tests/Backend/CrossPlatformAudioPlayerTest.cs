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
    private const int Capacity = BufferFrames * 2;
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
        player.WriteData(new float[] { 0.1f, 0.2f, 0.3f, 0.4f });

        float[] output = await backend.RequestAudio().WaitAsync(CallbackTimeout);

        output.Should().Equal(0.1f, 0.2f, 0.3f, 0.4f, 0f, 0f, 0f, 0f);
        player.QueuedSamples.Should().Be(0);
    }

    [Fact]
    public async Task Callback_WhenLastFrameIsIncomplete_KeepsItUntilTheRestIsWritten() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);
        player.WriteData(new float[] { 0.1f, 0.2f, 0.3f });

        float[] first = await backend.RequestAudio().WaitAsync(CallbackTimeout);
        player.WriteData(new float[] { 0.4f, 0.5f, 0.6f });
        float[] second = await backend.RequestAudio().WaitAsync(CallbackTimeout);

        first.Should().Equal(0.1f, 0.2f, 0f, 0f, 0f, 0f, 0f, 0f);
        second.Should().Equal(0.3f, 0.4f, 0.5f, 0.6f, 0f, 0f, 0f, 0f);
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

    [Fact]
    public void TryWriteData_WhenSpaceRunsOut_ReturnsAcceptedCount() {
        using CrossPlatformAudioPlayer player = CreatePlayer(new FakeAudioBackend());
        float[] data = Enumerable.Range(1, Capacity + 3).Select(i => (float)i).ToArray();

        player.TryWriteData(data).Should().Be(Capacity);
        player.TryWriteData(data.AsSpan(Capacity)).Should().Be(0);

        data.Skip(Capacity).Should().Equal(Capacity + 1f, Capacity + 2f, Capacity + 3f);
    }

    [Fact]
    public async Task WaitForSpaceAsync_CompletesOnlyWhenEnoughSpaceIsFree() {
        FakeAudioBackend backend = new();
        // 1 ms of prebuffer makes the queue larger than one device buffer.
        using CrossPlatformAudioPlayer player = CreatePlayer(backend, prebufferMs: 1);
        int capacity = Capacity + 48 * 2;
        player.TryWriteData(new float[capacity]).Should().Be(capacity);

        Task<bool> wait = player.WaitForSpaceAsync(Capacity + 1);
        await backend.RequestAudio().WaitAsync(CallbackTimeout);
        await Task.Delay(50);
        wait.IsCompleted.Should().BeFalse();
        await backend.RequestAudio().WaitAsync(CallbackTimeout);

        (await wait.WaitAsync(CallbackTimeout)).Should().BeTrue();
    }

    [Fact]
    public async Task WaitForSpaceAsync_ForMoreThanCapacity_CompletesWhenNoWholeFrameIsQueued() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);
        player.TryWriteData(new float[3]);
        Task<bool> wait = player.WaitForSpaceAsync(Capacity * 10);
        wait.IsCompleted.Should().BeFalse();

        await backend.RequestAudio().WaitAsync(CallbackTimeout);

        (await wait.WaitAsync(CallbackTimeout)).Should().BeTrue();
    }

    [Fact]
    public async Task WaitForSpaceAsync_WhenQueueIsCleared_Completes() {
        using CrossPlatformAudioPlayer player = CreatePlayer(new FakeAudioBackend());
        player.TryWriteData(new float[Capacity]);
        Task<bool> wait = player.WaitForSpaceAsync(1);

        player.ClearQueuedData();

        (await wait.WaitAsync(CallbackTimeout)).Should().BeTrue();
    }

    [Fact]
    public async Task WaitForSpaceAsync_WhenPlayerIsDisposed_ReturnsFalse() {
        CrossPlatformAudioPlayer player = CreatePlayer(new FakeAudioBackend());
        player.TryWriteData(new float[Capacity]);
        Task<bool> wait = player.WaitForSpaceAsync(1);

        player.Dispose();

        (await wait.WaitAsync(CallbackTimeout)).Should().BeFalse();
        (await player.WaitForSpaceAsync(1)).Should().BeFalse();
    }

    [Fact]
    public async Task WaitForSpaceAsync_WhenCancelled_Throws() {
        using CrossPlatformAudioPlayer player = CreatePlayer(new FakeAudioBackend());
        player.TryWriteData(new float[Capacity]);
        using CancellationTokenSource cancellation = new();
        Task<bool> wait = player.WaitForSpaceAsync(1, cancellation.Token);

        cancellation.Cancel();

        await wait.Invoking(task => task.WaitAsync(CallbackTimeout)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task AsyncWriteLoop_DeliversAllSamplesInOrder() {
        FakeAudioBackend backend = new();
        using CrossPlatformAudioPlayer player = CreatePlayer(backend);
        float[] data = Enumerable.Range(1, 5000).Select(i => (float)i).ToArray();
        float[] expected = [.. data];
        Task writer = Task.Run(async () => {
            int offset = 0;
            while (offset < data.Length && await player.WaitForSpaceAsync(3)) {
                offset += player.TryWriteData(data.AsSpan(offset));
            }
        });

        List<float> played = [];
        while (!writer.IsCompleted || player.QueuedSamples > 0) {
            played.AddRange((await backend.RequestAudio().WaitAsync(CallbackTimeout)).Where(sample => sample != 0f));
        }
        await writer;

        played.Should().Equal(expected);
    }

    private static CrossPlatformAudioPlayer CreatePlayer(IAudioBackend backend, int prebufferMs = 0) =>
        new(new AudioFormat(48000, 2, SampleFormat.IeeeFloat32), backend, BufferFrames, prebufferMs,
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
