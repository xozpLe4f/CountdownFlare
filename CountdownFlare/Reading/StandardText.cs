using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
using Lumina.Text.ReadOnly;

namespace CountdownFlare.Reading;

internal enum CountMessage
{
    /// <summary>カウントとは関係のない文章。</summary>
    None,

    /// <summary>「戦闘開始まで○秒!」</summary>
    Coming,

    /// <summary>「戦闘開始!」</summary>
    Begun,
}

/// <summary>
/// 画面の上のほうに出る文章が、カウントのものかを見分ける。
/// 文章はゲームのデータから取るので、どの言語でも同じように働く。
/// </summary>
internal sealed class CountMessages(IEnumerable<string> comings, IEnumerable<string> beginnings)
{
    private static readonly uint[] ComingRows = [5260, 5261, 5263];
    private static readonly uint[] BegunRows = [5256, 5264];

    /// <summary>秒数より前の文章。短すぎるものは、ほかの文章と間違えるので使わない。</summary>
    private readonly string[] comings = [.. comings.Select(Tidy).Where(t => t.Length >= 4).Distinct()];
    private readonly string[] beginnings = [.. beginnings.Select(Tidy).Where(t => t.Length > 0).Distinct()];

    /// <summary>見分けられる文章の数。0 なら、何も隠せない。</summary>
    public int Count => comings.Length + beginnings.Length;

    public static CountMessages Load(IDataManager data)
    {
        var sheet = data.GetExcelSheet<LogMessage>();
        return new CountMessages(ComingRows.Select(row => Opening(sheet.GetRow(row).Text)), BegunRows.Select(row => sheet.GetRow(row).Text.ExtractText()));
    }

    /// <summary>数字などが入る前までの、決まった文字。</summary>
    public static string Opening(ReadOnlySeString text)
    {
        foreach (var payload in text) return payload.Type == ReadOnlySePayloadType.Text ? payload.ToString() : string.Empty;
        return string.Empty;
    }

    public CountMessage Of(string text)
    {
        text = Tidy(text);
        if (text.Length == 0) return CountMessage.None;
        if (beginnings.Contains(text)) return CountMessage.Begun;
        return text.Any(char.IsDigit) && comings.Any(c => text.StartsWith(c, StringComparison.Ordinal)) ? CountMessage.Coming : CountMessage.None;
    }

    /// <summary>空白と改行の違いを無視する。</summary>
    private static string Tidy(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
}

/// <summary>
/// カウントの「戦闘開始まで○秒!」と「戦闘開始!」を隠す。同じ部品がほかのお知らせにも使われるので、文章を見て、カウントのものだけを隠す。
/// wanted は、今その文章を隠してよいか。onHidden は、隠したときに呼ぶ。
/// </summary>
internal sealed unsafe class StandardText : IDisposable
{
    private const string Name = "_WideText";

    private readonly IAddonLifecycle lifecycle;
    private readonly IGameGui gui;
    private readonly IPluginLog log;
    private readonly CountMessages messages;
    private readonly Func<CountMessage, bool> wanted;
    private readonly Action<CountMessage> onHidden;

    /// <summary>自分が隠した部品。</summary>
    private nint hidden;

    public StandardText(IAddonLifecycle lifecycle, IGameGui gui, IPluginLog log, CountMessages messages, Func<CountMessage, bool> wanted, Action<CountMessage> onHidden)
    {
        (this.lifecycle, this.gui, this.log, this.messages, this.wanted, this.onHidden) = (lifecycle, gui, log, messages, wanted, onHidden);
        lifecycle.RegisterListener(AddonEvent.PreDraw, Name, OnDraw);
        lifecycle.RegisterListener(AddonEvent.PreFinalize, Name, OnGone);
    }

    /// <summary>隠したあとに別の文章に変わっていたら、出し直す。ほかのお知らせまで消さないため。毎フレーム呼ぶ。</summary>
    public void Check()
    {
        if (hidden == 0) return;
        if (gui.GetAddonByName(Name).Address != hidden)
        {
            hidden = 0;
            return;
        }

        var addon = (AtkUnitBase*)hidden;
        var text = Read(addon);
        if (text.Length == 0 || messages.Of(text) != CountMessage.None) return;
        addon->IsVisible = true;
        hidden = 0;
    }

    public void Dispose()
    {
        lifecycle.UnregisterListener(OnDraw);
        lifecycle.UnregisterListener(OnGone);
        hidden = 0;
    }

    /// <summary>部品の中の文字をつなげたもの。</summary>
    private static string Read(AtkUnitBase* addon)
    {
        var text = string.Empty;
        for (var i = 0; i < addon->UldManager.NodeListCount; i++)
        {
            var node = addon->UldManager.NodeList[i];
            if (node == null || node->Type != NodeType.Text) continue;
            text += new ReadOnlySeStringSpan(((AtkTextNode*)node)->NodeText.AsSpan()).ExtractText();
        }

        return text;
    }

    /// <summary>描く直前に見分けて、カウントの文章なら、描かれる前に隠す。</summary>
    private void OnDraw(AddonEvent type, AddonArgs args)
    {
        try
        {
            var addon = (AtkUnitBase*)args.Addon.Address;
            if (addon == null || !addon->IsVisible) return;
            var message = messages.Of(Read(addon));
            if (message == CountMessage.None || !wanted(message)) return;
            addon->IsVisible = false;
            hidden = args.Addon.Address;
            onHidden(message);
        }
        catch (Exception ex)
        {
            log.Error(ex, "Could not hide the text of the standard countdown");
        }
    }

    private void OnGone(AddonEvent type, AddonArgs args)
    {
        if (args.Addon.Address == hidden) hidden = 0;
    }
}
