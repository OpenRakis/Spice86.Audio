namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

/// <summary>
/// Asynchronous setup for audio output in the browser.
/// Await <see cref="InitializeAsync"/> once before opening a <see cref="BrowserAudioBackend"/>.
/// </summary>
[SupportedOSPlatform("browser")]
public static class BrowserAudio {
    private static Task<JSObject>? _initialization;

    internal static JSObject? Context =>
        _initialization is { IsCompletedSuccessfully: true } ? _initialization.Result : null;

    /// <summary>
    /// Loads the JS module and the audio worklet, and creates the browser's audio context.
    /// Later calls return the first call's result, so the first sample rate is the one that applies.
    /// </summary>
    /// <param name="sampleRate">Sample rate of the audio context, in Hz.</param>
    public static Task InitializeAsync(int sampleRate = 48000) {
        if (_initialization is null or { IsFaulted: true }) {
            _initialization = CreateContextAsync(sampleRate);
        }
        return _initialization;
    }

    /// <summary>
    /// Resumes the audio context. Browsers keep it suspended until the user interacts with the page,
    /// so call this from a click or key handler.
    /// </summary>
    public static Task ResumeAsync() =>
        BrowserAudioInterop.ResumeAsync(Context ?? throw new InvalidOperationException(
            $"Await {nameof(BrowserAudio)}.{nameof(InitializeAsync)} first."));

    private static async Task<JSObject> CreateContextAsync(int sampleRate) {
        await BrowserAudioInterop.ImportModuleAsync();
        return await BrowserAudioInterop.CreateContextAsync(sampleRate);
    }
}
