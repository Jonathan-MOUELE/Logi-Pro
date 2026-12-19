using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Core.Timeline;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class EditWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => ViewportControl;
    public TimelineCanvasControl TimelineCanvas => TimelineControl;

    public EditWorkspaceView()
    {
        InitializeComponent();

        TimelineControl.PlayheadScrubbed += (_, sec) =>
        {
            if (DataContext is StudioViewModel vm) vm.ScrubTimeline(sec);
        };
        TimelineControl.ClipSelected += (_, clipId) =>
        {
            if (DataContext is StudioViewModel vm) vm.SelectTimelineClip(clipId);
        };
        TimelineControl.ClipMoved += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.MoveTimelineClip(ev.ClipId, ev.NewStart, ev.TargetTrackId);
        };
        TimelineControl.ClipTrimmed += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.TrimTimelineClip(ev.ClipId, ev.NewStart, ev.NewDuration);
        };
        TimelineControl.ClipSplitRequested += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.SplitTimelineClip(ev.ClipId, ev.SplitSeconds);
        };
        TimelineControl.AssetDropped += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.HandleTimelineAssetDrop(ev);
        };
        TimelineControl.ExternalFilesDropped += async (_, ev) =>
        {
            if (DataContext is StudioViewModel vm)
                await vm.HandleTimelineExternalFilesDropAsync(ev.Paths, ev.TargetTrackId, ev.DropSeconds);
        };
        TimelineControl.ClipContextActionRequested += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.HandleClipContextAction(ev.ClipId, ev.Action);
        };
        TimelineControl.TrackActionRequested += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.HandleTrackAction(ev.TrackId, ev.Action);
        };

        ViewportControl.TransformChanged += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm)
                vm.CommitViewportClipTransform(ev.PosX, ev.PosY, ev.ScaleX, ev.ScaleY);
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

    private void OnResetViewportZoomClick(object? sender, RoutedEventArgs e)
    {
        ViewportControl.ResetView();
    }

    private void OnMediaCardDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (DataContext is StudioViewModel vm && sender is Control { Tag: string assetId })
        {
            vm.PreviewMediaAsset(assetId);
            e.Handled = true;
        }
    }

    private void OnLayoutPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: string preset }) return;
        if (DataContext is StudioViewModel vm)
            vm.SelectEditLayoutCommand.Execute(preset);

        switch (preset)
        {
            case "Media":
                EditTopGrid.ColumnDefinitions = ColumnDefinitions.Parse("560,5,*,5,248");
                EditOuterGrid.RowDefinitions = RowDefinitions.Parse("*,5,246");
                break;
            case "Attributes":
                EditTopGrid.ColumnDefinitions = ColumnDefinitions.Parse("310,5,*,5,420");
                EditOuterGrid.RowDefinitions = RowDefinitions.Parse("*,5,246");
                break;
            case "Vertical":
                EditTopGrid.ColumnDefinitions = ColumnDefinitions.Parse("390,5,*,5,310");
                EditOuterGrid.RowDefinitions = RowDefinitions.Parse("*,5,212");
                break;
            default:
                EditTopGrid.ColumnDefinitions = ColumnDefinitions.Parse("432,5,*,5,302");
                EditOuterGrid.RowDefinitions = RowDefinitions.Parse("*,5,268");
                break;
        }
    }

    private async void OnImportMediaFilesClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer vidéos, photos ou musiques",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Tous les médias (Vidéos, Photos, Audios)")
                {
                    Patterns = ["*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi", "*.m4v", "*.wmv", "*.3gp", "*.qt", "*.mpg", "*.mpeg", "*.gif", "*.nraw", "*.braw", "*.mxf", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.tiff", "*.heic", "*.heif", "*.nef", "*.nrw", "*.dng", "*.arw", "*.cr3", "*.wav", "*.mp3", "*.aac", "*.flac", "*.ogg", "*.m4a"],
                    AppleUniformTypeIdentifiers = ["public.movie", "public.audiovisual-content", "public.mpeg-4", "com.apple.quicktime-movie", "public.image", "public.audio"]
                }
            ]
        });
        foreach (var f in files)
        {
            if (f.TryGetLocalPath() is { } path)
                await vm.ImportMediaFileAsync(path);
        }
    }

    private async void OnImportMediaFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Importer un dossier de médias",
            AllowMultiple = false
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } dir) return;

        foreach (string file in Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories))
        {
            var ext = Path.GetExtension(file);
            if (string.IsNullOrEmpty(ext)) continue;
            var kind = MediaFormats.InferMediaKind(file);
            if (kind is MediaKind.Video or MediaKind.Image or MediaKind.Audio)
                await vm.ImportMediaFileAsync(file);
        }
    }
}
