using System;
using System.Diagnostics;
using System.IO;
using System.Numerics;
using CountdownFlare.Drawing;
using CountdownFlare.Reading;
using CountdownFlare.Ui;
using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Command;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace CountdownFlare;

public sealed class Plugin : IDalamudPlugin, ISettingsHost
{
    private const string CommandName = "/cflare";
    private const int SampleSeconds = 10;

    /// <summary>比べる表示のときの、数字の高さ。標準の数字と重ならないところ。</summary>
    private const float CompareY = 0.22f;

    /// <summary>カウントが終わってから、記録を続ける時間。</summary>
    private const double RecordTailMs = 4000;

    private readonly IDalamudPluginInterface pluginInterface;
    private readonly ICommandManager commands;
    private readonly IChatGui chat;
    private readonly IFramework framework;
    private readonly IClientState client;
    private readonly ICondition condition;
    private readonly IAddonLifecycle lifecycle;
    private readonly IPluginLog log;
    private readonly Settings settings;
    private readonly CountTracker tracker = new();
    private readonly CountTracker sample = new();
    private readonly CountLog records = new();
    private readonly CountView view;
    private readonly UiFonts uiFonts;
    private readonly SettingsView settingsView;
    private readonly WindowSystem windows = new("CountdownFlare");
    private readonly SettingsWindow window;
    private readonly PlaceView place;
    private readonly StandardCount standard;
    private readonly StandardText standardText;
    private readonly SoundCue cue = new();
    private readonly SoundCue sampleCue = new();
    private readonly ErrorBreaker breaker = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly string version;
    private readonly bool gameIsJapanese;
    private readonly CommandInfo command;
    private readonly bool commandRegistered;

    /// <summary>見本の0秒になる時刻。流していなければ null。</summary>
    private double? sampleEndMs;
    private double recordUntilMs = double.NegativeInfinity;
    private bool compare;
    private bool fighting;
    private bool stopAnnounced;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commands,
        IChatGui chat,
        IFramework framework,
        IClientState client,
        ICondition condition,
        IDataManager data,
        ITextureProvider textures,
        IAddonLifecycle lifecycle,
        IGameGui gui,
        IPluginLog log)
    {
        this.pluginInterface = pluginInterface;
        this.commands = commands;
        this.chat = chat;
        this.framework = framework;
        this.client = client;
        this.condition = condition;
        this.lifecycle = lifecycle;
        this.log = log;
        version = typeof(Plugin).Assembly.GetName().Version?.ToString(3) ?? "?";
        settings = LoadSettings();
        gameIsJapanese = data.Language == ClientLanguage.Japanese;
        Words.Use(settings.Language, gameIsJapanese);
        CountView NewView() => new(
            Path.Combine(pluginInterface.AssemblyLocation.DirectoryName!, "Assets"),
            (sheet, token) => textures.CreateFromRawAsync(RawImageSpecification.Rgba32(sheet.Width, sheet.Height), sheet.Rgba, "CountdownFlare numbers", token),
            ex => log.Error(ex, "Could not prepare the numbers"));
        view = NewView();
        uiFonts = new UiFonts(pluginInterface.UiBuilder);
        settingsView = new SettingsView(settings, NewView, uiFonts, this);
        window = new SettingsWindow(settingsView, uiFonts, () => NowMs);
        windows.AddWindow(window);
        place = new PlaceView(settings, view, uiFonts, FinishPlacing);
        standard = new StandardCount(lifecycle, gui, log, () => NowMs);
        standardText = new StandardText(lifecycle, gui, log, LoadMessages(data), MayHide, message => records.Add(NowMs, $"hid the text: {message}"));

        command = new CommandInfo(OnCommand) { HelpMessage = Words.CommandHelp };
        commandRegistered = commands.AddHandler(CommandName, command);
        lifecycle.RegisterListener(AddonEvent.PostSetup, OnAddon);
        lifecycle.RegisterListener(AddonEvent.PostShow, OnAddon);
        lifecycle.RegisterListener(AddonEvent.PreHide, OnAddon);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, OnAddon);
        framework.Update += OnUpdate;
        pluginInterface.UiBuilder.Draw += OnDraw;
        pluginInterface.UiBuilder.OpenConfigUi += OpenSettings;
        pluginInterface.UiBuilder.OpenMainUi += OpenSettings;

        if (!commandRegistered) log.Error("{Command} is already used by another plugin", CommandName);
        log.Information("CountdownFlare {Version} loaded", version);
    }

    public void Dispose()
    {
        pluginInterface.UiBuilder.OpenMainUi -= OpenSettings;
        pluginInterface.UiBuilder.OpenConfigUi -= OpenSettings;
        pluginInterface.UiBuilder.Draw -= OnDraw;
        framework.Update -= OnUpdate;
        lifecycle.UnregisterListener(OnAddon);
        standard.Dispose();
        standardText.Dispose();

        // 他のプラグインのコマンドを消さないよう、自分で登録できたときだけ外す。
        if (commandRegistered) commands.RemoveHandler(CommandName);
        windows.RemoveAllWindows();
        settingsView.Dispose();
        view.Dispose();
        uiFonts.Dispose();
        log.Information("CountdownFlare unloaded");
    }

    private double NowMs => clock.Elapsed.TotalMilliseconds;

    /// <summary>エリア移動、ムービー、撮影モードの途中か。</summary>
    private bool Away => condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51] || client.IsGPosing
        || condition[ConditionFlag.OccupiedInCutSceneEvent] || condition[ConditionFlag.WatchingCutscene] || condition[ConditionFlag.WatchingCutscene78];

    // ------------------------------------------------------------------
    // 毎フレームの処理
    // ------------------------------------------------------------------

    private void OnUpdate(IFramework _)
    {
        try
        {
            // エラーで止まったあとも、隠した標準の数字は必ず元に戻す。
            standard.Check();
            standardText.Check();
            if (breaker.Tripped) return;
            var now = NowMs;
            if (sampleEndMs is { } end)
            {
                var left = (float)((end - now) / 1000);
                sample.Update(new SeenCount(left > 0f, left, 0f, false), now);
                if (Finished(sample, now)) StopSample();
            }

            if (sampleCue.Update(sample.Phase == CountPhase.Counting, sample.LeftAt(now), settings.From) && settings.Sound) PlayTick();

            // PvP では表示も記録もしない。
            if (!client.IsLoggedIn || client.IsPvP)
            {
                tracker.Clear();
                return;
            }

            var seen = CountReader.Read();
            var changed = tracker.Update(seen, now);
            if (seen.Active || tracker.Phase == CountPhase.Counting) recordUntilMs = now + RecordTailMs;
            if (cue.Update(tracker.Phase == CountPhase.Counting, tracker.LeftAt(now), settings.From) && settings is { Sound: true, Enabled: true } && !Testing && !Away) PlayTick();
            if (now <= recordUntilMs) records.Add(now, changed ? tracker.Phase.ToString() : "frame", seen, tracker.LeftAt(now));
            if (condition[ConditionFlag.InCombat] != fighting)
            {
                fighting = !fighting;
                records.Add(now, fighting ? "combat" : "peace", seen);
            }

            if (Finished(tracker, now)) tracker.Clear();
        }
        catch (Exception ex)
        {
            Report(ex, "Reading the countdown");
        }
    }

    /// <summary>終わりの演出まで済んだか。</summary>
    private static bool Finished(CountTracker count, double now) => count.Phase switch
    {
        CountPhase.Started => now - count.EndedMs > Scene.StartMs,
        CountPhase.Cancelled => now - count.EndedMs > Scene.CancelMs,
        _ => false,
    };

    private void OnDraw()
    {
        if (breaker.Tripped)
        {
            if (stopAnnounced) return;
            stopAnnounced = true;
            Print(Words.Stopped);
            return;
        }

        try
        {
            if (place.Active)
            {
                var (viewport, scale) = (ImGui.GetMainViewport(), SettingsWindow.FitScale());
                uiFonts.Use(scale);
                place.Draw(viewport.Pos, viewport.Size, scale, NowMs);
            }
            else
            {
                DrawCount(NowMs);
            }

            windows.Draw();
        }
        catch (Exception ex)
        {
            Report(ex, "Drawing");
        }
    }

    private void DrawCount(double now)
    {
        var viewport = ImGui.GetMainViewport();
        var count = Testing ? sample : tracker;
        Scene? scene = !Testing && (!settings.Enabled || Away) ? null : SceneOf(count, SceneOptions.Of(settings), now);
        var center = viewport.Pos + (viewport.Size * new Vector2(settings.X, compare ? CompareY : settings.Y));
        var drawn = view.Draw(ImGui.GetBackgroundDrawList(), center, CountView.UnitOf(viewport.Size.Y, settings.Size), settings.Look, settings.Face, settings.Color, scene);

        // 今のカウントを描けている間だけ、標準の数字を隠してよい。START を出さない設定なら、標準の START は残す。
        var covers = drawn && scene is not null && !Testing && !compare && settings.HideStandard && (settings.Start || count.LeftAt(now) > 0f);
        if (covers) standard.Covered();
    }

    private static Scene? SceneOf(CountTracker count, in SceneOptions options, double now) => count.Phase switch
    {
        CountPhase.Counting => Scene.At(count.Total, Math.Max(0.0001f, count.LeftAt(now)), options),
        CountPhase.Started => Scene.At(count.Total, count.LeftAt(now), options),
        CountPhase.Cancelled => Scene.At(count.Total, Math.Max(0.0001f, count.LeftAt(now)), options, (float)(now - count.EndedMs)),
        _ => null,
    };

    /// <summary>カウントの前後に、どの部品が出入りしたかを記録する。標準の START を出しているものを調べるため。</summary>
    private void OnAddon(AddonEvent type, AddonArgs args)
    {
        if (NowMs <= recordUntilMs) records.Add(NowMs, $"{type} {args.AddonName}");
    }

    /// <summary>
    /// 標準の文字を、今隠してよいか。似た書き出しのお知らせを消さないよう、カウントの間だけにする。
    /// START を出さない設定なら、「戦闘開始!」は残す。
    /// </summary>
    private bool MayHide(CountMessage message)
        => settings is { Enabled: true, HideText: true } && !compare && !breaker.Tripped && !client.IsPvP && !Away
            && (tracker.Phase != CountPhase.Idle || CountReader.Read().Active) && (message != CountMessage.Begun || settings.Start);

    private CountMessages LoadMessages(IDataManager data)
    {
        try
        {
            return CountMessages.Load(data);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not read the text of the standard countdown; it will not be hidden");
            return new CountMessages([], []);
        }
    }

    private void Report(Exception ex, string where)
    {
        log.Error(ex, "{Where} failed", where);
        if (breaker.Report(NowMs)) log.Error("Errors kept happening; stopped until the plugin is reloaded");
    }

    private Settings LoadSettings()
    {
        try
        {
            var loaded = pluginInterface.GetPluginConfig() as Settings ?? new Settings();
            loaded.Repair();
            return loaded;
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not read the settings; using the defaults");
            return new Settings();
        }
    }

    /// <summary>保存できたら true。</summary>
    public bool Save()
    {
        try
        {
            pluginInterface.SavePluginConfig(settings);
            return true;
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not save the settings");
            return false;
        }
    }

    // ------------------------------------------------------------------
    // 設定画面
    // ------------------------------------------------------------------

    string ISettingsHost.Version => version;

    string? ISettingsHost.Problem => view.Failure is { } reason ? Words.PictureFailed(reason.Message) : null;

    /// <summary>ゲーム画面に見本を流しているか。</summary>
    public bool Testing
    {
        get => sampleEndMs is not null;
        set
        {
            if (value) PlaySample(SampleSeconds);
            else StopSample();
        }
    }

    /// <summary>音を1回鳴らし、かかった時間を記録する。</summary>
    public void PlayTick() => records.Add(NowMs, $"sound, {SoundCue.Play():0.00} ms");

    void ISettingsHost.UseLanguage(UiLanguage language)
    {
        settings.Language = language;
        Words.Use(language, gameIsJapanese);
        command.HelpMessage = Words.CommandHelp;
    }

    void ISettingsHost.StartPlacing()
    {
        window.IsOpen = false;
        place.Start();
    }

    private void FinishPlacing()
    {
        Save();
        window.IsOpen = true;
    }

    private void OpenSettings()
    {
        if (!place.Active) window.IsOpen = true;
    }

    // ------------------------------------------------------------------
    // コマンド
    // ------------------------------------------------------------------

    private void OnCommand(string command, string arguments)
    {
        var words = arguments.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (words is [var first, ..] ? first : string.Empty)
        {
            case "":
                if (window.IsOpen) window.IsOpen = false;
                else OpenSettings();
                break;
            case "on":
                Enable(true);
                break;
            case "off":
                Enable(false);
                break;
            case "test":
                StartSample(words.Length > 1 && int.TryParse(words[1], out var seconds) ? Math.Clamp(seconds, Settings.MinFrom, Settings.MaxFrom) : SampleSeconds);
                break;
            case "cancel":
                CancelSample();
                break;
            case "look":
                ChangeLook(words.Length > 1 ? words[1] : string.Empty);
                break;
            case "compare":
                compare = !compare;
                Print(compare ? Words.CompareOn : Words.CompareOff);
                break;
            case "log":
                SaveRecords();
                break;
            default:
                Print(Words.Usage(version, settings.Enabled));
                break;
        }
    }

    private void Enable(bool on)
    {
        settings.Enabled = on;
        Save();
        Print(on ? Words.Shown : Words.Hidden);
    }


    /// <summary>演出を番号で選ぶ。番号がなければ一覧を出す。本物のカウントが動いていなければ、見本を流す。</summary>
    private void ChangeLook(string number)
    {
        var looks = Enum.GetValues<CountLook>();
        if (!int.TryParse(number, out var chosen) || chosen < 1 || chosen > looks.Length)
        {
            Print(Words.LookList(settings.Look));
            return;
        }

        settings.Look = looks[chosen - 1];
        Save();
        Print(Words.LookChanged(settings.Look));
        if (tracker.Phase == CountPhase.Idle) PlaySample(SampleSeconds);
    }

    private void StartSample(int seconds)
    {
        PlaySample(seconds);
        Print(Words.SampleStarted(seconds));
        if (view.Failure is { } reason) Print(Words.PictureFailed(reason.Message));
    }

    private void PlaySample(int seconds)
    {
        sample.Clear();
        sampleEndMs = NowMs + (seconds * 1000.0);
    }

    private void CancelSample()
    {
        var running = sampleEndMs is not null && sample.Phase == CountPhase.Counting;

        // 0秒になる時刻を過ぎたことにすると START になるので、残りがあるうちに終わったことを伝える。
        if (running) sample.Update(default, NowMs);
        if (running && sample.Phase == CountPhase.Cancelled) sampleEndMs = double.NegativeInfinity;
        Print(running ? Words.SampleCancelled : Words.NoSample);
    }

    private void StopSample()
    {
        sample.Clear();
        sampleEndMs = null;
    }

    private void SaveRecords()
    {
        try
        {
            var path = Path.Combine(pluginInterface.GetPluginConfigDirectory(), "countdown.tsv");
            var count = records.Save(path, $"CountdownFlare {version}, enabled={settings.Enabled}, look={settings.Look}, compare={compare}, stopped={breaker.Tripped}, hidestandard={settings.HideStandard}, hidden={standard.Count}, hidetext={settings.HideText}, sound={settings.Sound}, jumps={tracker.Jumps}");
            Print(Words.RecordsSaved(count));
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not save the records");
            Print(Words.RecordsFailed(ex.Message));
        }
    }

    private void Print(string message) => chat.Print(message, "CountdownFlare");
}