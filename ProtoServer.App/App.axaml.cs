using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ProtoServer.App;

public partial class App : Application
{
    // macOS application menu: without this it offers "About Avalonia" instead of our About window. It has to be set
    // in Initialize: by OnFrameworkInitializationCompleted Avalonia has already built the default menu.
    private readonly NativeMenuItem _about = new("About ProtoServer");

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        NativeMenu.SetMenu(this, new NativeMenu { Items = { _about } });
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ThemeService.Apply(UiSettings.Load().Theme);
            AppState.Instance.Initialize();
            var vm = new ViewModels.MainViewModel();
            desktop.MainWindow = new Views.MainWindow { DataContext = vm };
            _about.Command = vm.AboutCommand;
            desktop.Exit += (_, _) => AppState.Instance.Shutdown();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
