namespace DesktopRail.Core.Persistence;

/// <summary>
/// 파일 시스템 추상화 경계(docs/PHASE3D_TECH.md 4.1절, C1).
/// 게임 계층은 UserDirSaveStore, 테스트는 InMemorySaveStore로 구현해 복구 정책을 xUnit으로 검증한다.
/// </summary>
public interface ISaveStore
{
    bool Exists(string name);
    string? ReadText(string name);
    void WriteAtomic(string name, string text);
    void Quarantine(string name, string newName);
}
