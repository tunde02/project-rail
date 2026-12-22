using System;
using System.Collections.Generic;
using System.Text;
using DesktopRail.Core;
using DesktopRail.Core.Companion;
using Godot;

namespace DesktopRail.Game;

/// <summary>
/// 일지 탭 안의 [승차권 스탬프 (N/14)] 전용 뷰(COMPANION_V2_TECH 7.2절).
/// - 스탬프 14종을 모두 보여 주되, 아직 열리지 않은 단위(featureGate)의 스탬프는 "이후 업데이트"로 잠가 표시한다.
/// - 뷰를 여는 순간의 미확인 스탬프는 NEW로 강조하고 미확인 목록을 비운다(일지 탭 배지에서 빠진다).
/// - 획득한 스탬프는 오른쪽 상세에서 에피소드 대사를 다시 볼 수 있다. 일지(Story.Journal)에는 넣지 않는다(1.4절 열거형 동결).
/// </summary>
public partial class JournalTab
{
    private Button? _stampsBtn;
    private HBoxContainer? _stampsPanel;
    private ScrollContainer? _stampsScroll;
    private GridContainer? _stampsGrid;
    private PanelContainer? _stampDetail;
    private VBoxContainer? _stampDetailVBox;

    private StyleBoxFlat? _stampUnlockedStyle;
    private StyleBoxFlat? _stampLockedStyle;
    private StyleBoxFlat? _stampGateStyle;
    private StyleBoxFlat? _stampSelectedStyle;

    private bool _stampMode;
    private string? _selectedStampId;
    private readonly HashSet<string> _newStampIds = new(StringComparer.Ordinal);
    private string _lastStampsSignature = "";

    /// <summary>스탬프 뷰를 보고 있는지(개발 캡처·스모크 확인용).</summary>
    public bool IsStampViewOpen => Visible && _stampMode;

    /// <summary>스탬프 뷰를 코드로 연다(개발 캡처·기록 하위 탭용).</summary>
    public void OpenStampView()
    {
        if (!_stampMode) ToggleStampMode();
    }

    /// <summary>스탬프 뷰를 닫고 일지 목록으로 돌아간다(기록 하위 탭용).</summary>
    public void CloseStampView()
    {
        if (_stampMode) ToggleStampMode();
    }

    private void ReadyStamps()
    {
        _stampsBtn = GetNodeOrNull<Button>("BgPanel/RootVBox/SummaryBar/SummaryHBox/StampsBtn");
        _stampsPanel = GetNodeOrNull<HBoxContainer>("BgPanel/RootVBox/StampsPanel");
        _stampsScroll = GetNodeOrNull<ScrollContainer>("BgPanel/RootVBox/StampsPanel/StampsScroll");
        _stampsGrid = GetNodeOrNull<GridContainer>("BgPanel/RootVBox/StampsPanel/StampsScroll/StampsGrid");
        _stampDetail = GetNodeOrNull<PanelContainer>("BgPanel/RootVBox/StampsPanel/StampDetail");
        _stampDetailVBox = GetNodeOrNull<VBoxContainer>("BgPanel/RootVBox/StampsPanel/StampDetail/StampDetailScroll/StampDetailVBox");

        if (_stampsBtn is not null)
        {
            _stampsBtn.FocusMode = FocusModeEnum.None;
            _stampsBtn.Pressed += ToggleStampMode;
            _stampsBtn.GuiInput += OnPassthroughGuiInput;
        }
        // 필터 버튼을 누르면 대사 목록으로 돌아간다.
        for (int i = 0; i < _filterBtns.Length; i++)
        {
            if (_filterBtns[i] is { } btn)
                btn.Pressed += LeaveStampMode;
        }
    }

    private void ExitStamps()
    {
        if (_stampsBtn is not null)
        {
            _stampsBtn.Pressed -= ToggleStampMode;
            _stampsBtn.GuiInput -= OnPassthroughGuiInput;
        }
        for (int i = 0; i < _filterBtns.Length; i++)
        {
            if (_filterBtns[i] is { } btn)
                btn.Pressed -= LeaveStampMode;
        }
        _stampUnlockedStyle?.Dispose(); _stampUnlockedStyle = null;
        _stampLockedStyle?.Dispose(); _stampLockedStyle = null;
        _stampGateStyle?.Dispose(); _stampGateStyle = null;
        _stampSelectedStyle?.Dispose(); _stampSelectedStyle = null;
    }

    private void ApplyStampsScale(float scale, int btnFs)
    {
        int b1 = Math.Max(1, Mathf.RoundToInt(1f * scale));
        int b2 = Math.Max(1, Mathf.RoundToInt(2f * scale));
        StyleBoxFlat Box(Color bg, Color border, int bw) => new()
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = bw,
            BorderWidthRight = bw,
            BorderWidthTop = bw,
            BorderWidthBottom = bw,
            ContentMarginLeft = 7f * scale,
            ContentMarginRight = 7f * scale,
            ContentMarginTop = 5f * scale,
            ContentMarginBottom = 5f * scale,
        };
        _stampUnlockedStyle?.Dispose(); _stampUnlockedStyle = Box(new Color(0.20f, 0.16f, 0.10f, 0.96f), UiStyle.Brass, b1);
        _stampLockedStyle?.Dispose(); _stampLockedStyle = Box(UiStyle.CardBg, new Color(UiStyle.BrassDim.R, UiStyle.BrassDim.G, UiStyle.BrassDim.B, 0.6f), b1);
        _stampGateStyle?.Dispose(); _stampGateStyle = Box(new Color(0.08f, 0.07f, 0.11f, 0.90f), new Color(0.35f, 0.34f, 0.40f, 0.6f), b1);
        _stampSelectedStyle?.Dispose(); _stampSelectedStyle = Box(UiStyle.CardSelectedBg, UiStyle.BrassBright, b2);

        _stampDetail?.AddThemeStyleboxOverride("panel", _subPanelStyle);
        _stampsPanel?.AddThemeConstantOverride("separation", Math.Max(5, Mathf.RoundToInt(10f * scale)));
        _stampsGrid?.AddThemeConstantOverride("h_separation", Math.Max(3, Mathf.RoundToInt(6f * scale)));
        _stampsGrid?.AddThemeConstantOverride("v_separation", Math.Max(3, Mathf.RoundToInt(6f * scale)));
        _stampDetailVBox?.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(6f * scale)));
        if (_stampsBtn is not null)
        {
            _stampsBtn.AddThemeFontSizeOverride("font_size", btnFs);
            _stampsBtn.AddThemeStyleboxOverride("hover", _btnHoverStyle);
            _stampsBtn.AddThemeStyleboxOverride("pressed", _btnActiveStyle);
        }
        _lastStampsSignature = "";
    }

    private void ToggleStampMode()
    {
        _stampMode = !_stampMode;
        _lastStampsSignature = "";
        _newStampIds.Clear();
        if (_stampMode && _lastSession is not null)
        {
            foreach (string id in _lastSession.CompanionSettings.UnseenMilestoneIds)
                _newStampIds.Add(id);
            if (_selectedStampId is null && _newStampIds.Count > 0)
                foreach (string id in _newStampIds) { _selectedStampId = id; break; }
        }
        if (_stampsScroll is not null) _stampsScroll.ScrollVertical = 0;
    }

    private void LeaveStampMode()
    {
        if (!_stampMode) return;
        _stampMode = false;
        _newStampIds.Clear();
        _lastStampsSignature = "";
    }

    /// <summary>요약 줄의 스탬프 버튼을 갱신하고, 스탬프 뷰면 본문을 대신 그린다. 스탬프 뷰를 그렸으면 true.</summary>
    private bool UpdateStampsView(GameSession session)
    {
        var catalog = session.Milestones;
        var unlocked = session.CompanionSettings.UnlockedMilestones;
        int unseen = session.UnseenMilestoneCount;
        if (_stampsBtn is not null)
        {
            _stampsBtn.Visible = false;
        }

        bool show = _stampMode && catalog.Entries.Count > 0;
        if (_summaryBar is not null) _summaryBar.Visible = !show;
        if (_bodySplit is not null) _bodySplit.Visible = !show;
        if (_stampsPanel is not null) _stampsPanel.Visible = show;
        if (!show) return false;

        // 보고 있는 동안 새로 받은 스탬프도 NEW로 남기고 미확인 목록에서는 뺀다(일지 탭 배지 합산 해제).
        if (unseen > 0)
        {
            foreach (string id in session.CompanionSettings.UnseenMilestoneIds)
                _newStampIds.Add(id);
            session.MarkMilestonesSeen();
        }

        var progress = session.MilestoneProgress;
        bool joyUnlocked = CompanionGate.IsUnlocked(session.Story);
        int columns = Math.Max(1, Math.Min(3, (int)((_stampsScroll?.Size.X ?? 300f) / MathF.Max(1f, 162f * _scale))));
        var sb = new StringBuilder();
        sb.Append(columns).Append('|').Append(_scale.ToString("0.00")).Append('|').Append(_selectedStampId).Append('|')
          .Append(joyUnlocked ? 'J' : '-').Append('|');
        foreach (var def in catalog.Entries)
        {
            unlocked.TryGetValue(def.Id, out string? date);
            sb.Append(def.Id).Append(':').Append(date).Append(':')
              .Append(MilestoneCatalog.MetricValue(def.Metric, progress)).Append(':')
              .Append(_newStampIds.Contains(def.Id) ? 'N' : '-').Append(';');
        }
        string sig = sb.ToString();
        if (sig == _lastStampsSignature) return true;
        _lastStampsSignature = sig;

        if (_stampsGrid is not null)
        {
            _stampsGrid.Columns = columns;
            ClearChildren(_stampsGrid);
            foreach (var def in catalog.Entries)
                _stampsGrid.AddChild(BuildStampCell(def, unlocked, progress));
        }
        RefreshStampDetail(catalog, unlocked, progress, joyUnlocked);
        return true;
    }

    private Control BuildStampCell(MilestoneDef def, IReadOnlyDictionary<string, string> unlocked, in MilestoneProgress progress)
    {
        bool gateOpen = MilestoneCatalog.IsGateOpen(def);
        bool got = unlocked.TryGetValue(def.Id, out string? date);
        bool selected = string.Equals(def.Id, _selectedStampId, StringComparison.Ordinal);
        bool isNew = _newStampIds.Contains(def.Id);

        var cell = new PanelContainer
        {
            MouseFilter = MouseFilterEnum.Stop,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(Mathf.Round(136f * _scale), Mathf.Round(96f * _scale)),
            TooltipText = def.Description,
        };
        var style = selected ? _stampSelectedStyle : got ? _stampUnlockedStyle : gateOpen ? _stampLockedStyle : _stampGateStyle;
        if (style is not null) cell.AddThemeStyleboxOverride("panel", style);

        var vbox = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", Math.Max(3, Mathf.RoundToInt(5f * _scale)));
        cell.AddChild(vbox);

        // 스탬프 도장 인장(Stamp Seal) 비주얼: 획득 시 황동 이중 원 + 잉크 도장, 미획득 시 빈 도장 틀
        float sealPx = Mathf.Round(38f * _scale);
        var seal = new Control
        {
            CustomMinimumSize = new Vector2(sealPx, sealPx),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        bool capGot = got;
        bool capGate = gateOpen;
        float capScale = _scale;
        seal.Draw += () =>
        {
            Vector2 c = seal.Size * 0.5f;
            float r = MathF.Min(seal.Size.X, seal.Size.Y) * 0.44f;
            float wOuter = MathF.Max(1.5f, 2f * capScale);
            float wInner = MathF.Max(1f, 1.2f * capScale);
            if (capGot)
            {
                seal.DrawCircle(c, r, new Color(0.58f, 0.24f, 0.16f, 0.92f));
                seal.DrawArc(c, r, 0f, Mathf.Tau, 24, UiStyle.BrassBright, wOuter);
                seal.DrawArc(c, r * 0.76f, 0f, Mathf.Tau, 20, new Color(UiStyle.BrassBright.R, UiStyle.BrassBright.G, UiStyle.BrassBright.B, 0.72f), wInner);
                var font = ArtAssets.LoadUiFont();
                int fs = UiStyle.FontPx(10f, capScale, 8);
                Vector2 sz = font.GetStringSize("★", HorizontalAlignment.Left, -1, fs);
                float bx = c.X - sz.X * 0.5f;
                float by = c.Y + (font.GetAscent(fs) - font.GetDescent(fs)) * 0.5f;
                seal.DrawString(font, new Vector2(Mathf.Round(bx), Mathf.Round(by)), "★", HorizontalAlignment.Left, -1, fs, new Color(1f, 0.95f, 0.78f));
            }
            else if (capGate)
            {
                seal.DrawCircle(c, r, new Color(0.08f, 0.07f, 0.12f, 0.75f));
                // 점선 느낌의 8조각 아크로 빈 도장 자리를 표현한다.
                Color rim = new(UiStyle.BrassDim.R, UiStyle.BrassDim.G, UiStyle.BrassDim.B, 0.65f);
                for (int k = 0; k < 8; k++)
                {
                    float a0 = k * (Mathf.Tau / 8f) + 0.08f;
                    float a1 = (k + 1) * (Mathf.Tau / 8f) - 0.18f;
                    seal.DrawArc(c, r, a0, a1, 5, rim, wInner);
                }
            }
            else
            {
                seal.DrawCircle(c, r, new Color(0.06f, 0.06f, 0.09f, 0.65f));
                seal.DrawArc(c, r, 0f, Mathf.Tau, 18, new Color(0.32f, 0.31f, 0.38f, 0.50f), wInner);
            }
        };
        vbox.AddChild(seal);

        var title = new Label
        {
            Text = isNew ? $"{def.Title} ●" : def.Title,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MaxLinesVisible = 2,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        title.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(9.5f, _scale, 8));
        title.AddThemeColorOverride("font_color", got ? (isNew ? UiStyle.BrassBright : UiStyle.TextPrimary) : gateOpen ? UiStyle.TextSecondary : UiStyle.TextMuted);
        vbox.AddChild(title);

        if (got || !gateOpen)
        {
            var sub = new Label
            {
                Text = got ? $"{date}" : "추후 개방",
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipText = true,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            sub.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(8.5f, _scale, 8));
            sub.AddThemeColorOverride("font_color", got ? UiStyle.SuccessMint : UiStyle.TextMuted);
            vbox.AddChild(sub);
        }

        string id = def.Id;
        cell.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
            {
                cell.AcceptEvent();
                _selectedStampId = id;
                _lastStampsSignature = "";
                AudioController.TryPlaySfx("ui_click");
            }
            else
            {
                OnPassthroughGuiInput(e);
            }
        };
        return cell;
    }

    private void RefreshStampDetail(MilestoneCatalog catalog, IReadOnlyDictionary<string, string> unlocked, in MilestoneProgress progress, bool joyUnlocked)
    {
        if (_stampDetailVBox is null) return;
        ClearChildren(_stampDetailVBox);

        var def = catalog.FindById(_selectedStampId);
        if (def is null)
        {
            AddDetailLabel($"승차권 스탬프 {CountUnlocked(catalog, unlocked)}/{catalog.Entries.Count}", 10.5f, UiStyle.BrassBright);
            AddDetailLabel("스탬프를 누르면 조건과 태엽 소녀의 한마디를 볼 수 있습니다.", 9f, UiStyle.TextSecondary);
            return;
        }

        bool gateOpen = MilestoneCatalog.IsGateOpen(def);
        bool got = unlocked.TryGetValue(def.Id, out string? date);
        AddDetailLabel(def.Title, 11f, got ? UiStyle.BrassBright : UiStyle.TextPrimary);
        AddDetailLabel(def.Description, 9f, UiStyle.TextSecondary);
        if (!string.IsNullOrWhiteSpace(def.StampText))
            AddDetailLabel(def.StampText, 9f, UiStyle.TextMuted);
        if (got)
        {
            AddDetailLabel($"{date} 획득", 9f, UiStyle.SuccessMint);
            // 「기쁨」 해금 전에는 무표정 말투판(episodeBeforeJoy)이 있으면 그것을 보여 준다.
            foreach (var line in def.EpisodeFor(joyUnlocked))
            {
                string speaker = UiStyle.FormatSpeakerName(line);
                AddDetailLabel($"{speaker}: {line.Text}", 9.5f, UiStyle.TextPrimary);
            }
        }
        else if (gateOpen)
        {
            AddDetailLabel($"진행 {ProgressText(def, progress)}", 9f, UiStyle.AlertAmber);
            AddDetailLabel("스탬프를 받으면 태엽 소녀의 한마디를 볼 수 있습니다.", 9f, UiStyle.TextMuted);
        }
        else
        {
            AddDetailLabel("이후 업데이트에서 열리는 스탬프입니다.", 9f, UiStyle.TextMuted);
        }
    }

    private void AddDetailLabel(string text, float fontDp, Color color)
    {
        if (_stampDetailVBox is null) return;
        var lbl = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        lbl.AddThemeFontSizeOverride("font_size", UiStyle.FontPx(fontDp, _scale, 8));
        lbl.AddThemeColorOverride("font_color", color);
        _stampDetailVBox.AddChild(lbl);
    }

    private static string ProgressText(MilestoneDef def, in MilestoneProgress progress)
    {
        long value = Math.Min(MilestoneCatalog.MetricValue(def.Metric, progress), def.Threshold);
        return $"{value:N0}/{def.Threshold:N0}";
    }

    private static int CountUnlocked(MilestoneCatalog catalog, IReadOnlyDictionary<string, string> unlocked)
    {
        int n = 0;
        foreach (var def in catalog.Entries)
            if (unlocked.ContainsKey(def.Id)) n++;
        return n;
    }
}
