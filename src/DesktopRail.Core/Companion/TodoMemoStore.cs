using System.Globalization;
using System.Text;

namespace DesktopRail.Core.Companion;

public enum TodoAddResult
{
    Added,
    EmptyText,
    Full,
}

public static class TodoMemoStore
{
    public const int MaxItems = 10;
    public const int MaxTextLength = 28;

     public static string SanitizeText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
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

     public static TodoItemSnapshot? FindIncomplete(IReadOnlyList<TodoItemSnapshot> items, string? id) =>
        id is null ? null : items.FirstOrDefault(x => x.Id == id && !x.IsCompleted);

     public static TodoItemSnapshot? FirstIncomplete(IReadOnlyList<TodoItemSnapshot> items) =>
        items.FirstOrDefault(x => !x.IsCompleted);
}
