using Avalonia.Controls;
using ProtoServer.App.ViewModels;

namespace ProtoServer.App.Views;

/// <summary>The desktop window around <see cref="MainView"/>: remembers its size and position and asks before closing with unsaved remote edits.</summary>
public partial class MainWindow : Window
{
    private bool _closeApproved;

    public MainWindow()
    {
        InitializeComponent();
        WindowPlacementService.Attach(this, "Main");
        Closing += (_, _) => View.SavePanes();
        Closing += OnClosingConfirmRemote;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel vm) vm.Exit = Close;
        };
    }

    /// <summary>Closing with edits that were never pushed to a remote service asks first.</summary>
    private async void OnClosingConfirmRemote(object? sender, WindowClosingEventArgs e)
    {
        var app = AppState.Instance;
        if (_closeApproved || !app.IsRemote || !app.IsDirty) return;

        e.Cancel = true;
        if (await Dialogs.ConfirmAsync("Close ProtoServer? Changes that are not saved to the service will be lost.", "Discard"))
        {
            _closeApproved = true;
            Close();
        }
    }
}
