// 전역 키보드 감지 확인 도구 (docs/PHASE1_TECH.md 3절).
//
//   dotnet run --project tools/KeyProbe              # 30초 동안 그룹별 입력 수를 1초마다 출력
//   dotnet run --project tools/KeyProbe -- 10        # 10초
//   dotnet run --project tools/KeyProbe -- --selftest
//
// --selftest: 어떤 앱에도 영향이 없는 F13 키를 가상으로 눌러, 이 콘솔에 포커스가 없어도
// 그룹 4로 세는지와 자동 반복이 걸러지는지 확인한다. 기대값: 그룹 4 = 2.
using System.Runtime.InteropServices;
using DesktopRail.Core;
using DesktopRail.Windows;

var counter = new StrokeCounter();
using var listener = new DesktopListener(counter);
listener.Start();

if (args.Contains("--selftest"))
{
    const byte vkF13 = 0x7C, scF13 = 0x64;
    const uint keyUp = 0x0002;
    Thread.Sleep(300);
    keybd_event(vkF13, scF13, 0, 0);     // 누름 → 1타
    keybd_event(vkF13, scF13, 0, 0);     // 떼기 전에 다시 누름(자동 반복과 같다) → 세지 않음
    keybd_event(vkF13, scF13, keyUp, 0); // 뗌
    keybd_event(vkF13, scF13, 0, 0);     // 다시 누름 → 2타
    keybd_event(vkF13, scF13, keyUp, 0);
    Thread.Sleep(500);
    var got = counter.Drain();
    Console.WriteLine($"selftest group1..4 = {string.Join(",", got)}");
    bool ok = got[0] == 0 && got[1] == 0 && got[2] == 0 && got[3] == 2;
    Console.WriteLine(ok ? "PASS" : "FAIL");
    return ok ? 0 : 1;
}

int seconds = args.Length > 0 && int.TryParse(args[0], out var s) ? s : 30;
var total = new int[4];
Console.WriteLine($"{seconds}초 동안 그룹별 입력 수를 셉니다. 다른 창에서 타이핑해 보세요.");
for (int i = 0; i < seconds; i++)
{
    Thread.Sleep(1000);
    var d = counter.Drain();
    for (int g = 0; g < 4; g++) total[g] += d[g];
    Console.WriteLine($"{i + 1,3}s  +[{string.Join(",", d)}]  누적 [{string.Join(",", total)}]");
}
return 0;

[DllImport("user32.dll")]
static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, nuint dwExtraInfo);
