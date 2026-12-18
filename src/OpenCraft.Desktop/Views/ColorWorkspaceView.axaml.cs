using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using OpenCraft.Core.Color;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class ColorWorkspaceView : UserControl
{
    public SkiaViewportControl Viewport => ViewportControl;
    public VideoScopeControl Scopes => ScopeControl;

    public ColorWorkspaceView()
    {
        InitializeComponent();

        LiftWheel.ValueCommitted += (_, v) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitWheel("lift", v.R, v.G, v.B, v.Master);
        };
        GammaWheel.ValueCommitted += (_, v) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitWheel("gamma", v.R, v.G, v.B, v.Master);
        };
        GainWheel.ValueCommitted += (_, v) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitWheel("gain", v.R, v.G, v.B, v.Master);
        };
        OffsetWheel.ValueCommitted += (_, v) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitWheel("offset", v.R, v.G, v.B, v.Master);
        };
        CurveControl.CurveChanged += (_, ev) =>
        {
            if (DataContext is StudioViewModel vm) vm.CommitCurve(ev.Channel, ev.Points);
        };
    }

    public void SyncFromGrade(StudioViewModel vm, ColorGradeSettings grade)
    {
        LiftWheel.RedOffset = grade.Lift.R;
        LiftWheel.GreenOffset = grade.Lift.G;
        LiftWheel.BlueOffset = grade.Lift.B;
        LiftWheel.MasterValue = grade.Lift.Master;

        GammaWheel.RedOffset = grade.Gamma.R;
        GammaWheel.GreenOffset = grade.Gamma.G;
        GammaWheel.BlueOffset = grade.Gamma.B;
        GammaWheel.MasterValue = grade.Gamma.Master;

        GainWheel.RedOffset = grade.Gain.R;
        GainWheel.GreenOffset = grade.Gain.G;
        GainWheel.BlueOffset = grade.Gain.B;
        GainWheel.MasterValue = grade.Gain.Master;

        OffsetWheel.RedOffset = grade.Offset.R;
        OffsetWheel.GreenOffset = grade.Offset.G;
        OffsetWheel.BlueOffset = grade.Offset.B;
        OffsetWheel.MasterValue = grade.Offset.Master;

        string chName = vm.GetSelectedCurveChannelName();
        var ch = chName switch
        {
            "red" => grade.ToneCurves.Red,
            "green" => grade.ToneCurves.Green,
            "blue" => grade.ToneCurves.Blue,
            _ => grade.ToneCurves.Luma
        };
        CurveControl.SetChannel(chName, ch);
    }

    private async void OnLoadCubeLutClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Charger une LUT 3D (.cube)",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("3D LUT .cube") { Patterns = ["*.cube"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.LoadCubeLutFile(path);
    }
}
