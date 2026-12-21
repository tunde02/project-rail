using System;
using System.Collections.Generic;
using System.Text;
using DesktopRail.Core;
using DesktopRail.Core.Story;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// Phase 3B 공통 스팀펑크 UI 팔레트·텍스트 줄바꿈·화자/구역 라벨 포매터.
/// CutsceneOverlay, DialogueBubble, JournalView, CrewView, Main에서 시각 톤을 일관되게 유지한다.
/// </summary>
public static class UiStyle
{
    public static readonly Color Brass = new(0.75f, 0.58f, 0.30f);
    public static readonly Color BrassBright = new(0.98f, 0.84f, 0.48f);
    public static readonly Color BrassDim = new(0.75f, 0.58f, 0.30f, 0.45f);
    public static readonly Color PanelBg = new(0.08f, 0.07f, 0.12f, 0.95f);
    public static readonly Color SubPanelBg = new(0.06f, 0.05f, 0.09f, 0.94f);
    public static readonly Color CardBg = new(0.13f, 0.12f, 0.18f, 0.94f);
    public static readonly Color CardSelectedBg = new(0.24f, 0.19f, 0.13f, 0.96f);

    public static readonly Color TextPrimary = new(0.96f, 0.93f, 0.86f);
    public static readonly Color TextSecondary = new(0.78f, 0.76f, 0.82f);
    public static readonly Color TextMuted = new(0.55f, 0.54f, 0.62f);

    /// <summary>
    /// 오너 실기 피드백 2차: 게임 UI 전체 글자 크기 가산값(dp). 모든 텍스트 크기는 <see cref="FontPx"/>를 거쳐 이 값만큼 커진다.
    /// 호버 툴팁(HoverTooltip)은 피드백 1차에서 이미 +2pt를 반영했으므로 이 헬퍼를 쓰지 않는다(이중 가산 방지).
    /// </summary>
    public const float FontBoostDp = 2f;

    /// <summary>
    /// Galmuri11 도트 한글 폰트의 네이티브 픽셀 격자 크기(12px).
    /// 비안티앨리어싱 렌더링에서 12의 배수(12, 24, 36…)가 아니면 획 굵기가 불균일하게 깨져 보이므로
    /// 모든 UI 글자 크기를 이 격자의 정수 배수로 스냅한다.
    /// </summary>
    public const int PixelFontNativePx = 12;

    /// <summary>임의의 픽셀 크기를 도트 폰트 네이티브 격자(12의 배수)로 스냅한다. 20px 미만은 12px, 이후 12px 단위.</summary>
    public static int SnapFontPx(int rawPx)
    {
        if (rawPx < 20) return PixelFontNativePx;
        int mult = Math.Max(2, (rawPx + 4) / PixelFontNativePx);
        return mult * PixelFontNativePx;
    }

    /// <summary>기준 글자 크기(dp)에 <see cref="FontBoostDp"/>를 더한 뒤 도트 폰트 정수 배수(12, 24…)로 맞춘다.</summary>
    public static int FontPx(float baseDp, float scale, int minPx = 7)
    {
        int raw = Mathf.Max(minPx + (int)FontBoostDp, Mathf.RoundToInt((baseDp + FontBoostDp) * scale));
        return SnapFontPx(raw);
    }

    public static readonly Color AlertAmber = new(0.98f, 0.72f, 0.30f);
    public static readonly Color UnreadDot = new(0.98f, 0.58f, 0.24f);
    public static readonly Color SuccessMint = new(0.56f, 0.88f, 0.68f);

    public static Color ZoneAccent(ZoneType zone) =>
        (uint)zone < 4u ? TrainSkin.Active[zone].Accent : Brass;

    public static string ZoneName(ZoneType zone) =>
        (uint)zone < 4u ? TrainSkin.Active[zone].Name : zone.ToString();

    public static string FormatSpeakerName(DialogueLine line)
    {
        if (!string.IsNullOrWhiteSpace(line.SpeakerName))
            return line.SpeakerName;

        return line.Speaker.ToLowerInvariant() switch
        {
            "scientist" => "과학자",
            "girl" => "태엽 소녀",
            "passenger" => "승객",
            "crew" => "승무원",
            "narrator" => "내레이션",
            _ => line.Speaker,
        };
    }

    public static Color SpeakerColor(string speaker) => speaker.ToLowerInvariant() switch
    {
        "scientist" => new Color(0.96f, 0.82f, 0.48f),
        "girl" => new Color(0.68f, 0.88f, 0.96f),
        "passenger" => new Color(0.96f, 0.74f, 0.58f),
        "crew" => new Color(0.66f, 0.88f, 0.70f),
        _ => new Color(0.82f, 0.78f, 0.72f),
    };

    public static string? FormatMoodTag(string? mood)
    {
        if (string.IsNullOrWhiteSpace(mood)) return null;
        return mood.ToLowerInvariant() switch
        {
            "cynical" => "무심",
            "curious" => "호기심",
            "warm" => "따뜻함",
            "smile" => "미소",
            "surprised" => "놀람",
            _ => null,
        };
    }

    public static string FormatGirlMoodState(string state) => state.ToLowerInvariant() switch
    {
        "emotionless" => "무표정",
        "observing" => "관찰 중",
        "stirring" => "태엽 동요",
        "joy_unlocked" => "기쁨 해금",
        _ => state,
    };

    public static string NarrativeKindLabel(NarrativeKind kind) => kind switch
    {
        NarrativeKind.Cutscene => "장면",
        NarrativeKind.Tutorial => "안내",
        NarrativeKind.Foreshadow => "전조",
        NarrativeKind.PassengerStory => "사연",
        NarrativeKind.Bubble => "대화",
        NarrativeKind.Ambient => "풍경",
        _ => "기록",
    };

    public static Color NarrativeKindColor(NarrativeKind kind) => kind switch
    {
        NarrativeKind.Cutscene => BrassBright,
        NarrativeKind.Tutorial => new Color(0.96f, 0.64f, 0.34f),
        NarrativeKind.Foreshadow => new Color(0.76f, 0.66f, 0.96f),
        NarrativeKind.PassengerStory => new Color(0.60f, 0.84f, 0.92f),
        NarrativeKind.Bubble => SuccessMint,
        _ => TextSecondary,
    };

    public static string FormatElapsed(double seconds)
    {
        int totalSec = Math.Max(0, (int)Math.Floor(seconds));
        int h = totalSec / 3600;
        int m = (totalSec % 3600) / 60;
        int s = totalSec % 60;
        return h > 0 ? $"{h}시간 {m:00}분" : $"{m:00}:{s:00}";
    }

    public static void DrawButton(
        CanvasItem canvas,
        Rect2 rect,
        string label,
        bool enabled,
        bool highlighted,
        float scale,
        Font font,
        float fontDp = 10f)
    {
        Color bg = !enabled
            ? new Color(0.13f, 0.12f, 0.17f, 0.78f)
            : highlighted
                ? new Color(0.36f, 0.27f, 0.14f, 0.96f)
                : new Color(0.22f, 0.18f, 0.15f, 0.94f);
        Color border = !enabled
            ? new Color(0.34f, 0.33f, 0.40f, 0.55f)
            : highlighted
                ? BrassBright
                : Brass;
        Color fg = !enabled
            ? TextMuted
            : highlighted
                ? new Color(1.0f, 0.96f, 0.84f)
                : TextPrimary;

        canvas.DrawRect(rect, bg);
        canvas.DrawRect(rect, border, filled: false, width: Mathf.Max(1f, (highlighted ? 1.5f : 1.0f) * scale));
        int fontSize = FontPx(fontDp, scale, 8);
        float textY = rect.Position.Y + (rect.Size.Y + fontSize * 0.72f) * 0.5f;
        canvas.DrawString(font, new Vector2(rect.Position.X + 4f * scale, textY), label,
            HorizontalAlignment.Center, Mathf.Max(4f, rect.Size.X - 8f * scale), fontSize, fg);
    }

    /// <summary>
    /// 한국어·영문 혼합 문장을 maxWidth 폭에 맞춰 안전하게 줄바꿈한다.
    /// maxLines > 0이면 최대 줄 수로 제한하고 말줄임표(…)를 붙인다.
    /// </summary>
    public static List<string> WrapText(Font font, string text, int fontSize, float maxWidth, int maxLines = 0)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text) || maxWidth <= 10f)
            return lines;

        string[] paragraphs = text.Replace("\r\n", "\n").Split('\n');
        var current = new StringBuilder();

        foreach (string para in paragraphs)
        {
            if (para.Length == 0)
            {
                lines.Add("");
                continue;
            }

            current.Clear();
            string[] words = para.Split(' ');
            for (int w = 0; w < words.Length; w++)
            {
                string word = words[w];
                string candidate = current.Length == 0 ? word : $"{current} {word}";
                if (MeasureWidth(font, candidate, fontSize) <= maxWidth)
                {
                    current.Clear();
                    current.Append(candidate);
                    continue;
                }

                if (current.Length > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }

                // 단어 하나가 maxWidth보다 길면 문자 단위로 분할(한국어 조사·긴 문장 대응)
                if (MeasureWidth(font, word, fontSize) <= maxWidth)
                {
                    current.Append(word);
                }
                else
                {
                    foreach (char ch in word)
                    {
                        string next = current.ToString() + ch;
                        if (current.Length > 0 && MeasureWidth(font, next, fontSize) > maxWidth)
                        {
                            lines.Add(current.ToString());
                            current.Clear();
                        }
                        current.Append(ch);
                    }
                }
            }

            if (current.Length > 0)
                lines.Add(current.ToString());
        }

        if (maxLines > 0 && lines.Count > maxLines)
        {
            var trimmed = lines.GetRange(0, maxLines);
            string last = trimmed[^1];
            while (last.Length > 1 && MeasureWidth(font, last + "…", fontSize) > maxWidth)
                last = last[..^1];
            trimmed[^1] = last.TrimEnd() + "…";
            return trimmed;
        }

        return lines;
    }

    public static float MeasureWidth(Font font, string text, int fontSize) =>
        font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize).X;
}
