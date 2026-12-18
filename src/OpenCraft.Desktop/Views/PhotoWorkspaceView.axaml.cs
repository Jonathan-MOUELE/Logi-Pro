using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.Services;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class PhotoWorkspaceView : UserControl
{
    private static readonly IBrush NormalCardBorder = new SolidColorBrush(Color.Parse("#2B2E38"));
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

        ViewportControl.AssetDropped += (_, payload) =>
        {
            if (DataContext is StudioViewModel vm) vm.HandleViewportAssetDrop(payload);
        };

        ViewportControl.ExternalFilesDropped += async (_, paths) =>
        {
            if (DataContext is StudioViewModel vm) await vm.HandleExternalDropAsync(paths);
        };
    }

    private void OnLayerCardLoaded(object? sender, RoutedEventArgs e)
    {
        if (sender is not Border border) return;
        border.RemoveHandler(DragDrop.DragOverEvent, OnLayerDragOver);
        border.RemoveHandler(DragDrop.DragLeaveEvent, OnLayerDragLeave);
        border.RemoveHandler(DragDrop.DropEvent, OnLayerDrop);
        border.AddHandler(DragDrop.DragOverEvent, OnLayerDragOver);
        border.AddHandler(DragDrop.DragLeaveEvent, OnLayerDragLeave);
        border.AddHandler(DragDrop.DropEvent, OnLayerDrop);
    }

    private void OnLayerDragOver(object? sender, DragEventArgs e)
    {
        if (sender is not Border border) return;
        var payload = StudioDragDrop.TryGetPayload(e.DataTransfer);
        if (payload?.Kind == StudioDragKind.PhotoLayer && border.Tag is string targetId && targetId != payload.Id)
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            border.BorderBrush = DropHighlightBorder;
        }
    }

    private void OnLayerDragLeave(object? sender, DragEventArgs e)
    {
        if (sender is Border border)
            border.BorderBrush = NormalCardBorder;
    }

    private void OnLayerDrop(object? sender, DragEventArgs e)
    {
        if (sender is not Border border) return;
        border.BorderBrush = NormalCardBorder;
        var payload = StudioDragDrop.TryGetPayload(e.DataTransfer);
        if (payload?.Kind == StudioDragKind.PhotoLayer && border.Tag is string targetId && DataContext is StudioViewModel vm)
        {
            e.Handled = true;
            vm.ReorderPhotoLayerByDrop(payload.Id, targetId);
        }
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
