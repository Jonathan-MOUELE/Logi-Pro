using OpenCraft.Core.Color;
using SkiaSharp;

namespace OpenCraft.Rendering.Compositor;

/// <summary>
/// Deterministic CPU color reference oracle matching the GPU ColorGradeSksl shader pipeline,
/// plus LUT texture bakers for ToneCurves (256x1 RGBA) and 3D .cube LUT atlases ((N*N) x N).
/// </summary>
public static class CpuColorOracle
{
    public static SKImage BakeCurvesLutImage(ToneCurves curves)
    {
        float[] rLut = curves.Red.SampleLut256();
        float[] gLut = curves.Green.SampleLut256();
        float[] bLut = curves.Blue.SampleLut256();
        float[] aLut = curves.Luma.SampleLut256();

        // 256x2 opaque texture (A=255 everywhere so Skia never premultiplies RGB by Luma):
        // Row 0: R/G/B channel curves, Row 1: Master Luma curve.
        var pixels = new byte[256 * 2 * 4];
        for (int i = 0; i < 256; i++)
        {
            int row0 = i * 4;
            pixels[row0 + 0] = ToByte(rLut[i]);
            pixels[row0 + 1] = ToByte(gLut[i]);
            pixels[row0 + 2] = ToByte(bLut[i]);
            pixels[row0 + 3] = 255;

            int row1 = (256 + i) * 4;
            byte lByte = ToByte(aLut[i]);
            pixels[row1 + 0] = lByte;
            pixels[row1 + 1] = lByte;
            pixels[row1 + 2] = lByte;
            pixels[row1 + 3] = 255;
        }

        var info = new SKImageInfo(256, 2, SKColorType.Rgba8888, SKAlphaType.Premul);
        return SKImage.FromPixelCopy(info, pixels, 256 * 4);
    }

    public static SKImage BakeIdentityCurvesLutImage()
    {
        return BakeCurvesLutImage(new ToneCurves());
    }

    public static SKImage BakeLut3DAtlasImage(CubeLut3D lut)
    {
        int n = lut.Size;
        int width = n * n;
        int height = n;
        var pixels = new byte[width * height * 4];

        for (int g = 0; g < n; g++)
        {
            for (int b = 0; b < n; b++)
            {
                for (int r = 0; r < n; r++)
                {
                    int srcIdx = ((b * n + g) * n + r) * 3;
                    int x = b * n + r;
                    int y = g;
                    int dstIdx = (y * width + x) * 4;
                    pixels[dstIdx + 0] = ToByte(lut.Data[srcIdx + 0]);
                    pixels[dstIdx + 1] = ToByte(lut.Data[srcIdx + 1]);
                    pixels[dstIdx + 2] = ToByte(lut.Data[srcIdx + 2]);
                    pixels[dstIdx + 3] = 255;
                }
            }
        }

        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        return SKImage.FromPixelCopy(info, pixels, width * 4);
    }

    public static SKImage BakeDummy1x1Image()
    {
        var info = new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        return SKImage.FromPixelCopy(info, [0, 0, 0, 255], 4);
    }

    /// <summary>
    /// Evaluates a single linear/sRGB [0..1] RGB pixel through the exact same stages as ColorGradeSksl (without spatial vignette/grain).
    /// </summary>
    public static (float R, float G, float B) EvaluatePixel(float inR, float inG, float inB, ColorGradeSettings grade, CubeLut3D? lut3d = null)
    {
        if (!grade.Enabled)
            return (inR, inG, inB);

        float r = inR;
        float g = inG;
        float b = inB;

        // 1. White balance
        float temp = grade.Temperature * 0.0025f;
        float tint = grade.Tint * 0.0025f;
        r *= 1f + temp;
        g *= 1f - tint * 0.7f;
        b *= 1f - temp + tint * 0.3f;

        // 2. Exposure
        float expMul = MathF.Pow(2f, grade.Exposure);
        r *= expMul;
        g *= expMul;
        b *= expMul;

        // 3. Contrast
        float cScale = 1f + grade.Contrast;
        r = (r - grade.Pivot) * cScale + grade.Pivot;
        g = (g - grade.Pivot) * cScale + grade.Pivot;
        b = (b - grade.Pivot) * cScale + grade.Pivot;

        // 4. Highlights / Shadows / Whites / Blacks
        float luma = 0.2126f * r + 0.7152f * g + 0.0722f * b;
        float shadowMask = Math.Clamp(1f - luma * 2f, 0f, 1f);
        float highMask = Math.Clamp((luma - 0.45f) * 1.8f, 0f, 1f);
        float blackMask = MathF.Pow(Math.Clamp(1f - luma * 2.5f, 0f, 1f), 1.5f);
        float whiteMask = MathF.Pow(Math.Clamp((luma - 0.6f) * 2.5f, 0f, 1f), 1.5f);
        float toneDelta = grade.Shadows * 0.35f * shadowMask + grade.Highlights * 0.35f * highMask
                        + grade.Blacks * 0.25f * blackMask + grade.Whites * 0.25f * whiteMask;
        r += toneDelta;
        g += toneDelta;
        b += toneDelta;

        // 5. Lift / Gamma / Gain / Offset
        float liftR = grade.Lift.R + grade.Lift.Master;
        float liftG = grade.Lift.G + grade.Lift.Master;
        float liftB = grade.Lift.B + grade.Lift.Master;

        float gainMaster = Math.Max(0.01f, grade.Gain.Master);
        float gainR = grade.Gain.R * gainMaster;
        float gainG = grade.Gain.G * gainMaster;
        float gainB = grade.Gain.B * gainMaster;

        float gammaR = Math.Clamp(1f - (grade.Gamma.R + grade.Gamma.Master) * 0.5f, 0.2f, 3f);
        float gammaG = Math.Clamp(1f - (grade.Gamma.G + grade.Gamma.Master) * 0.5f, 0.2f, 3f);
        float gammaB = Math.Clamp(1f - (grade.Gamma.B + grade.Gamma.Master) * 0.5f, 0.2f, 3f);

        float offR = grade.Offset.R + grade.Offset.Master;
        float offG = grade.Offset.G + grade.Offset.Master;
        float offB = grade.Offset.B + grade.Offset.Master;

        r = Math.Clamp(r, 0f, 1f);
        g = Math.Clamp(g, 0f, 1f);
        b = Math.Clamp(b, 0f, 1f);

        r = Math.Clamp((r + liftR * (1f - r)) * gainR + offR, 0f, 1f);
        g = Math.Clamp((g + liftG * (1f - g)) * gainG + offG, 0f, 1f);
        b = Math.Clamp((b + liftB * (1f - b)) * gainB + offB, 0f, 1f);

        r = MathF.Pow(Math.Max(r, 0.0001f), gammaR);
        g = MathF.Pow(Math.Max(g, 0.0001f), gammaG);
        b = MathF.Pow(Math.Max(b, 0.0001f), gammaB);

        // 6. Saturation & Vibrance
        float l2 = 0.2126f * r + 0.7152f * g + 0.0722f * b;
        float curSat = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
        float vibFactor = 1f + grade.Vibrance * (1f - Math.Clamp(curSat * 1.5f, 0f, 1f));
        float sat = grade.Saturation * vibFactor;
        r = Math.Clamp(l2 + (r - l2) * sat, 0f, 1f);
        g = Math.Clamp(l2 + (g - l2) * sat, 0f, 1f);
        b = Math.Clamp(l2 + (b - l2) * sat, 0f, 1f);

        // 7. Tone Curves
        if (!grade.ToneCurves.IsIdentity)
        {
            float[] aLut = grade.ToneCurves.Luma.SampleLut256();
            float[] rLut = grade.ToneCurves.Red.SampleLut256();
            float[] gLut = grade.ToneCurves.Green.SampleLut256();
            float[] bLut = grade.ToneCurves.Blue.SampleLut256();

            float lPre = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            float lPost = Sample256(aLut, lPre);
            if (lPre <= 0.001f)
            {
                float d = lPost - lPre;
                r += d;
                g += d;
                b += d;
            }
            else
            {
                float ratio = lPost / lPre;
                r = Math.Clamp(r * ratio, 0f, 1f);
                g = Math.Clamp(g * ratio, 0f, 1f);
                b = Math.Clamp(b * ratio, 0f, 1f);
            }

            r = Sample256(rLut, r);
            g = Sample256(gLut, g);
            b = Sample256(bLut, b);
        }

        // 8. 3D LUT
        if (lut3d != null && grade.LutIntensity > 0.001f)
        {
            var (lr, lg, lb) = lut3d.SampleTrilinear(r, g, b);
            float t = Math.Clamp(grade.LutIntensity, 0f, 1f);
            r = r + (lr - r) * t;
            g = g + (lg - g) * t;
            b = b + (lb - b) * t;
        }

        return (Math.Clamp(r, 0f, 1f), Math.Clamp(g, 0f, 1f), Math.Clamp(b, 0f, 1f));
    }

    private static float Sample256(float[] lut, float x)
    {
        float idx = Math.Clamp(x, 0f, 1f) * 255f;
        int i0 = (int)MathF.Floor(idx);
        int i1 = Math.Min(255, i0 + 1);
        float t = idx - i0;
        return lut[i0] + (lut[i1] - lut[i0]) * t;
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}
