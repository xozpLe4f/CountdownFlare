using System;
using System.Collections.Generic;
using System.Numerics;
using CountdownFlare.Drawing;
using Dalamud.Bindings.ImGui;

namespace CountdownFlare.Ui;

/// <summary>設定画面で使う書体。</summary>
internal enum UiFont
{
    Small,
    Body,
    Heading,
}

/// <summary>書体を用意する側。ゲームなしでも画面を確かめられるように分けてある。</summary>
internal interface IUiFonts
{
    /// <summary>破棄するまで、その書体を使う。</summary>
    IDisposable Push(UiFont font);
}

/// <summary>
/// 設定画面の部品。位置と長さは、拡大率が1のときのピクセルで、画面の左上から測る。
/// 部品の見た目はすべて自分で描き、押せる範囲の判定だけを ImGui に任せる。DebuffBand の設定画面から写したもの。
/// </summary>
internal sealed class Panel(IUiFonts fonts)
{
    private readonly Dictionary<string, float> switches = [];
    private ImDrawListPtr list;
    private Vector2 origin;

    /// <summary>窓を開く前に <see cref="Measure"/> を使うときだけ、先に決めておく。ふだんは <see cref="Begin"/> が決める。</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>選んでいるものの色。</summary>
    public Rgb Accent { get; set; } = Theme.Pick;

    public ImDrawListPtr List => list;

    /// <summary>今の ImGui の窓に描き始める。</summary>
    public void Begin(Vector2 topLeft, float scale)
    {
        list = ImGui.GetWindowDrawList();
        origin = topLeft;
        Scale = scale;
    }

    public Vector2 At(float x, float y) => Round(origin + (new Vector2(x, y) * Scale));

    // ------------------------------------------------------------------
    // 図形と文字
    // ------------------------------------------------------------------

    public void Fill(float x, float y, float width, float height, Rgb color, float radius = 0f, ImDrawFlags corners = ImDrawFlags.RoundCornersAll, float alpha = 1f)
        => list.AddRectFilled(At(x, y), At(x + width, y + height), color.Pack(alpha), radius * Scale, radius > 0f ? corners : ImDrawFlags.RoundCornersNone);

    /// <summary>上から下へ色が変わる四角。</summary>
    public void Shade(float x, float y, float width, float height, Rgb top, Rgb bottom)
        => list.AddRectFilledMultiColor(At(x, y), At(x + width, y + height), top.Pack(1f), top.Pack(1f), bottom.Pack(1f), bottom.Pack(1f));

    public void Frame(float x, float y, float width, float height, Rgb color, float radius, float thickness)
    {
        // 線の太さの分だけ内側に寄せ、外側の寸法をそろえる。
        var inset = new Vector2(thickness * Scale / 2f);
        list.AddRect(At(x, y) + inset, At(x + width, y + height) - inset, color.Pack(1f), radius * Scale, ImDrawFlags.RoundCornersAll, thickness * Scale);
    }

    public void Circle(float x, float y, float radius, Rgb color) => list.AddCircleFilled(origin + (new Vector2(x, y) * Scale), radius * Scale, color.Pack(1f), 32);

    /// <summary>斜めに2色に分けた丸。</summary>
    public void Chip(float x, float y, float radius, Rgb upper, Rgb lower)
    {
        Circle(x, y, radius, lower);
        list.PathArcTo(origin + (new Vector2(x, y) * Scale), radius * Scale, MathF.PI * 0.75f, MathF.PI * 1.75f, 20);
        list.PathFillConvex(upper.Pack(1f));
    }

    public void Stroke(float x1, float y1, float x2, float y2, Rgb color, float thickness)
        => list.AddLine(origin + (new Vector2(x1, y1) * Scale), origin + (new Vector2(x2, y2) * Scale), color.Pack(1f), thickness * Scale);

    /// <summary>1行の文字。y は行の真ん中の高さ。</summary>
    public void Text(float x, float y, string text, Rgb color, UiFont font = UiFont.Body)
    {
        using (fonts.Push(font))
        {
            var height = ImGui.GetFontSize();
            var place = origin + (new Vector2(x, y) * Scale) - new Vector2(0f, height * 0.535f);
            list.AddText(Round(place), color.Pack(1f), text);
        }
    }

    public void TextCenter(float x, float y, string text, Rgb color, UiFont font = UiFont.Body) => Text(x - (Measure(text, font) / 2f), y, text, color, font);

    public void TextRight(float x, float y, string text, Rgb color, UiFont font = UiFont.Body) => Text(x - Measure(text, font), y, text, color, font);

    /// <summary>width で折り返す小さい文字。y は1行目の真ん中の高さ。</summary>
    public void Paragraph(float x, float y, float width, string text, Rgb color, float lineHeight = 21f)
    {
        var lines = Wrap(text, width, UiFont.Small);
        for (var i = 0; i < lines.Count; i++) Text(x, y + (i * lineHeight), lines[i], color, UiFont.Small);
    }

    public float Measure(string text, UiFont font)
    {
        using (fonts.Push(font)) return ImGui.CalcTextSize(text).X / Scale;
    }

    private List<string> Wrap(string text, float width, UiFont font)
    {
        var lines = new List<string>();
        var from = 0;
        for (var i = 1; i <= text.Length; i++)
        {
            // 句読点は、次の行の頭に送らない。
            var hanging = i < text.Length && text[i] is '、' or '。' or ')';
            if (i < text.Length && (hanging || Measure(text[from..(i + 1)], font) <= width)) continue;
            var end = i < text.Length ? EndOfLine(text, from, i) : i;
            lines.Add(text[from..end].TrimEnd());
            while (end < text.Length && text[end] == ' ') end++;
            from = i = end;
        }

        return lines;
    }

    /// <summary>from から始まる行に i の文字が入らないとき、行をどこで終えるか。英語などの単語の途中なら、その前の空白まで戻る。</summary>
    private static int EndOfLine(string text, int from, int i)
    {
        if (!InWord(text[i]) || !InWord(text[i - 1])) return i;
        for (var at = i - 1; at > from; at--)
        {
            if (text[at] == ' ') return at;
            if (!InWord(text[at])) return i;
        }

        return i;

        // 漢字、かな、全角の記号より前の文字。
        static bool InWord(char letter) => letter is not ' ' and < '\u2E80';
    }

    private static Vector2 Round(Vector2 at) => new(MathF.Round(at.X), MathF.Round(at.Y));

    // ------------------------------------------------------------------
    // 押せる部品
    // ------------------------------------------------------------------

    /// <summary>押せる範囲。押されたら true。</summary>
    public bool Press(string id, float x, float y, float width, float height, out bool hovered)
    {
        ImGui.SetCursorScreenPos(At(x, y));
        var pressed = ImGui.InvisibleButton(id, At(x + width, y + height) - At(x, y));
        hovered = ImGui.IsItemHovered();
        return pressed;
    }

    /// <summary>ボタン。y は上端。strong なら、選んでいるものと同じ色で目立たせる。</summary>
    public bool Button(string id, string text, float x, float y, float width, float height = 36f, bool strong = false)
    {
        var pressed = Press(id, x, y, width, height, out var hovered);
        Fill(x, y, width, height, strong ? hovered ? Rgb.Mix(Accent, Rgb.White, 0.25f) : Accent : hovered ? Theme.Hover : Theme.Raise, Theme.Corner);
        TextCenter(x + (width / 2f), y + (height / 2f), text, strong ? Theme.On(Accent) : Theme.Text);
        return pressed;
    }

    /// <summary>目立たせない、下線だけのボタン。x は右端で、y は文字の真ん中の高さ。</summary>
    public bool Link(string id, string text, float x, float y)
    {
        var width = Measure(text, UiFont.Small);
        x -= width;
        var pressed = Press(id, x - 4f, y - 13f, width + 8f, 26f, out var hovered);
        var color = hovered ? Theme.Text : Theme.Sub;
        Text(x, y, text, color, UiFont.Small);
        Fill(x, y + 10f, width, 1f, color);
        return pressed;
    }

    /// <summary>入と切のスイッチ。y は真ん中の高さ。label が前なら、つまみは文字の右に付く。押されたら true。</summary>
    public bool Switch(string id, string label, float x, float y, bool on, bool labelFirst = false)
    {
        const float width = 38f;
        const float gap = 10f;
        var text = Measure(label, UiFont.Body);
        var pressed = Press(id, x, y - 15f, width + gap + text, 30f, out _);

        // 切り替わりは、つまみが滑る短い動きで見せる。
        var target = on ? 1f : 0f;
        var step = ImGui.GetIO().DeltaTime / 0.11f;
        var now = switches.TryGetValue(id, out var last) ? last + Math.Clamp(target - last, -step, step) : target;
        switches[id] = now;

        var left = labelFirst ? x + text + gap : x;
        Text(labelFirst ? x : x + width + gap, y, label, Theme.Text);
        Fill(left, y - 9f, width, 18f, Rgb.Mix(Theme.Hover, Accent, now), Theme.Corner);
        Fill(left + 2f + (18f * now), y - 7f, 16f, 14f, Rgb.Mix(Theme.Sub, Theme.On(Accent), now), Theme.Corner);
        return pressed;
    }

    /// <summary>
    /// 横のスライダー。y は文字の真ん中の高さで、全体の高さは約 38。動かしている間は true を返し、value が変わる。
    /// released は、動かし終えて手を離したとき。
    /// </summary>
    public bool Slider(string id, string label, float x, float y, float width, ref float value, float min, float max, float step, string shown, out bool released)
    {
        // つまみを端でも楽につかめるように、押せる範囲を左右に広げる。
        const float reach = 8f;
        var rail = y + 21f;
        var changed = false;
        Press(id, x - reach, rail - 11f, width + (reach * 2f), 22f, out var hot);
        released = ImGui.IsItemDeactivated();
        if (ImGui.IsItemActive())
        {
            hot = true;
            var along = (ImGui.GetMousePos().X - At(x, 0f).X) / (width * Scale);
            var next = Math.Clamp(min + (MathF.Round((max - min) * Math.Clamp(along, 0f, 1f) / step) * step), min, max);
            changed = MathF.Abs(next - value) > step / 4f;
            if (changed) value = next;
        }

        var filled = Math.Clamp((value - min) / (max - min), 0f, 1f) * width;
        Text(x, y, label, Theme.Sub, UiFont.Small);
        TextRight(x + width, y, shown, Theme.Text, UiFont.Small);
        Fill(x, rail - 1f, width, 2f, Theme.Hover);
        if (filled > 1f) Fill(x, rail - 1f, filled, 2f, Accent);
        var tall = hot ? 18f : 16f;
        Fill(x + filled - 3f, rail - (tall / 2f), 6f, tall, Theme.Text, Theme.Corner);
        return changed;
    }

    /// <summary>横に並んだ選択肢から1つを選ぶ。選び直されたら、その番号を返す。</summary>
    public int? Choose(string id, ReadOnlySpan<string> options, float x, float y, float width, int current)
    {
        // 選択肢の間は、1ピクセルの隙間だけで区切る。
        const float gap = 1f;
        const float height = 36f;
        var cell = (width - (gap * (options.Length - 1))) / options.Length;
        int? chosen = null;
        for (var i = 0; i < options.Length; i++)
        {
            var left = x + (i * (cell + gap));
            var pressed = Press($"{id}.{i}", left, y, cell, height, out var hovered);
            Fill(left, y, cell, height, i == current ? Accent : hovered ? Theme.Hover : Theme.Raise);
            if (pressed && i != current) chosen = i;
            TextCenter(left + (cell / 2f), y + (height / 2f), options[i], i == current ? Theme.On(Accent) : hovered ? Theme.Text : Theme.Sub, UiFont.Small);
        }

        return chosen;
    }
}
