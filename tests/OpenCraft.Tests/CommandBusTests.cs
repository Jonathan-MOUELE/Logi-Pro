using OpenCraft.Core.Color;
using OpenCraft.Core.Effects;
using OpenCraft.Core.Serialization;
using OpenCraft.Engine;
using OpenCraft.Rendering;
using Xunit;

namespace OpenCraft.Tests;

public class CommandBusTests
{
    [Fact]
    public void CommandRegistryExposesRichCatalog()
    {
        var session = new StudioSession(new RenderingExportService());
        var cmds = session.Registry.GetAllDescriptors();
        Assert.True(cmds.Count >= 35, $"Expected >=35 commands, got {cmds.Count}");
    }

    [Fact]
    public void UndoAndRedoRestoreExactProjectState()
    {
        var session = new StudioSession(new RenderingExportService());
        int initialClips = session.Project.Timeline.Tracks.Sum(t => t.Clips.Count);

        var splitRes = session.ExecuteJson("timeline.split_clip", """{"clipId":"clip_01","splitTimeSeconds":2.5}""");
        Assert.True(splitRes.Success, splitRes.Message);
        Assert.Equal(initialClips + 1, session.Project.Timeline.Tracks.Sum(t => t.Clips.Count));

        var gradeRes = session.ExecuteJson("color.set_lut", """{"lutId":"builtin:teal_orange","intensity":0.9}""");
        Assert.True(gradeRes.Success, gradeRes.Message);

        Assert.True(session.Undo().Success); // Undo LUT
        Assert.Null(session.Project.Timeline.FindClip("clip_01", out _)?.ColorGrade.LutId);

        Assert.True(session.Undo().Success); // Undo split
        Assert.Equal(initialClips, session.Project.Timeline.Tracks.Sum(t => t.Clips.Count));

        Assert.True(session.Redo().Success); // Redo split
        Assert.Equal(initialClips + 1, session.Project.Timeline.Tracks.Sum(t => t.Clips.Count));
    }

    [Fact]
    public void OcprojRoundTripPreservesGradeEffectsAndPhotoLayers()
    {
        var session = new StudioSession(new RenderingExportService());
        session.ExecuteJson("color.set_primary", """{"target":"master","exposure":0.42,"contrast":0.22}""");
        session.ExecuteJson("effect.add", """{"target":"clip","clipId":"clip_01","effectType":"HalationGlow"}""");
        session.ExecuteJson("photo.paint_stroke", """{"colorHex":"#E89B3C","size":18,"points":[{"x":100,"y":100},{"x":240,"y":180}]}""");

        string json = ProjectSerializer.Serialize(session.Project);
        var restored = ProjectSerializer.Deserialize(json);

        Assert.Equal(0.42f, restored.Timeline.MasterGrade.Exposure, 3);
        Assert.Equal(0.22f, restored.Timeline.MasterGrade.Contrast, 3);
        Assert.Single(restored.Timeline.FindClip("clip_01", out _)!.Effects);
        Assert.Equal(EffectType.HalationGlow, restored.Timeline.FindClip("clip_01", out _)!.Effects[0].Type);
        Assert.Single(restored.GetActivePhotoDocument()!.GetActiveLayer()!.Strokes);
    }

    [Fact]
    public void DuplicateAndCrossTrackMoveWorkWithUndo()
    {
        var session = new StudioSession(new RenderingExportService());
        int initialCount = session.Project.Timeline.Tracks.Sum(t => t.Clips.Count);

        var dupRes = session.ExecuteJson("timeline.duplicate_clip", """{"clipId":"clip_01"}""");
        Assert.True(dupRes.Success, dupRes.Message);
        Assert.Equal(initialCount + 1, session.Project.Timeline.Tracks.Sum(t => t.Clips.Count));

        string dupId = session.Project.Timeline.SelectedClipId!;
        var v2 = session.Project.Timeline.Tracks.First(t => t.Id != "track_v1" && t.Kind == OpenCraft.Core.Timeline.TrackKind.Video);

        var moveRes = session.ExecuteJson("timeline.move_clip", $$"""{"clipId":"{{dupId}}","startSeconds":2.5,"targetTrackId":"{{v2.Id}}"}""");
        Assert.True(moveRes.Success, moveRes.Message);
        var moved = session.Project.Timeline.FindClip(dupId, out var movedTrack);
        Assert.NotNull(moved);
        Assert.Equal(v2.Id, movedTrack!.Id);
        Assert.Equal(2.5, moved!.StartSeconds, 3);

        Assert.True(session.Undo().Success);
        session.Project.Timeline.FindClip(dupId, out var restoredTrack);
        Assert.NotEqual(v2.Id, restoredTrack!.Id);
    }

    [Fact]
    public void PhotoLayerReorderByTargetIndexWorks()
    {
        var session = new StudioSession(new RenderingExportService());
        session.ExecuteJson("photo.add_layer", """{"kind":"Raster","name":"LayerA"}""");
        session.ExecuteJson("photo.add_layer", """{"kind":"Raster","name":"LayerB"}""");
        var doc = session.Project.GetActivePhotoDocument()!;
        string topId = doc.Layers[^1].Id;

        var res = session.ExecuteJson("photo.reorder_layer", $$"""{"layerId":"{{topId}}","targetIndex":0}""");
        Assert.True(res.Success, res.Message);
        Assert.Equal(topId, doc.Layers[0].Id);
    }

    [Fact]
    public void DavinciTimelineCommandsMarkersRippleFreezeReverseSpeedRampWork()
    {
        var session = new StudioSession(new RenderingExportService());

        // Markers
        Assert.True(session.ExecuteJson("timeline.add_marker", """{"timeSeconds":2.0,"label":"Intro","colorHex":"#00D1E0"}""").Success);
        Assert.Single(session.Project.Timeline.Markers);
        Assert.Equal(2.0, session.Project.Timeline.Markers[0].TimeSeconds, 3);

        // Reverse + Speed Ramp
        Assert.True(session.ExecuteJson("timeline.toggle_reverse", """{"clipId":"clip_01","reversed":true}""").Success);
        Assert.True(session.ExecuteJson("timeline.set_speed_ramp", """{"clipId":"clip_01","preset":"HeroMoment"}""").Success);
        var c1 = session.Project.Timeline.FindClip("clip_01", out _)!;
        Assert.True(c1.Reversed);
        Assert.Equal(OpenCraft.Core.Timeline.SpeedRampPreset.HeroMoment, c1.SpeedRamp);
        Assert.True(c1.EvaluateSourceTime(0.0, 5.0) > c1.EvaluateSourceTime(4.9, 5.0));

        // Freeze Frame
        session.Project.Timeline.PlayheadSeconds = 1.5;
        Assert.True(session.ExecuteJson("timeline.freeze_frame", """{"clipId":"clip_01","freezeDurationSeconds":2.0}""").Success);
        var frozen = session.Project.Timeline.FindClip(session.Project.Timeline.SelectedClipId, out _)!;
        Assert.True(frozen.IsFrozen);
        Assert.Equal(frozen.EvaluateSourceTime(0.0, 5.0), frozen.EvaluateSourceTime(1.8, 5.0), 3);

        // Ripple Delete shifts downstream clips left
        double clip2StartBefore = session.Project.Timeline.FindClip("clip_02", out _)!.StartSeconds;
        Assert.True(session.ExecuteJson("timeline.ripple_delete_clip", $$"""{"clipId":"{{frozen.Id}}"}""").Success);
        double clip2StartAfter = session.Project.Timeline.FindClip("clip_02", out _)!.StartSeconds;
        Assert.True(clip2StartAfter < clip2StartBefore);

        // Mixer master volume
        Assert.True(session.ExecuteJson("timeline.set_track_mixer", """{"masterVolume":1.35}""").Success);
        Assert.Equal(1.35f, session.Project.Timeline.MasterVolume, 2);
    }
}
