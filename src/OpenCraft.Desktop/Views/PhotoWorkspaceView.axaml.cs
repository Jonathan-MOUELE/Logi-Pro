using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.Services;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class PhotoWorkspaceView : UserControl
{
    private static readonly IBrush NormalCardBorder = new SolidColorBrush(Color.Parse("#242A3B"));
    private static readonly IBrush DropHighlightBorder = new SolidColorBrush(Color.Parse("#00E5F5"));

    public SkiaViewportControl Viewport => ViewportControl;

    public PhotoWorkspaceView()
    {
        InitializeComponent();

        ViewportControl.StrokeCompleted += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitViewportStroke(ev.Points);
        };

        ViewportControl.CropCompleted += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitViewportCrop(ev.X, ev.Y, ev.Width, ev.Height);
        };

        ViewportControl.TransformChanged += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm)
                vm.CommitViewportPhotoLayerTransform(ev.PosX, ev.PosY, ev.ScaleX, ev.ScaleY);
        };

        ViewportControl.CanvasClicked += (_, pt) =>
        {
            if (DataContext is StudioViewModel vm)
                vm.AutoSelectMovablePhotoLayerAtCanvas();
        };

        ViewportControl.AssetDropped += (_, payload) =>
        {
            if (DataContext is StudioViewModel vm) vm.HandleViewportAssetDrop(payload);
        };

        ViewportControl.ExternalFilesDropped += async (_, paths) =>
        {
            if (DataContext is StudioViewModel vm) await vm.HandleExternalDropAsync(paths);
        };
    }

    private void OnLayerCardLoaded(object? sender, RoutedEventArgs e) { }

    public void ClearLayerDragHighlights()
    {
        foreach (var b in LayersListBox.GetVisualDescendants().OfType<Border>())
        {
            if (b.Tag is string)
                b.BorderBrush = NormalCardBorder;
        }
    }

    public void UpdateInAppLayerDrag(Window win, Point winPos, StudioDragPayload payload)
    {
        foreach (var b in LayersListBox.GetVisualDescendants().OfType<Border>())
        {
            if (b.Tag is not string id) continue;
            var pt = win.TranslatePoint(winPos, b);
            bool inside = pt is { } p && p.X >= 0 && p.Y >= 0 && p.X <= b.Bounds.Width && p.Y <= b.Bounds.Height && id != payload.Id;
            b.BorderBrush = inside ? DropHighlightBorder : NormalCardBorder;
        }
    }

    public void CommitInAppLayerDrag(Window win, Point winPos, StudioDragPayload payload)
    {
        string? targetId = null;
        foreach (var b in LayersListBox.GetVisualDescendants().OfType<Border>())
        {
            if (b.Tag is not string id) continue;
            b.BorderBrush = NormalCardBorder;
            var pt = win.TranslatePoint(winPos, b);
            if (pt is { } p && p.X >= 0 && p.Y >= 0 && p.X <= b.Bounds.Width && p.Y <= b.Bounds.Height && id != payload.Id)
                targetId = id;
        }
        if (targetId != null && DataContext is StudioViewModel vm)
            vm.ReorderPhotoLayerByDrop(payload.Id, targetId);
    }

    private async void OnOpenPhotoImageClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ouvrir une image dans le studio Photo",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Images") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.OpenPhotoImageFile(path);
    }
}
