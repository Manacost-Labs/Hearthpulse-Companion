using System.Buffers;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthpulse.App.Infrastructure;

/// <summary>Scales a part of a frozen bitmap by area averages, as WPF's high-quality filter does when it shrinks; any thread.</summary>
internal static class PixelScaler
{
    /// <summary>The part <paramref name="source"/> (pixels) of <paramref name="bitmap"/> as premultiplied BGRA of the size asked for.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static byte[] Scale(BitmapSource bitmap, Rect source, int width, int height)
    {
        if (bitmap.Format != PixelFormats.Pbgra32)
        {
            bitmap = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        }

        var columns = Spans(source.X, source.Width, width, bitmap.PixelWidth);
        var rows = Spans(source.Y, source.Height, height, bitmap.PixelHeight);
        var top = rows[0].First;
        var needed = rows[^1].First + rows[^1].Weights.Length - top;
        var stride = bitmap.PixelWidth * 4;
        var from = ArrayPool<byte>.Shared.Rent(stride * needed);
        var across = ArrayPool<float>.Shared.Rent(needed * width * 4);
        bitmap.CopyPixels(new Int32Rect(0, top, bitmap.PixelWidth, needed), from, stride, 0);

        // Across first, then down.
        for (var y = 0; y < needed; y++)
        {
            for (var x = 0; x < width; x++)
            {
                Sum(from, (y * stride) + (columns[x].First * 4), columns[x].Weights, across.AsSpan(((y * width) + x) * 4, 4));
            }
        }

        var scaled = new byte[width * height * 4];
        Span<float> pixel = stackalloc float[4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                pixel.Clear();
                var at = (((rows[y].First - top) * width) + x) * 4;
                foreach (var weight in rows[y].Weights)
                {
                    for (var c = 0; c < 4; c++)
                    {
                        pixel[c] += across[at + c] * weight;
                    }

                    at += width * 4;
                }

                for (var c = 0; c < 4; c++)
                {
                    scaled[(((y * width) + x) * 4) + c] = (byte)Math.Clamp(pixel[c] + 0.5f, 0, 255);
                }
            }
        }

        ArrayPool<byte>.Shared.Return(from);
        ArrayPool<float>.Shared.Return(across);
        return scaled;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Sum(byte[] from, int at, float[] weights, Span<float> to)
    {
        to.Clear();
        foreach (var weight in weights)
        {
            for (var c = 0; c < 4; c++)
            {
                to[c] += from[at + c] * weight;
            }

            at += 4;
        }
    }

    /// <summary>For each target pixel: the source pixels under it and the share of each.</summary>
    private static (int First, float[] Weights)[] Spans(double start, double length, int count, int limit)
    {
        var step = length / count;
        var spans = new (int, float[])[count];
        for (var i = 0; i < count; i++)
        {
            var from = Math.Clamp(start + (i * step), 0, limit - 1);
            var to = Math.Clamp(from + step, from, limit);
            var first = (int)from;
            var weights = new float[Math.Max(1, (int)Math.Ceiling(to) - first)];
            for (var k = 0; k < weights.Length; k++)
            {
                weights[k] = (float)((Math.Min(to, first + k + 1) - Math.Max(from, first + k)) / (to - from));
            }

            spans[i] = (first, weights);
        }

        return spans;
    }
}
