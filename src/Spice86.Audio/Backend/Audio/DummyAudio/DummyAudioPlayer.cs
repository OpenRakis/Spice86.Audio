namespace Spice86.Audio.Backend.Audio.DummyAudio;

using System.Diagnostics;
using System.Threading;

/// <summary>
/// Dummy audio player with no backend.
/// Simulates real audio device backpressure by sleeping for the duration
/// the samples would have taken to play back, preventing the mixer thread
/// from spinning in a tight loop.
/// </summary>
sealed class DummyAudioPlayer : AudioPlayer {
    /// <summary>
    /// How much of a late write is caught up on, so that timer jitter does not slow playback down.
    /// </summary>
    private static readonly TimeSpan MaxCatchUp = TimeSpan.FromMilliseconds(100);

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly CancellationTokenSource _disposal = new();
    private TimeSpan _busyUntil;

    /// <summary>
    /// Initializes a new instance of the <see cref="DummyAudioPlayer"/> class.
    /// </summary>
    /// <param name="format">The audio playback format.</param>
    public DummyAudioPlayer(AudioFormat format) : base(format) {
    }

    /// <summary>
    /// Fakes writing data to the audio device.
    /// Sleeps for the expected playback duration to simulate real audio
    /// device backpressure (a real backend blocks in BulkEnqueue until
    /// the callback drains the queue).
    /// </summary>
    /// <param name="data">The input audio data</param>
    /// <returns>The data parameter length</returns>
    public override int WriteData(Span<float> data) {
        if (OperatingSystem.IsBrowser()) {
            int written = TryWriteData(data);
            return written == data.Length || _disposed ? written : throw CreateWouldBlockException();
        }

        int sampleRate = Format.SampleRate;
        int channels = Format.Channels;
        if (sampleRate > 0 && channels > 0) {
            int frames = data.Length / channels;
            int sleepMs = (int)((long)frames * 1000 / sampleRate);
            if (sleepMs > 0) {
                Thread.Sleep(sleepMs);
            }
        }
        return data.Length;
    }

    /// <summary>
    /// Accepts all of the data if the previous write would have finished playing by now, and none of it otherwise.
    /// </summary>
    public override int TryWriteData(Span<float> data) {
        TimeSpan now = _clock.Elapsed;
        if (_disposed || now < _busyUntil) {
            return 0;
        }
        TimeSpan start = _busyUntil > now - MaxCatchUp ? _busyUntil : now;
        _busyUntil = start + TimeSpan.FromSeconds((double)data.Length / Format.Channels / Format.SampleRate);
        return data.Length;
    }

    /// <inheritdoc/>
    public override async Task<bool> WaitForSpaceAsync(int samples, CancellationToken cancellationToken = default) {
        while (!_disposed) {
            cancellationToken.ThrowIfCancellationRequested();
            TimeSpan remaining = _busyUntil - _clock.Elapsed;
            if (remaining <= TimeSpan.Zero) {
                return true;
            }
            // Task.Delay rounds down to whole milliseconds.
            TimeSpan delay = TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds));
            using CancellationTokenSource wakeUp =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);
            // Both reasons to wake up early are handled by the loop.
            await Task.Delay(delay, wakeUp.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        return false;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing) {
        base.Dispose(disposing);
        if (disposing) {
            _disposal.Cancel();
        }
    }

    /// <inheritdoc/>
    public override void Start() {
        // No-op for dummy player
    }

    /// <inheritdoc/>
    public override void ClearQueuedData() {
        // No-op for dummy player
    }

    /// <inheritdoc/>
    public override void MuteOutput() {
        // No-op for dummy player
    }

    /// <inheritdoc/>
    public override void UnmuteOutput() {
        // No-op for dummy player
    }
}