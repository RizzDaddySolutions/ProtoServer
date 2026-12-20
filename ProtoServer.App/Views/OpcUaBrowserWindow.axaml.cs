using Avalonia.Controls;
using ProtoServer.App.ViewModels;

namespace ProtoServer.App.Views;

public partial class OpcUaBrowserWindow : DialogContent
{
    public OpcUaBrowserWindow()
    {
        InitializeComponent();
        PlacementKey = "OpcUaBrowser";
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
