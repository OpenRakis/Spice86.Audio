namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

/// <summary>
/// Asynchronous setup for audio output in the browser.
/// Await <see cref="InitializeAsync"/> once at startup, before <see cref="AudioPlayerFactory"/> creates a player.
/// </summary>
[SupportedOSPlatform("browser")]
public static class BrowserAudio {
    private static Task<JSObject>? _initialization;

    internal static BrowserAudioOptions Options { get; private set; } = new();

    internal static bool InitializationFailed => _initialization is { IsFaulted: true };

    internal static JSObject Host =>
        _initialization is { IsCompletedSuccessfully: true }
            ? _initialization.Result
            : throw new InvalidOperationException(
                $"Await {nameof(BrowserAudio)}.{nameof(InitializeAsync)} before using audio in the browser.");

    /// <summary>
    /// Loads the scripts and creates the browser's audio context. Once it has succeeded, later calls do nothing
    /// and their options are ignored. If it fails, <see cref="AudioPlayerFactory"/> creates silent players.
    /// </summary>
    /// <param name="options">Settings, or null for the defaults.</param>
    /// <exception cref="JSException">If the browser has no Web Audio support or blocks the scripts.</exception>
    public static Task InitializeAsync(BrowserAudioOptions? options = null) {
        if (_initialization is null or { IsFaulted: true }) {
            Options = options ?? new BrowserAudioOptions();
            _initialization = BrowserAudioInterop.CreateHostAsync(Options);
        }
        return _initialization;
    }

    /// <summary>
    /// Asks the browser to start audio output. Browsers keep it suspended until the user interacts with the page.
    /// The first click, key press or touch on the page starts it, so most apps don't need this method.
    /// The task may not complete until the user has interacted with the page.
    /// </summary>
    public static Task ResumeAsync() => BrowserAudioInterop.ResumeAsync(Host);
}
