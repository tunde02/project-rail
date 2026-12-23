using System;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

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

     private void UpdateModalPopupGuard()
    {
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
