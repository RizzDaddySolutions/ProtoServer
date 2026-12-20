using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using ProtoServer.App;

[assembly: SupportedOSPlatform("browser")]

namespace ProtoServer.Web;

internal static partial class Program
{
    private static async Task Main()
    {
        await JSHost.ImportAsync("protoserver", "../protoserver.js");

        WebHost.Origin = new Uri(Page.Origin());
        WebHost.Storage = new LocalStorage();
        WebHost.SetTitle = Page.SetTitle;

        await AppBuilder.Configure<App.App>()
            .WithInterFont()
            // A browser has no system fonts to fall back on: symbols Inter lacks (▸ ✔ ✖ …) come from a small bundled font.
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("avares://ProtoServer.Web/Assets/Fonts#ProtoServer Symbols") }],
            })
            .StartBrowserAppAsync("out");
    }
}

/// <summary>The page: its address and title (protoserver.js).</summary>
internal static partial class Page
{
    [JSImport("origin", "protoserver")]
    public static partial string Origin();

    [JSImport("setTitle", "protoserver")]
    public static partial void SetTitle(string title);
}

/// <summary>The browser's localStorage for this service's address.</summary>
internal sealed partial class LocalStorage : IBrowserStorage
{
    public string? Get(string key) => GetItem(key);

    public void Set(string key, string? value)
    {
        if (value is null) RemoveItem(key);
        else SetItem(key, value);
    }

    [JSImport("storage.get", "protoserver")]
    private static partial string? GetItem(string key);

    [JSImport("storage.set", "protoserver")]
    private static partial void SetItem(string key, string value);

    [JSImport("storage.remove", "protoserver")]
    private static partial void RemoveItem(string key);
}
