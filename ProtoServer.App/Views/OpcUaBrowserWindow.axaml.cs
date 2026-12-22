using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProtoServer.App.ViewModels;

namespace ProtoServer.App.Views;

public partial class OpcUaBrowserWindow : DialogContent
{
    public OpcUaBrowserWindow()
    {
        InitializeComponent();
        PlacementKey = "OpcUaBrowser";
        Tree.AddHandler(PointerPressedEvent, OnTreePointerPressed, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// The tree toggles rows with the platform's command key, which is Cmd on a Mac; Ctrl-click does the same there.
    /// </summary>
    private void OnTreePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var command = Application.Current?.PlatformSettings?.HotkeyConfiguration.CommandModifiers ?? KeyModifiers.Control;
        if (command == KeyModifiers.Control || e.KeyModifiers != KeyModifiers.Control) return;
        if (!e.GetCurrentPoint(null).Properties.IsLeftButtonPressed || e.Source is not Visual source) return;
        if (source.FindAncestorOfType<ToggleButton>(includeSelf: true) is not null) return;   // the checkbox or the expander
        if (source.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is not { } item) return;
        if (Tree.SelectedItems.Contains(item)) Tree.SelectedItems.Remove(item);
        else Tree.SelectedItems.Add(item);
        e.Handled = true;
    }

    public OpcUaBrowserWindow(OpcUaBrowserViewModel vm) : this()
    {
        DataContext = vm;
        vm.Close = () => Close();
        Opened += async (_, _) => await vm.StartAsync();
    }

    /// <summary>Shows the browser modally; returns the number of tags added.</summary>
    public static async Task<int> RunAsync(OpcUaBrowserViewModel vm)
    {
        await DialogHost.ShowDialogAsync(new OpcUaBrowserWindow(vm));
        return vm.Added;
    }
}

public partial class OpcUaCertificatesWindow : DialogContent
{
    public OpcUaCertificatesWindow()
    {
        InitializeComponent();
        PlacementKey = "OpcUaCertificates";
        var vm = new OpcUaCertificatesViewModel();
        DataContext = vm;
        Opened += async (_, _) => await vm.RefreshAsync();
    }
}
