using System;
using CountdownFlare.Drawing;

namespace CountdownFlare.Ui;

/// <summary>設定画面の色。DebuffBand とそろえてある。差し色だけは、カウントの色に合わせて変わる。</summary>
internal static class Theme
{
    public static readonly Rgb Side = Rgb.From(0x151B29);
    public static readonly Rgb Surface = Rgb.From(0x1C2435);
    public static readonly Rgb Raise = Rgb.From(0x2A354C);
    public static readonly Rgb Hover = Rgb.From(0x344160);
    public static readonly Rgb Line = Rgb.From(0x323E58);
    public static readonly Rgb Text = Rgb.From(0xEEF2F9);
    public static readonly Rgb Sub = Rgb.From(0xA9B5CC);
    public static readonly Rgb Plate = Rgb.From(0x121826);
    public static readonly Rgb Warn = Rgb.From(0xFFB27A);
    public static readonly Rgb Ink = Rgb.From(0x101624);

    /// <summary>演出を選ぶ絵の、後ろの色。上から下へ変わる。</summary>
    public static readonly Rgb SkyTop = Rgb.From(0x2B3850);
    public static readonly Rgb SkyBottom = Rgb.From(0x1C2536);

    /// <summary>見本が動く場所にかける色。後ろのゲーム画面が透ける濃さにする。</summary>
    public static readonly Rgb Shade = Rgb.From(0x0C111E);
    public const float StageShade = 0.34f;

    /// <summary>位置を決める小さな画面の、空と地面。</summary>
    public static readonly Rgb MiniSkyTop = Rgb.From(0x101A30);
    public static readonly Rgb MiniSkyBottom = Rgb.From(0x3B4660);
    public static readonly Rgb MiniGroundTop = Rgb.From(0x23272F);
    public static readonly Rgb MiniGroundBottom = Rgb.From(0x0F1116);
    public static readonly Rgb MiniLine = Rgb.From(0x96AFDC);

    public static Rgb AccentOf(Settings settings) => PaletteOf(settings.Look, settings.Color).Main;

    /// <summary>「おまかせ」なら、その演出の色にする。</summary>
    public static Palette PaletteOf(CountLook look, CountColor color) => Palette.Of(color == CountColor.Auto ? LookStyle.Of(look).Color : color);

    /// <summary>差し色の上にのせる文字の色。</summary>
    public static Rgb On(Rgb accent) => Contrast(accent, Ink) >= Contrast(accent, Rgb.White) ? Ink : Rgb.White;

    private static float Contrast(Rgb a, Rgb b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (MathF.Max(x, y) + 0.05f) / (MathF.Min(x, y) + 0.05f);
    }

    private static float Luminance(Rgb color)
    {
        return (0.2126f * Linear(color.R)) + (0.7152f * Linear(color.G)) + (0.0722f * Linear(color.B));

        static float Linear(byte value)
        {
            var v = value / 255f;
            return v <= 0.03928f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        }
    }
}
