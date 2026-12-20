namespace ProtoServer.App;

/// <summary>The browser's key/value storage (localStorage), supplied by ProtoServer.Web.</summary>
public interface IBrowserStorage
{
    string? Get(string key);

    /// <summary>Stores the value; null removes the key.</summary>
    void Set(string key, string? value);
}

/// <summary>
/// What the app needs from the page when it runs in a browser (ProtoServer.Web). The web project fills these in before
/// the app starts; on the desktop they stay null.
/// </summary>
public static class WebHost
{
    /// <summary>The address of the service that served the page (scheme, host and port). The app talks to this service only.</summary>
    public static Uri? Origin { get; set; }

    /// <summary>localStorage: UI preferences, and the API key when the user asks to remember it.</summary>
    public static IBrowserStorage? Storage { get; set; }

    /// <summary>Sets the page (tab) title.</summary>
    public static Action<string>? SetTitle { get; set; }
}
