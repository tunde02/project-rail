using System;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>사운드 패널 열기·닫기와 오디오·오르골 설정 반영(Main.ControlUi.cs에서 분리, 동작 변경 없음).</summary>
public partial class Main
{
    private void ToggleSoundPanel()
    {
        if (_soundPanel is null || _session is null || _cutscene.IsActive || _state is DockState.Collapsed or DockState.Medium) return;
        if (_soundPanel.IsOpen)
            _soundPanel.Close();
        else
        {
            _soundPanel.SnapMusicCursorToSelected(_session.CompanionSettings.SelectedTrackId);
            _soundPanel.SyncMusicBox(
                _session.IsCompanionUnlocked,
                _session.CompanionSettings.UnlockedTrackIds,
                _session.CompanionSettings.SelectedTrackId,
                Sim.Coins);
            _soundPanel.Open(_session.AudioSettings);
            UpdateControlUiLayout(0f);
        }
    }

    private void OnSoundPanelPreviewed(AudioSettingsSnapshot settings) =>
        ApplyAudioSettingsFromUi(settings, commit: false);

    private void OnSoundPanelCommitted(AudioSettingsSnapshot settings) =>
        ApplyAudioSettingsFromUi(settings, commit: true);

    private void OnMusicTrackSelected(string? trackId)
    {
        if (_session is null) return;
        if (_session.SelectMusicTrack(trackId))
        {
            _audio?.RefreshActiveBgm();
            AudioController.TryPlaySfx("ui_click");
            string name = DesktopRail.Core.Companion.MusicBoxCatalog.FindById(trackId)?.Title ?? "기본 구간 BGM";
            ShowStatusToast($"오르골 재생: {name}", _clock.Elapsed.TotalSeconds, 3.0);
        }
    }

    private void OnMusicTrackPurchaseRequested(string trackId)
    {
        if (_session is null) return;
        if (_session.TryPurchaseMusicTrack(trackId, out string? failReason))
        {
            _audio?.RefreshActiveBgm();
            AudioController.TryPlaySfx("unlock");
            string name = DesktopRail.Core.Companion.MusicBoxCatalog.FindById(trackId)?.Title ?? trackId;
            ShowStatusToast($"★ 오르골 악보 구매: {name} (잔액 {Sim.Coins:N0} 금화)", _clock.Elapsed.TotalSeconds, 4.5);
        }
        else
        {
            AudioController.TryPlaySfx("denied");
            ShowStatusToast($"⚠ {failReason ?? "구매할 수 없습니다."}", _clock.Elapsed.TotalSeconds, 3.5);
        }
    }
}
