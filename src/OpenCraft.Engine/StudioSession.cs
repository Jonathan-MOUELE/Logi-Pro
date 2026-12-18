using System.Text.Json;
using OpenCraft.Core;
using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Photo;
using OpenCraft.Core.Serialization;
using OpenCraft.Core.Text;
using OpenCraft.Core.Timeline;
using OpenCraft.Core.Workspace;
using OpenCraft.Engine.Commands;
using OpenCraft.Engine.Handlers;

namespace OpenCraft.Engine;

/// <summary>
/// Headless ArtCraft-style command-first studio session managing ProjectDocument, deterministic Undo/Redo, and MCP/CLI/UI dispatch.
/// </summary>
public sealed class StudioSession
{
    private const int MaxUndoSnapshots = 100;
    private readonly Stack<string> _undoStack = new();
    private readonly Stack<string> _redoStack = new();
    private readonly List<CommandLogEntry> _history = [];
    private readonly object _execLock = new();
    private string? _lastCoalescedCommand;
    private long _lastCoalescedTicks;

    private static readonly HashSet<string> CoalescableCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "color.set_primary",
        "color.set_wheel",
        "color.set_hsl",
        "color.set_lut",
        "timeline.set_clip_transform",
        "timeline.set_audio_props",
        "effect.set_param",
        "photo.set_layer_props"
    };

    public ProjectDocument Project { get; private set; }
    public CommandRegistry Registry { get; } = new();
    public IRenderExportService? RenderExportService { get; set; }
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public IReadOnlyList<CommandLogEntry> History => _history;

    public event EventHandler<SessionChangedEventArgs>? ProjectChanged;

    public StudioSession(IRenderExportService? renderExportService = null, ProjectDocument? initialProject = null)
    {
        RenderExportService = renderExportService;
        Project = initialProject ?? CreateDefaultStarterProject();
        RegisterBuiltInCommands();
    }

    public CommandResult Execute(string commandId, JsonElement? args = null)
    {
        lock (_execLock)
        {
            var handler = Registry.Resolve(commandId);
            if (handler == null)
                return CommandResult.Fail($"Commande inconnue : '{commandId}'.");

            long nowTicks = Environment.TickCount64;
            bool shouldCoalesce = handler.Descriptor.MutatesState
                && CoalescableCommands.Contains(handler.Descriptor.Id)
                && string.Equals(_lastCoalescedCommand, handler.Descriptor.Id, StringComparison.OrdinalIgnoreCase)
                && (nowTicks - _lastCoalescedTicks) < 450
                && _undoStack.Count > 0;

            string? beforeSnapshot = handler.Descriptor.MutatesState && !shouldCoalesce
                ? ProjectSerializer.Serialize(Project)
                : null;

            CommandResult result;
            try
            {
                result = handler.Execute(this, args);
            }
            catch (Exception ex)
            {
                result = CommandResult.Fail($"Erreur lors de '{handler.Descriptor.Id}': {ex.Message}");
            }

            if (result.Success && handler.Descriptor.MutatesState)
            {
                if (beforeSnapshot != null)
                {
                    _undoStack.Push(beforeSnapshot);
                    TrimStack(_undoStack);
                    _redoStack.Clear();
                }
                _lastCoalescedCommand = CoalescableCommands.Contains(handler.Descriptor.Id) ? handler.Descriptor.Id : null;
                _lastCoalescedTicks = nowTicks;
            }

            _history.Add(new CommandLogEntry(
                DateTimeOffset.UtcNow,
                handler.Descriptor.Id,
                result.Success,
                result.Message,
                args?.GetRawText()));
            if (_history.Count > 250)
                _history.RemoveAt(0);

            if (result.Success)
                ProjectChanged?.Invoke(this, new SessionChangedEventArgs(handler.Descriptor.Id, handler.Descriptor.MutatesState));

            return result;
        }
    }

    public CommandResult ExecuteJson(string commandId, string? jsonArgs)
    {
        if (string.IsNullOrWhiteSpace(jsonArgs))
            return Execute(commandId, null);

        using var doc = JsonDocument.Parse(jsonArgs);
        return Execute(commandId, doc.RootElement.Clone());
    }

    public CommandResult Undo()
    {
        lock (_execLock)
        {
            if (_undoStack.Count == 0)
                return CommandResult.Fail("Rien à annuler.");

            string current = ProjectSerializer.Serialize(Project);
            string prev = _undoStack.Pop();
            _redoStack.Push(current);
            Project = ProjectSerializer.Deserialize(prev);
            ProjectChanged?.Invoke(this, new SessionChangedEventArgs("project.undo", true));
            return CommandResult.Ok("Action annulée.");
        }
    }

    public CommandResult Redo()
    {
        lock (_execLock)
        {
            if (_redoStack.Count == 0)
                return CommandResult.Fail("Rien à rétablir.");

            string current = ProjectSerializer.Serialize(Project);
            string next = _redoStack.Pop();
            _undoStack.Push(current);
            Project = ProjectSerializer.Deserialize(next);
            ProjectChanged?.Invoke(this, new SessionChangedEventArgs("project.redo", true));
            return CommandResult.Ok("Action rétablie.");
        }
    }

    public void ReplaceProject(ProjectDocument document, bool clearHistory = true)
    {
        lock (_execLock)
        {
            Project = document;
            if (clearHistory)
            {
                _undoStack.Clear();
                _redoStack.Clear();
            }
            ProjectChanged?.Invoke(this, new SessionChangedEventArgs("project.replace", true));
        }
    }

    private static void TrimStack(Stack<string> stack)
    {
        if (stack.Count <= MaxUndoSnapshots) return;
        var items = stack.ToArray();
        stack.Clear();
        for (int i = MaxUndoSnapshots - 1; i >= 0; i--)
            stack.Push(items[i]);
    }

    private void RegisterBuiltInCommands()
    {
        ProjectAndMediaHandlers.Register(Registry);
        TimelineHandlers.Register(Registry);
        ColorAndEffectHandlers.Register(Registry);
        PhotoHandlers.Register(Registry);
        ExportHandlers.Register(Registry);
        InterchangeHandlers.Register(Registry);
    }

    public static ProjectDocument CreateEmptyProject(
        string name = "Sans titre",
        AspectRatioPreset aspect = AspectRatioPreset.Landscape16x9,
        double fps = 30.0)
        => ProjectLibraryService.CreateEmptyProjectDocument(name, aspect, fps);

    public static ProjectDocument CreateDefaultStarterProject()
    {
        var asset1 = new MediaAsset
        {
            Id = "asset_portrait",
            Name = "Portrait Cinéma (Studio)",
            Kind = MediaKind.ProceduralVideo,
            ProceduralPreset = "real_portrait.jpg",
            Width = 1920,
            Height = 1080,
            Fps = 30.0,
            DurationSeconds = 5.0,
            HasAudio = true,
            AudioPeaks = GenerateDemoPeaks(48, 0.7f)
        };
        var asset2 = new MediaAsset
        {
            Id = "asset_urban",
            Name = "Nuit Urbaine Néon",
            Kind = MediaKind.ProceduralVideo,
            ProceduralPreset = "real_city_night.jpg",
            Width = 1920,
            Height = 1080,
            Fps = 30.0,
            DurationSeconds = 4.5,
            HasAudio = true,
            AudioPeaks = GenerateDemoPeaks(40, 0.85f)
        };
        var asset3 = new MediaAsset
        {
            Id = "asset_alpine",
            Name = "Sommet Alpin 4K",
            Kind = MediaKind.ProceduralVideo,
            ProceduralPreset = "real_landscape.jpg",
            Width = 1920,
            Height = 1080,
            Fps = 30.0,
            DurationSeconds = 5.0,
            HasAudio = false
        };
        var asset4 = new MediaAsset
        {
            Id = "asset_greenscreen",
            Name = "Créateur Fond Vert",
            Kind = MediaKind.ProceduralVideo,
            ProceduralPreset = "real_man.jpg",
            Width = 1920,
            Height = 1080,
            Fps = 30.0,
            DurationSeconds = 5.0,
            HasAudio = true,
            AudioPeaks = GenerateDemoPeaks(40, 0.65f)
        };

        var t1 = new TimelineTrack { Id = "track_t1", Name = "T1 Titres", Kind = TrackKind.Text };
        var v1 = new TimelineTrack { Id = "track_v1", Name = "V1 Principal", Kind = TrackKind.Video };
        var v2 = new TimelineTrack { Id = "track_v2", Name = "V2 Incrustation", Kind = TrackKind.Video };
        var adj = new TimelineTrack { Id = "track_adj", Name = "ADJ Étalonnage", Kind = TrackKind.Adjustment };
        var a1 = new TimelineTrack { Id = "track_a1", Name = "A1 Audio", Kind = TrackKind.Audio };

        var clip1 = new TimelineClip
        {
            Id = "clip_01",
            AssetId = asset1.Id,
            Name = "Portrait Cinéma",
            TrackId = v1.Id,
            StartSeconds = 0.0,
            DurationSeconds = 5.0,
            ColorHex = "#2F6FED",
            MotionPreset = MotionPreset.KenBurnsZoomIn,
            MotionIntensity = 0.6f,
            TransitionOut = new ClipTransition(TransitionType.CrossDissolve, 0.7)
        };
        var clip2 = new TimelineClip
        {
            Id = "clip_02",
            AssetId = asset2.Id,
            Name = "Nuit Urbaine",
            TrackId = v1.Id,
            StartSeconds = 5.0,
            DurationSeconds = 4.5,
            ColorHex = "#7C3AED",
            MotionPreset = MotionPreset.PanRight,
            MotionIntensity = 0.5f,
            TransitionIn = new ClipTransition(TransitionType.CrossDissolve, 0.7),
            TransitionOut = new ClipTransition(TransitionType.LightLeakFlash, 0.6)
        };
        var clip3 = new TimelineClip
        {
            Id = "clip_03",
            AssetId = asset3.Id,
            Name = "Sommet Alpin",
            TrackId = v1.Id,
            StartSeconds = 9.5,
            DurationSeconds = 4.5,
            ColorHex = "#0EA5E9",
            MotionPreset = MotionPreset.KenBurnsZoomOut,
            MotionIntensity = 0.6f,
            TransitionIn = new ClipTransition(TransitionType.LightLeakFlash, 0.6)
        };
        v1.Clips.Add(clip1);
        v1.Clips.Add(clip2);
        v1.Clips.Add(clip3);

        var titleClip = new TimelineClip
        {
            Id = "title_01",
            Name = "Titre d'ouverture",
            TrackId = t1.Id,
            StartSeconds = 0.3,
            DurationSeconds = 4.2,
            ColorHex = "#E89B3C",
            TextStyle = new TextStyleSettings
            {
                Text = "OPENCRAFT STUDIO",
                FontSize = 68f,
                Bold = true,
                FillColorHex = "#FFFFFF",
                GradientEndHex = "#FBBF24",
                StrokeColorHex = "#111318",
                StrokeWidth = 4f,
                BoxEnabled = true,
                BoxColorHex = "#8810141C",
                Animation = TextAnimationKind.PopBounce
            }
        };
        titleClip.Transform.PositionY = 290f;
        t1.Clips.Add(titleClip);

        var photoBg = new PhotoLayer
        {
            Id = "layer_bg",
            Name = "Portrait Cinéma",
            Kind = PhotoLayerKind.Image,
            ProceduralPreset = "portrait_cinema.png"
        };
        var photoPaint = new PhotoLayer
        {
            Id = "layer_paint",
            Name = "Retouche Pinceau",
            Kind = PhotoLayerKind.Raster
        };
        var photoText = new PhotoLayer
        {
            Id = "layer_title",
            Name = "Titre Magazine",
            Kind = PhotoLayerKind.Text,
            OffsetY = 340f,
            TextContent = "ÉDITION STUDIO",
            FontSize = 72f,
            TextColorHex = "#FFFFFF",
            TextStyle = new TextStyleSettings
            {
                Text = "ÉDITION STUDIO",
                FontSize = 70f,
                Bold = true,
                FillColorHex = "#FFFFFF",
                StrokeColorHex = "#12141A",
                StrokeWidth = 3f,
                ShadowEnabled = true,
                Animation = TextAnimationKind.None
            }
        };

        var photoDoc = new PhotoDocument
        {
            Id = "photo_01",
            Name = "Portrait Studio",
            Width = 1920,
            Height = 1080,
            Layers = [photoBg, photoPaint, photoText],
            ActiveLayerId = photoPaint.Id
        };

        return new ProjectDocument
        {
            Name = "Projet Studio",
            MediaBin = [asset1, asset2, asset3, asset4],
            Timeline = new TimelineModel
            {
                Width = 1920,
                Height = 1080,
                Fps = 30.0,
                PlayheadSeconds = 1.5,
                SelectedClipId = clip1.Id,
                Tracks = [v1, v2, t1, adj, a1]
            },
            PhotoDocuments = [photoDoc],
            ActivePhotoDocumentId = photoDoc.Id,
            ExportSettings = new ExportSettings
            {
                OutputPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "OpenCraft_Render.mp4"),
                Format = ExportFormat.Mp4,
                Width = 1920,
                Height = 1080,
                Fps = 30.0,
                VideoCodec = "libx264",
                BitrateKbps = 18000
            }
        };
    }

    private static float[] GenerateDemoPeaks(int count, float amp)
    {
        var peaks = new float[count];
        for (int i = 0; i < count; i++)
            peaks[i] = Math.Clamp(0.25f + amp * MathF.Abs(MathF.Sin(i * 0.57f) * MathF.Cos(i * 0.23f)), 0.08f, 1f);
        return peaks;
    }
}
