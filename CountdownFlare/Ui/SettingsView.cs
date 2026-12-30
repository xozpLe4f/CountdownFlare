using System;
using System.Linq;
using System.Numerics;
using CountdownFlare.Drawing;
using Dalamud.Bindings.ImGui;

namespace CountdownFlare.Ui;

/// <summary>設定画面から、プラグインの側に頼むこと。</summary>
internal interface ISettingsHost
{
    string Version { get; }

    /// <summary>伝えるべき問題。なければ null。</summary>
    string? Problem { get; }

    /// <summary>ゲーム画面に見本を流しているか。</summary>
    bool Testing { get; set; }

    /// <summary>保存できたら true。</summary>
    bool Save();

    /// <summary>6秒より前の音を、1回鳴らす。</summary>
    void PlayTick();

    /// <summary>設定画面を隠して、位置を決め始める。</summary>
    void StartPlacing();

    /// <summary>プラグインの言語を変える。保存はしない。</summary>
    void UseLanguage(UiLanguage language);
}

/// <summary>
/// 設定画面の中身。変えた内容はすぐ表示に効き、操作を終えたときに保存する。見本は「設定画面.html」。
/// newView は、カウントを描くものを作る。大きさや演出の違う見本を同時に出すので、場所ごとに1つずつ使う。
/// </summary>
internal sealed class SettingsView(Settings settings, Func<CountView> newView, IUiFonts fonts, ISettingsHost host) : IDisposable
{
    /// <summary>拡大率が1のときの、画面の大きさ。</summary>
    public const float Width = 940f;
    public const float Height = 690f;

    private const float Head = 56f;
    private const float Side = 184f;
    private const float Main = Width - Side;
    private const float StageHeight = 204f;
    private const float Top = Head + StageHeight;
    private const float Left = Side + 24f;
    private const float Right = Width - 24f;
    private const float Column = 330f;
    private const float Second = Right - Column;
    private const float Foot = Height - 28f;

    /// <summary>上の見本と、演出を選ぶ絵の、カウントの基準の長さ。</summary>
    private const float StageUnit = 74f;
    private const float CardUnit = 47f;

    private enum Page
    {
        Look,
        Face,
        Content,
        Place,
    }

    private static readonly Page[] Pages = Enum.GetValues<Page>();
    private static readonly CountLook[] Looks = Enum.GetValues<CountLook>();
    private static readonly NumberFace[] Faces = Enum.GetValues<NumberFace>();
    private static readonly CountColor[] Colors = Enum.GetValues<CountColor>();

    private readonly Panel ui = new(fonts);
    private readonly StageSample sample = new();
    private readonly CountView stage = newView();
    private readonly CountView[] cards = [.. Looks.Select(_ => newView())];
    private readonly CountView[] faces = [.. Faces.Select(_ => newView())];

    private Page page = Page.Look;

    /// <summary>演出を選ぶ絵を流し始めた時刻。ページを開くたびに、始めから流す。</summary>
    private double? cardsMs;

    /// <summary>スライダーを動かしている途中の大きさ。数字の画像を何度も作り直さないよう、離したときに決める。</summary>
    private float? sizeDraft;

    /// <summary>変えたあと、まだ保存していない。操作している間は待ち、手を離したときに一度だけ保存する。</summary>
    private bool unsaved;
    private bool saveFailed;
    private Vector2 screen;
    private double now;

    /// <summary>「×」が押されたか。</summary>
    public bool CloseRequested { get; private set; }

    /// <summary>頼んだ画像が、すべてできているか。</summary>
    public bool Ready => stage.Ready && cards.All(v => v.Ready) && faces.All(v => v.Ready);

    public void OnClose()
    {
        host.Testing = false;
        if (unsaved) Save();
        sizeDraft = null;
        cardsMs = null;
    }

    public void Dispose()
    {
        stage.Dispose();
        foreach (var view in cards) view.Dispose();
        foreach (var view in faces) view.Dispose();
    }

    /// <summary>今の ImGui の窓に描く。screenSize は、ゲーム画面の大きさ。</summary>
    public void Draw(Vector2 topLeft, float scale, Vector2 screenSize, double nowMs)
    {
        (now, screen) = (nowMs, screenSize);
        CloseRequested = false;
        ui.Begin(topLeft, scale);

        DrawHead();
        DrawSide();
        ui.Fill(0f, Head - 1f, Width, 1f, Theme.Line);
        ui.Fill(Side - 1f, Head, 1f, Height - Head, Theme.Line);
        DrawStage();
        ui.Fill(Side, Top, Main, Height - Top, Theme.Surface, Theme.WindowCorner, ImDrawFlags.RoundCornersBottomRight);
        switch (page)
        {
            case Page.Look: DrawLooks(); break;
            case Page.Face: DrawFaces(); break;
            case Page.Content: DrawContent(); break;
            default: DrawPlace(); break;
        }

        ui.Frame(0f, 0f, Width, Height, Theme.Line, Theme.WindowCorner, 1f);
        if (unsaved && !ImGui.IsAnyItemActive()) Save();
    }

    // ------------------------------------------------------------------
    // 枠
    // ------------------------------------------------------------------

    private void DrawHead()
    {
        var label = Words.ShowCountdown;
        ui.Fill(0f, 0f, Width, Head, Theme.Side, Theme.WindowCorner, ImDrawFlags.RoundCornersTop);
        ui.Text(24f, Head / 2f, "CountdownFlare", Theme.Text, UiFont.Heading);

        var close = Width - 48f;
        var toggle = close - 16f - 48f - ui.Measure(label, UiFont.Body);
        DragWindow(toggle - 12f);
        if (ui.Switch("enabled", label, toggle, Head / 2f, settings.Enabled, labelFirst: true))
        {
            settings.Enabled = !settings.Enabled;
            unsaved = true;
        }

        if (ui.Press("close", close, 11f, 34f, 34f, out var hovered)) CloseRequested = true;
        if (hovered) ui.Fill(close, 11f, 34f, 34f, Theme.Hover, Theme.Corner);
        var cross = hovered ? Theme.Text : Theme.Sub;
        ui.Stroke(close + 12f, 23f, close + 22f, 33f, cross, 2f);
        ui.Stroke(close + 22f, 23f, close + 12f, 33f, cross, 2f);

        // 伝えるべき問題があるときだけ、上の空いているところに出す。
        var problem = host.Problem ?? (saveFailed ? Words.SaveFailed : null);
        if (problem is not null) ui.Paragraph(Left, 19f, toggle - 24f - Left, problem, Theme.Warn, 18f);
    }

    /// <summary>上の帯をつかんで、窓を動かす。題名の帯がない窓なので、自分で動かす。</summary>
    private void DragWindow(float width)
    {
        ui.Press("drag", 0f, 0f, width, Head, out _);
        if (!ImGui.IsItemActive() || !ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f)) return;

        var place = ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta;
        var viewport = ImGui.GetMainViewport();
        var keep = new Vector2(Side, Head) * ui.Scale;
        if ((ImGui.GetIO().ConfigFlags & ImGuiConfigFlags.ViewportsEnable) == 0)
            place = Vector2.Max(viewport.Pos, Vector2.Min(place, viewport.Pos + viewport.Size - keep));
        ImGui.SetWindowPos(place);
    }

    private void DrawSide()
    {
        ui.Fill(0f, Head, Side, Height - Head, Theme.Side, Theme.WindowCorner, ImDrawFlags.RoundCornersBottomLeft);
        for (var i = 0; i < Pages.Length; i++)
        {
            var top = 64f + (i * 46f);
            var here = Pages[i] == page;
            var pressed = ui.Press($"page.{i}", 12f, top, 160f, 42f, out var hovered);
            if (here) ui.Fill(0f, top, Side, 42f, Theme.Raise);
            ui.Text(24f, top + 21f, NameOf(Pages[i]), here || hovered ? Theme.Text : Theme.Sub);
            if (!pressed || here) continue;
            page = Pages[i];
            cardsMs = null;
            sample.Restart(settings, now);
        }

        // どのページを開いていても見えるところに置き、読めない言語になっていても切り替えられるようにする。
        ui.Text(24f, 507f, Words.LanguageLabel, Theme.Sub, UiFont.Small);
        if (ui.Choose("language", Words.LanguageNames, 12f, 524f, 160f, Words.English ? 1 : 0) is { } language)
        {
            host.UseLanguage(UiLanguage.Japanese + language);
            unsaved = true;
        }

        ui.Text(24f, 586f, Words.TryOnScreen, Theme.Sub, UiFont.Small);
        if (ui.Button("try", host.Testing ? Words.StopSample : Words.PlaySample, 12f, 603f, 160f)) host.Testing = !host.Testing;
        ui.Text(24f, Foot + 2f, Words.Version(host.Version), Theme.Sub, UiFont.Small);
    }

    private static string NameOf(Page page) => page switch
    {
        Page.Look => Words.LookPage,
        Page.Face => Words.FacePage,
        Page.Content => Words.ContentPage,
        _ => Words.PlacePage,
    };

    /// <summary>見本が動く場所。後ろのゲーム画面が透けるので、実際の背景での見え方が分かる。</summary>
    private void DrawStage()
    {
        ui.Fill(Side, Head, Main, StageHeight, Theme.Shade, alpha: Theme.StageShade);
        var scene = sample.Now(settings, now);
        if (page == Page.Place)
        {
            DrawMiniScreen(scene);
            return;
        }

        ui.List.PushClipRect(ui.At(Side, Head), ui.At(Width, Top), true);
        stage.Draw(ui.List, ui.At(Side + (Main / 2f), Head + (StageHeight / 2f)), StageUnit * ui.Scale, settings.Look, settings.Face, settings.Color, scene);
        ui.List.PopClipRect();
    }

    // ------------------------------------------------------------------
    // 演出
    // ------------------------------------------------------------------

    /// <summary>それぞれの演出が動いている絵を、選ぶボタンにする。</summary>
    private void DrawLooks()
    {
        const float gap = 14f;
        const float width = (Right - Left - (gap * 2f)) / 3f;
        const float height = 189f;
        const float picture = 122f;

        cardsMs ??= now;
        var scene = StageSample.CardAt(settings, now - cardsMs.Value);
        for (var i = 0; i < Looks.Length; i++)
        {
            var look = Looks[i];
            var (row, column) = Math.DivRem(i, 3);
            var (left, top) = (Left + (column * (width + gap)), Top + 20f + (row * (height + gap)));
            var here = settings.Look == look;
            var pressed = ui.Press($"look.{i}", left, top, width, height, out var hovered);
            ui.Fill(left, top, width, height, Theme.Plate, Theme.Corner);
            ui.Fill(left, top, width, 20f, Theme.SkyTop, Theme.Corner, ImDrawFlags.RoundCornersTop);
            ui.Shade(left, top + 10f, width, picture - 10f, Theme.SkyTop, Theme.SkyBottom);
            ui.List.PushClipRect(ui.At(left + 1f, top + 1f), ui.At(left + width - 1f, top + picture), true);
            cards[i].Draw(ui.List, ui.At(left + (width / 2f), top + (picture / 2f)), CardUnit * ui.Scale, look, settings.Face, settings.Color, scene);
            ui.List.PopClipRect();
            if (here) ui.Fill(left, top + picture, width, height - picture, ui.Accent);
            ui.Text(left + 14f, top + 140f, Words.NameOf(look), here ? Theme.Ink : Theme.Text);
            ui.Text(left + 14f, top + 162f, Words.NoteOf(look), here ? Theme.PickSub : Theme.Sub, UiFont.Small);
            ui.Frame(left, top, width, height, here ? ui.Accent : hovered ? Theme.Hover : Theme.Line, Theme.Corner, 1f);
            if (!pressed || here) continue;
            settings.Look = look;
            Commit(StageSample.Numbers);
        }
    }

    // ------------------------------------------------------------------
    // 文字と色
    // ------------------------------------------------------------------

    private void DrawFaces()
    {
        const float width = 160f;
        const float step = width + 10f;
        const float first = Top + 59f;
        ui.Text(Left, Top + 30f, Words.Face, Theme.Sub, UiFont.Small);
        for (var i = 0; i < Faces.Length; i++)
        {
            var face = Faces[i];
            var (row, column) = Math.DivRem(i, 2);
            var (left, top) = (Left + (column * step), first + (row * 98f));
            var here = settings.Face == face;
            if (Tile($"face.{i}", left, top, width, 88f, here))
            {
                settings.Face = face;
                Commit(StageSample.Numbers);
            }

            faces[i].DrawNumber(ui.List, ui.At(left + (width / 2f), top + 32f), 42f * ui.Scale, 90f * ui.Scale, settings.Look, face, settings.Color, "4", ".2");
            if (here) ui.Fill(left, top + 54f, width, 34f, ui.Accent);
            ui.TextCenter(left + (width / 2f), top + 71f, Words.NameOf(face), here ? Theme.Ink : Theme.Sub, UiFont.Small);
        }

        ui.Text(Second, Top + 30f, Words.Color, Theme.Sub, UiFont.Small);
        for (var i = 0; i < Colors.Length; i++)
        {
            var color = Colors[i];
            var (row, column) = Math.DivRem(i, 2);
            var (left, top) = (Second + (column * step), first + (row * 58f));
            var here = settings.Color == color;
            if (Tile($"color.{i}", left, top, width, 48f, here))
            {
                settings.Color = color;
                Commit(StageSample.Numbers);
            }

            if (here) ui.Fill(left, top, width, 48f, ui.Accent, Theme.Corner);
            var palette = Theme.PaletteOf(settings.Look, color);
            ui.Chip(left + 25f, top + 24f, 11f, palette.Main, palette.Glow);
            ui.Text(left + 48f, top + 24f, Words.NameOf(color), here ? Theme.Ink : Theme.Sub, UiFont.Small);
        }

        ui.Text(Left, Foot, Words.AutoNote, Theme.Sub, UiFont.Small);
        if (!ResetLink()) return;
        settings.ResetFace();
        Commit(StageSample.Numbers);
    }

    /// <summary>選ぶ四角の、面と枠。ほかのものに選び直されたら true。</summary>
    private bool Tile(string id, float left, float top, float width, float height, bool here)
    {
        var pressed = ui.Press(id, left, top, width, height, out var hovered);
        ui.Fill(left, top, width, height, Theme.Plate, Theme.Corner);
        ui.Frame(left, top, width, height, here ? ui.Accent : hovered ? Theme.Hover : Theme.Line, Theme.Corner, 1f);
        return pressed && !here;
    }

    // ------------------------------------------------------------------
    // 表示する内容
    // ------------------------------------------------------------------

    private void DrawContent()
    {
        var from = (float)settings.From;
        if (ui.Slider("from", Words.From, Left, Top + 30f, Column, ref from, Settings.MinFrom, Settings.MaxFrom, 1f, Words.SecondsLeft(settings.From), out _))
        {
            // 選んだ秒数の数字が出る場面を、少しだけ見せる。
            settings.From = (int)MathF.Round(from);
            unsaved = true;
            sample.Play(settings.From - 0.001f, now, StageSample.ShortMs);
        }

        ui.Text(Left, Top + 90f, Words.Decimals, Theme.Sub, UiFont.Small);
        if (ui.Choose("decimals", Words.DecimalNames, Left, Top + 107f, Column, settings.Decimals) is { } decimals)
        {
            settings.Decimals = decimals;
            unsaved = true;
            if (sample.LeftAt(now) < 0.5f) Commit(StageSample.Numbers);
        }

        ui.Text(Left, Top + 171f, Words.Early, Theme.Sub, UiFont.Small);
        if (ui.Choose("calm", Words.CalmNames, Left, Top + 188f, Column, settings.Calm ? 0 : 1) is { } calm)
        {
            settings.Calm = calm == 0;
            Commit(StageSample.Early);
        }

        if (ui.Switch("start", Words.StartEffect, Left, Top + 258f, settings.Start))
        {
            settings.Start = !settings.Start;
            Commit(StageSample.BeforeStart);
        }

        if (ui.Switch("standard", Words.HideStandard, Second, Top + 32f, settings.HideStandard))
        {
            settings.HideStandard = !settings.HideStandard;
            unsaved = true;
        }

        ui.Paragraph(Second, Top + 61f, Column, Words.HideStandardNote, Theme.Sub);
        if (ui.Switch("text", Words.HideText, Second, Top + 122f, settings.HideText))
        {
            settings.HideText = !settings.HideText;
            unsaved = true;
        }

        ui.Paragraph(Second, Top + 151f, Column, Words.HideTextNote, Theme.Sub);
        if (ui.Switch("sound", Words.Sound, Second, Top + 191f, settings.Sound))
        {
            settings.Sound = !settings.Sound;
            unsaved = true;

            // どんな音か分かるよう、入れたときに1回鳴らす。
            if (settings.Sound) host.PlayTick();
        }

        ui.Paragraph(Second, Top + 220f, Column, Words.SoundNote, Theme.Sub);

        ui.Text(Left, Foot, Words.NotShownIn, Theme.Sub, UiFont.Small);
        if (!ResetLink()) return;
        settings.ResetContent();
        unsaved = true;
        sample.Restart(settings, now);
    }

    // ------------------------------------------------------------------
    // 位置と大きさ
    // ------------------------------------------------------------------

    private void DrawPlace()
    {
        var size = sizeDraft ?? settings.Size;
        if (ui.Slider("size", Words.Size, Left, Top + 30f, Column, ref size, Settings.MinSize, Settings.MaxSize, Settings.SizeStep, Words.Percent(size), out var released)) sizeDraft = size;
        if (released && sizeDraft is { } chosen)
        {
            settings.Size = (int)MathF.Round(chosen);
            sizeDraft = null;
            unsaved = true;
        }

        ui.Paragraph(Left, Top + 90f, Column, Words.SizeNote, Theme.Sub);

        ui.Text(Second, Top + 30f, Words.Place, Theme.Sub, UiFont.Small);
        if (ui.Button("place", Words.PlaceOnScreen, Second, Top + 47f, 176f)) host.StartPlacing();
        ui.Text(Second + 192f, Top + 65f, Words.PlaceAt(settings.X * 100f, settings.Y * 100f), Theme.Sub, UiFont.Small);
        ui.Paragraph(Second, Top + 111f, Column, Words.DragNote, Theme.Sub);

        if (!ResetLink()) return;
        settings.ResetPlace();
        sizeDraft = null;
        unsaved = true;
        sample.Restart(settings, now);
    }

    /// <summary>ゲーム画面を縮めたもの。大きさと位置が画面の中でどう見えるかが分かり、つかんで動かせる。</summary>
    private void DrawMiniScreen(in Scene? scene)
    {
        const float horizon = StageHeight * 0.555f;
        var width = Math.Min(Main, StageHeight * screen.X / Math.Max(1f, screen.Y));
        var left = Side + ((Main - width) / 2f);
        ui.Press("mini", left, Head, width, StageHeight, out var hovered);
        var held = ImGui.IsItemActive();
        if (held || hovered) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        var (min, max) = (ui.At(left, Head), ui.At(left + width, Top));
        var span = max - min;
        if (held && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f) && ImGui.GetIO().MouseDelta != Vector2.Zero)
        {
            PlaceView.Move(settings, ImGui.GetIO().MouseDelta / span, span.X / span.Y);
            unsaved = true;
        }

        ui.List.PushClipRect(min, max, true);
        ui.Shade(left, Head, width, horizon, Theme.MiniSkyTop, Theme.MiniSkyBottom);
        ui.Shade(left, Head + horizon, width, StageHeight - horizon, Theme.MiniGroundTop, Theme.MiniGroundBottom);
        foreach (var part in (ReadOnlySpan<float>)[0.3f, 0.62f, 0.92f])
        {
            var middle = min + (span * new Vector2(0.5f, 0.82f));
            for (var i = 0; i < 72; i++) ui.List.PathLineTo(middle + (Effects.Polar(Motion.Tau * i / 72f, part) * span * new Vector2(0.5f, 0.2f)));
            ui.List.PathStroke(Theme.MiniLine.Pack(0.16f), ImDrawFlags.Closed, 1.5f * ui.Scale);
        }

        var size = (int)MathF.Round(sizeDraft ?? settings.Size);
        stage.Draw(ui.List, min + (span * new Vector2(settings.X, settings.Y)), CountView.UnitOf(span.Y, size), settings.Look, settings.Face, settings.Color, scene);
        ui.List.PopClipRect();
    }

    // ------------------------------------------------------------------
    // 共通
    // ------------------------------------------------------------------

    private bool ResetLink() => ui.Link("reset", Words.ResetPage, Right, Foot);

    /// <summary>変えたことを覚え、見本を、違いが分かる場面から見せ直す。保存は、操作が終わってから行う。</summary>
    private void Commit(float from)
    {
        unsaved = true;
        sample.Play(Math.Min(settings.From, from), now);
    }

    private void Save()
    {
        unsaved = false;
        saveFailed = !host.Save();
    }
}
