using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace CountdownFlare.Reading;

/// <summary>
/// 不具合を調べるための記録。直近の分だけを、決まった大きさの配列に持つ。
/// 誰がカウントを始めたかなど、人に関わる情報は残さない。
/// </summary>
internal sealed class CountLog
{
    private const int Capacity = 16_000;

    private readonly Entry[] entries = new Entry[Capacity];
    private int written;

    private readonly record struct Entry(double TimeMs, string What, SeenCount Seen, float Ours);

    public void Add(double nowMs, string what, in SeenCount seen = default, float ours = 0f) => entries[written++ % Capacity] = new Entry(nowMs, what, seen, ours);

    public int Save(string path, string header)
    {
        var text = new StringBuilder();
        text.AppendLine(header);
        text.AppendLine("time\twhat\tactive\tleft\tbefore\tshowing\tours");
        var count = Math.Min(written, Capacity);
        for (var i = written - count; i < written; i++)
        {
            var (time, what, seen, ours) = entries[i % Capacity];
            text.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{time / 1000:0.0000}\t{what}\t{seen.Active}\t{seen.Left:0.0000}\t{seen.Before:0.0000}\t{seen.Showing}\t{ours:0.0000}"));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        return count;
    }
}