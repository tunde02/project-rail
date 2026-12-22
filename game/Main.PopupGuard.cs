using System;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 통일 별도 팝업(객실 내부 UI · 비강제 컷신 · 자원/열차 4탭 허브 팝업) 포커스 및 외부/타 앱 이탈 닫기 코디네이터.
/// - 오프닝·강제 컷신(_cutscene.IsForcedActive)은 오너 결정(2026-12-22)에 따라 외부 클릭·타 앱 전환 닫기 예외.
/// - Windows 포그라운드 잠금으로 SetForegroundWindow가 거부된 경우, 실제로 포커스를 얻은 적(_modalFocusWasOurs)이 있을 때만
///   타 앱 이탈로 닫아 시작 직후 자동 닫힘을 방지한다.
/// - 메모 텍스트 입력(_isTextInputFocused)이 활성화된 동안에는 Main.Todo.cs가 포커스를 전담하므로 간섭하지 않는다.
/// </summary>
public partial class Main
{
    private const double ModalForegroundGraceSec = 0.25;

    private enum ModalKind { None, RoomDetail, NonForcedCutscene, ExpandedPopup }

    private ModalKind _trackedModal;
    private IntPtr _modalPrevForeground;
    private double _modalEnteredAt;
    private bool _modalFocusWasOurs;

    private ModalKind GetActiveDismissibleModal()
    {
        if (IsRoomDetailOpen)
            return ModalKind.RoomDetail;
        if (_cutscene.IsActive)
            return _cutscene.IsForcedActive ? ModalKind.None : ModalKind.NonForcedCutscene;
        if (_state is DockState.Docked or DockState.Expanded && IsPanelExpandedView)
            return ModalKind.ExpandedPopup;
        return ModalKind.None;
    }

    private bool HasAnyModalPopup =>
        IsRoomDetailOpen
        || _cutscene.IsActive
        || (_state is DockState.Docked or DockState.Expanded && IsPanelExpandedView);

    private void EnterModalFocus(ModalKind kind)
    {
        _trackedModal = kind;
        _modalEnteredAt = _clock.Elapsed.TotalSeconds;
        IntPtr fg = WindowStyles.GetForegroundWindow();
        bool alreadyOurs = WindowStyles.IsWindowInCurrentProcess(fg);
        _modalPrevForeground = alreadyOurs ? IntPtr.Zero : fg;

        bool granted = alreadyOurs || WindowStyles.SetForeground(NativeHandle());
        _modalFocusWasOurs = alreadyOurs || granted || WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow());
    }

    private void ExitModalFocus(bool restoreForeground)
    {
        IntPtr prev = _modalPrevForeground;
        _trackedModal = ModalKind.None;
        _modalPrevForeground = IntPtr.Zero;
        _modalFocusWasOurs = false;

        if (!restoreForeground) return;
        IntPtr hwnd = NativeHandle();
        if (WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow()))
        {
            if (!(WindowStyles.IsValidForegroundTarget(prev) && WindowStyles.SetForeground(prev)))
                WindowStyles.ReleaseForeground(hwnd);
        }
    }

    private void DismissActiveModal(ModalKind kind, bool restoreForeground)
    {
        switch (kind)
        {
            case ModalKind.RoomDetail:
                CloseRoomDetail();
                break;
            case ModalKind.NonForcedCutscene:
                OnCutsceneLater();
                break;
            case ModalKind.ExpandedPopup:
                OnExpandedPanelCloseLeft();
                break;
        }
        if (GetActiveDismissibleModal() == ModalKind.None)
            ExitModalFocus(restoreForeground);
    }

    /// <summary>매 프레임 호출: 모달 진입/이탈 추적 및 다른 앱 클릭(포그라운드 이탈) 시 즉시 닫기.</summary>
    private void UpdateModalPopupGuard()
    {
        // 스모크 테스트·캡처 실행 및 메모 직접 입력 중에는 자동 닫기를 하지 않는다.
        if (_activeSmokeScenario is not null || _devShot is not null || _devCaptureTimes is not null || _isTextInputFocused)
            return;

        ModalKind current = GetActiveDismissibleModal();
        if (current == ModalKind.None)
        {
            if (_trackedModal != ModalKind.None)
                ExitModalFocus(restoreForeground: true);
            return;
        }

        if (current != _trackedModal)
        {
            if (_trackedModal == ModalKind.None)
                EnterModalFocus(current);
            else
            {
                _trackedModal = current;
                _modalEnteredAt = _clock.Elapsed.TotalSeconds;
                if (WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow()))
                    _modalFocusWasOurs = true;
            }
            return;
        }

        bool isOursNow = WindowStyles.IsWindowInCurrentProcess(WindowStyles.GetForegroundWindow());
        if (!_modalFocusWasOurs)
        {
            if (isOursNow) _modalFocusWasOurs = true;
            return;
        }

        if (_clock.Elapsed.TotalSeconds - _modalEnteredAt < ModalForegroundGraceSec)
            return;

        if (!isOursNow)
            DismissActiveModal(current, restoreForeground: false);
    }

    /// <summary>Esc 키로 최상위 닫기 가능 팝업을 닫는다. 소비했으면 true.</summary>
    private bool HandleModalEscapeKey(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
            return false;
        ModalKind current = GetActiveDismissibleModal();
        if (current == ModalKind.None)
            return false;
        DismissActiveModal(current, restoreForeground: true);
        GetViewport().SetInputAsHandled();
        return true;
    }
}
