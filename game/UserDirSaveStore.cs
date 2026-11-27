using System;
using System.IO;
using System.Text;
using DesktopRail.Core.Persistence;

namespace DesktopRail.Game;

/// <summary>
/// 로컬 디렉터리(user:// 또는 --save-dir) 기반 원자적 파일 저장소(docs/PHASE3D_TECH.md 4.1절).
/// 메인 스레드 자동 저장과 리스너 스레드 OS 종료 폴백 저장이 겹치지 않도록 lock으로 직렬화한다.
/// </summary>
public sealed class UserDirSaveStore : ISaveStore
{
    private readonly string _baseDir;
    private readonly object _ioLock = new();

    public UserDirSaveStore(string baseDir)
    {
        if (string.IsNullOrWhiteSpace(baseDir))
            throw new ArgumentException("Save directory must not be empty.", nameof(baseDir));
        _baseDir = baseDir;
    }

    public string BaseDirectory => _baseDir;

    private string FullPath(string name) => Path.Combine(_baseDir, name);

    public bool Exists(string name)
    {
        lock (_ioLock)
            return File.Exists(FullPath(name));
    }

    public string? ReadText(string name)
    {
        lock (_ioLock)
        {
            string path = FullPath(name);
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }
    }

    public void WriteAtomic(string name, string text)
    {
        lock (_ioLock)
        {
            Directory.CreateDirectory(_baseDir);
            string target = FullPath(name);
            string tmp = target + ".tmp";
            string bak = target + ".bak";

            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var sw = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
            {
                sw.Write(text);
                sw.Flush();
                fs.Flush(true);
            }

            if (File.Exists(target))
                File.Replace(tmp, target, bak, ignoreMetadataErrors: true);
            else
                File.Move(tmp, target);
        }
    }

    public void Quarantine(string name, string newName)
    {
        lock (_ioLock)
        {
            string src = FullPath(name);
            if (!File.Exists(src)) return;
            string dst = FullPath(newName);
            File.Move(src, dst, overwrite: true);
        }
    }
}
