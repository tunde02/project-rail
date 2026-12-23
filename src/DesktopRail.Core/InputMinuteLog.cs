using System.Globalization;

namespace DesktopRail.Core;

public sealed class InputMinuteLog
{
    public const string CsvHeader = "minute,group1,group2,group3,group4";

    private DateTime? _minute;
    private readonly int[] _counts = new int[4];

       public MinuteRecord? Add(int[] strokes, DateTime now)
    {
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, now.Kind);
        MinuteRecord? done = null;
        if (_minute is { } current && minute != current)
            done = Flush();
        _minute ??= minute;
        for (int i = 0; i < 4; i++)
            _counts[i] += strokes[i];
        return done;
    }

     public MinuteRecord? Flush()
    {
        if (_minute is not { } minute) return null;
        var record = new MinuteRecord(minute, _counts[0], _counts[1], _counts[2], _counts[3]);
        Array.Clear(_counts);
        _minute = null;
        return record.Total == 0 ? null : record;
    }
}

public readonly record struct MinuteRecord(DateTime Minute, int Group1, int Group2, int Group3, int Group4)
{
    public int Total => Group1 + Group2 + Group3 + Group4;

    public string ToCsv() =>
        string.Create(CultureInfo.InvariantCulture, $"{Minute:yyyy-MM-ddTHH:mm},{Group1},{Group2},{Group3},{Group4}");
}
