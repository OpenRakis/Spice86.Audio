namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

/// <summary>
/// Audio backend for .NET WebAssembly. An AudioWorklet plays samples from a ring buffer and reports
/// how many frames it consumed. Each report makes this class call the audio callback for more.
/// </summary>
[SupportedOSPlatform("browser")]
public sealed class BrowserAudioBackend : IAudioBackend {
    private const int TargetLatencyMs = 100;

    private JSObject? _stream;
    private float[] _buffer = [];
    private int _targetFrames;
    private int _framesInFlight;

    /// <inheritdoc/>
    public AudioSpec ObtainedSpec { get; private set; } = new();

    /// <inheritdoc/>
    public AudioDeviceState State { get; private set; } = AudioDeviceState.Stopped;

    /// <inheritdoc/>
    public string? LastError { get; private set; }

    /// <summary>
    /// Gets how many times the worklet ran out of samples since the device was opened.
    /// </summary>
    public int Underruns { get; private set; }

    /// <inheritdoc/>
    public bool Open(AudioSpec desiredSpec) {
        ArgumentNullException.ThrowIfNull(desiredSpec);
        ArgumentNullException.ThrowIfNull(desiredSpec.Callback);
        Close();

        JSObject? context = BrowserAudio.Context;
        if (context == null) {
            LastError = $"Await {nameof(BrowserAudio)}.{nameof(BrowserAudio.InitializeAsync)} before opening the device.";
            State = AudioDeviceState.Error;
            return false;
        }

        ObtainedSpec = new AudioSpec {
            SampleRate = BrowserAudioInterop.GetSampleRate(context),
            Channels = desiredSpec.Channels,
            BufferFrames = desiredSpec.BufferFrames,
            Callback = desiredSpec.Callback,
            PostmixCallback = desiredSpec.PostmixCallback,
            AllowNegotiate = desiredSpec.AllowNegotiate
        };
        _buffer = new float[ObtainedSpec.BufferSamples];
        _targetFrames = Math.Max(ObtainedSpec.SampleRate * TargetLatencyMs / 1000, ObtainedSpec.BufferFrames * 2);
        _framesInFlight = 0;
        Underruns = 0;
        LastError = null;
        _stream = BrowserAudioInterop.CreateStream(context, ObtainedSpec.Channels,
            ringFrames: _targetFrames + ObtainedSpec.BufferFrames,
            reportFrames: ObtainedSpec.BufferFrames / 2, OnReport);
        State = AudioDeviceState.Stopped;
        return true;
    }

    /// <inheritdoc/>
    public void Start() {
        if (_stream == null) {
            return;
        }
        State = AudioDeviceState.Playing;
        Pump();
    }

    /// <inheritdoc/>
    public void Pause() {
        if (State == AudioDeviceState.Playing) {
            State = AudioDeviceState.Stopped;
        }
    }

    /// <inheritdoc/>
    public void Close() {
        State = AudioDeviceState.Stopped;
        if (_stream != null) {
            BrowserAudioInterop.CloseStream(_stream);
            _stream.Dispose();
            _stream = null;
        }
    }

    /// <inheritdoc/>
    public void Dispose() => Close();

    private void OnReport(int consumedFrames, int underruns) {
        _framesInFlight -= consumedFrames;
        Underruns = underruns;
        Pump();
    }

    private void Pump() {
        while (_stream != null && State == AudioDeviceState.Playing && _framesInFlight < _targetFrames) {
            ObtainedSpec.Callback!.Invoke(_buffer);
            BrowserAudioInterop.Send(_stream, MemoryMarshal.AsBytes(_buffer.AsSpan()));
            _framesInFlight += ObtainedSpec.BufferFrames;
        }
    }
}
