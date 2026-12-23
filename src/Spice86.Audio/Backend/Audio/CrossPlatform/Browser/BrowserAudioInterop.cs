namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

/// <summary>
/// Bindings for the functions exported by spice86-audio.js.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class BrowserAudioInterop {
    private const string ModuleName = "Spice86.Audio";
    private const string ModuleResource = "Spice86.Audio.spice86-audio.js";
    private const string WorkletResource = "Spice86.Audio.spice86-audio-worklet.js";

    /// <summary>
    /// Imports the embedded JS module. A data: URL is used so that the app does not have to host the file.
    /// </summary>
    public static async Task ImportModuleAsync() {
        string source = ReadResource(ModuleResource);
        string encoded = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(source));
        await JSHost.ImportAsync(ModuleName, $"data:text/javascript;base64,{encoded}");
    }

    public static Task<JSObject> CreateContextAsync(int sampleRate) =>
        CreateContextAsync(sampleRate, ReadResource(WorkletResource));

    [JSImport("createContext", ModuleName)]
    private static partial Task<JSObject> CreateContextAsync(int sampleRate, string workletSource);

    [JSImport("getSampleRate", ModuleName)]
    public static partial int GetSampleRate(JSObject context);

    [JSImport("resume", ModuleName)]
    public static partial Task ResumeAsync(JSObject context);

    [JSImport("createStream", ModuleName)]
    public static partial JSObject CreateStream(JSObject context, int channels, int ringFrames, int reportFrames,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number>>] Action<int, int> onReport);

    [JSImport("send", ModuleName)]
    public static partial void Send(JSObject stream, [JSMarshalAs<JSType.MemoryView>] Span<byte> interleavedFloats);

    [JSImport("closeStream", ModuleName)]
    public static partial void CloseStream(JSObject stream);

    private static string ReadResource(string name) {
        using Stream stream = typeof(BrowserAudioInterop).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded resource {name}");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
