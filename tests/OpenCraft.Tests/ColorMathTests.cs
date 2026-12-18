using OpenCraft.Core.Color;
using OpenCraft.Rendering.Compositor;
using OpenCraft.Rendering.Shaders;
using SkiaSharp;
using Xunit;

namespace OpenCraft.Tests;

public class ColorMathTests
{
    [Fact]
    public void AllSkslShadersCompileWithoutError()
    {
        foreach (string key in SkslShaders.AllKeys)
        {
            var effect = SkslShaders.GetEffect(key);
            Assert.NotNull(effect);
        }
    }

    [Fact]
    public void ParsesSyntheticCubeLutAndInterpolatesTrilinearly()
    {
        const string cubeText = """
            TITLE "Synthetic Test 2x2x2"
            LUT_3D_SIZE 2
            DOMAIN_MIN 0.0 0.0 0.0
            DOMAIN_MAX 1.0 1.0 1.0
            0.0 0.0 0.0
            1.0 0.0 0.0
            0.0 1.0 0.0
            1.0 1.0 0.0
            0.0 0.0 1.0
            1.0 0.0 1.0
            0.0 1.0 1.0
            1.0 1.0 1.0
            """;

        var lut = CubeLut3D.Parse(cubeText);
        Assert.Equal("Synthetic Test 2x2x2", lut.Title);
        Assert.Equal(2, lut.Size);

        var (r, g, b) = lut.SampleTrilinear(0.25f, 0.5f, 0.75f);
        Assert.InRange(r, 0.24f, 0.26f);
        Assert.InRange(g, 0.49f, 0.51f);
        Assert.InRange(b, 0.74f, 0.76f);
    }

    [Fact]
    public void AllBuiltInLutsResolveValid3DTables()
    {
        Assert.Equal(12, BuiltInLuts.Catalog.Count);
        foreach (var info in BuiltInLuts.Catalog)
        {
            var lut = BuiltInLuts.Resolve(info.Id);
            Assert.NotNull(lut);
            Assert.Equal(17, lut!.Size);
            var (r, g, b) = lut.SampleTrilinear(0.5f, 0.5f, 0.5f);
            Assert.InRange(r, 0f, 1f);
            Assert.InRange(g, 0f, 1f);
            Assert.InRange(b, 0f, 1f);
        }
    }

    [Fact]
    public void ToneCurveChannelProducesMonotonic256SampleLut()
    {
        var ch = new ToneCurveChannel
        {
            Points = [new(0f, 0f), new(0.25f, 0.18f), new(0.75f, 0.85f), new(1f, 1f)]
        };

        float[] lut = ch.SampleLut256();
        Assert.Equal(256, lut.Length);
        Assert.Equal(0f, lut[0], 3);
        Assert.Equal(1f, lut[255], 3);
        for (int i = 1; i < lut.Length; i++)
            Assert.True(lut[i] >= lut[i - 1] - 1e-4f);
    }

    [Fact]
    public void GpuSkslColorGradeMatchesCpuColorOracle()
    {
        var grade = new ColorGradeSettings
        {
            Exposure = 0.35f,
            Contrast = 0.18f,
            Temperature = 16f,
            Saturation = 1.15f,
            Lift = new ColorWheelValue(0.02f, 0f, -0.02f, 0f),
            Gain = new ColorWheelValue(1.05f, 1f, 0.96f, 1.02f),
            LutId = BuiltInLuts.Kodak2383Id,
            LutIntensity = 0.8f
        };

        const int w = 16, h = 16;
        var srcInfo = new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul);
        var px = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            px[i * 4 + 0] = 168;
            px[i * 4 + 1] = 112;
            px[i * 4 + 2] = 74;
            px[i * 4 + 3] = 255;
        }
        using var inputImg = SKImage.FromPixelCopy(srcInfo, px, w * 4);
        var compositor = new SkiaFrameCompositor();
        using var gpuOut = compositor.ApplyColorGrade(inputImg, grade, 0);

        using var outBmp = SKBitmap.FromImage(gpuOut);
        var c = outBmp.GetPixel(8, 8);

        var lut = BuiltInLuts.Resolve(BuiltInLuts.Kodak2383Id);
        var (expR, expG, expB) = CpuColorOracle.EvaluatePixel(168 / 255f, 112 / 255f, 74 / 255f, grade, lut);

        Assert.InRange(c.Red / 255f, expR - 0.04f, expR + 0.04f);
        Assert.InRange(c.Green / 255f, expG - 0.04f, expG + 0.04f);
        Assert.InRange(c.Blue / 255f, expB - 0.04f, expB + 0.04f);
    }
}
