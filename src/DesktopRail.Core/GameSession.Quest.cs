using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

/// <summary>
/// 동반자 v2 단위 ③: 단편 승객 퀘스트(COMPANION_V2_TECH 6절, D-V2-1 A안).
/// - 퀘스트 목록·스폰 쿨다운은 매 프레임 흐르는 실행 중 상태라 엔진이 들고, 저장할 때만 CompanionSettings에 넣는다
///   (WithCompanionRuntimeState). AttachQuests 전에는 엔진이 없어 스냅샷 원본을 그대로 둔다(기존 왕복 테스트 보호).
/// - 해금 전(!IsCompanionUnlocked)에는 스폰·진행·완료를 모두 막는다(1.2절).
/// - 진행(타자·감상)만 바뀐 프레임은 dirty를 세우지 않고 60초 주기 저장에 맡긴다. 목록 구조가 바뀌면 dirty.
/// </summary>
public sealed partial class GameSession
{
    private PassengerQuestEngine? _quests;
    private Random _questRng = new();

    /// <summary>퀘스트 목록·상태가 바뀌었을 때(제안·수락·거절·포기·만료·목표 달성·완료).</summary>
    public event Action? QuestsChanged;

    /// <summary>목표를 채워 완료 대기가 된 퀘스트(토스트용).</summary>
    public event Action<QuestViewItem>? QuestReady;

    /// <summary>보상을 지급하고 완료한 퀘스트.</summary>
    public event Action<QuestCompletionRewardResult>? QuestCompleted;

    public bool HasQuestEngine => _quests is not null;

    public PassengerQuestCatalog QuestCatalog => _quests?.Catalog ?? PassengerQuestCatalog.Empty;

    public IReadOnlyList<QuestViewItem> OfferedQuests =>
        _quests?.BuildOfferedView() ?? (IReadOnlyList<QuestViewItem>)Array.Empty<QuestViewItem>();

    public IReadOnlyList<QuestViewItem> ActiveQuests =>
        _quests?.BuildActiveView() ?? (IReadOnlyList<QuestViewItem>)Array.Empty<QuestViewItem>();

    public double QuestSpawnCooldownSec => _quests?.CooldownRemainingSeconds ?? CompanionSettings.QuestSpawnCooldownSec;

    /// <summary>새 제안 + 완료 대기 수. 해금 전에는 0(배지 숨김).</summary>
    public int QuestAlertCount => IsCompanionUnlocked && _quests is not null ? _quests.AlertCount : 0;

    /// <summary>
    /// 퀘스트 카탈로그를 붙이고 저장된 제안·진행 목록과 스폰 쿨다운을 복원한다. rng는 테스트용 주입(없으면 새 Random).
    /// </summary>
    public void AttachQuests(PassengerQuestCatalog catalog, DateTimeOffset utcNow, Random? rng = null)
    {
        _ = utcNow;
        _quests = new PassengerQuestEngine();
        _quests.Restore(CompanionSettings.OfferedQuests, CompanionSettings.ActiveQuests, CompanionSettings.QuestSpawnCooldownSec, catalog);
        _questRng = rng ?? new Random();
        CompanionSettings = WithQuestState(CompanionSettings);
    }

    /// <summary>엔진이 붙어 있으면 실행 중 퀘스트 상태로 덮어쓴다(없으면 원본 유지).</summary>
    private CompanionStateSnapshot WithQuestState(CompanionStateSnapshot c) =>
        _quests is null
            ? c
            : c with
            {
                OfferedQuests = _quests.CaptureOffered(),
                ActiveQuests = _quests.CaptureActive(),
                QuestSpawnCooldownSec = _quests.CooldownRemainingSeconds,
            };

    /// <summary>
    /// 매 프레임: 퀘스트 시계를 흘린다. wallDeltaSeconds는 배속 미적용 실경과(FrameStepOutcome.AppliedWallDeltaSeconds).
    /// 부재·차고 중에는 0으로 취급한다. isCompactOrMinimized(최소화·중간 뷰)면 기상 감상 퀘스트의 기한·누적을 멈춘다.
    /// </summary>
    public void UpdateQuests(double wallDeltaSeconds, bool isCompactOrMinimized, WeatherKind activeWeather)
    {
        if (_quests is null || !IsCompanionUnlocked) return;
        double dt = IsAway || IsInGarage ? 0.0 : wallDeltaSeconds;
        if (_quests.Tick(dt, isCompactOrMinimized, activeWeather, out _))
        {
            MarkDirty();
            RaiseNewlyReady();
            QuestsChanged?.Invoke();
        }
    }

    /// <summary>테스트·개발 시드: 지정 퀘스트를 제안 목록에 바로 넣는다.</summary>
    public string? ForceOfferQuest(string questId)
    {
        if (_quests is null) return null;
        string? id = _quests.ForceOffer(questId);
        if (id is not null) QuestStructureChanged();
        return id;
    }

    public bool AcceptQuest(string instanceId)
    {
        if (_quests is null || !IsCompanionUnlocked || !_quests.TryAccept(instanceId)) return false;
        QuestStructureChanged();
        return true;
    }

    public bool DeclineQuest(string instanceId)
    {
        if (_quests is null || !_quests.TryDecline(instanceId)) return false;
        QuestStructureChanged();
        return true;
    }

    public bool AbandonQuest(string instanceId)
    {
        if (_quests is null || !_quests.TryAbandon(instanceId)) return false;
        QuestStructureChanged();
        return true;
    }

    /// <summary>이야기 의뢰를 끝까지 듣고 선택지까지 골랐을 때만 부른다(도중 닫기는 완료가 아니다).</summary>
    public bool CompleteListenStoryQuest(string instanceId)
    {
        if (_quests is null || !IsCompanionUnlocked || !_quests.TryCompleteListenStory(instanceId)) return false;
        QuestStructureChanged();
        if (_quests.FindActive(instanceId) is { } item) QuestReady?.Invoke(item);
        return true;
    }

    public QuestViewItem? FindActiveQuest(string instanceId) => _quests?.FindActive(instanceId);

    /// <summary>
    /// 의뢰 완료: 납품 유형이면 자원을 먼저 차감하고, 보상을 즉시 지급한다.
    /// 금화 = CoinsMinutes × 현재 구간 기본 분당 수입 + FixedCoins, 연료 = FuelRatio × 탱크(넘치는 양은 버림), 톱니 = Gears.
    /// 납품 유형은 카탈로그 검증이 CoinsMinutes·FuelRatio를 0으로 강제해 후반 구간에서도 보상 가치 < 납품 가치가 유지된다.
    /// </summary>
    public QuestCompletionRewardResult? CompleteQuest(string instanceId, DateTimeOffset utcNow, out string? failReason)
    {
        failReason = null;
        if (_quests is null || !IsCompanionUnlocked)
        {
            failReason = "첫 감정 「기쁨」 해금 후에 의뢰를 받을 수 있습니다.";
            return null;
        }
        if (IsInGarage)
        {
            failReason = "차고 정차 중에는 의뢰를 마칠 수 없습니다.";
            return null;
        }
        if (!_quests.TryComplete(instanceId, Deliver, out var done, out failReason) || done is null)
            return null;

        var def = done.Def;
        double coins = def.Reward.CoinsMinutes * Simulation.BaseCoinIncomePerMin() + def.Reward.FixedCoins;
        Simulation.AddCoins(coins);
        double fuelAdded = Simulation.RefillFuelClamped(def.Reward.FuelRatio * Simulation.TankCapacity);
        Simulation.AddGears(def.Reward.Gears);

        Lifetime.AddQuestCompleted();
        CheckMilestones(utcNow);
        QuestStructureChanged();
        var result = new QuestCompletionRewardResult(instanceId, def, Math.Max(0.0, coins), fuelAdded, Math.Max(0.0, def.Reward.Gears));
        QuestCompleted?.Invoke(result);
        return result;
    }

    private bool Deliver(QuestKind kind, PassengerQuestDef def) => def.DeliverResource switch
    {
        DeliverResourceKind.Gears => Simulation.TrySpendGears(def.DeliverAmount),
        DeliverResourceKind.Fuel => Simulation.TrySpendFuel(def.DeliverAmount * Simulation.TankCapacity),
        _ => false,
    };

    /// <summary>RecordDailyKeystrokes에서 부른다: Keystrokes 선두 1건에만 더한다.</summary>
    private void RecordQuestKeystrokes(int count)
    {
        if (_quests is null || !IsCompanionUnlocked) return;
        if (_quests.RecordKeystrokes(count))
            OnQuestBecameReady();
    }

    /// <summary>UpdateFocusTimer의 집중 완료에서 부른다. 5분 이상·실경과 95% 검증을 통과한 완료만 센다.</summary>
    private void RecordQuestFocusCompleted(FocusRewardResult? reward)
    {
        if (_quests is null || !IsCompanionUnlocked) return;
        if (reward is not { TimeCheckPassed: true, Blocks: > 0 }) return;
        if (_quests.RecordFocusCompleted())
            OnQuestBecameReady();
    }

    /// <summary>역 도착 때 부른다(차고 정산 중 제외).</summary>
    private void TrySpawnQuestOnStation()
    {
        if (_quests is null || IsInGarage) return;
        if (_quests.OnStationArrived(Simulation.Section, IsCompanionUnlocked, _questRng))
            QuestStructureChanged();
    }

    private void OnQuestBecameReady()
    {
        MarkDirty();
        RaiseNewlyReady();
        QuestsChanged?.Invoke();
    }

    private void QuestStructureChanged()
    {
        MarkDirty();
        QuestsChanged?.Invoke();
    }

    private void RaiseNewlyReady()
    {
        if (_quests is null) return;
        foreach (string id in _quests.DrainJustReady())
        {
            if (_quests.FindActive(id) is { } item)
                QuestReady?.Invoke(item);
        }
    }
}
