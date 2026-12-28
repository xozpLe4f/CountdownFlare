using System;
using CountdownFlare.Drawing;

namespace CountdownFlare.Ui;

/// <summary>設定画面の上で動く見本。いつもは残り7秒から START までをくり返し、設定を変えたときは、違いが分かる場面から見せる。</summary>
internal sealed class StageSample
{
    /// <summary>数字や色の違いが分かる場面。1つの数字が入れ替わる少し前から見せる。</summary>
    public const float Numbers = 5.15f;

    /// <summary>START の違いが分かる場面。</summary>
    public const float BeforeStart = 1.2f;

    /// <summary>6秒より前の動きの違いが分かる場面。</summary>
    public const float Early = 8.15f;

    /// <summary>スライダーを止めたあと、いつもの繰り返しに戻るまでの時間。</summary>
    public const double ShortMs = 2600;

    private const float LoopFrom = 7.3f;
    private const float Tail = 2.4f;

    /// <summary>演出を選ぶ絵で、くり返しを始める秒数と、START が消えてから次に始まるまでの間。</summary>
    private const int CardFrom = 3;
    private const double CardRestMs = 400;

    private double playedMs;
    private double untilMs = double.NegativeInfinity;
    private float from;
    private int total = 15;

    /// <summary>演出を選ぶ絵の場面。短いカウントを、START が消えるまで流してくり返す。ms は、流し始めてからの時間。</summary>
    public static Scene? CardAt(Settings settings, double ms)
    {
        const double length = (CardFrom * 1000) + Scene.StartMs + CardRestMs;
        return Scene.At(CardFrom, CardFrom - (float)(ms % length / 1000), SceneOptions.Of(settings) with { From = Settings.MaxFrom });
    }

    /// <summary>残り left 秒の場面から見せる。lasting を過ぎたら、いつもの繰り返しに戻る。</summary>
    public void Play(float left, double nowMs, double lasting = double.PositiveInfinity)
    {
        (from, playedMs, untilMs) = (left, nowMs, nowMs + lasting);

        // 残りの割合を出す演出が不自然にならないよう、よくある長さのカウントとして見せる。
        total = left > 15f ? 30 : 15;
    }

    /// <summary>いつもの繰り返しの、始めから見せる。</summary>
    public void Restart(Settings settings, double nowMs) => Play(Math.Min(settings.From, LoopFrom - 0.3f) + 0.3f, nowMs);

    public float LeftAt(double nowMs) => from - (float)((nowMs - playedMs) / 1000);

    public Scene? Now(Settings settings, double nowMs)
    {
        if (nowMs > untilMs || LeftAt(nowMs) < -Tail) Restart(settings, nowMs);
        return Scene.At(total, LeftAt(nowMs), SceneOptions.Of(settings));
    }
}
