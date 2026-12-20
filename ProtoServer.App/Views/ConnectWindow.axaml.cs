using Avalonia.Controls;
using Avalonia.Interactivity;
using ProtoServer.Core.Api;

namespace ProtoServer.App.Views;

/// <summary>
/// File ▸ Connect to Service. Services connected to before are listed (most recent first, <see cref="UiSettings.SavedServices"/>,
/// addresses only); picking one connects with the API key kept in the operating system's secure store
/// (see <see cref="ApiKeyStore"/>) without showing or asking for it. The key box only appears for a new service, when no key
/// is saved for the chosen one, when the service refuses the saved key, or after <b>Use another key</b>; a typed key replaces
/// the saved one. <b>Remove</b> drops a service from the list together with its saved key and trusted certificate.
/// In a browser the address is fixed to the page's service and there is no list.
/// </summary>
public partial class ConnectWindow : DialogContent
{
    private const string DefaultUrl = "http://127.0.0.1:5080";
    private const string KeyPlaceholder = "printed once when the service first starts (or: protoserver-service keys create)";

    /// <summary>An entry of the service list: a saved service, or null for "New service…".</summary>
    private sealed record ServiceChoice(SavedService? Saved)
    {
        public override string ToString() => Saved?.Address ?? "New service…";
    }

    /// <summary>The saved key of the address being connected to, or null.</summary>
    private string? _savedKey;
    private Uri? _savedFor;
    private int _lookup;
    private bool _lookupPending;

    /// <summary>Set when the saved key must not be used as is (refused by the service, or the user wants another), so the key box is shown.</summary>
    private bool _askKey;

    private static bool IsWeb => WebHost.Origin is not null;

    public ConnectWindow()
    {
        InitializeComponent();

        if (WebHost.Origin is { } origin)
        {
            // In a browser the page can only talk to the service it came from: the address is fixed, only the key is asked.
            UrlBox.Text = origin.GetLeftPart(UriPartial.Authority);
            UrlBox.IsReadOnly = true;
            IntroText.Text = "Sign in to edit and run the project of this ProtoServer service. Close this page any time; the service keeps running.";
            RememberBox.Content = "Remember the key in this browser";
        }
        else
        {
            if (ApiKeyStore.IsAvailable)
            {
                RememberBox.Content = $"Remember the key on this computer (in {ApiKeyStore.StoreName})";
            }
            else
            {
                RememberBox.Content = "Remember the key on this computer";
                RememberBox.IsChecked = false;
                RememberBox.IsEnabled = false;
                RememberNote.Text = OperatingSystem.IsLinux()
                    ? "No keyring was found (libsecret and a Secret Service such as GNOME Keyring or KWallet), so the key can't be saved securely and is asked for each time."
                    : "No secure credential store is available, so the key is asked for each time.";
                RememberNote.IsVisible = true;
            }
            LoadServices(select: null);
            ServerCombo.SelectionChanged += async (_, _) =>
            {
                _askKey = false;
                KeyBox.Text = "";
                ErrorText.IsVisible = false;
                await LookUpSavedKeyAsync();
            };
        }

        UrlBox.LostFocus += async (_, _) => await LookUpSavedKeyAsync();
        Opened += async (_, _) =>
        {
            await LookUpSavedKeyAsync();
            if (!KeyPanel.IsVisible) ConnectButton.Focus();
            else if (AddressPanel.IsVisible && !IsWeb && (UrlBox.Text is not { Length: > 0 } || UrlBox.Text == DefaultUrl)) UrlBox.Focus();
            else KeyBox.Focus();
        };
    }

    /// <summary>The chosen saved service, or null for a new one (and always in a browser).</summary>
    private SavedService? Selected => IsWeb ? null : (ServerCombo.SelectedItem as ServiceChoice)?.Saved;

    /// <summary>Fills the list (most recent first, then "New service…") and selects <paramref name="select"/>, else the most recent.</summary>
    private void LoadServices(string? select)
    {
        var choices = UiSettings.Instance.ServicesByRecent.Select(s => new ServiceChoice(s)).Append(new ServiceChoice(null)).ToList();
        ServerCombo.ItemsSource = choices;
        ServerCombo.SelectedItem = choices.FirstOrDefault(c => c.Saved is not null &&
            string.Equals(c.Saved.Address, select, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
        if (choices.Count == 1 && UrlBox.Text is not { Length: > 0 }) UrlBox.Text = DefaultUrl;
        UpdateMode();
    }

    /// <summary>The address to connect to: the chosen saved service, or the one typed in the box.</summary>
    private bool TryGetTarget(out Uri url) =>
        Selected is { } saved ? TryParseUrl(saved.Address, out url) : TryParseUrl(UrlBox.Text, out url);

    /// <summary>
    /// Saved service with a saved key: just the list and Connect. New service: address and key boxes.
    /// Saved service without a usable key: the key box under the list.
    /// </summary>
    private void UpdateMode()
    {
        var saved = Selected;
        var hasList = !IsWeb && UiSettings.Instance.SavedServices.Count > 0;
        SavedServicesPanel.IsVisible = hasList;
        RemoveButton.IsEnabled = saved is not null;
        AddressPanel.IsVisible = IsWeb || saved is null;

        var pickedService = IsWeb || saved is not null;
        var useSavedKey = pickedService && !_askKey && _savedKey is not null;
        var waiting = pickedService && _lookupPending;   // don't flash the key box while the keyring is read
        SavedKeyPanel.IsVisible = useSavedKey && !waiting;
        KeyPanel.IsVisible = !useSavedKey && !waiting;
        SavedKeyText.Text = useSavedKey
            ? IsWeb ? "Signs in with the key remembered in this browser." : $"Connects with the API key saved in {ApiKeyStore.StoreName}."
            : "";

        // A new address that happens to have a saved key: offer it, as before (leave the box empty to use it).
        var hint = !pickedService && !_askKey && _savedKey is not null;
        SavedPanel.IsVisible = hint;
        SavedText.Text = hint ? $"A key for this address is saved in {ApiKeyStore.StoreName}. Leave the box empty to use it, or type a new key to replace it." : "";
        KeyBox.PlaceholderText = hint ? "●●●●●●●● saved key" : KeyPlaceholder;
    }

    /// <summary>Finds the saved key of the address being connected to. The keyring may be slow or ask to be unlocked, so this runs off the UI thread.</summary>
    private async Task LookUpSavedKeyAsync()
    {
        var ticket = ++_lookup;
        var hasTarget = TryGetTarget(out var url);
        ShowTrusted(hasTarget ? url : null);
        if (!ApiKeyStore.IsAvailable || !hasTarget)
        {
            ShowSaved(null, null);
            return;
        }
        if (_savedFor is not null && ApiKeyStore.AccountFor(_savedFor) == ApiKeyStore.AccountFor(url) && !_lookupPending)
        {
            UpdateMode();
            return;
        }
        _lookupPending = true;
        UpdateMode();
        var key = await Task.Run(() => ApiKeyStore.Get(url));
        if (ticket != _lookup) return;
        _lookupPending = false;
        ShowSaved(url, key);
    }

    private void ShowSaved(Uri? url, string? key)
    {
        _lookupPending = false;
        _savedFor = url;
        _savedKey = key;
        UpdateMode();
    }

    private async void OnConnect(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        if (!TryGetTarget(out var url))
        {
            Fail("Enter the service address, for example http://192.168.1.20:5080");
            return;
        }

        ConnectButton.IsEnabled = false;
        ConnectButton.Content = "Connecting…";
        try
        {
            await LookUpSavedKeyAsync();
            var askedKey = KeyPanel.IsVisible;
            var typed = askedKey ? KeyBox.Text?.Trim() ?? "" : "";
            var usingSaved = typed.Length == 0 && _savedKey is not null && !_askKey;
            var key = usingSaved ? _savedKey! : typed;
            if (key.Length == 0)
            {
                Fail("Enter the API key ('protoserver-service keys create' on the service makes a new one).");
                KeyBox.Focus();
                return;
            }
            try
            {
                if (!await ConnectTrustingAsync(url, key)) return;
            }
            catch (ServiceApiException ex) when (ex.IsUnauthorized && usingSaved)
            {
                _askKey = true;
                UpdateMode();
                Fail("The service rejected the saved API key (it may have been revoked or replaced). Enter the current key; it will replace the saved one.");
                KeyBox.Focus();
                return;
            }

            if (!IsWeb)
            {
                var account = ApiKeyStore.AccountFor(url);
                UiSettings.Instance.RememberService(account);   // adds it to the list, or moves it to the top
                UiSettings.Instance.Save();
            }
            if (askedKey) await RememberAsync(url, typed);
            Close(true);
        }
        catch (ServiceApiException ex) { Fail(ex.IsUnauthorized ? "The service rejected the API key." : ex.FullMessage); }
        catch (ServiceCertificateException ex) { Fail(ex.Message + " It was not trusted, so the app did not connect."); }
        catch (InvalidOperationException ex) { Fail(ex.Message); }
        finally
        {
            ConnectButton.IsEnabled = true;
            ConnectButton.Content = "Connect";
        }
    }

    /// <summary>
    /// Connects with the certificate pinned for this address. When the service's certificate is not trusted by the OS (the
    /// service's self-signed one) or differs from the pinned one, asks the user; if they trust it, pins its fingerprint and
    /// connects again. False when the user declined.
    /// </summary>
    private async Task<bool> ConnectTrustingAsync(Uri url, string key)
    {
        var account = ApiKeyStore.AccountFor(url);
        var pinned = UiSettings.Instance.TrustedCertificates.GetValueOrDefault(account);
        try
        {
            await AppState.Instance.ConnectRemoteAsync(url, key, pinned);
            return true;
        }
        catch (ServiceCertificateException ex)
        {
            if (!await Dialogs.TrustCertificateAsync(url, ex))
            {
                Fail(ex.Changed
                    ? "The service's certificate has changed and was not trusted, so the app did not connect."
                    : "The service's certificate was not trusted, so the app did not connect. Trust it, or install a certificate this computer trusts on the service.");
                return false;
            }
            UiSettings.Instance.TrustedCertificates[account] = ex.Certificate.Sha256;
            UiSettings.Instance.Save();
            AppState.Instance.LogInfo($"Trusted the HTTPS certificate of {account} (SHA-256 {ex.Certificate.Sha256Display}).");
            ShowTrusted(url);
            await AppState.Instance.ConnectRemoteAsync(url, key, ex.Certificate.Sha256);   // a second refusal propagates
            return true;
        }
    }

    private void ShowTrusted(Uri? url)
    {
        var pin = url is null ? null : UiSettings.Instance.TrustedCertificates.GetValueOrDefault(ApiKeyStore.AccountFor(url));
        CertPanel.IsVisible = pin is not null;
        CertText.Text = pin is null ? "" : $"You trusted this service's HTTPS certificate (SHA-256 {pin[..Math.Min(16, pin.Length)]}…).";
    }

    private void OnForgetCertificate(object? sender, RoutedEventArgs e)
    {
        if (!TryGetTarget(out var url)) return;
        var account = ApiKeyStore.AccountFor(url);
        if (UiSettings.Instance.TrustedCertificates.Remove(account))
        {
            UiSettings.Instance.Save();
            AppState.Instance.LogInfo($"Stopped trusting the HTTPS certificate of {account}.");
        }
        ShowTrusted(url);
    }

    /// <summary>After a successful connection with a typed key: save it, or drop the saved one when Remember is cleared.</summary>
    private async Task RememberAsync(Uri url, string typed)
    {
        if (!ApiKeyStore.IsAvailable) return;
        if (RememberBox.IsChecked == true)
        {
            if (typed.Length == 0 || typed == _savedKey) return;
            if (await Task.Run(() => ApiKeyStore.Save(url, typed)) is { } problem) AppState.Instance.LogWarning(problem);
            else AppState.Instance.LogInfo($"Saved the API key for {ApiKeyStore.AccountFor(url)} in {ApiKeyStore.StoreName}.");
        }
        else if (_savedKey is not null && await Task.Run(() => ApiKeyStore.Forget(url)))
        {
            AppState.Instance.LogInfo($"Removed the saved API key for {ApiKeyStore.AccountFor(url)}.");
        }
    }

    /// <summary>Shows the key box for a saved service, to connect with (and save) a different key.</summary>
    private void OnChangeKey(object? sender, RoutedEventArgs e)
    {
        _askKey = true;
        UpdateMode();
        KeyBox.Focus();
    }

    private async void OnForget(object? sender, RoutedEventArgs e)
    {
        if (_savedFor is not { } url) return;
        await Task.Run(() => ApiKeyStore.Forget(url));
        AppState.Instance.LogInfo($"Removed the saved API key for {ApiKeyStore.AccountFor(url)}.");
        ShowSaved(url, null);
        KeyBox.Focus();
    }

    /// <summary>Removes the chosen service from the list, with its saved key and trusted certificate.</summary>
    private async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } saved) return;
        if (!await Dialogs.ConfirmAsync($"Remove {saved.Address} from the list? Its saved API key and trusted certificate are forgotten too.", "Remove"))
            return;
        if (TryParseUrl(saved.Address, out var url)) await Task.Run(() => ApiKeyStore.Forget(url));
        UiSettings.Instance.ForgetService(saved.Address);
        UiSettings.Instance.Save();
        AppState.Instance.LogInfo($"Removed {saved.Address} from the saved services (with its API key and trusted certificate).");
        _savedFor = null;
        _savedKey = null;
        LoadServices(select: null);
        await LookUpSavedKeyAsync();
    }

    private void OnCancel(object? sender, RoutedEventArgs e) => Close(false);

    private void Fail(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }

    /// <summary>Accepts "host:port" without a scheme (http is assumed).</summary>
    public static bool TryParseUrl(string? text, out Uri url)
    {
        url = null!;
        text = text?.Trim();
        if (string.IsNullOrEmpty(text)) return false;
        if (!text.Contains("://")) text = "http://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var parsed) || parsed.Scheme is not ("http" or "https")) return false;
        url = parsed;
        return true;
    }
}
