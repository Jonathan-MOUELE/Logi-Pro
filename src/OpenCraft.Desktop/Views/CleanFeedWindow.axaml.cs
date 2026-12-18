using Avalonia.Controls;
using Avalonia.Input;
using SkiaSharp;

namespace OpenCraft.Desktop.Views;

public partial class CleanFeedWindow : Window
{
    public CleanFeedWindow()
    {
        InitializeComponent();
        KeyDown += OnCleanFeedKeyDown;
    }

    public void UpdateFrame(SKImage? image) => CleanFeedViewport.SetFrame(image);

    private void OnCleanFeedKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            WindowState = WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }
}
