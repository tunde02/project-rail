namespace DesktopRail.Core.Persistence;

public interface ISaveStore
{
    bool Exists(string name);
    string? ReadText(string name);
    void WriteAtomic(string name, string text);
    void Quarantine(string name, string newName);
}
