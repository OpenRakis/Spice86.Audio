namespace Spice86.Audio.Backend.Audio.CrossPlatform.Browser;

using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;

/// <summary>
/// Bindings for the functions exported by spice86-audio.js.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class BrowserAudioInterop {
    private const string ModuleName = "Spice86.Audio";
    private const string ModuleFile = "spice86-audio.js";
    private const string WorkletFile = "spice86-audio-worklet.js";

    /// <summary>
    /// Imports the module and connects to the page's audio context.
    /// </summary>
    public static async Task<JSObject> CreateHostAsync(BrowserAudioOptions options) {
        if (options.ScriptBaseUrl == null) {
            string module = Convert.ToBase64String(Encoding.UTF8.GetBytes(ReadResource(ModuleFile)));
            await JSHost.ImportAsync(ModuleName, $"data:text/javascript;base64,{module}");
            return await CreateHostAsync(options.SampleRate, null, ReadResource(WorkletFile));
        }

        // ImportAsync would resolve a relative URL against the .NET runtime's own folder.
        using JSObject location = JSHost.GlobalThis.GetPropertyAsJSObject("location")!;
        Uri folder = new(new Uri(location.GetPropertyAsString("href")!), options.ScriptBaseUrl.TrimEnd('/') + "/");
        await JSHost.ImportAsync(ModuleName, new Uri(folder, ModuleFile).AbsoluteUri);
        return await CreateHostAsync(options.SampleRate, new Uri(folder, WorkletFile).AbsoluteUri, null);
    }

    [JSImport("createHost", ModuleName)]
    private static partial Task<JSObject> CreateHostAsync(int sampleRate, string? workletUrl, string? workletSource);

    [JSImport("getSampleRate", ModuleName)]
    public static partial int GetSampleRate(JSObject host);

    [JSImport("resume", ModuleName)]
    public static partial Task ResumeAsync(JSObject host);

    [JSImport("openStream", ModuleName)]
    public static partial JSObject OpenStream(JSObject host, int channels, int capacity, int reportSamples,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number>>] Action<int, int> onReport);

    [JSImport("write", ModuleName)]
    public static partial void Write(JSObject stream, [JSMarshalAs<JSType.MemoryView>] Span<byte> interleavedFloats);

    [JSImport("control", ModuleName)]
    public static partial void Control(JSObject stream, string message);

    private static string ReadResource(string file) {
        string name = $"Spice86.Audio.{file}";
        using Stream stream = typeof(BrowserAudioInterop).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded resource {name}");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
