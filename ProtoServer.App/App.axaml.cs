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
        else if (ApplicationLifetime is ISingleViewApplicationLifetime page)
        {
            // In a browser (ProtoServer.Web, served by the service): the same view, on the service the page came from.
            ThemeService.Apply(UiSettings.Load().Theme);
            AppState.Instance.InitializeWeb();
            var vm = new ViewModels.MainViewModel();
            page.MainView = new Views.MainView { DataContext = vm };
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = vm.SignInAsync(), Avalonia.Threading.DispatcherPriority.Background);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
