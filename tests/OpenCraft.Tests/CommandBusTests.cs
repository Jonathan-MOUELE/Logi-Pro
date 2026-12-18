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
}
