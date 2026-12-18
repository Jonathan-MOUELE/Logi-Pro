using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using OpenCraft.Desktop.ViewModels;
using OpenCraft.Desktop.Views;

namespace OpenCraft.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = new StudioViewModel();
            if (desktop.Args is { Length: > 0 } && File.Exists(desktop.Args[0]))
            {
                try { vm.OpenProjectFile(desktop.Args[0]); } catch { }
            }
            desktop.MainWindow = new MainWindow
            {
                DataContext = vm
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
