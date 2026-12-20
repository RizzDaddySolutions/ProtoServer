using Avalonia.Controls;
using ProtoServer.App.ViewModels;

namespace ProtoServer.App.Views;

public partial class WizardWindow : DialogContent
{
    public WizardWindow()
    {
        InitializeComponent();
        // Size is remembered; position stays centred on the main window.
        PlacementKey = "Wizard";
    }

    public WizardWindow(WizardViewModel vm) : this()
    {
        DataContext = vm;
        vm.CloseRequested += finished => Close(finished);
    }

    /// <summary>Shows the wizard modally; true when the user pressed Finish.</summary>
    public static Task<bool> RunAsync(WizardViewModel vm) =>
        DialogHost.ShowDialogAsync<bool>(new WizardWindow(vm));
}
