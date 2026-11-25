using System;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3C 공방 감정 조율 장치 카드(docs/PHASE3_TECH.md 4.2절).
/// 구역 상세 뷰에서 공방 칸을 선택하면 단면 뷰포트 오른쪽 아래에 겹쳐 그린다.
/// - Gathering/Ready: 사연·재료·(정차)·톱니 진행도 + [감정 조율 실행]
/// - AwaitingScene: 해금 직후 [장면 보기 ▶](알림 배지와 같은 컷신 큐 항목을 연다)
/// - Completed: 해금 완료·구간 개통 요약
/// 판정은 Core EmotionTunerPanel이 하고, 이 클래스는 그리기와 클릭 영역만 맡는다.
/// </summary>
public sealed class EmotionTunerView
{
    public enum Action { None, Tune, ViewScene }

    private Rect2 _cardRect;
    private Rect2 _buttonRect;
    private EmotionTunerPhase _lastPhase;
    private double _flashUntil;

    public Rect2 CardRect => _cardRect;

    /// <summary>조율 성공 직후 카드가 잠깐 밝게 빛나도록 표시 시각을 기록한다.</summary>
    public void Flash(double now) => _flashUntil = now + 1.6;

    public void Hide()
    {
        _cardRect = new Rect2();
        _buttonRect = new Rect2();
    }

    /// <summary>카드 영역 클릭을 소비하고(뒤 단면 드래그 방지) 버튼이면 동작을 돌려준다.</summary>
    public bool HandleClick(Vector2 pos, out Action action)
    {
        action = Action.None;
        if (_cardRect.Size.X < 1f || !_cardRect.HasPoint(pos))
            return false;
        if (_buttonRect.Size.X > 1f && _buttonRect.HasPoint(pos))
        {
            action = _lastPhase switch
            {
                EmotionTunerPhase.Ready => Action.Tune,
                EmotionTunerPhase.AwaitingScene => Action.ViewScene,
                _ => Action.None,
            };
        }
        return true;
    }

    public void Draw(CanvasItem canvas, Rect2 viewport, EmotionTunerPanelState state, int collectedMaterials, double now, float scale)
    {
        _lastPhase = state.Phase;
        if (state.Phase == EmotionTunerPhase.None)
        {
            Hide();
            return;
        }

        var font = ThemeDB.FallbackFont;
        bool showStops = state.Status is { RequiredSectionStops: > 0 } && state.Phase is EmotionTunerPhase.Gathering or EmotionTunerPhase.Ready;
        int rows = state.Phase is EmotionTunerPhase.Gathering or EmotionTunerPhase.Ready ? (showStops ? 4 : 3) : 2;
        float pad = 10f * scale;
        float rowH = 19f * scale;
        float headerH = 30f * scale;
        float btnH = 26f * scale;
        float cardW = MathF.Min(260f * scale, viewport.Size.X - 16f * scale);
        float cardH = MathF.Min(headerH + rows * rowH + 18f * scale + btnH + pad * 1.5f, viewport.Size.Y - 12f * scale);
        _cardRect = new Rect2(viewport.End.X - cardW - 8f * scale, viewport.End.Y - cardH - 6f * scale, cardW, cardH);

        bool flashing = now < _flashUntil;
        float flash = flashing ? (float)((_flashUntil - now) / 1.6) : 0f;
        bool unlocked = state.Phase is EmotionTunerPhase.AwaitingScene or EmotionTunerPhase.Completed;
        Color glow = new(1.0f, 0.74f, 0.36f);

        // 카드 바탕(공방 청록 테두리 + 해금 후 호박빛)
        canvas.DrawRect(new Rect2(_cardRect.Position + new Vector2(3f * scale, 4f * scale), _cardRect.Size), new Color(0f, 0f, 0f, 0.4f));
        canvas.DrawRect(_cardRect, new Color(0.09f, 0.10f, 0.14f, 0.96f));
        if (unlocked || flashing)
            canvas.DrawRect(_cardRect, new Color(glow.R, glow.G, glow.B, 0.07f + flash * 0.25f));
        Color border = unlocked ? UiStyle.BrassBright : state.Phase == EmotionTunerPhase.Ready ? UiStyle.BrassBright : UiStyle.Brass;
        canvas.DrawRect(_cardRect, border, filled: false, width: Mathf.Max(1f, 1.5f * scale));

        // 장치 아이콘: 가운데 심장부 + 사방 재료 슬롯 4개
        float iconR = 11f * scale;
        var iconC = new Vector2(_cardRect.Position.X + pad + iconR + 2f * scale, _cardRect.Position.Y + headerH * 0.5f + 2f * scale);
        int slotCount = Math.Max(1, state.Status?.RequiredMaterials ?? 4);
        int filledSlots = unlocked ? slotCount : Math.Min(collectedMaterials, slotCount);
        float pulse = state.Phase == EmotionTunerPhase.Ready ? 0.5f + 0.5f * MathF.Sin((float)now * 4f) : 0f;
        canvas.DrawArc(iconC, iconR, 0f, Mathf.Tau, 20, UiStyle.Brass, Mathf.Max(1f, 1.3f * scale));
        Color core = unlocked ? glow : new Color(0.35f, 0.75f, 0.74f, 0.35f + pulse * 0.5f);
        canvas.DrawCircle(iconC, iconR * 0.45f, core);
        for (int i = 0; i < slotCount; i++)
        {
            float a = -Mathf.Pi / 2f + i * Mathf.Tau / slotCount;
            var p = iconC + new Vector2(MathF.Cos(a), MathF.Sin(a)) * iconR;
            canvas.DrawCircle(p, 3.2f * scale, i < filledSlots ? glow : new Color(0.22f, 0.22f, 0.28f));
        }

        float textX = iconC.X + iconR + 8f * scale;
        float textW = _cardRect.End.X - pad - textX;
        string title = $"감정 조율 장치 — 「{state.EmotionName}」";
        canvas.DrawString(font, new Vector2(textX, _cardRect.Position.Y + 20f * scale), title,
            HorizontalAlignment.Left, textW, UiStyle.FontPx(10.5f, scale), unlocked ? glow : UiStyle.TextPrimary);

        float y = _cardRect.Position.Y + headerH + 4f * scale;
        float rowW = _cardRect.Size.X - pad * 2f;
        string buttonLabel;
        bool buttonEnabled;
        string? note;
        Color noteCol;

        if (state.Status is { } st && state.Phase is EmotionTunerPhase.Gathering or EmotionTunerPhase.Ready)
        {
            DrawProgressRow(canvas, font, new Vector2(_cardRect.Position.X + pad, y), rowW, "핵심 사연", st.CompletedStories, st.RequiredStories, scale);
            y += rowH;
            DrawProgressRow(canvas, font, new Vector2(_cardRect.Position.X + pad, y), rowW, "감정 재료", st.CollectedMaterials, st.RequiredMaterials, scale);
            y += rowH;
            if (showStops)
            {
                DrawProgressRow(canvas, font, new Vector2(_cardRect.Position.X + pad, y), rowW, "구간 정차", st.CurrentSectionStops, st.RequiredSectionStops, scale);
                y += rowH;
            }
            DrawProgressRow(canvas, font, new Vector2(_cardRect.Position.X + pad, y), rowW, "톱니",
                (int)Math.Floor(Math.Min(st.CurrentGears, st.RequiredGears)), (int)Math.Round(st.RequiredGears), scale);
            y += rowH;

            buttonLabel = "감정 조율 실행";
            buttonEnabled = state.Phase == EmotionTunerPhase.Ready;
            note = st.BlockReason ?? "조건 충족 — 조율할 수 있습니다";
            noteCol = st.BlockReason is null ? UiStyle.SuccessMint : UiStyle.TextSecondary;
        }
        else
        {
            canvas.DrawString(font, new Vector2(_cardRect.Position.X + pad, y + 12f * scale),
                $"조율 완료 · {state.MaxUnlockedSection}구간 선로 개통",
                HorizontalAlignment.Left, rowW, UiStyle.FontPx(10f, scale), UiStyle.TextPrimary);
            y += rowH;
            canvas.DrawString(font, new Vector2(_cardRect.Position.X + pad, y + 12f * scale),
                "시설 레벨·칸 증설 상한이 늘어났습니다",
                HorizontalAlignment.Left, rowW, UiStyle.FontPx(9f, scale), UiStyle.TextSecondary);
            y += rowH;

            bool awaiting = state.Phase == EmotionTunerPhase.AwaitingScene;
            buttonLabel = awaiting ? "장면 보기 ▶" : "장면은 일지에서 다시 보기";
            buttonEnabled = awaiting;
            note = awaiting ? "새 장면이 도착했습니다" : null;
            noteCol = glow;
        }

        if (note is not null)
        {
            canvas.DrawString(font, new Vector2(_cardRect.Position.X + pad, y + 12f * scale), note,
                HorizontalAlignment.Left, rowW, UiStyle.FontPx(9f, scale), noteCol);
        }

        _buttonRect = new Rect2(_cardRect.Position.X + pad, _cardRect.End.Y - pad - btnH, rowW, btnH);
        bool highlight = buttonEnabled && (state.Phase == EmotionTunerPhase.AwaitingScene || pulse > 0.5f);
        UiStyle.DrawButton(canvas, _buttonRect, buttonLabel, buttonEnabled, highlight, scale, font, 10f);
    }

    private static void DrawProgressRow(CanvasItem canvas, Font font, Vector2 origin, float width, string label, int value, int required, float scale)
    {
        bool done = required <= 0 || value >= required;
        float labelW = 58f * scale;
        float countW = 58f * scale;
        int fs = UiStyle.FontPx(9.5f, scale);
        canvas.DrawString(font, origin + new Vector2(0f, 12f * scale), label, HorizontalAlignment.Left, labelW, fs, UiStyle.TextSecondary);

        var bar = new Rect2(origin.X + labelW, origin.Y + 5f * scale, MathF.Max(10f, width - labelW - countW - 4f * scale), 8f * scale);
        canvas.DrawRect(bar, new Color(0.16f, 0.16f, 0.22f));
        float ratio = required <= 0 ? 1f : Mathf.Clamp((float)value / required, 0f, 1f);
        canvas.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * ratio, bar.Size.Y)), done ? UiStyle.SuccessMint : UiStyle.Brass);
        canvas.DrawRect(bar, UiStyle.BrassDim, filled: false, width: Mathf.Max(1f, scale));

        canvas.DrawString(font, new Vector2(bar.End.X + 4f * scale, origin.Y + 12f * scale), $"{value}/{required}",
            HorizontalAlignment.Right, countW, fs, done ? UiStyle.SuccessMint : UiStyle.TextPrimary);
    }
}
