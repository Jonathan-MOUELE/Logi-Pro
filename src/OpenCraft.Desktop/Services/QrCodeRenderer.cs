using System.Text;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace OpenCraft.Desktop.Services;

/// <summary>
/// Pure C# QR Code Version 3-L / 4-L byte-mode encoder rendered cleanly via SkiaSharp for Android Companion LAN pairing.
/// Zero third-party NuGet dependencies; scannable by any Android/iOS camera app.
/// </summary>
public static class QrCodeRenderer
{
    public static Bitmap RenderUrlQrBitmap(string payload, int pixelSize = 180)
    {
        bool[,] modules = EncodeQrMatrix(payload);
        int count = modules.GetLength(0);
        int quiet = 3;
        int total = count + quiet * 2;
        float cell = (float)pixelSize / total;

        var info = new SKImageInfo(pixelSize, pixelSize, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);

        using var dark = new SKPaint { Color = new SKColor(12, 14, 22), IsAntialias = false };
        for (int y = 0; y < count; y++)
        {
            for (int x = 0; x < count; x++)
            {
                if (!modules[y, x]) continue;
                float px = (x + quiet) * cell;
                float py = (y + quiet) * cell;
                canvas.DrawRect(px, py, MathF.Ceiling(cell), MathF.Ceiling(cell), dark);
            }
        }

        using var snap = surface.Snapshot();
        using var data = snap.Encode(SKEncodedImageFormat.Png, 100);
        using var ms = new MemoryStream(data.ToArray());
        return new Bitmap(ms);
    }

    // Standard ISO/IEC 18004 QR Version 4-L (33x33, capacity 78 bytes, EC level L: 80 data + 20 EC codewords)
    private static bool[,] EncodeQrMatrix(string text)
    {
        const int size = 33;
        const int dataCodewords = 80;
        const int ecCodewords = 20;

        byte[] raw = Encoding.UTF8.GetBytes(text);
        if (raw.Length > 76) raw = raw[..76];

        // Build bitstream: mode 0100 (byte), 8-bit length, payload, terminator, pad bytes
        var bits = new List<bool>(dataCodewords * 8);
        AppendBits(bits, 0b0100, 4);
        AppendBits(bits, raw.Length, 8);
        foreach (byte b in raw) AppendBits(bits, b, 8);
        int term = Math.Min(4, dataCodewords * 8 - bits.Count);
        AppendBits(bits, 0, term);
        while (bits.Count % 8 != 0) bits.Add(false);

        var codewords = new List<byte>(dataCodewords + ecCodewords);
        for (int i = 0; i < bits.Count; i += 8)
        {
            byte v = 0;
            for (int j = 0; j < 8; j++) v = (byte)((v << 1) | (bits[i + j] ? 1 : 0));
            codewords.Add(v);
        }
        bool toggle = true;
        while (codewords.Count < dataCodewords)
        {
            codewords.Add(toggle ? (byte)0xEC : (byte)0x11);
            toggle = !toggle;
        }

        byte[] ec = ComputeReedSolomon(codewords.ToArray(), ecCodewords);
        codewords.AddRange(ec);

        var grid = new bool[size, size];
        var reserved = new bool[size, size];

        DrawFinder(grid, reserved, 0, 0);
        DrawFinder(grid, reserved, size - 7, 0);
        DrawFinder(grid, reserved, 0, size - 7);
        DrawAlignment(grid, reserved, 26, 26);

        // Timing patterns
        for (int i = 8; i < size - 8; i++)
        {
            grid[6, i] = (i % 2 == 0); reserved[6, i] = true;
            grid[i, 6] = (i % 2 == 0); reserved[i, 6] = true;
        }
        // Dark module
        grid[4 * 4 + 9, 8] = true; reserved[4 * 4 + 9, 8] = true;

        // Reserve format info areas
        for (int i = 0; i < 9; i++) { reserved[8, i] = true; reserved[i, 8] = true; }
        for (int i = size - 8; i < size; i++) { reserved[8, i] = true; reserved[i, 8] = true; }

        // Place data bits in upward/downward zigzag columns
        var allBits = new List<bool>(codewords.Count * 8);
        foreach (byte cw in codewords) AppendBits(allBits, cw, 8);

        int bitIdx = 0;
        bool upward = true;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int step = 0; step < size; step++)
            {
                int y = upward ? (size - 1 - step) : step;
                for (int dx = 0; dx < 2; dx++)
                {
                    int x = right - dx;
                    if (reserved[y, x]) continue;
                    bool bit = bitIdx < allBits.Count && allBits[bitIdx++];
                    // Mask pattern 0: (y + x) % 2 == 0
                    grid[y, x] = ((y + x) % 2 == 0) ? !bit : bit;
                }
            }
            upward = !upward;
        }

        // Write Format Info for EC Level L (01) + Mask 0 (000) -> 01000 -> BCH+XOR = 0x77C4 (111011111000100)
        const int formatBits = 0b111011111000100;
        int[] fCoords1X = [0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8];
        int[] fCoords1Y = [8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0];
        for (int i = 0; i < 15; i++)
        {
            bool b = ((formatBits >> (14 - i)) & 1) == 1;
            grid[fCoords1Y[i], fCoords1X[i]] = b;
            if (i < 7) grid[size - 1 - i, 8] = b;
            else grid[8, size - 15 + i] = b;
        }

        return grid;
    }

    private static void DrawFinder(bool[,] grid, bool[,] res, int x0, int y0)
    {
        int size = grid.GetLength(0);
        for (int dy = -1; dy <= 7; dy++)
        {
            for (int dx = -1; dx <= 7; dx++)
            {
                int x = x0 + dx, y = y0 + dy;
                if (x < 0 || y < 0 || x >= size || y >= size) continue;
                res[y, x] = true;
                bool border = dx is 0 or 6 || dy is 0 or 6;
                bool inside = dx >= 0 && dx <= 6 && dy >= 0 && dy <= 6;
                bool center = dx >= 2 && dx <= 4 && dy >= 2 && dy <= 4;
                grid[y, x] = inside && (border || center);
            }
        }
    }

    private static void DrawAlignment(bool[,] grid, bool[,] res, int cx, int cy)
    {
        for (int dy = -2; dy <= 2; dy++)
        {
            for (int dx = -2; dx <= 2; dx++)
            {
                int x = cx + dx, y = cy + dy;
                res[y, x] = true;
                int m = Math.Max(Math.Abs(dx), Math.Abs(dy));
                grid[y, x] = m != 1;
            }
        }
    }

    private static void AppendBits(List<bool> sink, int val, int count)
    {
        for (int i = count - 1; i >= 0; i--)
            sink.Add(((val >> i) & 1) == 1);
    }

    private static byte[] ComputeReedSolomon(byte[] data, int ecCount)
    {
        byte[] gen = [1];
        byte root = 1;
        for (int i = 0; i < ecCount; i++)
        {
            gen = PolyMul(gen, [1, root]);
            root = GfMul(root, 2);
        }

        var rem = new byte[ecCount];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, ecCount - 1);
            rem[ecCount - 1] = 0;
            for (int j = 0; j < ecCount; j++)
                rem[j] ^= GfMul(gen[j + 1], factor);
        }
        return rem;
    }

    private static byte[] PolyMul(byte[] a, byte[] b)
    {
        var r = new byte[a.Length + b.Length - 1];
        for (int i = 0; i < a.Length; i++)
            for (int j = 0; j < b.Length; j++)
                r[i + j] ^= GfMul(a[i], b[j]);
        return r;
    }

    private static byte GfMul(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            if (((y >> i) & 1) != 0) z ^= x;
        }
        return (byte)z;
    }
}
