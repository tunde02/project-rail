using System.Globalization;

namespace DesktopRail.Core;

/// <summary>
/// 그룹별 입력 수를 1분 단위로 묶는다(개발용 입력 기록, docs/PHASE1_TECH.md 6절).
/// 키 내용은 받지 않고 그룹별 개수만 다룬다.
/// </summary>
public sealed class InputMinuteLog
{
    public const string CsvHeader = "minute,group1,group2,group3,group4";

    private DateTime? _minute;
    private readonly int[] _counts = new int[4];

    /// <summary>
    /// now가 속한 분에 입력 수를 더한다. 분이 바뀌었으면 끝난 분의 기록을 돌려준다(입력이 없던 분은 null).
    /// </summary>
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

    /// <summary>지금 분을 강제로 끝낸다(종료 시). 입력이 없었으면 null.</summary>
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
