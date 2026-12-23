namespace Spice86.Audio.Backend.Audio;

using System;

/// <summary>
/// The base class for all implementations of Audio Players
/// </summary>
public abstract class AudioPlayer : IDisposable {
    /// <summary>
    /// Whether the native resources were disposed.
    /// </summary>
    protected bool _disposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioPlayer"/> class.
    /// </summary>
    /// <param name="format">Format of the audio stream.</param>
    protected AudioPlayer(AudioFormat format) {
        Format = format ?? throw new ArgumentNullException(nameof(format));
        BufferFrames = 0;
    }

    /// <summary>
    /// Gets the playback audio format.
    /// </summary>
    public AudioFormat Format { get; protected set; }

    /// <summary>
    /// Gets the buffer size in frames for the audio device.
    /// </summary>
    public int BufferFrames { get; protected set; }

    /// <inheritdoc />
    public void Dispose() {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Performs application-defined tasks associated with freeing, releasing, or resetting unmanaged resources.
    /// </summary>
    /// <param name="disposing">Whether we are disposing of managed resources.</param>
    protected virtual void Dispose(bool disposing) {
        _disposed = true;
    }

    /// <summary>
    /// Writes the audio data to the rendering backend, blocking the calling thread until all of it is accepted.
    /// </summary>
    /// <param name="data">The data to write</param>
    /// <returns>The length of data written. Equal to the input data length, unless the player was disposed.</returns>
    /// <exception cref="InvalidOperationException">
    /// In the browser, where the thread cannot block, if there is no room for all of the data. Nothing is written then.
    /// Use <see cref="TryWriteData"/> and <see cref="WaitForSpaceAsync"/> there.
    /// </exception>
    public abstract int WriteData(Span<float> data);

    /// <summary>
    /// Writes as much of the audio data as the backend has room for, without blocking.
    /// Call again with the rest of the data after <see cref="WaitForSpaceAsync"/> completes.
    /// </summary>
    /// <param name="data">The data to write. The accepted part may be overwritten with zeros.</param>
    /// <returns>The number of samples accepted, from the start of <paramref name="data"/>. May be zero.</returns>
    public virtual int TryWriteData(Span<float> data) =>
        throw new NotSupportedException($"{GetType().Name} does not support non-blocking writes.");

    /// <summary>
    /// Waits, without blocking the thread, until <see cref="TryWriteData"/> has room for
    /// <paramref name="samples"/> samples. If that is more than the backend can ever buffer,
    /// the wait ends when its buffer is empty.
    /// </summary>
    /// <remarks>
    /// An incomplete frame in the buffer cannot be played until the rest of it is written, so the wait does not include
    /// it. After writes that end in the middle of a frame there can be room for up to one frame less than requested.
    /// Check the result of <see cref="TryWriteData"/>, and write the samples it did not accept again.
    /// </remarks>
    /// <param name="samples">Number of samples to make room for, counting every channel.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>True once there is room; false if the player was disposed.</returns>
    public virtual Task<bool> WaitForSpaceAsync(int samples, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException($"{GetType().Name} does not support non-blocking writes.");

    private protected static InvalidOperationException CreateWouldBlockException() =>
        new($"{nameof(WriteData)} cannot wait for room in the audio buffer, because threads cannot block in the browser. " +
            $"Use {nameof(TryWriteData)} and {nameof(WaitForSpaceAsync)}.");

    /// <summary>
    /// Starts audio playback.
    /// </summary>
    public abstract void Start();

    /// <summary>
    /// Clears any queued audio data, if supported by the backend.
    /// </summary>
    public abstract void ClearQueuedData();

    /// <summary>
    /// Mutes the audio output at the callback level.
    /// The callback fills with silence regardless of queued data.
    /// </summary>
    public abstract void MuteOutput();

    /// <summary>
    /// Unmutes the audio output at the callback level.
    /// The callback resumes reading from the queue.
    /// </summary>
    public abstract void UnmuteOutput();

    public void WriteSilence() {
        WriteData(new Span<float>([0]));
    }
}