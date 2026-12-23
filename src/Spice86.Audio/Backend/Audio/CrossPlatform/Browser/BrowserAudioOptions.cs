namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

/// <summary>
/// Settings for <see cref="BrowserAudio.InitializeAsync"/>.
/// </summary>
public sealed record BrowserAudioOptions {
    /// <summary>
    /// Sample rate of the browser's audio context, in Hz. It applies to every player.
    /// </summary>
    public int SampleRate { get; init; } = 48000;

    /// <summary>
    /// Minimum amount of audio to buffer, in milliseconds. The buffer covers the time in which the thread that
    /// runs .NET is busy with other work, so lower values reduce latency and raise the risk of gaps.
    /// </summary>
    public int LatencyMs { get; init; } = 100;

    /// <summary>
    /// Folder URL that serves spice86-audio.js and spice86-audio-worklet.js, relative to the page (or worker script).
    /// By default the copies embedded in the assembly are loaded through data: and blob: URLs. Set this if the site's
    /// Content-Security-Policy blocks those. The files are in the "browser" folder of the NuGet package.
    /// The scripts run with the page's rights, so never take this value from user input such as the page's query string.
    /// </summary>
    public string? ScriptBaseUrl { get; init; }
}
