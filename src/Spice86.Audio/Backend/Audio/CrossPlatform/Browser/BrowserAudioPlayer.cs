namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

/// <summary>
/// Audio player for .NET WebAssembly. Samples go straight into the ring buffer of an AudioWorklet, which plays them on
/// the browser's audio thread and reports how many it consumed. All members must be called from the same thread.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class BrowserAudioPlayer : AudioPlayer {
    /// <summary>
    /// Least audio to keep buffered while the app waits for room for its next write.
    /// </summary>
    private const int MinReserveMs = 20;

    private readonly JSObject _stream;
    private readonly int _capacity;
    private int _queuedSamples;
    private bool _started;
    private bool _muted;
    private string? _failure;
    private TaskCompletionSource? _spaceFreed;

    /// <summary>
    /// Creates a player on the audio context that <see cref="BrowserAudio.InitializeAsync"/> set up.
    /// </summary>
    /// <param name="format">Audio format. The sample rate is replaced by that of the audio context.</param>
    /// <param name="bufferFrames">Number of frames the app intends to write at a time.</param>
    /// <param name="prebufferMs">Audio to buffer on top of <paramref name="bufferFrames"/>, in milliseconds. At least 20.
    /// <see cref="BrowserAudioOptions.LatencyMs"/> applies if it is longer than the two together.</param>
    public BrowserAudioPlayer(AudioFormat format, int bufferFrames, int prebufferMs) : base(format) {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bufferFrames);
        ArgumentOutOfRangeException.ThrowIfNegative(prebufferMs);
        JSObject host = BrowserAudio.Host;
        int sampleRate = BrowserAudioInterop.GetSampleRate(host);
        Format = format with { SampleRate = sampleRate };
        BufferFrames = bufferFrames;

        long capacityFrames = Math.Max(bufferFrames + (long)sampleRate * Math.Max(prebufferMs, MinReserveMs) / 1000,
            (long)sampleRate * BrowserAudio.Options.LatencyMs / 1000);
        if (capacityFrames * format.Channels > int.MaxValue / sizeof(float)) {
            throw new ArgumentException($"A buffer of {capacityFrames} frames is too large. " +
                $"Lower {nameof(bufferFrames)}, {nameof(prebufferMs)} or {nameof(BrowserAudioOptions.LatencyMs)}.");
        }
        _capacity = (int)capacityFrames * format.Channels;
        // A write has room once only the reserve is left. Report often enough to learn that before the reserve is played.
        int reserveFrames = (int)capacityFrames - bufferFrames;
        int reportSamples = Math.Min(bufferFrames, reserveFrames) / 2 * format.Channels;
        _stream = BrowserAudioInterop.OpenStream(host, format.Channels, _capacity, reportSamples, OnReport, OnFailure);
    }

    /// <summary>
    /// Gets the number of samples written but not yet reported as played.
    /// </summary>
    public int QueuedSamples => _queuedSamples;

    /// <summary>
    /// Gets how many times playback ran out of samples.
    /// </summary>
    public int Underruns { get; private set; }

    /// <inheritdoc/>
    public override void Start() {
        _started = true;
        UpdatePlayback();
    }

    /// <inheritdoc/>
    public override void ClearQueuedData() => Control("flush");

    /// <inheritdoc/>
    public override void MuteOutput() {
        _muted = true;
        UpdatePlayback();
        Control("flush");
    }

    /// <inheritdoc/>
    public override void UnmuteOutput() {
        _muted = false;
        UpdatePlayback();
    }

    /// <inheritdoc/>
    public override int WriteData(Span<float> data) {
        if (!_disposed && _capacity - _queuedSamples < data.Length) {
            throw CreateWouldBlockException();
        }
        return TryWriteData(data);
    }

    /// <inheritdoc/>
    public override int TryWriteData(Span<float> data) {
        ThrowIfFailed();
        int accepted = Math.Min(data.Length, _capacity - _queuedSamples);
        if (_disposed || accepted == 0) {
            return 0;
        }
        BrowserAudioInterop.Write(_stream, MemoryMarshal.AsBytes(data[..accepted]));
        _queuedSamples += accepted;
        return accepted;
    }

    /// <inheritdoc/>
    public override async Task<bool> WaitForSpaceAsync(int samples, CancellationToken cancellationToken = default) {
        // An incomplete frame stays in the buffer until the rest of it is written, so don't wait for that part.
        int wanted = Math.Min(samples, _capacity - (Format.Channels - 1));
        while (!_disposed) {
            ThrowIfFailed();
            cancellationToken.ThrowIfCancellationRequested();
            if (_capacity - _queuedSamples >= wanted) {
                return true;
            }
            // Continuations run directly in OnReport. That refills the buffer without a trip through the browser's
            // timers, which are slowed down in background tabs.
            _spaceFreed ??= new TaskCompletionSource();
            await _spaceFreed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        return false;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing) {
        if (_disposed) {
            return;
        }
        if (disposing) {
            Control("close");
            _stream.Dispose();
        }
        base.Dispose(disposing);
        SignalSpaceFreed();
    }

    private void UpdatePlayback() => Control(_started && !_muted ? "play" : "pause");

    private void Control(string message) {
        if (!_disposed) {
            BrowserAudioInterop.Control(_stream, message);
        }
    }

    private void OnReport(int consumedSamples, int underruns) {
        _queuedSamples -= consumedSamples;
        Underruns = underruns;
        SignalSpaceFreed();
    }

    /// <summary>
    /// Called when .NET runs in a worker and the page could not create the audio worklet node.
    /// </summary>
    private void OnFailure(string message) {
        _failure = message;
        SignalSpaceFreed();
    }

    private void ThrowIfFailed() {
        if (_failure != null && !_disposed) {
            throw new InvalidOperationException($"The browser could not open the audio stream: {_failure}");
        }
    }

    private void SignalSpaceFreed() {
        TaskCompletionSource? waiters = _spaceFreed;
        _spaceFreed = null;
        waiters?.TrySetResult();
    }
}
