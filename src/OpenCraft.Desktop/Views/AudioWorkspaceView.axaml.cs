using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class AudioWorkspaceView : UserControl
{
    public AudioWorkspaceView()
    {
        InitializeComponent();

        WaveformControl.SeekRequested += (_, sec) =>
        {
            if (DataContext is StudioViewModel vm) vm.SeekAudioEditor(sec);
        };

        WaveformControl.SelectionChanged += (_, range) =>
        {
            if (DataContext is StudioViewModel vm)
            {
                vm.AudioSelectionStart = range.Start;
                vm.AudioSelectionEnd = range.End;
            }
        };
    }

    private void OnAudioShapingSliderChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Slider.ValueProperty && DataContext is StudioViewModel vm)
            vm.ReprocessAudioEditorPreview();
    }

    private async void OnImportAudioFileClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer un fichier audio (WAV natif, MP3/FLAC/M4A via FFmpeg)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Audio") { Patterns = ["*.wav", "*.mp3", "*.flac", "*.ogg", "*.m4a", "*.aac"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.LoadAudioFileIntoEditor(path);
    }

    private async void OnExportAudioWavClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exporter l'audio édité en WAV 48 kHz",
            SuggestedFileName = "LogiPro_Audio_Edit.wav",
            DefaultExtension = "wav"
        });
        if (file?.TryGetLocalPath() is { } path)
            vm.ExportAudioEditorWav(path);
    }
}
