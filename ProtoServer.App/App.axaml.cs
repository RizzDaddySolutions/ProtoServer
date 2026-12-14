using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace ProtoServer.App;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ThemeService.Apply(UiSettings.Load().Theme);
            AppState.Instance.Initialize();
            var vm = new ViewModels.MainViewModel();
            desktop.MainWindow = new Views.MainWindow { DataContext = vm };
            // macOS application menu: without this it offers "About Avalonia" instead of our About window.
            var about = new NativeMenuItem("About ProtoServer") { Command = vm.AboutCommand };
            NativeMenu.SetMenu(this, new NativeMenu { Items = { about } });
            desktop.Exit += (_, _) => AppState.Instance.Shutdown();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
