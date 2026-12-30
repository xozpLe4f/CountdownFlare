using System;
using CountdownFlare.Drawing;

namespace CountdownFlare.Ui;

/// <summary>設定画面の色と角の丸み。DamageWave とそろえてある。黒とグレーだけで作り、色が付くのはカウントと色見本だけにする。</summary>
internal static class Theme
{
    public static readonly Rgb Side = Rgb.From(0x0E0E0E);
    public static readonly Rgb Surface = Rgb.From(0x171717);
    public static readonly Rgb Raise = Rgb.From(0x292929);
    public static readonly Rgb Hover = Rgb.From(0x383838);
    public static readonly Rgb Line = Rgb.From(0x303030);
    public static readonly Rgb Text = Rgb.From(0xEFEFEF);
    public static readonly Rgb Sub = Rgb.From(0xA6A6A6);
    public static readonly Rgb Plate = Rgb.From(0x0B0B0B);
    public static readonly Rgb Warn = Rgb.From(0xFFB27A);
    public static readonly Rgb Ink = Rgb.From(0x121212);

    /// <summary>選んでいるものの色と、その上にのせる控えめな文字の色。演出が変わっても、いつも同じにする。</summary>
    public static readonly Rgb Pick = Rgb.From(0xD0D0D0);
    public static readonly Rgb PickSub = Rgb.From(0x444444);

    /// <summary>部品の角の丸み。</summary>
    public const float Corner = 2f;

    /// <summary>窓の角の丸み。</summary>
    public const float WindowCorner = 4f;

    /// <summary>演出を選ぶ絵の、後ろの色。上から下へ変わる。</summary>
    public static readonly Rgb SkyTop = Rgb.From(0x2B2B2B);
    public static readonly Rgb SkyBottom = Rgb.From(0x1B1B1B);

    /// <summary>見本が動く場所にかける色。後ろのゲーム画面が透ける濃さにする。</summary>
    public static readonly Rgb Shade = Rgb.From(0x000000);
    public const float StageShade = 0.34f;

    /// <summary>位置を決める小さな画面の、空と地面。</summary>
    public static readonly Rgb MiniSkyTop = Rgb.From(0x191919);
    public static readonly Rgb MiniSkyBottom = Rgb.From(0x4A4A4A);
    public static readonly Rgb MiniGroundTop = Rgb.From(0x2A2A2A);
    public static readonly Rgb MiniGroundBottom = Rgb.From(0x111111);
    public static readonly Rgb MiniLine = Rgb.From(0xB4B4B4);

    /// <summary>「おまかせ」なら、その演出の色にする。</summary>
    public static Palette PaletteOf(CountLook look, CountColor color) => Palette.Of(color == CountColor.Auto ? LookStyle.Of(look).Color : color);

    /// <summary>選んでいるものの上にのせる文字の色。</summary>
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
