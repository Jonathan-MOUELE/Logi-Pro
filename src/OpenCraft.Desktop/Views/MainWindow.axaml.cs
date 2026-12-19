using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using OpenCraft.Desktop.Controls;
using OpenCraft.Desktop.Services;
using OpenCraft.Desktop.ViewModels;

namespace OpenCraft.Desktop.Views;

public partial class MainWindow : Window
{
    private CleanFeedWindow? _cleanFeed;
    private readonly DispatcherTimer _externalDragWatchdog;
    private DateTime _lastExternalDragUtc = DateTime.MinValue;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnStudioKeyDown;

        // Auto-expire watchdog so macOS AppKit / Finder drag overlays can NEVER stay stuck after drop/cancel
        _externalDragWatchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _externalDragWatchdog.Tick += (_, _) =>
        {
            if ((DateTime.UtcNow - _lastExternalDragUtc).TotalMilliseconds > 360)
                ClearExternalDragUi();
        };

        // 60fps In-Window Floating Drag & Drop Tunnel Tracking
        AddHandler(InputElement.PointerPressedEvent, OnGlobalPointerPressed, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerMovedEvent, OnGlobalPointerMoved, RoutingStrategies.Tunnel);
        AddHandler(InputElement.PointerReleasedEvent, OnGlobalPointerReleased, RoutingStrategies.Tunnel);

        StudioDragDrop.DragStarted += OnInAppDragStarted;
        StudioDragDrop.DragMoved += OnInAppDragMoved;
        StudioDragDrop.DragEnded += OnInAppDragEnded;

        // External OS Explorer / macOS Finder File & Folder Drop Handlers
        AddHandler(DragDrop.DragEnterEvent, OnWindowDragEnter, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOverTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DragOverEvent, OnWindowDragOver, RoutingStrategies.Bubble);
        AddHandler(DragDrop.DragLeaveEvent, OnWindowDragLeave, RoutingStrategies.Tunnel | RoutingStrategies.Bubble);
        AddHandler(DragDrop.DropEvent, OnWindowDropTunnel, RoutingStrategies.Tunnel);
        AddHandler(DragDrop.DropEvent, OnWindowDrop, RoutingStrategies.Bubble);
        Deactivated += (_, _) => ClearExternalDragUi();

        Closed += (_, _) =>
        {
            _externalDragWatchdog.Stop();
            StudioDragDrop.DragStarted -= OnInAppDragStarted;
            StudioDragDrop.DragMoved -= OnInAppDragMoved;
            StudioDragDrop.DragEnded -= OnInAppDragEnded;
            _cleanFeed?.Close();
            (DataContext as IDisposable)?.Dispose();
        };
    }

    private void ClearExternalDragUi()
    {
        _externalDragWatchdog.Stop();
        if (DataContext is StudioViewModel vm && vm.IsExternalFileDragActive)
            vm.IsExternalFileDragActive = false;
        ClearAllInAppPreviews();
    }

    private void TouchExternalDragWatchdog()
    {
        _lastExternalDragUtc = DateTime.UtcNow;
        if (!_externalDragWatchdog.IsEnabled)
            _externalDragWatchdog.Start();
    }

    private void OnGlobalPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Any normal mouse click means no external OS drag is active — dismiss any stuck overlay immediately
        if (DataContext is StudioViewModel vm && vm.IsExternalFileDragActive)
            ClearExternalDragUi();
    }

    private void OnTitleBarDragPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        for (Visual? v = e.Source as Visual; v != null && v != this; v = v.GetVisualParent())
        {
            if (v is Button or TextBox or ComboBox or Slider or CheckBox)
                return;
        }
        if (e.ClickCount == 2)
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        else
            BeginMoveDrag(e);
    }

    private void OnMinimizeWindowClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestoreWindowClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseWindowClick(object? sender, RoutedEventArgs e) => Close();

    // --- 60fps In-App Floating Drag & Drop Handlers ---
    private void OnGlobalPointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is StudioViewModel vm && vm.IsExternalFileDragActive && (DateTime.UtcNow - _lastExternalDragUtc).TotalMilliseconds > 150)
            ClearExternalDragUi();

        if (StudioDragDrop.HandleWindowPointerMoved(this, e))
            e.Handled = true;
    }

    private void OnGlobalPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is StudioViewModel vm && vm.IsExternalFileDragActive)
            ClearExternalDragUi();

        if (StudioDragDrop.HandleWindowPointerReleased(this, e))
            e.Handled = true;
    }

    private void OnInAppDragStarted(object? sender, (StudioDragPayload Payload, Point WindowPos) ev)
    {
        DragGhostBadge.Text = StudioDragDrop.GetKindBadge(ev.Payload.Kind);
        DragGhostLabel.Text = ev.Payload.Label;
        if (ev.Payload.PreviewBitmap != null)
        {
            DragGhostImage.Source = ev.Payload.PreviewBitmap;
            DragGhostImgHost.IsVisible = true;
        }
        else
        {
            DragGhostImage.Source = null;
            DragGhostImgHost.IsVisible = false;
        }
        DragGhostCard.IsVisible = true;
        PositionDragGhost(ev.WindowPos);
    }

    private void OnInAppDragMoved(object? sender, (StudioDragPayload Payload, Point WindowPos) ev)
    {
        PositionDragGhost(ev.WindowPos);
        UpdateInAppDropTargets(ev.WindowPos, ev.Payload);
    }

    private void OnInAppDragEnded(object? sender, (StudioDragPayload Payload, Point WindowPos, bool Cancelled) ev)
    {
        DragGhostCard.IsVisible = false;
        ClearAllInAppPreviews();
        if (!ev.Cancelled)
            CommitInAppDrop(ev.WindowPos, ev.Payload);
    }

    private void PositionDragGhost(Point winPos)
    {
        double x = Math.Clamp(winPos.X + 14, 4, Math.Max(4, Bounds.Width - 220));
        double y = Math.Clamp(winPos.Y + 14, 4, Math.Max(4, Bounds.Height - 54));
        Canvas.SetLeft(DragGhostCard, x);
        Canvas.SetTop(DragGhostCard, y);
    }

    private bool TryGetLocalPointIfInside(Control target, Point winPos, out Point localPt)
    {
        localPt = default;
        if (!target.IsEffectivelyVisible || target.Bounds.Width <= 1 || target.Bounds.Height <= 1)
            return false;
        var pt = this.TranslatePoint(winPos, target);
        if (pt is not { } p) return false;
        if (p.X < 0 || p.Y < 0 || p.X > target.Bounds.Width || p.Y > target.Bounds.Height)
            return false;
        localPt = p;
        return true;
    }

    private void ClearAllInAppPreviews()
    {
        EditView.TimelineCanvas.ClearDragPreview();
        EditView.Viewport.ClearDragPreview();
        PhotoView.Viewport.ClearDragPreview();
        ColorView.Viewport.ClearDragPreview();
        EffectsView.Viewport.ClearDragPreview();
        PhotoView.ClearLayerDragHighlights();
    }

    private void UpdateInAppDropTargets(Point winPos, StudioDragPayload payload)
    {
        if (payload.Kind == StudioDragKind.PhotoLayer)
        {
            PhotoView.UpdateInAppLayerDrag(this, winPos, payload);
            return;
        }

        // 1. Timeline Canvas (Edit Workspace)
        if (TryGetLocalPointIfInside(EditView.TimelineCanvas, winPos, out var tlPt))
        {
            EditView.TimelineCanvas.UpdateInAppDrag(tlPt, payload);
            EditView.Viewport.ClearDragPreview();
            return;
        }
        EditView.TimelineCanvas.ClearDragPreview();

        // 2. Active Viewport Canvas (Edit / Photo / Color / Effects)
        SkiaViewportControl[] viewports = [EditView.Viewport, PhotoView.Viewport, ColorView.Viewport, EffectsView.Viewport];
        foreach (var vp in viewports)
        {
            if (TryGetLocalPointIfInside(vp, winPos, out _))
                vp.UpdateInAppDrag(payload);
            else
                vp.ClearDragPreview();
        }
    }

    private void CommitInAppDrop(Point winPos, StudioDragPayload payload)
    {
        if (payload.Kind == StudioDragKind.PhotoLayer)
        {
            PhotoView.CommitInAppLayerDrag(this, winPos, payload);
            return;
        }

        if (TryGetLocalPointIfInside(EditView.TimelineCanvas, winPos, out var tlPt))
        {
            EditView.TimelineCanvas.CommitInAppDrag(tlPt, payload);
            return;
        }

        SkiaViewportControl[] viewports = [EditView.Viewport, PhotoView.Viewport, ColorView.Viewport, EffectsView.Viewport];
        foreach (var vp in viewports)
        {
            if (TryGetLocalPointIfInside(vp, winPos, out _))
            {
                vp.CommitInAppDrag(payload);
                return;
            }
        }
    }

    // --- External OS Explorer / macOS Finder File & Folder Drop Handlers ---
    private bool IsOverAnyActiveViewport(Point winPos)
    {
        SkiaViewportControl[] viewports = [EditView.Viewport, PhotoView.Viewport, ColorView.Viewport, EffectsView.Viewport];
        foreach (var vp in viewports)
        {
            if (TryGetLocalPointIfInside(vp, winPos, out _))
                return true;
        }
        return false;
    }

    private void OnWindowDragOverTunnel(object? sender, DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        if (!StudioDragDrop.HasExternalFiles(e.DataTransfer)) return;

        TouchExternalDragWatchdog();

        // If cursor is directly over the Timeline canvas, route straight to Timeline ghost preview!
        var winPos = e.GetPosition(this);
        if (!vm.IsWelcomeHubOpen && vm.IsEditWorkspace && TryGetLocalPointIfInside(EditView.TimelineCanvas, winPos, out var tlPt))
        {
            vm.IsExternalFileDragActive = false;
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
            EditView.TimelineCanvas.HandleExternalDragOver(tlPt, StudioDragDrop.ExtractLocalPaths(e.DataTransfer));
            return;
        }
        EditView.TimelineCanvas.ClearDragPreview();

        if (!vm.IsWelcomeHubOpen && IsOverAnyActiveViewport(winPos))
            vm.IsExternalFileDragActive = false;
    }

    private async void OnWindowDropTunnel(object? sender, DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        ClearExternalDragUi();

        if (!StudioDragDrop.HasExternalFiles(e.DataTransfer)) return;
        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count == 0) return;

        var winPos = e.GetPosition(this);
        if (!vm.IsWelcomeHubOpen && vm.IsEditWorkspace && TryGetLocalPointIfInside(EditView.TimelineCanvas, winPos, out var tlPt))
        {
            e.Handled = true;
            EditView.TimelineCanvas.HandleExternalDrop(tlPt, paths);
            ClearExternalDragUi();
            return;
        }
        EditView.TimelineCanvas.ClearDragPreview();

        if (!vm.IsWelcomeHubOpen && IsOverAnyActiveViewport(winPos))
        {
            e.Handled = true;
            ClearExternalDragUi();
            await vm.HandleExternalDropAsync(paths);
            ClearExternalDragUi();
        }
    }

    private void OnWindowDragEnter(object? sender, DragEventArgs e) => UpdateWindowExternalDragOverlay(e);
    private void OnWindowDragOver(object? sender, DragEventArgs e) => UpdateWindowExternalDragOverlay(e);

    private void UpdateWindowExternalDragOverlay(DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        if (e.Handled) return;

        if (StudioDragDrop.HasExternalFiles(e.DataTransfer))
        {
            TouchExternalDragWatchdog();
            e.DragEffects = DragDropEffects.Copy;

            var winPos = e.GetPosition(this);
            // Don't pop the full-window overlay over the top header bar or when an inline Viewport/Timeline target owns the drag
            if (winPos.Y < 48 || (!vm.IsWelcomeHubOpen && (TryGetLocalPointIfInside(EditView.TimelineCanvas, winPos, out _) || IsOverAnyActiveViewport(winPos))))
            {
                vm.IsExternalFileDragActive = false;
                return;
            }

            var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
            vm.ExternalDragHint = paths.Count == 1
                ? $"Importer « {Path.GetFileName(paths[0])} » (vidéo, photo, audio, .ocproj, .cube, .srt)"
                : $"Importer {paths.Count} fichiers ou dossiers dans votre projet";
            vm.IsExternalFileDragActive = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
            ClearExternalDragUi();
        }
    }

    private void OnWindowDragLeave(object? sender, DragEventArgs e)
    {
        ClearExternalDragUi();
    }

    private async void OnWindowDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        ClearExternalDragUi();

        if (!StudioDragDrop.HasExternalFiles(e.DataTransfer)) return;
        var paths = StudioDragDrop.ExtractLocalPaths(e.DataTransfer);
        if (paths.Count == 0) return;

        e.Handled = true;
        await vm.HandleExternalDropAsync(paths);
        ClearExternalDragUi();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;

        vm.FrameRendered += (_, img) =>
        {
            // Zero-copy ownership handoff to the single currently visible viewport (0ms UI-thread copy!)
            bool hasCleanFeed = _cleanFeed != null && _cleanFeed.IsVisible;
            if (hasCleanFeed) _cleanFeed!.UpdateFrame(img);

            if (vm.IsEditWorkspace) EditView.Viewport.SetFrame(img, takeOwnership: true);
            else if (vm.IsPhotoWorkspace) PhotoView.Viewport.SetFrame(img, takeOwnership: true);
            else if (vm.IsColorWorkspace) ColorView.Viewport.SetFrame(img, takeOwnership: true);
            else if (vm.IsEffectsWorkspace) EffectsView.Viewport.SetFrame(img, takeOwnership: true);
            else img?.Dispose();
        };

        ColorView.Viewport.AssetDropped += (_, payload) => vm.HandleViewportAssetDrop(payload);
        ColorView.Viewport.ExternalFilesDropped += async (_, paths) => await vm.HandleExternalDropAsync(paths);
        EffectsView.Viewport.AssetDropped += (_, payload) => vm.HandleViewportAssetDrop(payload);
        EffectsView.Viewport.ExternalFilesDropped += async (_, paths) => await vm.HandleExternalDropAsync(paths);

        vm.CleanFeedRequested += (_, _) =>
        {
            if (_cleanFeed == null || !_cleanFeed.IsVisible)
            {
                _cleanFeed = new CleanFeedWindow();
                _cleanFeed.Closed += (_, _) => _cleanFeed = null;
                _cleanFeed.Show();
            }
            else
            {
                _cleanFeed.Activate();
            }
            vm.RenderCurrentFrame();
        };

        vm.WebcamFrameRendered += (_, img) => WebcamView.Viewport.SetFrame(img);
        vm.ScopesUpdated += (_, scopes) => ColorView.Scopes.UpdateScopes(scopes);
        vm.TimelineUpdated += (_, _) => EditView.TimelineCanvas.UpdateTimeline(vm.Session.Project.Timeline, vm.Session.Project.MediaBin);
        vm.PlayheadTicked += (_, sec) => EditView.TimelineCanvas.UpdatePlayheadOnly(sec);
        vm.ColorDeckSynced += (_, grade) => ColorView.SyncFromGrade(vm, grade);

        vm.RenderCurrentFrame();
        EditView.TimelineCanvas.UpdateTimeline(vm.Session.Project.Timeline, vm.Session.Project.MediaBin);
        ColorView.SyncFromGrade(vm, vm.Session.Project.Timeline.FindClip(vm.Session.Project.Timeline.SelectedClipId, out _)?.ColorGrade ?? vm.Session.Project.Timeline.MasterGrade);
    }

    private void OnStudioKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;

        if (e.Key == Key.Escape && StudioDragDrop.CancelIfDragging())
        {
            e.Handled = true;
            return;
        }

        bool ctrlOrCmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        bool shift = e.KeyModifiers.HasFlag(KeyModifiers.Shift);

        if (ctrlOrCmd && e.Key == Key.K) { vm.ToggleCommandPaletteCommand.Execute(null); e.Handled = true; return; }
        if (ctrlOrCmd && e.Key == Key.Z) { vm.UndoCommand.Execute(null); vm.ShowToast("Action annulée"); e.Handled = true; return; }
        if (ctrlOrCmd && e.Key == Key.Y) { vm.RedoCommand.Execute(null); vm.ShowToast("Action rétablie"); e.Handled = true; return; }
        if (ctrlOrCmd && e.Key == Key.S) { if (vm.TrySaveCurrentDraft()) vm.ShowToast("Projet sauvegardé"); e.Handled = true; return; }
        if (ctrlOrCmd && e.Key == Key.D) { vm.DuplicateSelectedClipCommand.Execute(null); e.Handled = true; return; }
        if (ctrlOrCmd && e.Key == Key.B) { vm.SplitSelectedClipAtPlayheadCommand.Execute(null); vm.ShowToast("Clip coupé à la tête de lecture"); e.Handled = true; return; }

        if (e.Key == Key.Escape)
        {
            if (vm.IsCommandPaletteOpen) { vm.IsCommandPaletteOpen = false; e.Handled = true; return; }
            if (vm.IsShortcutsOpen) { vm.IsShortcutsOpen = false; e.Handled = true; return; }
            if (vm.IsSettingsOpen) { vm.IsSettingsOpen = false; e.Handled = true; return; }
            if (vm.IsNewProjectModalOpen) { vm.IsNewProjectModalOpen = false; e.Handled = true; return; }
        }

        if (e.Source is TextBox) return;

        switch (e.Key)
        {
            case Key.Space:
            case Key.K:
                vm.TogglePlayPause(); e.Handled = true; break;
            case Key.L:
                if (!vm.IsPlaying) vm.TogglePlayPause(); e.Handled = true; break;
            case Key.J:
                vm.StepFrameBy(-5); e.Handled = true; break;
            case Key.M:
                vm.AddTimelineMarkerCommand.Execute(null); e.Handled = true; break;
            case Key.Up when shift:
                vm.JumpToPrevMarkerCommand.Execute(null); e.Handled = true; break;
            case Key.Down when shift:
                vm.JumpToNextMarkerCommand.Execute(null); e.Handled = true; break;
            case Key.Left:
                vm.StepFrameBy(-1); e.Handled = true; break;
            case Key.Right:
                vm.StepFrameBy(1); e.Handled = true; break;
            case Key.Home:
                vm.ScrubTimeline(0); e.Handled = true; break;
            case Key.B:
                vm.TimelineTool = TimelineToolMode.Razor; e.Handled = true; break;
            case Key.V:
                if (vm.ActiveWorkspace == WorkspaceTab.Photo) vm.PhotoTool = PhotoToolMode.Select;
                else vm.TimelineTool = TimelineToolMode.Select;
                e.Handled = true; break;
            case Key.Delete:
            case Key.Back:
                if (vm.ActiveWorkspace == WorkspaceTab.Edit && vm.HasSelectedClip)
                {
                    if (shift) vm.RippleDeleteSelectedClipCommand.Execute(null);
                    else vm.DeleteSelectedClipCommand.Execute(null);
                    e.Handled = true;
                }
                break;
            case Key.OemPlus:
            case Key.Add:
                vm.ZoomTimelineInCommand.Execute(null); e.Handled = true; break;
            case Key.OemMinus:
            case Key.Subtract:
                vm.ZoomTimelineOutCommand.Execute(null); e.Handled = true; break;
        }
    }

    private async void OnOpenProjectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Ouvrir un projet OpenCraft",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj", "*.json"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            vm.OpenProjectFile(path);
    }

    private async void OnSaveProjectClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        if (vm.TrySaveCurrentDraft()) { vm.ShowToast("Projet sauvegardé"); return; }

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Enregistrer le projet",
            DefaultExtension = "ocproj",
            SuggestedFileName = "mon_projet.ocproj",
            FileTypeChoices = [new FilePickerFileType("Projet OpenCraft") { Patterns = ["*.ocproj"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
        {
            vm.SaveProjectFile(path);
            vm.ShowToast("Projet enregistré");
        }
    }

    private async void OnPickSettingsDraftsFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choisir le dossier de base des projets (Drafts)",
            AllowMultiple = false
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
            vm.SetBaseDraftsFolderPath(path);
    }

    private async void OnImportMediaClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StudioViewModel vm) return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Importer vidéos, photos ou musiques",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Tous les médias (Vidéos, Photos, Audios)")
                {
                    Patterns = ["*.mp4", "*.mov", "*.mkv", "*.webm", "*.avi", "*.m4v", "*.wmv", "*.3gp", "*.qt", "*.gif", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.tiff", "*.heic", "*.heif", "*.wav", "*.mp3", "*.aac", "*.flac", "*.ogg", "*.m4a"],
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
}
