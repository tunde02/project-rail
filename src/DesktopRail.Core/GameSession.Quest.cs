using DesktopRail.Core.Companion;

namespace DesktopRail.Core;

public sealed partial class GameSession
{
    private PassengerQuestEngine? _quests;
    private Random _questRng = new();

     public event Action? QuestsChanged;

     public event Action<QuestViewItem>? QuestReady;

     public event Action<QuestCompletionRewardResult>? QuestCompleted;

    public bool HasQuestEngine => _quests is not null;

    public PassengerQuestCatalog QuestCatalog => _quests?.Catalog ?? PassengerQuestCatalog.Empty;

    public IReadOnlyList<QuestViewItem> OfferedQuests =>
        _quests?.BuildOfferedView() ?? (IReadOnlyList<QuestViewItem>)Array.Empty<QuestViewItem>();

    public IReadOnlyList<QuestViewItem> ActiveQuests =>
        _quests?.BuildActiveView() ?? (IReadOnlyList<QuestViewItem>)Array.Empty<QuestViewItem>();

    public double QuestSpawnCooldownSec => _quests?.CooldownRemainingSeconds ?? CompanionSettings.QuestSpawnCooldownSec;

     public int QuestAlertCount => IsCompanionUnlocked && _quests is not null ? _quests.AlertCount : 0;

       public void AttachQuests(PassengerQuestCatalog catalog, DateTimeOffset utcNow, Random? rng = null)
    {
        _ = utcNow;
        _quests = new PassengerQuestEngine();
        _quests.Restore(CompanionSettings.OfferedQuests, CompanionSettings.ActiveQuests, CompanionSettings.QuestSpawnCooldownSec, catalog);
        _questRng = rng ?? new Random();
        CompanionSettings = WithQuestState(CompanionSettings);
    }

     private CompanionStateSnapshot WithQuestState(CompanionStateSnapshot c) =>
        _quests is null
            ? c
            : c with
            {
                OfferedQuests = _quests.CaptureOffered(),
                ActiveQuests = _quests.CaptureActive(),
                QuestSpawnCooldownSec = _quests.CooldownRemainingSeconds,
            };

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

     public bool CompleteListenStoryQuest(string instanceId)
    {
        if (_quests is null || !IsCompanionUnlocked || !_quests.TryCompleteListenStory(instanceId)) return false;
        QuestStructureChanged();
        if (_quests.FindActive(instanceId) is { } item) QuestReady?.Invoke(item);
        return true;
    }

    public QuestViewItem? FindActiveQuest(string instanceId) => _quests?.FindActive(instanceId);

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

     private void RecordQuestKeystrokes(int count)
    {
        if (_quests is null || !IsCompanionUnlocked) return;
        if (_quests.RecordKeystrokes(count))
            OnQuestBecameReady();
    }

     private void RecordQuestFocusCompleted(FocusRewardResult? reward)
    {
        if (_quests is null || !IsCompanionUnlocked) return;
        if (reward is not { TimeCheckPassed: true, Blocks: > 0 }) return;
        if (_quests.RecordFocusCompleted())
            OnQuestBecameReady();
    }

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
