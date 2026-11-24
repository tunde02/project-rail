namespace DesktopRail.Core;

/// <summary>키보드 4그룹과 매칭된 열차 구역 (GDD 4.1).</summary>
public enum KeyGroup
{
    /// <summary>어느 그룹에도 세지 않는 키(수식 키, 한/영 등).</summary>
    None = 0,
    /// <summary>그룹 1: 두벌식 자음 자리 → 연료실.</summary>
    Fuel = 1,
    /// <summary>그룹 2: 두벌식 모음 자리 → 기관실.</summary>
    Engine = 2,
    /// <summary>그룹 3: Space·Enter·방향키 등 제어 키 → 여관/객차.</summary>
    Inn = 3,
    /// <summary>그룹 4: 숫자·기호·기능 키와 그 밖의 키 → 공방.</summary>
    Workshop = 4,
}
