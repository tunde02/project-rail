using System.Globalization;
using System.Text;

namespace DesktopRail.Core.Companion;

/// <summary>메모 추가 실패 이유.</summary>
public enum TodoAddResult
{
    Added,
    EmptyText,
    Full,
}

/// <summary>
/// 간이 메모(To-Do) 순수 로직(COMPANION_V2_TECH 5.1절). 상태는 CompanionStateSnapshot.TodoItems 한 곳에 두고,
/// 이 클래스는 새 목록을 돌려주는 함수만 가진다(GameSession이 단일 증가 지점에서 통계를 올린다).
/// </summary>
public static class TodoMemoStore
{
    public const int MaxItems = 10;
    public const int MaxTextLength = 28;

    /// <summary>개행·제어문자를 지우고 앞뒤 공백을 자른 뒤 28자(문자 요소 기준)로 자른다.</summary>
    public static string SanitizeText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            // 개행·탭은 공백 하나로 바꾸고 연속 공백은 하나로 줄인다
            if (c is '\r' or '\n' or '\t' or '\u2028' or '\u2029' || char.IsWhiteSpace(c))
            {
                if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                continue;
            }
            if (char.IsControl(c)) continue;
            sb.Append(c);
        }
        string trimmed = sb.ToString().Trim();
        var info = new StringInfo(trimmed);
        if (info.LengthInTextElements > MaxTextLength)
            trimmed = info.SubstringByTextElements(0, MaxTextLength).TrimEnd();
        return trimmed;
    }

    /// <summary>세이브에서 읽은 메모 목록을 정규화한다(8.2절 4항: 5개·28자·제어문자·중복 Id·빈 글).</summary>
    public static List<TodoItemSnapshot> SanitizeItems(List<TodoItemSnapshot>? items)
    {
        var result = new List<TodoItemSnapshot>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var it in items ?? new())
        {
            if (it is null || string.IsNullOrWhiteSpace(it.Id)) continue;
            string id = it.Id.Trim();
            if (id.Length > 64 || !seen.Add(id)) continue;
            string text = SanitizeText(it.Text);
            if (text.Length == 0) continue;
            result.Add(it with
            {
                Id = id,
                Text = text,
                WasEverCompleted = it.WasEverCompleted || it.IsCompleted,
            });
            if (result.Count >= MaxItems) break;
        }
        return result;
    }

    public static TodoAddResult TryAdd(
        IReadOnlyList<TodoItemSnapshot> items, string? text, DateTimeOffset utcNow,
        out List<TodoItemSnapshot> next, out TodoItemSnapshot? added)
    {
        next = items.ToList();
        added = null;
        string clean = SanitizeText(text);
        if (clean.Length == 0) return TodoAddResult.EmptyText;
        if (items.Count >= MaxItems) return TodoAddResult.Full;

        string id;
        do id = "todo_" + Guid.NewGuid().ToString("N")[..10];
        while (items.Any(x => x.Id == id));

        added = new TodoItemSnapshot(id, clean, false, false, utcNow);
        next.Add(added);
        return TodoAddResult.Added;
    }

    /// <summary>
    /// 완료 상태를 바꾼다. 처음 완료되는 경우에만 firstCompletion=true(통계·마일스톤은 이때만 올린다, #18).
    /// </summary>
    public static bool TrySetCompleted(
        IReadOnlyList<TodoItemSnapshot> items, string id, bool completed,
        out List<TodoItemSnapshot> next, out bool firstCompletion)
    {
        next = items.ToList();
        firstCompletion = false;
        int idx = next.FindIndex(x => x.Id == id);
        if (idx < 0) return false;
        var it = next[idx];
        if (it.IsCompleted == completed) return false;
        firstCompletion = completed && !it.WasEverCompleted;
        next[idx] = it with { IsCompleted = completed, WasEverCompleted = it.WasEverCompleted || completed };
        return true;
    }

    public static bool TryRemove(IReadOnlyList<TodoItemSnapshot> items, string id, out List<TodoItemSnapshot> next)
    {
        next = items.Where(x => x.Id != id).ToList();
        return next.Count != items.Count;
    }

    public static bool TryClearCompleted(IReadOnlyList<TodoItemSnapshot> items, out List<TodoItemSnapshot> next)
    {
        next = items.Where(x => !x.IsCompleted).ToList();
        return next.Count != items.Count;
    }

    /// <summary>id 항목이 아직 미완료로 남아 있으면 그 항목.</summary>
    public static TodoItemSnapshot? FindIncomplete(IReadOnlyList<TodoItemSnapshot> items, string? id) =>
        id is null ? null : items.FirstOrDefault(x => x.Id == id && !x.IsCompleted);

    /// <summary>가장 먼저 추가된 미완료 항목.</summary>
    public static TodoItemSnapshot? FirstIncomplete(IReadOnlyList<TodoItemSnapshot> items) =>
        items.FirstOrDefault(x => !x.IsCompleted);
}
