using Avalonia.Controls;
using Avalonia.Interactivity;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class WebcamWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => WebcamViewportControl;

    public WebcamWorkspaceView()
    {
        InitializeComponent();
    }

    private void OnSelectWebcamLutClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StudioViewModel vm && sender is Button { Tag: string lutId })
            vm.WebcamLutId = lutId;
    }
}
