namespace DesktopRail.Core.Companion;

/// <summary>
/// 우측 도킹 슬롯 상호 배타 규칙(COMPANION_V2_TECH 6.4절, #17). 사운드 패널·메모 팝업·대화 말풍선(단위 ③의 퀘스트 팝업 포함)은
/// 한 번에 하나만 열린다. 매 프레임 각 팝업의 열림 여부를 받아, 이번 프레임에 새로 열린 쪽을 주인으로 삼고
/// 나머지 열린 팝업의 id를 닫을 목록으로 돌려준다. 같은 프레임에 둘 이상 새로 열리면 목록 뒤쪽(우선순위 높은 쪽)이 이긴다.
/// 팝업을 여는 곳마다 닫기 코드를 넣지 않고 한곳에서 판정하려고 상태 변화만 본다.
/// </summary>
public sealed class RightDockArbiter
{
    private readonly HashSet<string> _wasOpen = new(StringComparer.Ordinal);

    /// <summary>지금 슬롯을 차지한 팝업 id. 아무것도 안 열렸으면 null.</summary>
    public string? Owner { get; private set; }

    /// <param name="openStates">(id, 지금 열림 여부) 목록. 뒤쪽일수록 동시에 새로 열렸을 때 우선한다.</param>
    /// <returns>닫아야 할 팝업 id(없으면 빈 목록).</returns>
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
