using System;
using System.Collections.Generic;

[Serializable]
public class PlayerData
{
    public PlayerData DetachedCopy()
    {
        // Keep the small remainder on Unity serialization; avoid JSON for large histories.
        var header = (PlayerData)MemberwiseClone();
        header.tasks = null; header.tags = null; header.occurrences = null;
        header.history = null; header.focusSessions = null;
        var copy = UnityEngine.JsonUtility.FromJson<PlayerData>(UnityEngine.JsonUtility.ToJson(header));
        if (tutorial == null) copy.tutorial = null;
        copy.tasks = tasks?.ConvertAll(v => v?.DetachedCopy());
        copy.tags = tags?.ConvertAll(v => v?.DetachedCopy());
        copy.occurrences = occurrences?.ConvertAll(v => v?.DetachedCopy());
        copy.history = history?.ConvertAll(v => v?.DetachedCopy());
        copy.focusSessions = focusSessions?.ConvertAll(v => v?.DetachedCopy());
        return copy;
    }
    public TutorialProgress tutorial;
    public PetBond petBond;
    public string username;
    public int version = 6;
    public AppSettings settings;
    public AccountPreferences account;
    public bool equipmentUnlocked;
    public List<EquipmentItem> equipment = new List<EquipmentItem>();
    public List<EquipmentUpgradeReceipt> equipmentUpgrades = new List<EquipmentUpgradeReceipt>();
    public List<LootReceipt> lootReceipts = new List<LootReceipt>();
    public string equippedWeaponId, equippedBodyOutfitId, equippedHeadAccessoryId;
    public int masterStage = 1;
    public List<BossProgress> bossProgress = new List<BossProgress>();
    public List<BattleAttempt> battles = new List<BattleAttempt>();
    public int fishCoins;
    public int tickets;
    public string lastTicketExchangeId;
    public int lastTicketExchangeQuantity;
    public int experience;
    public bool tagsInitialized;
    public List<QuestTask> tasks = new List<QuestTask>();
    public List<QuestTag> tags = new List<QuestTag>();
    public List<TaskOccurrence> occurrences = new List<TaskOccurrence>();
    public List<TaskCompletion> history = new List<TaskCompletion>();
    public List<RewardDay> rewardDays = new List<RewardDay>();
    public List<FocusSession> focusSessions = new List<FocusSession>();
}

public enum TaskDifficulty { Easy, Normal, Hard }
public enum TaskTab { Today, Daily, Todo, Tags, History }
[Serializable] public class QuestTag { public QuestTag DetachedCopy() => (QuestTag)MemberwiseClone(); public string id; public string name; public string colorHex = TagColors.DefaultHex; }
[Serializable] public class QuestSubtask { public QuestSubtask DetachedCopy() => (QuestSubtask)MemberwiseClone(); public string id; public string title; }
[Serializable] public class QuestTask
{
    public QuestTask DetachedCopy()
    {
        var copy = (QuestTask)MemberwiseClone();
        copy.tagIds = tagIds == null ? null : new List<string>(tagIds);
        copy.subtasks = subtasks?.ConvertAll(v => v?.DetachedCopy());
        return copy;
    }
    public string id;
    public string title;
    public string description;
    public TaskDifficulty difficulty = TaskDifficulty.Normal;
    public bool daily;
    public RepeatUnit repeatUnit;
    public int repeatInterval;
    public int repeatWeekdays; // Monday = bit 0. Zero uses the start weekday on legacy weekly rules.
    public string repeatUntil; // Optional inclusive local date.
    public bool scheduled;
    public string date; // Local yyyy-MM-dd; start date for daily tasks.
    public int minuteOfDay; // Legacy save compatibility; no longer used for scheduling.
    public List<string> tagIds = new List<string>();
    public List<QuestSubtask> subtasks = new List<QuestSubtask>();
}
[Serializable] public class TaskOccurrence
{
    public TaskOccurrence DetachedCopy()
    {
        var copy = (TaskOccurrence)MemberwiseClone();
        copy.completedSubtaskIds = completedSubtaskIds == null ? null : new List<string>(completedSubtaskIds);
        return copy;
    }
    public string taskId;
    public string day; // Local date for daily tasks; "once" for ordinary tasks.
    public bool completed;
    public bool rewardGranted;
    public List<string> completedSubtaskIds = new List<string>();
}
[Serializable] public class TaskCompletion
{
    public TaskCompletion DetachedCopy()
    {
        var copy = (TaskCompletion)MemberwiseClone();
        copy.snapshot = snapshot?.DetachedCopy();
        copy.tagNames = tagNames == null ? null : new List<string>(tagNames);
        copy.tagColors = tagColors == null ? null : new List<string>(tagColors);
        return copy;
    }
    public string id;
    public string taskId;
    public string day;
    public string completedUtc;
    public string completedLocalDay;
    public string rewardedLocalDay;
    public QuestTask snapshot;
    public List<string> tagNames = new List<string>();
    public List<string> tagColors = new List<string>();
    public int fishCoins;
    public int experience;
    public bool revoked;
    public int tickets; // Historical automatic first-task tickets paid with this receipt.
}

[Serializable] public class RewardDay
{
    public RewardDay Copy() => (RewardDay)MemberwiseClone();
    public string day;
    public int taskExperience;
    public int taskFishCoins;
    public int focusMinutes;
    public int focusTickets;
    public bool questsClaimed;
    public bool focusClaimed;
    public int questsExperience, questsFishCoins, questsTickets;
    public int focusGoalExperience, focusGoalFishCoins;
    // Additive fields: legacy days are marked lazily without repricing old receipts.
    public bool rewardRulesInitialized, firstTaskSettled;
    public int taskTickets;
    public bool firstQuestClaimed;
    public int firstQuestExperience, firstQuestFishCoins;
}

public enum DailyRewardGoal { ThreeQuests, Focus25Minutes, FirstQuest }
public enum FocusSessionStatus { Running, Completed, EndedEarly, Cancelled, Invalid }
public enum FocusTimerMode { Pomodoro, Stopwatch, Countdown }
[Serializable] public class FocusSession
{
    public FocusSession DetachedCopy()
    {
        var copy = (FocusSession)MemberwiseClone();
        copy.tagIds = tagIds == null ? null : new List<string>(tagIds);
        copy.tagNames = tagNames == null ? null : new List<string>(tagNames);
        return copy;
    }
    // Zero in legacy receipts means the original level-one reward rules.
    public int rewardLevel;
    public FocusTimerMode mode;
    public double elapsedSeconds;
    public int focusDurationSeconds = 1500;
    public int restDurationSeconds = 300;
    public string questId, questTitle, occurrenceDay;
    public List<string> tagIds = new List<string>();
    public List<string> tagNames = new List<string>();
    public string id;
    public FocusSessionStatus status;
    public string startedUtc;
    public string completedUtc;
    public string rewardDay;
    public int eligibleMinutes;
    public double eligibleSeconds;
    public int rewardedMinutes;
    public int rawTickets;
    public int experience;
    public int fishCoins;
    public int tickets;
}

[Serializable] public sealed class FocusSessionOptions
{
    public FocusTimerMode mode;
    public int focusMinutes = 25, restMinutes = 5;
    public string questId, questTitle, occurrenceDay;
    public List<string> tagIds = new List<string>();
    public List<string> tagNames = new List<string>();
    public bool IsValid => Enum.IsDefined(typeof(FocusTimerMode), mode)
        && (mode == FocusTimerMode.Stopwatch || (focusMinutes >= 1 && focusMinutes <= (mode == FocusTimerMode.Countdown ? 180 : 60)))
        && (mode != FocusTimerMode.Pomodoro || (restMinutes >= 1 && restMinutes <= 60));
    public FocusSessionOptions Copy()
    {
        var copy = (FocusSessionOptions)MemberwiseClone();
        copy.tagIds = new List<string>(tagIds ?? new List<string>());
        copy.tagNames = new List<string>(tagNames ?? new List<string>());
        return copy;
    }
}

public readonly struct RewardAmounts
{
    public readonly int experience, fishCoins, tickets;
    public RewardAmounts(int experience, int fishCoins, int tickets = 0)
    { this.experience = experience; this.fishCoins = fishCoins; this.tickets = tickets; }
}
