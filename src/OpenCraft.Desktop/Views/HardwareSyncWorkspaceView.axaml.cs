using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class HardwareSyncWorkspaceView : UserControl
{
    public HardwareSyncWorkspaceView()
    {
        InitializeComponent();
    }

    private async void OnBrowseWatchFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier de surveillance caméra / ingest",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            vm.WatchFolderPath = path;
    }

    private async void OnExportInterchangeClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm || sender is not Button btn) return;
        string kind = btn.Tag?.ToString() ?? "fcpxml";
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = $"Exporter ({kind.ToUpperInvariant()})",
            DefaultExtension = kind,
            SuggestedFileName = $"{vm.ProjectTitle}.{kind}",
            FileTypeChoices = [new FilePickerFileType(kind.ToUpperInvariant()) { Patterns = [$"*.{kind}"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.ExportInterchange(kind, path);
    }

    private async void OnImportInterchangeClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm || sender is not Button btn) return;
        string kind = btn.Tag?.ToString() ?? "fcpxml";
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = $"Importer ({kind.ToUpperInvariant()})",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(kind.ToUpperInvariant()) { Patterns = [$"*.{kind}"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.ImportInterchange(kind, path);
    }
}
