using System.Text.Json;
using ProtoServer.Core;

namespace ProtoServer.App;

public enum ThemeMode { System, Light, Dark }

/// <summary>Where a window was last, in screen pixels (position) and DIPs (size).</summary>
public sealed class WindowPlacement
{
    public int X { get; set; }
    public int Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

/// <summary>A headless service in the Connect to Service list: its address (as <see cref="ApiKeyStore.AccountFor"/> writes it) and when it was last used.</summary>
public sealed class SavedService
{
    public string Address { get; set; } = "";
    public DateTime LastUsedUtc { get; set; }
}

/// <summary>
/// Per-user UI preferences (theme, window size/position, pane sizes). Stored beside the project
/// file but separate from it, because they describe this machine's screen, not the project.
/// </summary>
public sealed class UiSettings
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static UiSettings Instance { get; private set; } = new();

    /// <summary>Overridable for tests.</summary>
    public static string FilePath
    {
        get => _filePath ??= Path.Combine(ConfigStore.DataDirectory, "ui-settings.json");
        set => _filePath = value;
    }

    private static string? _filePath;

    public ThemeMode Theme { get; set; } = ThemeMode.System;
    public Dictionary<string, WindowPlacement> Windows { get; set; } = new();
    public double TreeWidth { get; set; } = 260;
    public double LogHeight { get; set; } = 190;
    public bool LogVisible { get; set; } = true;

    /// <summary>
    /// Before the saved-service list: the last address used in Connect to Service. Read once into <see cref="SavedServices"/>
    /// and cleared, so an older ui-settings.json keeps its last service.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? LastServiceUrl { get; set; }

    /// <summary>
    /// Headless services this computer has connected to, shown in Connect to Service (most recent first). Addresses only:
    /// API keys are never written here, they go to the OS secure store (ApiKeyStore).
    /// </summary>
    public List<SavedService> SavedServices { get; set; } = new();

    /// <summary>
    /// HTTPS certificates the user chose to trust in Connect to Service, by service address (see ApiKeyStore.AccountFor):
    /// SHA-256 fingerprints, upper-case hex. Public data, not secrets: a fingerprint only says which certificate to accept.
    /// </summary>
    public Dictionary<string, string> TrustedCertificates { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The localStorage key the preferences are kept under in a browser.</summary>
    private const string BrowserKey = "ProtoServer.ui-settings";

    public static UiSettings Load()
    {
        try
        {
            if (WebHost.Storage is { } storage)
            {
                if (storage.Get(BrowserKey) is { Length: > 0 } json) Instance = JsonSerializer.Deserialize<UiSettings>(json, Options) ?? new();
            }
            else if (File.Exists(FilePath))
                Instance = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(FilePath), Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Instance = new UiSettings(); // unreadable preferences must never stop the app starting
        }
        Instance.MigrateLastServiceUrl();
        return Instance;
    }

    /// <summary>Saved services, most recently used first.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<SavedService> ServicesByRecent => SavedServices.OrderByDescending(s => s.LastUsedUtc).ToList();

    public SavedService? FindService(string address) =>
        SavedServices.FirstOrDefault(s => string.Equals(s.Address, address, StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds the service to the list (or moves it to the top). Does not save.</summary>
    public void RememberService(string address)
    {
        var saved = FindService(address);
        if (saved is null) SavedServices.Add(saved = new SavedService { Address = address });
        saved.LastUsedUtc = DateTime.UtcNow;
    }

    /// <summary>Removes the service from the list and stops trusting its certificate. Does not save; the key is removed by the caller.</summary>
    public bool ForgetService(string address)
    {
        var removed = SavedServices.RemoveAll(s => string.Equals(s.Address, address, StringComparison.OrdinalIgnoreCase)) > 0;
        return TrustedCertificates.Remove(address) | removed;
    }

    private void MigrateLastServiceUrl()
    {
        if (string.IsNullOrEmpty(LastServiceUrl)) return;
        if (SavedServices.Count == 0 && Uri.TryCreate(LastServiceUrl, UriKind.Absolute, out var url))
            SavedServices.Add(new SavedService { Address = ApiKeyStore.AccountFor(url), LastUsedUtc = DateTime.UtcNow });
        LastServiceUrl = null;
    }

    public void Save()
    {
        if (WebHost.Storage is { } storage)
        {
            storage.Set(BrowserKey, JsonSerializer.Serialize(this, Options));
            return;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Preferences are best-effort.
        }
    }
}
