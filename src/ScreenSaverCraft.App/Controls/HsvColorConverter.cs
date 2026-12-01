using System;

namespace ScreenSaverCraft.App.Controls;

/// <summary>
/// 색조(H 0~360)·채도(S 0~1)·명도(V 0~1)와 RGB 사이의 변환.
/// WPF에 의존하지 않아 스모크 테스트에서 같은 구현을 그대로 검증한다.
/// </summary>
internal static class HsvColorConverter
{
    public static (double Hue, double Saturation, double Value) RgbToHsv(byte r, byte g, byte b)
    {
        var red = r / 255.0;
        var green = g / 255.0;
        var blue = b / 255.0;
        var max = Math.Max(red, Math.Max(green, blue));
        var min = Math.Min(red, Math.Min(green, blue));
        var delta = max - min;

        double hue = 0;
        if (delta > 0)
        {
            if (max == red) hue = 60 * (((green - blue) / delta) % 6);
            else if (max == green) hue = 60 * ((blue - red) / delta + 2);
            else hue = 60 * ((red - green) / delta + 4);
            if (hue < 0) hue += 360;
        }

        return (hue, max <= 0 ? 0 : delta / max, max);
    }

    public static (byte R, byte G, byte B) HsvToRgb(double hue, double saturation, double value)
    {
        hue = ((hue % 360) + 360) % 360;
        saturation = Math.Clamp(saturation, 0, 1);
        value = Math.Clamp(value, 0, 1);

        var chroma = value * saturation;
        var second = chroma * (1 - Math.Abs((hue / 60) % 2 - 1));
        var match = value - chroma;

        double red, green, blue;
        if (hue < 60) (red, green, blue) = (chroma, second, 0);
        else if (hue < 120) (red, green, blue) = (second, chroma, 0);
        else if (hue < 180) (red, green, blue) = (0, chroma, second);
        else if (hue < 240) (red, green, blue) = (0, second, chroma);
        else if (hue < 300) (red, green, blue) = (second, 0, chroma);
        else (red, green, blue) = (chroma, 0, second);

        return (
            ToByte(red + match),
            ToByte(green + match),
            ToByte(blue + match));
    }

    private static byte ToByte(double value) =>
        (byte)Math.Round(Math.Clamp(value, 0, 1) * 255, MidpointRounding.AwayFromZero);

    public static double Clamp(double value, double min, double max) => Math.Clamp(value, min, max);
}
