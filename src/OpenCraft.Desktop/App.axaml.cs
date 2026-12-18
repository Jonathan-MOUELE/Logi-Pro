using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using OpenCraft.Core.Workspace;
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
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            LogCrash(e.Exception);
            e.Handled = true;
        };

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

    private static void LogCrash(Exception ex)
    {
        try
        {
            string logDir = AppWorkspaceConfig.GetDefaultSubFolder("Logs");
            Directory.CreateDirectory(logDir);
            File.AppendAllText(Path.Combine(logDir, "runtime.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
