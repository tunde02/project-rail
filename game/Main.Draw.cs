using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Mutex = System.Threading.Mutex;
using DesktopRail.Core;
using DesktopRail.Core.Codex;
using DesktopRail.Core.Dev;
using DesktopRail.Core.Story;
using DesktopRail.Windows;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 렌더링: 프레임·최소화 미니 탭·확장 크롬·HUD·배지·게이지.
/// </summary>
public partial class Main
{
    // ---- 렌더링 ----

    public override void _Draw()
    {
        PerfBeginDraw();
        DrawFrame();
        PerfEndDraw();
    }

    private void DrawFrame()
    {
        double now = _clock.Elapsed.TotalSeconds;
        _expandedHeaderToastDrawn = false;
        var brass = UiStyle.Brass;
        var dark = new Color(0.10f, 0.09f, 0.14f, 0.94f);

        if (_state == DockState.Collapsed)
        {
            DrawCollapsedMiniTab(brass, dark, now);
            return;
        }
        if (_state == DockState.Medium)
        {
            DrawMediumView(brass, dark, now);
            return;
        }

        var winVec = new Vector2(_winSize.X, _winSize.Y);

        // 1. 외부 주행 배경 (불투명)
        var fullViewport = new Rect2(Vector2.Zero, winVec);
        _exterior.Draw(this, fullViewport, Sim, _buffs, now, _scale);

        // 외부 주행 뷰에서 HUD 숨김(순수 풍경) 시: 비방해 말풍선 + 은은한 조작 힌트 + 호버 [◀ 패널] 버튼만 표시
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView && _hideHudInExterior)
        {
            _bubble.Draw(this, winVec, _exterior.TrainBounds, new Rect2(), panelCoversCenter: false, _scale);
            DrawDialogueBadge(now);
            DrawString(ThemeDB.FallbackFont, new Vector2(_winSize.X - Px(260), _winSize.Y - Px(10)),
                "우클릭: 뷰 메뉴  |  우상단 [◀ 패널]: 복귀",
                HorizontalAlignment.Right, Px(248), Fs(FontDp - 1), new Color(0.95f, 0.90f, 0.78f, 0.65f));
            DrawExteriorReturnButton();
            if (_devStoryMode && _devBtnRect.Size.X > 1f)
                DrawDevButton();
            return;
        }

        // 2. 컷신 오버레이 또는 확장 5탭 패널 (IsPanelExpandedView 가드 필수 — 3.4절 M1)
        if (_cutscene.IsActive)
        {
            _cutscene.Draw(this, winVec, _hudRect, _scale);
        }
        else if (_state == DockState.Expanded && IsPanelExpandedView)
        {
            DrawExpandedChrome(brass, dark, now);
        }

        // 3. 비방해 말풍선 (컷신 재생 중엔 숨김)
        if (!_cutscene.IsActive)
        {
            bool panelCoversCenter = _state == DockState.Expanded && IsPanelExpandedView;
            _bubble.Draw(this, winVec, _exterior.TrainBounds, _hudRect, panelCoversCenter, _scale, _expandedRect);
        }

        // 4. 컴팩트 HUD(숨김 상태 제외) + 알림/우체통 배지 + 외부 뷰 호버 복귀 버튼 + (--dev-story 전용) [DEV] 버튼
        if (_hudRect.Size.X > 1f)
            DrawCompactHud(brass, dark, now);
        DrawNotificationBadges(brass, now);
        if (!_cutscene.IsActive && _view == ActiveView.ExteriorView)
            DrawExteriorReturnButton();
        if (_devStoryMode && _devBtnRect.Size.X > 1f)
            DrawDevButton();

        DrawStatusOrErrorBanner(now);
        _tooltip.Draw(this, winVec, _scale);
    }

    private void DrawCollapsedMiniTab(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        int pendingCutscenes = Story.PendingCutsceneCount;
        int pendingDialogue = Story.PendingStoryDialogueCount;
        bool urgentAlert = pendingCutscenes > 0 || pendingDialogue > 0;
        int unreadDialogue = UnreadDialogueBadgeCount();
        bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
        int passiveCount = unreadDialogue + (hasOffline ? 1 : 0);
        bool hasAnyBadge = urgentAlert || passiveCount > 0;

        DrawRect(_hudRect, dark);

        float borderW = Mathf.Max(1f, Px(2));
        Color borderCol;
        if (urgentAlert)
        {
            // 3.5절: 스토리 대화·컷신 대기 시 1.8초 주기의 완만한 맥동(알파 0.65~1.0)
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
            borderCol = brass.Lerp(UiStyle.BrassBright, _collapsedHovered ? 1f : pulse);
            borderCol.A = _collapsedHovered ? 1f : (0.65f + 0.35f * pulse);
        }
        else
        {
            borderCol = _collapsedHovered ? UiStyle.BrassBright : brass;
        }
        DrawRect(_hudRect, borderCol, filled: false, width: borderW);

        // V2 2분할(V1_V2_TECH 4.1절, 검토 #11): 좌측 60dp 스펙트럼 + 구분선 + 우측 진행 막대·자원(긴급 알림 중에도 유지)
        float leftW = Mathf.Min(Px(60), _hudRect.Size.X * 0.45f);
        var leftRect = new Rect2(_hudRect.Position.X, _hudRect.Position.Y, leftW, _hudRect.Size.Y);
        float sepX = leftRect.End.X;
        DrawLine(new Vector2(sepX, _hudRect.Position.Y + Px(6)), new Vector2(sepX, _hudRect.End.Y - Px(6)),
            new Color(brass.R, brass.G, brass.B, 0.35f), Mathf.Max(1f, Px(1)));

        if (urgentAlert)
        {
            float pad = Px(6);
            float gaugeH = Mathf.Max(Px(16), leftRect.Size.Y - pad * 2f - Px(13));
            DrawGaugeBars(new Rect2(leftRect.Position.X + pad, leftRect.Position.Y + pad, leftRect.Size.X - pad * 2f, gaugeH), compact: true);

            string statusLabel = pendingDialogue > 0 ? "새 대화" : "새 장면";
            DrawString(font, new Vector2(leftRect.Position.X + Px(2), leftRect.End.Y - Px(5)), statusLabel,
                HorizontalAlignment.Center, leftRect.Size.X - Px(4), UiStyle.FontPx(8.5f, _scale, 7), UiStyle.BrassBright);
        }
        else
        {
            float pad = Px(7);
            DrawGaugeBars(new Rect2(leftRect.Position.X + pad, leftRect.Position.Y + pad, leftRect.Size.X - pad * 2f, leftRect.Size.Y - pad * 2f), compact: true);
        }

        // 우측 정보 영역(진행 막대 + 금화·톱니·연료, 검토 #10)
        float rightX = sepX + Px(6);
        float rightW = Mathf.Max(Px(40), _hudRect.End.X - rightX - Px(6));
        DrawCollapsedInfo(new Rect2(rightX, _hudRect.Position.Y + Px(6), rightW, _hudRect.Size.Y - Px(12)), hasAnyBadge, brass);

        // 우상단 알림 배지
        if (urgentAlert)
        {
            int urgentCount = Math.Max(1, pendingDialogue + pendingCutscenes);
            string badgeText = urgentCount > 9 ? "9+" : urgentCount.ToString();
            Vector2 badgeCenter = new(_hudRect.End.X - Px(10), _hudRect.Position.Y + Px(10));
            float badgeR = Px(9);
            DrawCircle(badgeCenter, badgeR, UiStyle.UnreadDot);
            DrawArc(badgeCenter, badgeR, 0f, Mathf.Tau, 18, UiStyle.BrassBright, Mathf.Max(1f, Px(1.1f)));
            DrawString(font, new Vector2(badgeCenter.X - badgeR, badgeCenter.Y + Px(3.5f)), badgeText,
                HorizontalAlignment.Center, badgeR * 2f, UiStyle.FontPx(8.5f, _scale, 7), new Color(0.08f, 0.06f, 0.10f));
        }
        else if (passiveCount > 0)
        {
            Vector2 dotCenter = new(_hudRect.End.X - Px(9), _hudRect.Position.Y + Px(9));
            float dotR = Px(6.5f);
            DrawCircle(dotCenter, dotR, UiStyle.AlertAmber);
            string passiveText = passiveCount > 9 ? "9+" : passiveCount.ToString();
            DrawString(font, new Vector2(dotCenter.X - dotR, dotCenter.Y + Px(3)), passiveText,
                HorizontalAlignment.Center, dotR * 2f, UiStyle.FontPx(7.5f, _scale, 6), new Color(0.08f, 0.06f, 0.10f));
        }
    }

    private void DrawCollapsedInfo(Rect2 area, bool hasAnyBadge, Color brass)
    {
        var font = ThemeDB.FallbackFont;
        int fs = UiStyle.FontPx(8.5f, _scale, 7);
        float badgeReserve = hasAnyBadge ? Px(18) : 0f;

        // 상단 행: 다음 역 진행 막대 + 상태/퍼센트
        string stateText;
        float progressRatio;
        Color fillColor;
        switch (Sim.MotionState)
        {
            case TrainMotionState.DockedAtStation:
                stateText = "정차";
                progressRatio = 1f;
                fillColor = UiStyle.BrassBright;
                break;
            case TrainMotionState.StayingAtStation:
                stateText = "머무름";
                progressRatio = 1f;
                fillColor = UiStyle.BrassBright;
                break;
            case TrainMotionState.StalledOutOfFuel:
                stateText = "연료 부족";
                progressRatio = (float)Sim.LegProgressRatio;
                fillColor = new Color(0.95f, 0.36f, 0.30f);
                break;
            default:
                int pct = Mathf.Clamp(Mathf.RoundToInt((float)(Sim.LegProgressRatio * 100.0)), 0, 100);
                stateText = $"{pct}%";
                progressRatio = (float)Sim.LegProgressRatio;
                fillColor = brass;
                break;
        }

        float topAvailW = Mathf.Max(Px(36), area.Size.X - badgeReserve);
        float labelW = Mathf.Min(Px(46), topAvailW * 0.45f);
        float barW = Mathf.Max(Px(24), topAvailW - labelW - Px(4));
        float barH = Px(6);
        float barY = area.Position.Y + Px(7);
        var barRect = new Rect2(area.Position.X, barY, barW, barH);
        DrawRect(barRect, new Color(0.18f, 0.16f, 0.24f, 0.95f));
        if (progressRatio > 0.001f)
            DrawRect(new Rect2(barRect.Position, new Vector2(barRect.Size.X * Mathf.Clamp(progressRatio, 0f, 1f), barRect.Size.Y)), fillColor);
        DrawRect(barRect, new Color(brass.R, brass.G, brass.B, 0.65f), filled: false, width: Mathf.Max(1f, Px(1)));

        DrawString(font, new Vector2(barRect.End.X + Px(4), barY + barH + Px(1)), stateText,
            HorizontalAlignment.Left, labelW, fs,
            Sim.MotionState == TrainMotionState.StalledOutOfFuel ? new Color(1f, 0.45f, 0.38f) : UiStyle.TextPrimary);

        // 하단 행: 금화 · 톱니 · 연료 %(기호 미사용 + 압축 숫자 포맷 + maxWidth, 검토 #10)
        string coinsStr = $"{ViewCycle.FormatCompactNumber(Sim.Coins)}G";
        string gearsStr = $"{ViewCycle.FormatCompactNumber(Sim.Gears)}톱니";
        int fuelPct = Mathf.Clamp(Mathf.RoundToInt((float)(Sim.TankRatio * 100.0)), 0, 100);
        string fuelStr = $"{fuelPct}%";
        Color fuelCol = Sim.MotionState == TrainMotionState.StalledOutOfFuel
            ? new Color(1f, 0.42f, 0.36f)
            : (Sim.TankRatio < 0.20 ? UiStyle.AlertAmber : UiStyle.ZoneAccent(ZoneType.Fuel));

        float rowY = area.End.Y - Px(5);
        float x = area.Position.X;
        float maxX = area.End.X;
        float gap = Px(6);

        float DrawSegment(string text, Color col)
        {
            float remain = maxX - x;
            if (remain < Px(18)) return 0f;
            float w = Mathf.Min(remain, font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X + Px(1));
            DrawString(font, new Vector2(x, rowY), text, HorizontalAlignment.Left, remain, fs, col);
            x += w + gap;
            return w;
        }

        DrawSegment(coinsStr, UiStyle.BrassBright);
        DrawSegment(gearsStr, UiStyle.ZoneAccent(ZoneType.Workshop));
        DrawSegment(fuelStr, fuelCol);
    }

    /// <summary>
    /// V1 중간 뷰(320×136dp, docs/V1_V2_TECH.md 3절): 기관차 앞부분 중심 외부 주행 + 기차 앞쪽 여백 말풍선 사연 알림 + 정적 알림 점.
    /// </summary>
    private void DrawMediumView(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        var winVec = new Vector2(_winSize.X, _winSize.Y);
        var fullRect = new Rect2(Vector2.Zero, winVec);

        _exterior.Draw(this, fullRect, Sim, _buffs, now, _scale, focusLocomotive: true);

        int pendingDialogue = Story.PendingStoryDialogueCount;
        int pendingForced = Story.CountPendingCutscenes(CutsceneDisplayMode.Forced);
        int pendingNotif = PendingNotificationCutsceneCount();
        int urgentCount = pendingDialogue + pendingForced + pendingNotif;
        bool urgentAlert = urgentCount > 0;
        int unreadDialogue = UnreadDialogueBadgeCount();
        bool hasOffline = Sim.HasPendingOfflineRewards && Sim.PendingOfflineSeconds >= EconomyRules.OfflineReportMinSeconds;
        int passiveCount = unreadDialogue + (hasOffline ? 1 : 0);

        // 황동 테두리(2dp, 긴급 알림 시 맥동)
        float borderW = Mathf.Max(1f, Px(2));
        Color borderCol;
        if (urgentAlert)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
            borderCol = brass.Lerp(UiStyle.BrassBright, _mediumHovered ? 1f : pulse);
            borderCol.A = _mediumHovered ? 1f : (0.70f + 0.30f * pulse);
        }
        else
        {
            borderCol = _mediumHovered ? UiStyle.BrassBright : brass;
        }
        DrawRect(fullRect, borderCol, filled: false, width: borderW);

        // 기차 앞쪽 여백 말풍선 사연/컷신 알림(48×28dp, 굴뚝 증기 가림 제거: 검토 #12·#20)
        _mediumBubbleAlertRect = new Rect2();
        if (urgentAlert && _exterior.TrainBounds.Size.X > 1f)
        {
            float bw = Px(48), bh = Px(28);
            float bx = Mathf.Clamp(_exterior.TrainBounds.End.X + Px(6), Px(8), winVec.X - bw - Px(6));
            float by = Mathf.Clamp(_exterior.TrainBounds.Position.Y + Px(4), Px(10), winVec.Y - bh - Px(10));
            var bubbleRect = new Rect2(bx, by, bw, bh);
            _mediumBubbleAlertRect = bubbleRect;

            float pulse = 0.5f + 0.5f * Mathf.Sin((float)(now * Math.Tau / 1.8));
            Color bBorder = _mediumBubbleHovered ? UiStyle.BrassBright : brass.Lerp(UiStyle.BrassBright, 0.35f + 0.65f * pulse);
            Color bFill = _mediumBubbleHovered ? new Color(0.18f, 0.15f, 0.22f, 0.96f) : dark;

            // 왼쪽 아래 기관차 앞머리를 향하는 꼬리 삼각형
            var tail = new[]
            {
                new Vector2(bubbleRect.Position.X + Px(2), bubbleRect.End.Y - Px(9)),
                new Vector2(bubbleRect.Position.X - Px(6), bubbleRect.End.Y - Px(3)),
                new Vector2(bubbleRect.Position.X + Px(8), bubbleRect.End.Y - Px(2)),
            };
            DrawPolygon(tail, new[] { bFill, bFill, bFill });
            DrawPolyline(new[] { tail[0], tail[1], tail[2] }, bBorder, Mathf.Max(1f, Px(1.4f)));

            DrawRect(bubbleRect, bFill);
            DrawRect(bubbleRect, bBorder, filled: false, width: Mathf.Max(1f, Px(1.5f)));

            string iconText = pendingDialogue > 0 ? "..." : "!";
            int iconFs = UiStyle.FontPx(11f, _scale, 9);
            DrawString(font, new Vector2(bubbleRect.Position.X, CenteredBaseline(bubbleRect, iconFs)), iconText,
                HorizontalAlignment.Center, bubbleRect.Size.X, iconFs, UiStyle.BrassBright);

            // 말풍선 우상단 건수 배지
            string badgeText = urgentCount > 9 ? "9+" : urgentCount.ToString();
            Vector2 badgeCenter = new(bubbleRect.End.X - Px(2), bubbleRect.Position.Y + Px(2));
            float badgeR = Px(8);
            DrawCircle(badgeCenter, badgeR, UiStyle.UnreadDot);
            DrawArc(badgeCenter, badgeR, 0f, Mathf.Tau, 18, UiStyle.BrassBright, Mathf.Max(1f, Px(1.0f)));
            DrawString(font, new Vector2(badgeCenter.X - badgeR, badgeCenter.Y + Px(3)), badgeText,
                HorizontalAlignment.Center, badgeR * 2f, UiStyle.FontPx(8f, _scale, 6), new Color(0.08f, 0.06f, 0.10f));
        }

        // 차순위: 밤사이 정산·일반 미확인 대사 정적 알림 점(검토 #13)
        if (!urgentAlert && passiveCount > 0)
        {
            Vector2 dotCenter = new(winVec.X - Px(11), Px(11));
            float dotR = Px(7);
            DrawCircle(dotCenter, dotR, UiStyle.AlertAmber);
            string passiveText = passiveCount > 9 ? "9+" : passiveCount.ToString();
            DrawString(font, new Vector2(dotCenter.X - dotR, dotCenter.Y + Px(3)), passiveText,
                HorizontalAlignment.Center, dotR * 2f, UiStyle.FontPx(7.5f, _scale, 6), new Color(0.08f, 0.06f, 0.10f));
        }
    }

    private void DrawExteriorReturnButton()
    {
        if (_exteriorReturnBtnRect.Size.X <= 1f || _exteriorReturnAlpha <= 0.02f) return;
        var font = ThemeDB.FallbackFont;
        float a = _exteriorReturnAlpha;
        DrawRect(_exteriorReturnBtnRect, new Color(0.11f, 0.10f, 0.16f, 0.86f * a));
        DrawRect(_exteriorReturnBtnRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, 0.85f * a),
            filled: false, width: Mathf.Max(1f, Px(1.3f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(_exteriorReturnBtnRect.Position.X + Px(2), CenteredBaseline(_exteriorReturnBtnRect, fs)), "◀ 패널",
            HorizontalAlignment.Center, _exteriorReturnBtnRect.Size.X - Px(4), fs,
            new Color(UiStyle.TextPrimary.R, UiStyle.TextPrimary.G, UiStyle.TextPrimary.B, a));
    }

    private void DrawStatusOrErrorBanner(double now)
    {
        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
        string? text = null;
        Color color = UiStyle.BrassBright;
        if (hasActiveToast)
        {
            text = _statusToastText;
            color = UiStyle.BrassBright;
        }
        else if (_storyLoadError != null)
        {
            text = $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}";
            color = new Color(1f, 0.55f, 0.32f);
        }
        else if (_saveReadOnlyReason != null)
        {
            text = $"⚠ {_saveReadOnlyReason}";
            color = UiStyle.AlertAmber;
        }
        else if (_listenerError != null)
        {
            text = $"키보드 감지 실패: {_listenerError}";
            color = new Color(1f, 0.4f, 0.4f);
        }

        if (text is null) return;

        var font = ThemeDB.FallbackFont;
        if (_hudRect.Size.X > 1f)
        {
            int fs = Fs(FontDp - 1);
            float maxBannerW = Mathf.Max(Px(120), _winSize.X - Px(40));
            float textW = Mathf.Min(maxBannerW - Px(16), font.GetStringSize(text, HorizontalAlignment.Left, -1, fs).X);
            float bannerH = Px(20);
            float bannerY = Mathf.Max(Px(4), _hudRect.Position.Y - bannerH - Px(4));
            var banner = new Rect2(_hudRect.Position.X, bannerY, textW + Px(16), bannerH);
            DrawRect(banner, new Color(0.06f, 0.05f, 0.10f, 0.94f));
            DrawRect(banner, new Color(color.R, color.G, color.B, 0.70f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, banner.Position + new Vector2(Px(8), Px(14)),
                text, HorizontalAlignment.Left, banner.Size.X - Px(16), fs, color);
        }
        else if (_expandedRect.Size.X > 1f)
        {
            // M-2: 패널 뷰에서 지속 오류는 DrawExpandedChrome의 탭 바 아래 전용 20dp 스트립에 이미 표시됨(하단 푸터 가림 0px).
            // 일시 토스트도 헤더 중앙 요약 공간에 표시됐으면 건너뛰고, 좁은 창에서만 상단 경계에 짧게 폴백 표시한다.
            if (!hasActiveToast || _expandedHeaderToastDrawn) return;

            float bannerH = Px(20);
            float bannerW = Mathf.Min(_expandedRect.Size.X - Px(24), Px(460));
            var banner = new Rect2(_expandedRect.Position.X + Px(12), _expandedContentRect.Position.Y + Px(2), bannerW, bannerH);
            DrawRect(banner, new Color(0.06f, 0.05f, 0.10f, 0.92f));
            DrawRect(banner, new Color(color.R, color.G, color.B, 0.55f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, banner.Position + new Vector2(Px(8), Px(14)), text,
                HorizontalAlignment.Left, banner.Size.X - Px(16), Fs(FontDp - 1), color);
        }
    }

    private void DrawDevButton()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(_devBtnRect, new Color(0.24f, 0.14f, 0.08f, 0.94f));
        DrawRect(_devBtnRect, UiStyle.AlertAmber, filled: false, width: Mathf.Max(1f, Px(1.4f)));
        string label = $"DEV {_simSpeedScale:0}×";
        int fs = Fs(FontDp - 1.5f);
        DrawString(font, new Vector2(_devBtnRect.Position.X + Px(2), CenteredBaseline(_devBtnRect, fs)), label,
            HorizontalAlignment.Center, _devBtnRect.Size.X - Px(4), fs, UiStyle.BrassBright);
    }

    private void DrawExpandedChrome(Color brass, Color dark, double now)
    {
        if (!IsPanelExpandedView || _expandedRect.Size.X <= 1f) return;

        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2f));

        DrawRect(_expandedRect, UiStyle.PanelBg);
        DrawRect(_expandedRect, brass, filled: false, width: borderW);
        DrawLine(_expandedRect.Position + new Vector2(0, Px(40)),
            new Vector2(_expandedRect.End.X, _expandedRect.Position.Y + Px(40)),
            UiStyle.BrassDim, Mathf.Max(1, Px(1f)));

        if (HasPersistentError)
        {
            // M-2: 탭 바 아래 전용 20dp 경고 스트립(ApplyState에서 _expandedContentRect를 Px(62)로 내려 본문 겹침 없음)
            var errStrip = new Rect2(_expandedRect.Position.X + Px(6), _expandedRect.Position.Y + Px(42),
                _expandedRect.Size.X - Px(12), Px(21));
            string errText = _storyLoadError is not null
                ? $"⚠ 대본 로드 실패(서사 비활성): {_storyLoadError}"
                : _saveReadOnlyReason is not null
                    ? $"⚠ {_saveReadOnlyReason}"
                    : $"⚠ 키보드 감지 실패: {_listenerError}";
            Color errColor = _storyLoadError is not null
                ? new Color(1f, 0.55f, 0.32f)
                : _saveReadOnlyReason is not null
                    ? UiStyle.AlertAmber
                    : new Color(1f, 0.45f, 0.42f);
            DrawRect(errStrip, new Color(0.18f, 0.08f, 0.08f, 0.92f));
            DrawRect(errStrip, new Color(errColor.R, errColor.G, errColor.B, 0.55f), filled: false, width: Mathf.Max(1f, Px(1)));
            DrawString(font, errStrip.Position + new Vector2(Px(8), Px(15)), errText,
                HorizontalAlignment.Left, errStrip.Size.X - Px(16), Fs(FontDp - 1.2f), errColor);
        }

        bool compactTabs = _expandedRect.Size.X < Px(640);
        int unreadDialogue = UnreadDialogueBadgeCount();
        string journalLabel = unreadDialogue > 0 ? $"일지 ({unreadDialogue})" : "일지";
        int unassignedCrew = Sim.Crew.Count(c => !c.IsAssigned);
        string crewLabel = compactTabs
            ? (unassignedCrew > 0 ? $"승무원!" : "승무원")
            : (unassignedCrew > 0 ? $"승무원 (!{unassignedCrew})" : $"승무원 ({Sim.Crew.Count})");
        bool fuelStalled = Sim.MotionState == TrainMotionState.StalledOutOfFuel;
        int unreadCodex = _session.Codex.CountUnread(Story);

        DrawTab(_tabInteriorRect, compactTabs ? "구역" : "구역 상세", _view == ActiveView.InteriorView, brass, font, highlightDot: IsTunerReady());
        DrawTab(_tabJournalRect, journalLabel, _view == ActiveView.JournalView, brass, font, highlightDot: unreadDialogue > 0);
        DrawTab(_tabCrewRect, crewLabel, _view == ActiveView.CrewView, brass, font, highlightDot: unassignedCrew > 0);
        DrawTab(_tabResourceRect, compactTabs ? "자원" : "자원 효율", _view == ActiveView.ResourceView, brass, font, highlightDot: fuelStalled);
        DrawTab(_tabCodexRect, "도감", _view == ActiveView.CodexView, brass, font, highlightDot: unreadCodex > 0);

        // M6 & M-2: 헤더 중앙 빈 공간에 핵심 자원·운행 요약 통합(일시 토스트 활성 시 임시 대체 표시해 본문 가림 제거)
        float infoLeft = _tabCodexRect.End.X + Px(10);
        bool devInHeader = _devStoryMode && _devBtnRect.Size.X > 1f && _devBtnRect.Position.Y < _expandedContentRect.Position.Y;
        float infoRight = devInHeader ? _devBtnRect.Position.X - Px(6) : _panelStayBtnRect.Position.X - Px(6);
        float infoMaxW = infoRight - infoLeft;
        bool hasActiveToast = _statusToastText != null && now <= _statusToastUntil;
        // 헤더 폭에 다 들어가지 않는 토스트는 잘리지 않게 본문 상단 폴백 배너로 넘긴다(교차 검토 L3).
        bool toastFitsHeader = hasActiveToast
            && font.GetStringSize(_statusToastText!, HorizontalAlignment.Left, -1, Fs(FontDp - 1)).X <= infoMaxW;
        if (infoMaxW >= Px(140))
        {
            if (toastFitsHeader)
            {
                DrawString(font, new Vector2(infoLeft, _expandedRect.Position.Y + Px(25)), _statusToastText!,
                    HorizontalAlignment.Left, infoMaxW, Fs(FontDp - 1), UiStyle.BrassBright);
                _expandedHeaderToastDrawn = true;
            }
            else
            {
                string summary = infoMaxW >= Px(240)
                    ? $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | 연료 {Sim.TankRatio * 100:0}% | {FormatMotionShort()}"
                    : $"{Sim.Coins:N0}G | 톱니 {Sim.Gears:0} | {Sim.TankRatio * 100:0}%";
                DrawString(font, new Vector2(infoLeft, _expandedRect.Position.Y + Px(25)), summary,
                    HorizontalAlignment.Left, infoMaxW, Fs(FontDp - 1), new Color(0.90f, 0.86f, 0.75f));
            }
        }

        // 우측 3버튼: [머무르기] [외부 뷰] [∨]
        DrawStayHeaderButton(_panelStayBtnRect, brass, font);
        DrawHeaderActionButton(_panelExteriorBtnRect, "외부 뷰", highlighted: false, eventAccent: false, brass, font);

        DrawRect(_expandedCloseRect, brass);
        var c = _expandedCloseRect.GetCenter();
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, -h), c + new Vector2(0, h), dark, borderW);
        DrawLine(c + new Vector2(0, h), c + new Vector2(w, -h), dark, borderW);

        switch (_view)
        {
            case ActiveView.InteriorView:
                _interior.Draw(this, _expandedContentRect, Sim, _buffs, now, _scale);
                DrawTunerCard(now);
                break;
            case ActiveView.JournalView:
                _journal.Draw(this, _expandedContentRect, _session, _scale);
                break;
            case ActiveView.CrewView:
                _crew.Draw(this, _expandedContentRect, _session, now, _scale);
                break;
            case ActiveView.ResourceView:
                _resourceView.Draw(this, _expandedContentRect, _session, _buffs, _barDisplay, _barPeak, now, _scale);
                break;
            case ActiveView.CodexView:
                _codexView.Draw(this, _expandedContentRect, _session, now, _scale);
                break;
        }
    }

    private string FormatMotionShort() => Sim.MotionState switch
    {
        TrainMotionState.DockedAtStation => $"정차({Sim.DwellRemainingSeconds:0}s)",
        TrainMotionState.StayingAtStation => "머무르는 중",
        TrainMotionState.StalledOutOfFuel => "연료 정지",
        _ => $"→ {Sim.NextStationName} {Sim.LegProgressRatio * 100:0}%",
    };

    private (string Label, bool Highlighted) GetStayButtonVisual(bool compact)
    {
        if (Sim.MotionState == TrainMotionState.StayingAtStation)
            return ("출발", true);
        if (Sim.StayOnNextStation)
            return ("머무름✓", true);
        return (compact ? "머무름" : "머무르기", false);
    }

    private void DrawStayHeaderButton(Rect2 r, Color brass, Font font)
    {
        var (label, highlighted) = GetStayButtonVisual(compact: false);
        DrawHeaderActionButton(r, label, highlighted, eventAccent: false, brass, font);
    }

    private void DrawHeaderActionButton(Rect2 r, string label, bool highlighted, bool eventAccent, Color brass, Font font)
    {
        Color bg = eventAccent
            ? new Color(0.16f, 0.28f, 0.34f, 0.96f)
            : (highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.96f) : new Color(0.16f, 0.15f, 0.22f, 0.92f));
        Color border = eventAccent
            ? UiStyle.BrassBright
            : (highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f));
        Color textCol = eventAccent
            ? new Color(0.84f, 0.95f, 1.00f)
            : (highlighted ? new Color(1f, 0.95f, 0.80f) : UiStyle.TextPrimary);

        DrawRect(r, bg);
        DrawRect(r, border, filled: false, width: Mathf.Max(1f, Px(1.2f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(r.Position.X + Px(2), CenteredBaseline(r, fs)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), fs, textCol);
    }

    private void DrawTab(Rect2 r, string text, bool active, Color brass, Font font, bool highlightDot)
    {
        DrawRect(r, active ? new Color(0.32f, 0.24f, 0.14f, 0.96f) : new Color(0.14f, 0.13f, 0.19f, 0.88f));
        DrawRect(r, active ? brass : new Color(brass.R, brass.G, brass.B, 0.45f), filled: false, width: Mathf.Max(1, Px(1.5f)));
        int fs = Fs(FontDp - 0.5f);
        DrawString(font, new Vector2(r.Position.X + Px(4), CenteredBaseline(r, fs)), text,
            HorizontalAlignment.Center, r.Size.X - Px(8), fs, active ? new Color(1f, 0.95f, 0.82f) : new Color(0.75f, 0.74f, 0.80f));
        if (highlightDot && !active)
            DrawCircle(new Vector2(r.End.X - Px(6), r.Position.Y + Px(6)), Px(2.8f), UiStyle.UnreadDot);
    }

    /// <summary>15.2절: 확인 대기 스토리 대화 알림(맥동 테두리 + 건수). 누르면 말풍선이 열린다.</summary>
    private void DrawDialogueBadge(double now)
    {
        int pending = Story.PendingStoryDialogueCount;
        if (_dialogueBadgeRect.Size.X <= 1f || pending <= 0 || _bubble.IsOpen) return;

        var font = ThemeDB.FallbackFont;
        float pulse = 0.65f + 0.35f * Mathf.Sin((float)(now * Math.Tau / 1.8));
        string label = "💬 새 대화";
        if (pending > 1) label += $" ({pending})";
        DrawRect(_dialogueBadgeRect, new Color(0.14f, 0.24f, 0.30f, 0.97f));
        DrawRect(_dialogueBadgeRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse),
            filled: false, width: Mathf.Max(1.5f, Px(1.8f)));
        DrawCircle(new Vector2(_dialogueBadgeRect.Position.X + Px(8), _dialogueBadgeRect.GetCenter().Y), Px(3), UiStyle.UnreadDot);
        DrawString(font, new Vector2(_dialogueBadgeRect.Position.X + Px(12), CenteredBaseline(_dialogueBadgeRect, Fs(FontDp - 1))), label,
            HorizontalAlignment.Center, _dialogueBadgeRect.Size.X - Px(16), Fs(FontDp - 1), new Color(0.88f, 0.97f, 1.00f));
    }

    private void DrawNotificationBadges(Color brass, double now)
    {
        var font = ThemeDB.FallbackFont;
        float pulse = 0.75f + 0.25f * Mathf.Sin((float)(now * 3.6));
        DrawDialogueBadge(now);

        int pendingNotifCutscenes = PendingNotificationCutsceneCount();
        if (_sceneBadgeRect.Size.X > 1f && pendingNotifCutscenes > 0)
        {
            string label = pendingNotifCutscenes > 1 ? $"▶ 새 장면 ({pendingNotifCutscenes})" : "▶ 새 장면";
            DrawRect(_sceneBadgeRect, new Color(0.36f, 0.22f, 0.10f, 0.96f));
            DrawRect(_sceneBadgeRect, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, pulse),
                filled: false, width: Mathf.Max(1.5f, Px(1.6f)));
            DrawString(font, new Vector2(_sceneBadgeRect.Position.X + Px(4), CenteredBaseline(_sceneBadgeRect, Fs(FontDp - 1))), label,
                HorizontalAlignment.Center, _sceneBadgeRect.Size.X - Px(8), Fs(FontDp - 1), UiStyle.BrassBright);
        }

        int unreadDialogue = UnreadDialogueBadgeCount();
        if (_journalBadgeRect.Size.X > 1f && unreadDialogue > 0)
        {
            string label = $"✉ 놓친 대사 {unreadDialogue}";
            DrawRect(_journalBadgeRect, new Color(0.16f, 0.14f, 0.22f, 0.95f));
            DrawRect(_journalBadgeRect, brass, filled: false, width: Mathf.Max(1f, Px(1.4f)));
            DrawCircle(new Vector2(_journalBadgeRect.Position.X + Px(8), _journalBadgeRect.GetCenter().Y), Px(3), UiStyle.UnreadDot);
            DrawString(font, new Vector2(_journalBadgeRect.Position.X + Px(12), CenteredBaseline(_journalBadgeRect, Fs(FontDp - 1))), label,
                HorizontalAlignment.Center, _journalBadgeRect.Size.X - Px(16), Fs(FontDp - 1), UiStyle.TextPrimary);
        }
    }

    private void DrawCompactHud(Color brass, Color dark, double now)
    {
        var font = ThemeDB.FallbackFont;
        float borderW = Mathf.Max(1, Px(2f));
        DrawRect(_hudRect, dark);
        DrawRect(_hudRect, brass, filled: false, width: borderW);

        string motionText = FormatMotionShort();
        string topLine = $"{Sim.Coins:0}G  |  톱니 {Sim.Gears:0}  |  연료 {Sim.TankRatio * 100:0}%  |  {motionText}";
        DrawString(font, _hudRect.Position + new Vector2(Px(10), Px(17)), topLine,
            HorizontalAlignment.Left, _hudRect.Size.X - Px(76), Fs(FontDp - 1), new Color(0.95f, 0.90f, 0.76f));

        float inset = Px(10);
        float rightControlsW = Px(68);
        DrawGaugeBars(new Rect2(
            _hudRect.Position + new Vector2(inset, Px(24)),
            new Vector2(_hudRect.Size.X - rightControlsW - inset * 2, _hudRect.Size.Y - Px(30))), compact: false);

        // 손잡이 (좌클릭 확장/복귀, 우클릭 접기)
        DrawRect(_handleRect, brass);
        var c = _handleRect.GetCenter();
        float a = _state == DockState.Docked ? 1 : -1;
        float w = Px(6), h = Px(3);
        DrawLine(c + new Vector2(-w, h * a), c + new Vector2(0, -h * a), dark, borderW);
        DrawLine(c + new Vector2(0, -h * a), c + new Vector2(w, h * a), dark, borderW);

        // 머무르기 버튼
        var (stayLabel, staying) = GetStayButtonVisual(compact: true);
        DrawMiniButton(_stayBtnRect, stayLabel, staying, brass, font);

        // 외부 주행 뷰 / 일반 뷰 전환 버튼
        bool isExt = _view == ActiveView.ExteriorView;
        DrawMiniButton(_exteriorBtnRect, isExt ? "일반뷰" : "외부뷰", isExt, brass, font);
    }

    private void DrawMiniButton(Rect2 r, string label, bool highlighted, Color brass, Font font, bool eventAccent = false)
    {
        Color bg = eventAccent
            ? new Color(0.16f, 0.28f, 0.34f, 0.96f)
            : (highlighted ? new Color(0.36f, 0.27f, 0.14f, 0.95f) : new Color(0.16f, 0.15f, 0.21f, 0.92f));
        Color border = eventAccent ? UiStyle.BrassBright : (highlighted ? brass : new Color(brass.R, brass.G, brass.B, 0.55f));
        Color fg = eventAccent ? new Color(0.84f, 0.95f, 1.00f) : (highlighted ? new Color(1f, 0.95f, 0.80f) : Colors.White);
        DrawRect(r, bg);
        DrawRect(r, border, filled: false, width: Mathf.Max(1, Px(1f)));
        int fs = Fs(FontDp - 1);
        DrawString(font, new Vector2(r.Position.X + Px(2), CenteredBaseline(r, fs)), label,
            HorizontalAlignment.Center, r.Size.X - Px(4), fs, fg);
    }

    private void DrawGaugeBars(Rect2 area, bool compact)
    {
        double now = _clock.Elapsed.TotalSeconds;
        var font = ThemeDB.FallbackFont;
        int fontSize = Fs(FontDp - 1);
        float groupGap = compact ? Px(3) : Px(8);
        float colW = (area.Size.X - groupGap * 3) / 4f;
        float labelH = compact ? 0f : Px(17);
        float specH = Mathf.Max(Px(16), area.Size.Y - labelH);
        int barCount = compact ? CompactBarsPerGroup : BarsPerGroup;
        int segs = compact ? 8 : SegmentCount;
        float barGap = Mathf.Max(1f, Px(2));
        float segGap = Mathf.Max(1f, Px(1.5f));
        float segH = (specH - segGap * (segs - 1)) / segs;

        for (int g = 0; g < 4; g++)
        {
            var group = (KeyGroup)(g + 1);
            var look = TrainSkin.Active[g];
            float colX = area.Position.X + g * (colW + groupGap);
            float barW = (colW - barGap * (barCount - 1)) / barCount;
            Color baseCol = look.Accent;
            Color brightCol = baseCol.Lightened(0.45f);
            Color dimCol = new(baseCol.R, baseCol.G, baseCol.B, 0.12f);
            Color peakCol = new(1f, 0.96f, 0.85f, 0.95f);

            for (int b = 0; b < barCount; b++)
            {
                int srcBar = compact ? b * 2 : b;
                float val = _barDisplay[g, srcBar];
                float peak = _barPeak[g, srcBar];
                int litSegs = val > 0.005f ? Mathf.Clamp(Mathf.CeilToInt(val * segs), 1, segs) : 0;
                int peakSeg = peak > 0.01f ? Mathf.Clamp(Mathf.CeilToInt(peak * segs) - 1, 0, segs - 1) : -1;
                float bx = colX + b * (barW + barGap);

                for (int s = 0; s < segs; s++)
                {
                    float sy = area.Position.Y + specH - (s + 1) * segH - s * segGap;
                    var segRect = new Rect2(bx, sy, barW, segH);
                    if (s < litSegs)
                    {
                        float t = (float)s / (segs - 1);
                        DrawRect(segRect, baseCol.Lerp(brightCol, t * 0.75f));
                    }
                    else
                    {
                        DrawRect(segRect, dimCol);
                    }
                }

                if (peakSeg >= 0)
                {
                    float py = area.Position.Y + specH - (peakSeg + 1) * segH - peakSeg * segGap;
                    DrawRect(new Rect2(bx, py, barW, Mathf.Max(1.5f, segH * 0.55f)), peakCol);
                }
            }

            if (!compact)
            {
                float textY = area.Position.Y + specH + labelH - Px(2);
                string label = $"{look.ShortName} ×{_buffs[group].Multiplier(now):0.00}";
                DrawString(font, new Vector2(colX, textY), label, HorizontalAlignment.Left, colW + Px(4), fontSize, Colors.White);
            }
        }
    }
}
