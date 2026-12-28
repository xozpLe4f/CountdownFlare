using System;
using System.Numerics;
using CountdownFlare.Drawing;
using Dalamud.Bindings.ImGui;

namespace CountdownFlare.Ui;

/// <summary>
/// カウントの位置を、画面の上でつかんで決める。動いている見本を点線で囲み、上に「決定」などを出す。
/// view はゲーム画面のカウントを描くもの、finish は終わったときに呼ぶもの。
/// </summary>
internal sealed class PlaceView(Settings settings, CountView view, IUiFonts fonts, Action finish)
{
    private const float BarHeight = 60f;
    private const float BarMargin = 28f;

    /// <summary>基準の長さに対する、点線の囲みの半分の大きさ。いちばん大きい輪の外に、少し余白が付く。</summary>
    private const float HalfBox = 1.25f;
    private const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoMove
        | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoNav | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing;

    private readonly Panel ui = new(fonts);
    private (float X, float Y) before;

    public bool Active { get; private set; }

    public void Start()
    {
        before = (settings.X, settings.Y);
        Active = true;
    }

    /// <summary>元の位置に戻して終わる。</summary>
    public void Cancel()
    {
        if (!Active) return;
        (settings.X, settings.Y) = before;
        End();
    }

    /// <summary>by は画面の大きさに対する比、aspect は画面の横と縦の比。点線の囲みが、画面からはみ出さないように動かす。</summary>
    public static void Move(Settings settings, Vector2 by, float aspect)
    {
        var half = HalfBox * CountView.UnitOf(1f, settings.Size);
        var least = Vector2.Min(new Vector2(half / aspect, half), new Vector2(0.5f));
        var at = Vector2.Max(least, Vector2.Min(new Vector2(settings.X, settings.Y) + by, Vector2.One - least));
        (settings.X, settings.Y) = (at.X, at.Y);
    }

    public void Draw(Vector2 screenPos, Vector2 screenSize, float uiScale, double nowMs)
    {
        if (!Active) return;
        var unit = CountView.UnitOf(screenSize.Y, settings.Size);
        var center = screenPos + (screenSize * new Vector2(settings.X, settings.Y));
        var scene = Scene.At(15, 9.999f - (float)(nowMs / 1000 % 5), SceneOptions.Of(settings) with { From = Settings.MaxFrom });
        view.Draw(ImGui.GetBackgroundDrawList(), center, unit, settings.Look, settings.Face, settings.Color, scene);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, Vector2.One);

        // 窓の位置は整数に丸められるので、点線が欠けないように先にそろえる。
        var (min, max) = (Round(center - new Vector2(unit * HalfBox)), Round(center + new Vector2(unit * HalfBox)));
        DrawBox(min, max, screenSize, uiScale);

        // カウントと重なるときは、案内を下へよける。
        DrawBar(screenPos, screenSize, uiScale, min.Y > screenPos.Y + ((BarMargin + BarHeight + 12f) * uiScale));
        ImGui.PopStyleVar(3);
    }

    private void DrawBox(Vector2 min, Vector2 max, Vector2 screenSize, float uiScale)
    {
        ImGui.SetNextWindowPos(min);
        ImGui.SetNextWindowSize(max - min);
        // 大きいときは枠が案内に重なるので、押しても前に出てこないようにする。
        if (ImGui.Begin("CountdownFlare place box", Flags | ImGuiWindowFlags.NoBringToFrontOnFocus))
        {
            ui.Begin(min, uiScale);
            ui.Accent = Theme.AccentOf(settings);
            ImGui.SetCursorScreenPos(min);
            ImGui.InvisibleButton("box", max - min);
            var held = ImGui.IsItemActive();
            if (held || ImGui.IsItemHovered()) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
            if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) Move(settings, ImGui.GetIO().MouseDelta / screenSize, screenSize.X / screenSize.Y);
            Dashes(min, max, uiScale);
        }

        ImGui.End();
    }

    private static Vector2 Round(Vector2 at) => new(MathF.Round(at.X), MathF.Round(at.Y));

    private void Dashes(Vector2 min, Vector2 max, float uiScale)
    {
        var color = ui.Accent.Pack(1f);
        var (dash, step, thick) = (8f * uiScale, 14f * uiScale, MathF.Max(1f, 2f * uiScale));
        for (var x = min.X; x < max.X; x += step)
        {
            var end = MathF.Min(max.X, x + dash);
            ui.List.AddRectFilled(new Vector2(x, min.Y), new Vector2(end, min.Y + thick), color);
            ui.List.AddRectFilled(new Vector2(x, max.Y - thick), new Vector2(end, max.Y), color);
        }

        for (var y = min.Y; y < max.Y; y += step)
        {
            var end = MathF.Min(max.Y, y + dash);
            ui.List.AddRectFilled(new Vector2(min.X, y), new Vector2(min.X + thick, end), color);
            ui.List.AddRectFilled(new Vector2(max.X - thick, y), new Vector2(max.X, end), color);
        }
    }

    private void DrawBar(Vector2 screenPos, Vector2 screenSize, float uiScale, bool onTop)
    {
        ui.Scale = uiScale;
        var text = ui.Measure(Words.PlaceGuide, UiFont.Body);
        var width = 20f + text + 20f + 112f + 10f + 80f + 10f + 64f + 14f;
        var size = new Vector2(width, BarHeight) * uiScale;
        var place = Round(screenPos + new Vector2((screenSize.X - size.X) / 2f, onTop ? BarMargin * uiScale : screenSize.Y - size.Y - (BarMargin * uiScale)));
        ImGui.SetNextWindowPos(place);
        ImGui.SetNextWindowSize(size);
        if (ImGui.Begin("CountdownFlare place bar", Flags))
        {
            ui.Begin(place, uiScale);
            ui.Accent = Theme.AccentOf(settings);
            ui.Fill(0f, 0f, width, BarHeight, Theme.Side, 12f);
            ui.Text(20f, BarHeight / 2f, Words.PlaceGuide, Theme.Text);
            var left = 20f + text + 20f;
            if (ui.Button("home", Words.PlaceReset, left, 12f, 112f))
            {
                var initial = new Settings();
                (settings.X, settings.Y) = (initial.X, initial.Y);
            }

            if (ui.Button("cancel", Words.PlaceCancel, left + 122f, 12f, 80f)) Cancel();
            else if (ui.Button("done", Words.PlaceDone, left + 212f, 12f, 64f, strong: true)) End();
        }

        ImGui.End();
    }

    private void End()
    {
        Active = false;
        finish();
    }
}
