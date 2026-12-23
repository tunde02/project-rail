namespace DesktopRail.Core.Companion;

public sealed class RightDockArbiter
{
    private readonly HashSet<string> _wasOpen = new(StringComparer.Ordinal);

     public string? Owner { get; private set; }

      public IReadOnlyList<string> Update(IReadOnlyList<(string Id, bool Open)> openStates)
    {
        string? newlyOpened = null;
        foreach (var (id, open) in openStates)
        {
            if (open && !_wasOpen.Contains(id))
                newlyOpened = id;
        }

        if (newlyOpened is not null)
        {
            Owner = newlyOpened;
        }
        else if (Owner is null || !IsOpen(openStates, Owner))
        {
            Owner = null;
            foreach (var (id, open) in openStates)
            {
                if (open) { Owner = id; break; }
            }
        }

        var toClose = new List<string>();
        _wasOpen.Clear();
        foreach (var (id, open) in openStates)
        {
            if (!open) continue;
            if (id == Owner) _wasOpen.Add(id);
            else toClose.Add(id);
        }
        return toClose;
    }

    public void Reset()
    {
        _wasOpen.Clear();
        Owner = null;
    }

    private static bool IsOpen(IReadOnlyList<(string Id, bool Open)> openStates, string id)
    {
        foreach (var (sid, open) in openStates)
        {
            if (sid == id) return open;
        }
        return false;
    }
}
