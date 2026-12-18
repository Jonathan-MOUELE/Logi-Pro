using Avalonia.Controls;
using OpenCraft.Desktop.Controls;

namespace OpenCraft.Desktop.Views;

public partial class EffectsWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => ViewportControl;

    public EffectsWorkspaceView()
    {
        InitializeComponent();
    }
}
