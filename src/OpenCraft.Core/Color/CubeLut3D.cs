using System.Globalization;

namespace OpenCraft.Core.Color;

/// <summary>
/// Industry-standard Adobe / DaVinci Resolve .cube 3D LUT parser and trilinear sampler.
/// </summary>
public sealed class CubeLut3D
{
    public string Title { get; }
    public int Size { get; }
    public float[] DomainMin { get; }
    public float[] DomainMax { get; }
    /// <summary>
    /// Flat RGB float array of length Size * Size * Size * 3, indexed as ((b * Size + g) * Size + r) * 3.
    /// </summary>
    public float[] Data { get; }

    public CubeLut3D(string title, int size, float[] data, float[]? domainMin = null, float[]? domainMax = null)
    {
        if (size < 2 || size > 65)
            throw new ArgumentOutOfRangeException(nameof(size), "3D LUT size must be between 2 and 65.");
        if (data.Length != size * size * size * 3)
            throw new ArgumentException($"Expected {size * size * size * 3} floats, got {data.Length}.", nameof(data));

        Title = string.IsNullOrWhiteSpace(title) ? "Untitled LUT" : title;
        Size = size;
        Data = data;
        DomainMin = domainMin is { Length: 3 } ? domainMin : [0f, 0f, 0f];
        DomainMax = domainMax is { Length: 3 } ? domainMax : [1f, 1f, 1f];
    }

    public static CubeLut3D ParseFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("LUT .cube file not found.", filePath);
        string text = File.ReadAllText(filePath);
        return Parse(text, Path.GetFileNameWithoutExtension(filePath));
    }

    public static CubeLut3D Parse(string content, string fallbackTitle = "Custom LUT")
    {
        string title = fallbackTitle;
        int size = 0;
        float[] domainMin = [0f, 0f, 0f];
        float[] domainMax = [1f, 1f, 1f];
        var entries = new List<float>(17 * 17 * 17 * 3);

        using var reader = new StringReader(content);
        string? rawLine;
        int lineNo = 0;
        while ((rawLine = reader.ReadLine()) != null)
        {
            lineNo++;
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            int commentIdx = line.IndexOf('#');
            if (commentIdx >= 0)
                line = line[..commentIdx].Trim();
            if (line.Length == 0)
                continue;

            if (line.StartsWith("TITLE", StringComparison.OrdinalIgnoreCase))
            {
                int firstQuote = line.IndexOf('"');
                int lastQuote = line.LastIndexOf('"');
                if (firstQuote >= 0 && lastQuote > firstQuote)
                    title = line[(firstQuote + 1)..lastQuote];
                else if (line.Length > 5)
                    title = line[5..].Trim();
                continue;
            }

            if (line.StartsWith("LUT_1D_SIZE", StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException($"Line {lineNo}: 1D .cube LUTs are not supported as 3D LUTs (expected LUT_3D_SIZE).");
            }

            if (line.StartsWith("LUT_3D_SIZE", StringComparison.OrdinalIgnoreCase))
            {
                var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out size))
                    throw new FormatException($"Line {lineNo}: invalid LUT_3D_SIZE directive.");
                continue;
            }

            if (line.StartsWith("DOMAIN_MIN", StringComparison.OrdinalIgnoreCase))
            {
                domainMin = ParseTriplet(line[10..], lineNo);
                continue;
            }

            if (line.StartsWith("DOMAIN_MAX", StringComparison.OrdinalIgnoreCase))
            {
                domainMax = ParseTriplet(line[10..], lineNo);
                continue;
            }

            var rgb = ParseTriplet(line, lineNo);
            entries.Add(rgb[0]);
            entries.Add(rgb[1]);
            entries.Add(rgb[2]);
        }

        if (size <= 1)
            throw new FormatException("Missing or invalid LUT_3D_SIZE in .cube file.");

        int expectedFloats = size * size * size * 3;
        if (entries.Count != expectedFloats)
            throw new FormatException($"Expected {expectedFloats / 3} RGB rows for LUT_3D_SIZE {size}, but found {entries.Count / 3}.");

        return new CubeLut3D(title, size, entries.ToArray(), domainMin, domainMax);
    }

    private static float[] ParseTriplet(string text, int lineNo)
    {
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
            throw new FormatException($"Line {lineNo}: expected 3 float values, found '{text}'.");

        float r = float.Parse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture);
        float g = float.Parse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture);
        float b = float.Parse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture);
        return [r, g, b];
    }

    /// <summary>
    /// Deterministic CPU trilinear interpolation matching GPU LUT sampling.
    /// </summary>
    public (float R, float G, float B) SampleTrilinear(float r, float g, float b)
    {
        float nr = Math.Clamp((r - DomainMin[0]) / Math.Max(1e-5f, DomainMax[0] - DomainMin[0]), 0f, 1f);
        float ng = Math.Clamp((g - DomainMin[1]) / Math.Max(1e-5f, DomainMax[1] - DomainMin[1]), 0f, 1f);
        float nb = Math.Clamp((b - DomainMin[2]) / Math.Max(1e-5f, DomainMax[2] - DomainMin[2]), 0f, 1f);

        float maxIdx = Size - 1;
        float fr = nr * maxIdx;
        float fg = ng * maxIdx;
        float fb = nb * maxIdx;

        int r0 = (int)MathF.Floor(fr);
        int g0 = (int)MathF.Floor(fg);
        int b0 = (int)MathF.Floor(fb);
        int r1 = Math.Min(Size - 1, r0 + 1);
        int g1 = Math.Min(Size - 1, g0 + 1);
        int b1 = Math.Min(Size - 1, b0 + 1);

        float dr = fr - r0;
        float dg = fg - g0;
        float db = fb - b0;

        (float R, float G, float B) Get(int ri, int gi, int bi)
        {
            int idx = ((bi * Size + gi) * Size + ri) * 3;
            return (Data[idx], Data[idx + 1], Data[idx + 2]);
        }

        var c000 = Get(r0, g0, b0);
        var c100 = Get(r1, g0, b0);
        var c010 = Get(r0, g1, b0);
        var c110 = Get(r1, g1, b0);
        var c001 = Get(r0, g0, b1);
        var c101 = Get(r1, g0, b1);
        var c011 = Get(r0, g1, b1);
        var c111 = Get(r1, g1, b1);

        float Lerp(float a, float bVal, float t) => a + (bVal - a) * t;

        float r00 = Lerp(c000.R, c100.R, dr);
        float r10 = Lerp(c010.R, c110.R, dr);
        float r01 = Lerp(c001.R, c101.R, dr);
        float r11 = Lerp(c011.R, c111.R, dr);
        float outR = Lerp(Lerp(r00, r10, dg), Lerp(r01, r11, dg), db);

        float g00 = Lerp(c000.G, c100.G, dr);
        float g10 = Lerp(c010.G, c110.G, dr);
        float g01 = Lerp(c001.G, c101.G, dr);
        float g11 = Lerp(c011.G, c111.G, dr);
        float outG = Lerp(Lerp(g00, g10, dg), Lerp(g01, g11, dg), db);

        float b00 = Lerp(c000.B, c100.B, dr);
        float b10 = Lerp(c010.B, c110.B, dr);
        float b01 = Lerp(c001.B, c101.B, dr);
        float b11 = Lerp(c011.B, c111.B, dr);
        float outB = Lerp(Lerp(b00, b10, dg), Lerp(b01, b11, dg), db);

        return (Math.Clamp(outR, 0f, 1f), Math.Clamp(outG, 0f, 1f), Math.Clamp(outB, 0f, 1f));
    }

    /// <summary>
    /// Serializes this 3D LUT into standard Adobe / DaVinci Resolve .cube format.
    /// </summary>
    public string ToCubeString()
    {
        var sb = new System.Text.StringBuilder(Size * Size * Size * 24 + 128);
        sb.Append("TITLE \"").Append(Title.Replace('"', '\'')).Append("\"\n");
        sb.Append("LUT_3D_SIZE ").Append(Size).Append('\n');
        sb.Append(string.Create(CultureInfo.InvariantCulture, $"DOMAIN_MIN {DomainMin[0]:F6} {DomainMin[1]:F6} {DomainMin[2]:F6}\n"));
        sb.Append(string.Create(CultureInfo.InvariantCulture, $"DOMAIN_MAX {DomainMax[0]:F6} {DomainMax[1]:F6} {DomainMax[2]:F6}\n"));

        for (int b = 0; b < Size; b++)
        {
            for (int g = 0; g < Size; g++)
            {
                for (int r = 0; r < Size; r++)
                {
                    int idx = ((b * Size + g) * Size + r) * 3;
                    sb.Append(string.Create(CultureInfo.InvariantCulture, $"{Data[idx]:F6} {Data[idx + 1]:F6} {Data[idx + 2]:F6}\n"));
                }
            }
        }
        return sb.ToString();
    }
}
