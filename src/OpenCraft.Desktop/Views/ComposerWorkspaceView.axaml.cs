using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class ComposerWorkspaceView : UserControl
{
    public ComposerWorkspaceView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) =>
        {
            if (DataContext is StudioViewModel vm) vm.EnsureComposerInitialized();
        };
        KeyDown += OnComposerKeyDown;
    }

    private void OnComposerKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not StudioViewModel vm || !IsVisible) return;
        string key = e.Key switch
        {
            Key.D1 => "1", Key.D2 => "2", Key.D3 => "3", Key.D4 => "4",
            Key.D5 => "5", Key.D6 => "6", Key.D7 => "7", Key.D8 => "8",
            Key.A => "A", Key.Z => "Z", Key.E => "E", Key.R => "R",
            Key.T => "T", Key.Y => "Y", Key.U => "U", Key.I => "I",
            Key.Q => "Q", Key.S => "S", Key.D => "D", Key.F => "F",
            Key.G => "G", Key.H => "H", Key.J => "J", Key.K => "K",
            _ => ""
        };
        if (string.IsNullOrEmpty(key)) return;
        var cube = vm.ComposerCubes.FirstOrDefault(c => c.Hotkey.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (cube != null)
        {
            vm.TriggerComposerCube(cube.Index);
            e.Handled = true;
        }
    }

    private async void OnImportCustomCubeSampleClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer votre son personnel dans le Cube sélectionné",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Audio") { Patterns = ["*.wav", "*.mp3", "*.flac", "*.ogg", "*.m4a", "*.aac"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            int idx = vm.SelectedComposerCube?.Index ?? 0;
            vm.AssignCustomSoundToCube(idx, path);
        }
    }

    private async void OnImportCustomCubeFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Importer un dossier de samples (WAV/MP3) dans les Cubes 17–32",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            vm.ImportCustomSoundsFolderToCubes(path);
    }

    private async void OnExportComposerWavClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exporter la production musicale en WAV 48 kHz",
            SuggestedFileName = "LogiPro_Prod.wav",
            DefaultExtension = "wav"
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.ExportComposerWav(path);
    }
}
