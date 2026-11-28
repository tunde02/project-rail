using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 입력 처리: 휠클릭 뷰 순환, 최소화/중간 뷰 격리 입력, 구역 상세(2D Pan & Zoom) 및 배경 우클릭 뷰 메뉴.
/// 상시 HUD·배지·말풍선·컷신·확장 5탭 크롬·일지·승무원·자원·도감 입력은 모두 Control 장면이 전담한다.
/// </summary>
public partial class Main
{
    public override void _UnhandledInput(InputEvent e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        if (e is InputEventMouseButton { Pressed: true })
            _tooltip.Hide();

        // 휠클릭: 4단계 순환(일반 → 확대 → 최소화 → 중간 → 일반). 드래그 중이면 무시(V1_V2_TECH 3.5절, 검토 #9).
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Middle })
        {
            CycleViewByMiddleClick();
            return;
        }

        // 최소화·중간 뷰: 맨 앞에서 전용 입력으로 격리해 일반/확장/외부 뷰 유령 클릭을 원천 차단한다(검토 #2·#3).
        if (_state is DockState.Collapsed or DockState.Medium)
        {
            HandleCompactWindowInput(e);
            return;
        }

        // Phase 3D-2(4.6절 3번): 사운드 슬라이더 패널이 열려 있을 때 패널 밖 클릭으로 닫기(백드롭 없이)
        if (_soundPanel is { IsOpen: true } && e is InputEventMouseButton { Pressed: true } spMb
            && !_soundPanel.GetGlobalRect().HasPoint(spMb.Position))
        {
            _soundPanel.Close();
            if (spMb.ButtonIndex == MouseButton.Left)
                return;
        }

        // 1. 컷신 오버레이 활성 시(UI-06 Control이 카드/버튼/무대 입력 전담): 뒤 UI 오작동 방지
        if (_cutscene.IsActive)
            return;

        // 2. 구역 상세 탭 2D Pan & Zoom + 감정 조율 카드 입력(UI-09 전환 전까지 유지)
        if (_state == DockState.Expanded && _view == ActiveView.InteriorView)
        {
            if (HandleTunerInput(e, now))
                return;
            if (_interior.HandleInput(e, _expandedContentRect, Sim, now, _scale))
            {
                QueueRedraw();
                return;
            }
        }

        if (e is not InputEventMouseButton { Pressed: true } mb) return;
        if (_devDiag)
        {
            GD.Print($"click {mb.ButtonIndex} at {mb.Position} state={_state} view={_view} cut={_cutscene.IsActive} {WindowStyles.Describe(NativeHandle())}");
            GetTree().CreateTimer(0.5).Timeout += () => GD.Print($"after click 0.5s: state={_state} {WindowStyles.Describe(NativeHandle())}");
        }

        // 3. 배경 우클릭으로 뷰 컨텍스트 메뉴 열기
        if (mb.ButtonIndex == MouseButton.Right)
        {
            ShowViewContextMenu();
        }
    }

    private void ShowStatusToast(string text, double now, double durationSeconds = 4.0)
    {
        _statusToastText = text;
        _statusToastUntil = now + durationSeconds;
    }

    private void ShowViewContextMenu() => ShowContextPopup(_viewMenu);
}
