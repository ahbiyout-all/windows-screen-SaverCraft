using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ScreenSaverCraft.App.MediaAi;

/// <summary>
/// 외부 라이브러리 없이 RGBA 프레임을 애니메이션 GIF로 인코딩한다.
/// 전역 팔레트를 한 번만 만들고 프레임마다 LZW로 압축한다.
/// </summary>
internal static class GifEncoder
{
    private sealed record Color(byte R, byte G, byte B);

    private sealed class Box
    {
        public required List<Color> Colors { get; init; }
    }

    /// <summary>프레임을 무한 반복 GIF 바이트로 만든다.</summary>
    public static byte[] Encode(IReadOnlyList<GifFrame> frames)
    {
        if (frames is null || frames.Count == 0)
            throw new MediaServiceException("GIF로 만들 프레임이 없습니다.");
        if (frames.Count > GifLimits.MaxFrames)
            throw new MediaServiceException($"GIF 프레임은 {GifLimits.MaxFrames}개 이하여야 합니다.");

        var width = frames[0].Width;
        var height = frames[0].Height;
        if (width < 1 || height < 1 || width > GifLimits.MaxDimension || height > GifLimits.MaxDimension)
            throw new MediaServiceException("GIF 프레임 크기가 허용 범위를 벗어났습니다.");
        if (frames.Any(f => f.Width != width || f.Height != height || f.Rgba.Length != width * height * 4))
            throw new MediaServiceException("GIF 프레임의 크기가 서로 달라 합칠 수 없습니다.");

        var samples = CollectSamples(frames);
        var palette = BuildPalette(samples);
        using var stream = new MemoryStream();
        WriteHeader(stream, width, height, palette);

        var lookup = new Dictionary<int, byte>();
        foreach (var frame in frames)
        {
            var indices = Quantize(frame.Rgba, palette, lookup);
            WriteGraphicControl(stream, frame.DelaySeconds);
            WriteImageDescriptor(stream, width, height);
            WriteLzw(stream, indices);
        }
        stream.WriteByte(0x3B);
        return stream.ToArray();
    }

    private static List<Color> CollectSamples(IReadOnlyList<GifFrame> frames)
    {
        var samples = new List<Color>();
        // 프레임마다 균일하게 샘플링해 전체 톤이 팔레트에 반영되게 한다.
        var maxPerFrame = 4000;
        foreach (var frame in frames)
        {
            var step = Math.Max(1, frame.PixelCount / maxPerFrame);
            for (var pixel = 0; pixel < frame.PixelCount; pixel += step)
            {
                var offset = pixel * 4;
                var (r, g, b) = Composite(frame.Rgba, offset);
                samples.Add(new Color(r, g, b));
            }
        }
        if (samples.Count == 0) samples.Add(new Color(0, 0, 0));
        return samples;
    }

    private static (byte R, byte G, byte B) Composite(byte[] rgba, int offset)
    {
        // GIF는 알파를 저장하지 않으므로 검은 배경에 합성한다.
        var alpha = rgba[offset + 3];
        if (alpha == 255) return (rgba[offset], rgba[offset + 1], rgba[offset + 2]);
        return ((byte)(rgba[offset] * alpha / 255),
                (byte)(rgba[offset + 1] * alpha / 255),
                (byte)(rgba[offset + 2] * alpha / 255));
    }

    private static Color[] BuildPalette(List<Color> samples)
    {
        var boxes = new List<Box> { new() { Colors = samples.ToList() } };
        while (boxes.Count < 256)
        {
            var splittable = boxes.Where(b => b.Colors.Count > 1)
                .OrderByDescending(b => Range(b.Colors))
                .FirstOrDefault();
            if (splittable is null) break;
            var axis = LongestAxis(splittable.Colors);
            var ordered = splittable.Colors
                .OrderBy(c => axis switch { 0 => c.R, 1 => c.G, _ => c.B }).ToList();
            var middle = ordered.Count / 2;
            if (middle == 0 || middle == ordered.Count) break;
            boxes.Remove(splittable);
            boxes.Add(new Box { Colors = ordered[..middle] });
            boxes.Add(new Box { Colors = ordered[middle..] });
        }

        var palette = new Color[256];
        for (var i = 0; i < palette.Length; i++)
            palette[i] = i < boxes.Count ? Average(boxes[i].Colors) : new Color(0, 0, 0);
        return palette;
    }

    private static int Range(List<Color> colors)
    {
        var r = colors.Max(c => c.R) - colors.Min(c => c.R);
        var g = colors.Max(c => c.G) - colors.Min(c => c.G);
        var b = colors.Max(c => c.B) - colors.Min(c => c.B);
        return Math.Max(r, Math.Max(g, b));
    }

    private static int LongestAxis(List<Color> colors)
    {
        var r = colors.Max(c => c.R) - colors.Min(c => c.R);
        var g = colors.Max(c => c.G) - colors.Min(c => c.G);
        var b = colors.Max(c => c.B) - colors.Min(c => c.B);
        return r >= g && r >= b ? 0 : g >= b ? 1 : 2;
    }

    private static Color Average(List<Color> colors)
    {
        long r = 0, g = 0, b = 0;
        foreach (var c in colors) { r += c.R; g += c.G; b += c.B; }
        var count = Math.Max(1, colors.Count);
        return new Color((byte)(r / count), (byte)(g / count), (byte)(b / count));
    }

    private static byte[] Quantize(byte[] rgba, Color[] palette, Dictionary<int, byte> cache)
    {
        var result = new byte[rgba.Length / 4];
        for (var pixel = 0; pixel < result.Length; pixel++)
        {
            var (r, g, b) = Composite(rgba, pixel * 4);
            var key = (r << 16) | (g << 8) | b;
            if (!cache.TryGetValue(key, out var index))
            {
                index = Nearest(r, g, b, palette);
                cache[key] = index;
            }
            result[pixel] = index;
        }
        return result;
    }

    private static byte Nearest(byte r, byte g, byte b, Color[] palette)
    {
        var best = 0;
        long bestDistance = long.MaxValue;
        for (var i = 0; i < palette.Length; i++)
        {
            var dr = r - palette[i].R;
            var dg = g - palette[i].G;
            var db = b - palette[i].B;
            var distance = (long)dr * dr + (long)dg * dg + (long)db * db;
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = i;
            if (distance == 0) break;
        }
        return (byte)best;
    }

    private static void WriteHeader(Stream stream, int width, int height, Color[] palette)
    {
        stream.Write("GIF89a"u8);
        WriteShort(stream, width);
        WriteShort(stream, height);
        var tableBits = 1;
        while ((1 << tableBits) < palette.Length) tableBits++;
        tableBits = Math.Clamp(tableBits, 1, 8);
        stream.WriteByte((byte)(0xF0 | (tableBits - 1))); // 전역 팔레트 + 색 해상도 7 + 크기
        stream.WriteByte(0); // 배경색 인덱스
        stream.WriteByte(0); // 픽셀 가로세로비
        for (var i = 0; i < (1 << tableBits); i++)
        {
            var c = palette[i];
            stream.WriteByte(c.R);
            stream.WriteByte(c.G);
            stream.WriteByte(c.B);
        }

        // 무한 반복 확장 블록
        stream.WriteByte(0x21);
        stream.WriteByte(0xFF);
        stream.WriteByte(0x0B);
        stream.Write("NETSCAPE2.0"u8);
        stream.WriteByte(0x03);
        stream.WriteByte(0x01);
        WriteShort(stream, 0);
        stream.WriteByte(0);
    }

    private static void WriteGraphicControl(Stream stream, double delaySeconds)
    {
        var hundredths = (int)Math.Clamp(Math.Round(delaySeconds * 100), 1, ushort.MaxValue);
        stream.WriteByte(0x21);
        stream.WriteByte(0xF9);
        stream.WriteByte(0x04);
        stream.WriteByte(0x04); // 처리 방식 1, 입력 없음, 투명색 없음
        WriteShort(stream, hundredths);
        stream.WriteByte(0);
        stream.WriteByte(0);
    }

    private static void WriteImageDescriptor(Stream stream, int width, int height)
    {
        stream.WriteByte(0x2C);
        WriteShort(stream, 0);
        WriteShort(stream, 0);
        WriteShort(stream, width);
        WriteShort(stream, height);
        stream.WriteByte(0); // 지역 팔레트 없음
    }

    private static void WriteLzw(Stream stream, byte[] indices)
    {
        const int minCodeSize = 8;
        const int clearCode = 1 << minCodeSize;
        const int endCode = clearCode + 1;
        var codeSize = minCodeSize + 1;
        var nextCode = endCode + 1;
        var dictionary = new Dictionary<int, int>();
        var data = new List<byte>();
        var bitBuffer = 0;
        var bitCount = 0;

        void WriteCode(int code)
        {
            bitBuffer |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                data.Add((byte)bitBuffer);
                bitBuffer >>= 8;
                bitCount -= 8;
            }
        }

        WriteCode(clearCode);
        var prefix = (int)indices[0];
        foreach (var pixel in indices.Skip(1))
        {
            var pixelCode = (int)pixel;
            var pair = (prefix << 8) | pixelCode;
            if (dictionary.TryGetValue(pair, out var known))
            {
                prefix = known;
                continue;
            }
            WriteCode(prefix);
            if (nextCode < 4096)
            {
                dictionary[pair] = nextCode++;
                // 디코더는 첫 코드 다음부터 사전에 항목을 추가하므로 인코더보다 한 단계 늦게
                // 코드 폭을 늘려야 마지막 코드가 어긋나지 않는다.
                if (nextCode > (1 << codeSize) && codeSize < 12) codeSize++;
            }
            else
            {
                WriteCode(clearCode);
                dictionary.Clear();
                codeSize = minCodeSize + 1;
                nextCode = endCode + 1;
            }
            prefix = pixelCode;
        }
        WriteCode(prefix);
        WriteCode(endCode);
        if (bitCount > 0) data.Add((byte)bitBuffer);

        stream.WriteByte(minCodeSize);
        for (var offset = 0; offset < data.Count; offset += 255)
        {
            var length = Math.Min(255, data.Count - offset);
            stream.WriteByte((byte)length);
            for (var i = 0; i < length; i++) stream.WriteByte(data[offset + i]);
        }
        stream.WriteByte(0);
    }

    private static void WriteShort(Stream stream, int value)
    {
        stream.WriteByte((byte)value);
        stream.WriteByte((byte)(value >> 8));
    }
}
