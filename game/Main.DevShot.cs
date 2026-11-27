using System;
using System.IO;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 개발용 화면 캡처(--dev-story 전용): 마우스 입력 없이 장면까지 진행한 뒤 창 화면을 PNG로 저장하고 종료한다.
/// - --dev-shot=tuner: 0구간 28정차(사연 4 완료)로 점프 → 구역 상세(공방) 조율 장치 카드
/// - --dev-shot=party: 조율 실행 → 「기쁨」 클라이맥스 컷신 마지막 줄(파티 공개 후)
/// - --dev-shot-out=경로.png: 저장 경로(기본 user://shots/{이름}.png)
/// </summary>
public partial class Main
{
    private string? _devShot;
    private string? _devShotOut;
    private int _devShotStep;
    private double _devShotAt;

    private void InitDevShot(string[] userArgs)
    {
        if (!_devStoryMode) return;
        foreach (string arg in userArgs)
        {
            if (arg.StartsWith("--dev-shot=", StringComparison.Ordinal))
                _devShot = arg["--dev-shot=".Length..];
            else if (arg.StartsWith("--dev-shot-out=", StringComparison.Ordinal))
                _devShotOut = arg["--dev-shot-out=".Length..];
        }
    }

    private void UpdateDevShot()
    {
        if (_devShot is null) return;
        double now = _clock.Elapsed.TotalSeconds;
        if (now < _devShotAt) return;

        switch (_devShotStep)
        {
            case 0:
                _devShotAt = now + 1.5;
                break;
            case 1:
                if (_cutscene.IsActive) _cutscene.CloseWithoutComplete();
                _preCutsceneState = null;
                DevJumps.JumpToSectionClimaxReady(_session);
                while (Story.TryPeekCutscene(out var cut) && cut is not null)
                    _session.CompleteCutscene(cut.SourceId);
                while (Story.TryPeekBubble(out var bubble) && bubble is not null)
                    _session.AcknowledgeBubble(bubble.EntryId);
                if (_devShot == "party")
                {
                    _session.TryUnlockCurrentEmotion();
                    var state = EmotionTunerPanel.Evaluate(Story, Sim);
                    if (EmotionTunerPanel.FindPendingClimax(Story, state) is { } climax)
                    {
                        OpenCutscene(climax, isReplay: false);
                        _cutscene.DevJumpToLine(climax.Lines.Count - 1);
                    }
                }
                else
                {
                    SwitchToInteriorView();
                }
                _devShotAt = now + 2.5;
                break;
            case 2:
                string path = _devShotOut ?? ProjectSettings.GlobalizePath($"user://shots/{_devShot}.png");
                // 파일 이름만 받으면(--dev-shot-out=shot.png) 디렉터리가 빈 문자열이다(교차 검토 L2).
                string? dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var err = GetViewport().GetTexture().GetImage().SavePng(path);
                GD.Print($"dev-shot: {_devShot} -> {path} ({err})");
                Quit(save: false);
                break;
        }
        _devShotStep++;
    }
}
