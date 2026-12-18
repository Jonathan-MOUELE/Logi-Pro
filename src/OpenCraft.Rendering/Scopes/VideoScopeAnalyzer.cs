using SkiaSharp;

namespace OpenCraft.Rendering.Scopes;

public enum VideoScopeMode
{
    Quad,
    Parade,
    Waveform,
    Vectorscope,
    Histogram
}

public sealed class VideoScopeData
{
    public int Width { get; init; }
    public int Height { get; init; }
    public int SampleColumns { get; init; }
    public int VerticalBins { get; init; }

    public int[] HistogramR { get; init; } = new int[256];
    public int[] HistogramG { get; init; } = new int[256];
    public int[] HistogramB { get; init; } = new int[256];
    public int[] HistogramLuma { get; init; } = new int[256];

    /// <summary>
    /// Parade density grids [channel 0=R,1=G,2=B][col * VerticalBins + bin].
    /// </summary>
    public int[] ParadeR { get; init; } = [];
    public int[] ParadeG { get; init; } = [];
    public int[] ParadeB { get; init; } = [];

    /// <summary>
    /// Luma waveform density grid [col * VerticalBins + bin].
    /// </summary>
    public int[] Waveform { get; init; } = [];

    /// <summary>
    /// 128x128 Rec.709 Cb/Cr vectorscope density grid.
    /// </summary>
    public int[] Vectorscope { get; init; } = new int[128 * 128];
}

/// <summary>
/// Real-time broadcast video scope analyzer (RGB Parade, Luma Waveform, Rec.709 Vectorscope, RGB Histogram).
/// </summary>
public static class VideoScopeAnalyzer
{
    public const int VectorSize = 128;

    public static VideoScopeData Analyze(SKImage image)
    {
        const int targetW = 192;
        const int targetH = 108;
        const int verticalBins = 64;

        var info = new SKImageInfo(targetW, targetH, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Black);
            canvas.DrawImage(image, new SKRect(0, 0, targetW, targetH), new SKSamplingOptions(SKFilterMode.Linear));
        }

        var span = bitmap.GetPixelSpan();
        var histR = new int[256];
        var histG = new int[256];
        var histB = new int[256];
        var histY = new int[256];

        var paradeR = new int[targetW * verticalBins];
        var paradeG = new int[targetW * verticalBins];
        var paradeB = new int[targetW * verticalBins];
        var waveform = new int[targetW * verticalBins];
        var vector = new int[VectorSize * VectorSize];

        for (int y = 0; y < targetH; y++)
        {
            int rowOff = y * targetW * 4;
            for (int x = 0; x < targetW; x++)
            {
                int o = rowOff + x * 4;
                byte r = span[o + 0];
                byte g = span[o + 1];
                byte b = span[o + 2];

                float fr = r / 255f;
                float fg = g / 255f;
                float fb = b / 255f;
                float luma = Math.Clamp(0.2126f * fr + 0.7152f * fg + 0.0722f * fb, 0f, 1f);
                byte yByte = (byte)Math.Clamp((int)MathF.Round(luma * 255f), 0, 255);

                histR[r]++;
                histG[g]++;
                histB[b]++;
                histY[yByte]++;

                int binR = Math.Clamp((r * (verticalBins - 1)) / 255, 0, verticalBins - 1);
                int binG = Math.Clamp((g * (verticalBins - 1)) / 255, 0, verticalBins - 1);
                int binB = Math.Clamp((b * (verticalBins - 1)) / 255, 0, verticalBins - 1);
                int binY = Math.Clamp((int)MathF.Round(luma * (verticalBins - 1)), 0, verticalBins - 1);

                int colOff = x * verticalBins;
                paradeR[colOff + binR]++;
                paradeG[colOff + binG]++;
                paradeB[colOff + binB]++;
                waveform[colOff + binY]++;

                // Rec.709 Cb / Cr [-0.5 .. +0.5]
                float cb = -0.1146f * fr - 0.3854f * fg + 0.5000f * fb;
                float cr = 0.5000f * fr - 0.4542f * fg - 0.0458f * fb;
                int vx = Math.Clamp((int)MathF.Round((cb + 0.5f) * (VectorSize - 1)), 0, VectorSize - 1);
                int vy = Math.Clamp((int)MathF.Round((0.5f - cr) * (VectorSize - 1)), 0, VectorSize - 1);
                vector[vy * VectorSize + vx]++;
            }
        }

        return new VideoScopeData
        {
            Width = image.Width,
            Height = image.Height,
            SampleColumns = targetW,
            VerticalBins = verticalBins,
            HistogramR = histR,
            HistogramG = histG,
            HistogramB = histB,
            HistogramLuma = histY,
            ParadeR = paradeR,
            ParadeG = paradeG,
            ParadeB = paradeB,
            Waveform = waveform,
            Vectorscope = vector
        };
    }
}
