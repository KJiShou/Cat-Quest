using System;
using System.Linq;
using System.Threading.Tasks;

public enum FocusPhase { Ready, Focusing, Saving, Resting, Finished, Interrupted }

// Owns one live session. Only successful persistent settlement can start Rest.
public sealed class FocusController : IFocusPresentation
{
    public event Action Changed;
    // Reminder consumers observe committed results, never the timer before saving succeeds.
    public event Action<string> FocusCompleted;
    public event Action<string> RestCompleted;
    public FocusSessionOptions Options { get; private set; } = new FocusSessionOptions();
    public string SessionId => sessionId;
    public int FocusSeconds => Options.mode == FocusTimerMode.Stopwatch ? 0 : Options.focusMinutes * 60;
    public int RestSeconds => Options.mode == FocusTimerMode.Pomodoro ? Options.restMinutes * 60 : 0;
    public bool CountsUp => Options.mode == FocusTimerMode.Stopwatch && Phase != FocusPhase.Resting;
    public double DisplaySeconds => CountsUp ? (Phase == FocusPhase.Ready || Phase == FocusPhase.Interrupted ? 0 : ElapsedSeconds) : RemainingSeconds;
    public static int DisplaySecond(double seconds, bool countsUp) => (int)Math.Min(int.MaxValue, Math.Max(0, countsUp ? Math.Floor(seconds) : Math.Ceiling(seconds)));
    public static string FormatTime(double seconds, bool countsUp)
    {
        int value = DisplaySecond(seconds, countsUp);
        return value >= 3600 ? $"{value / 3600}:{value / 60 % 60:00}:{value % 60:00}" : $"{value / 60:00}:{value % 60:00}";
    }
    public bool Configure(FocusSessionOptions options)
    {
        if (options == null || !options.IsValid || Phase == FocusPhase.Focusing || Phase == FocusPhase.Saving || Phase == FocusPhase.Resting) return false;
        Options = options.Copy(); Phase = FocusPhase.Ready; ElapsedSeconds = 0; LastResult = null;
        Message = ""; Changed?.Invoke(); return true;
    }
    public FocusPhase Phase { get; private set; }
    public string Message { get; private set; } = "25 minutes of Focus, then 5 minutes of Rest.";
    // Transient operation failure, separate from ordinary status text. Keep it until
    // a successful retry so changing settings/pages cannot hide an unsaved result.
    public string ErrorMessage { get; private set; } = "";
    public double ElapsedSeconds { get; private set; }
    public double RemainingSeconds => Phase == FocusPhase.Resting ? Math.Max(0, RestSeconds - restElapsed)
        : Phase == FocusPhase.Ready || Phase == FocusPhase.Finished || Phase == FocusPhase.Interrupted ? FocusSeconds
        : Math.Max(0, FocusSeconds - ElapsedSeconds);
    public FocusSession LastResult { get; private set; }
    private int fishMinute = -1, fishReadVersion = -1, fishCount;
    private DateTime fishDate;
    public int SpectatorFishCount
    {
        get
        {
            if (Phase != FocusPhase.Focusing && Phase != FocusPhase.Saving)
                return Phase == FocusPhase.Resting || Phase == FocusPhase.Finished ? LastResult?.fishCoins ?? 0 : 0;
            int minute = (int)(Math.Min(ElapsedSeconds, TaskService.FocusSessionMinuteCap * 60d) / 60);
            var today = (service != null ? service.LocalNow : sqlite.LocalNow).Date;
            int version = service != null ? service.ReadVersion : sqlite.ReadVersion;
            if (fishMinute != minute || fishReadVersion != version || fishDate != today) {
                fishCount = service != null ? service.PreviewFocusFish(ElapsedSeconds) : sqlite.PreviewFocusFish(ElapsedSeconds);
                fishMinute = minute; fishReadVersion = version; fishDate = today;
            }
            return fishCount;
        }
    }
    private readonly TaskService service;
    private readonly SqlitePlayerService sqlite;
    private bool operationPending;
    public bool OperationPending => operationPending;
    private string sessionId;
    private double restElapsed;
    private bool early, cancel, invalid, skipRest;
    public FocusController(TaskService service) { this.service = service; }
    public FocusController(SqlitePlayerService service) { sqlite = service; }
    internal void FollowSharedSession(FocusSession session)
    {
        if (sqlite == null || !sqlite.CloudEnabled || operationPending) return;
        if (session == null) {
            if (Phase != FocusPhase.Focusing) return;
            Phase = FocusPhase.Finished; Message = "Focus ended on another device.";
            Changed?.Invoke(); return;
        }
        if (!DateTimeOffset.TryParse(session.startedUtc, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var start)) return;
        sessionId = session.id;
        Options = new FocusSessionOptions { mode=session.mode, focusMinutes=session.focusDurationSeconds/60,
            restMinutes=session.restDurationSeconds/60, questId=session.questId, questTitle=session.questTitle,
            occurrenceDay=session.occurrenceDay, tagIds=session.tagIds.ToList(), tagNames=session.tagNames.ToList() };
        Phase=FocusPhase.Focusing;
        ElapsedSeconds=Math.Max(0,(DateTimeOffset.UtcNow-start).TotalSeconds);
        if (!CountsUp) ElapsedSeconds=Math.Min(FocusSeconds,ElapsedSeconds);
        LastResult=null; ErrorMessage=""; Message="Focus is shared across your devices.";
        Changed?.Invoke();
    }
    public bool Start() => Start(Options);
    public bool Start(FocusSessionOptions options)
    {
        if (sqlite != null) throw new InvalidOperationException("Use StartAsync for persistent Focus sessions.");
        if (Phase == FocusPhase.Focusing || Phase == FocusPhase.Saving || Phase == FocusPhase.Resting) return false;
        if (!service.BeginFocus(options, out sessionId)) {
            Message = ErrorMessage = service.LastError ?? "The Focus session could not be saved.";
            Changed?.Invoke(); return false;
        }
        Options = options.Copy();
        var receipt = service.FocusReceipt(sessionId);
        Options.questTitle = receipt.questTitle; Options.occurrenceDay = receipt.occurrenceDay;
        Options.tagIds = receipt.tagIds.ToList(); Options.tagNames = receipt.tagNames.ToList();
        Phase = FocusPhase.Focusing; ElapsedSeconds = 0; restElapsed = 0; LastResult = null;
        ErrorMessage = "";
        Message = "Stay focused. Your cat is training with you.";
        Changed?.Invoke(); return true;
    }
    public void Advance(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return;
        if (Phase == FocusPhase.Focusing)
        {
            // A large gap cannot be verified as active time (sleep, paused player loop, debugger).
            if (seconds > 10 && sqlite?.CloudEnabled != true) { if (sqlite != null) _ = CancelAsync(true); else Cancel(true); return; }
            ElapsedSeconds = CountsUp ? ElapsedSeconds + seconds : Math.Min(FocusSeconds, ElapsedSeconds + seconds);
            if (!CountsUp && ElapsedSeconds >= FocusSeconds) {
                if (sqlite != null) _ = SettleAsync(false, false, false);
                else Settle(false, false, false);
            }
        }
        else if (Phase == FocusPhase.Resting)
        {
            restElapsed += seconds;
            if (restElapsed >= RestSeconds) FinishRest(true);
        }
    }
    public bool EndEarly() => Phase == FocusPhase.Focusing && Settle(!CountsUp, false, false);
    public bool Cancel(bool invalidate = false) => Phase == FocusPhase.Focusing && Settle(false, true, invalidate);
    private bool Settle(bool endedEarly, bool cancelled, bool invalidated, bool skipRestAfterSave = false)
    {
        early = endedEarly; cancel = cancelled; invalid = invalidated;
        skipRest = skipRestAfterSave;
        Phase = FocusPhase.Saving;
        return RetrySettlement();
    }
    public bool RetrySettlement()
    {
        if (sqlite != null) throw new InvalidOperationException("Use RetrySettlementAsync for persistent Focus sessions.");
        if (Phase != FocusPhase.Saving) return false;
        bool saved = cancel ? service.CancelFocus(sessionId, invalid) : service.FinishFocus(sessionId, ElapsedSeconds, early);
        if (!saved) {
            ErrorMessage = service.LastError ?? "Your Focus result could not be saved.";
            Message = ErrorMessage + " Retry to save this result.";
            Changed?.Invoke(); return false;
        }
        return ApplySettlement(service.FocusReceipt(sessionId));
    }
    private bool ApplySettlement(FocusSession receipt)
    {
        ErrorMessage = "";
        LastResult = receipt;
        if (cancel)
        {
            Phase = FocusPhase.Interrupted;
            Message = invalid ? "Focus interrupted. No rewards granted." : "Focus cancelled. No rewards granted.";
        }
        else
        {
            Phase = Options.mode == FocusTimerMode.Pomodoro && !skipRest ? FocusPhase.Resting : FocusPhase.Finished; restElapsed = 0;
            Message = sqlite?.CloudEnabled == true ? "Focus saved. Rewards settle when synced." :
                $"Focus saved: +{LastResult.experience} EXP, +{LastResult.fishCoins} Fish Coins, +{LastResult.tickets} Ticket."
                + (Phase == FocusPhase.Resting ? " Time to rest." : "");
        }
        string completedId = sessionId;
        bool completedNormally = !cancel && LastResult.status == FocusSessionStatus.Completed;
        Changed?.Invoke();
        if (completedNormally) FocusCompleted?.Invoke(completedId);
        return true;
    }
    public Task<bool> StartAsync() => StartAsync(Options);
    public async Task<bool> StartAsync(FocusSessionOptions options)
    {
        if (sqlite == null) return Start(options);
        if (operationPending || Phase == FocusPhase.Focusing || Phase == FocusPhase.Saving || Phase == FocusPhase.Resting) return false;
        var draft = options?.Copy();
        operationPending = true;
        var previous = Phase;
        Phase = FocusPhase.Saving; Changed?.Invoke();
        try {
            var started = await sqlite.BeginFocusAsync(draft);
            if (!started.Succeeded) { Phase = previous; Message = ErrorMessage = started.Message; Changed?.Invoke(); return false; }
            sessionId = started.Value;
            var fetched = await sqlite.FocusReceiptAsync(sessionId);
            if (!fetched.Succeeded || fetched.Value == null) {
                // Entry is already committed. Never start a second session because
                // its presentation read failed; invalidate this exact identity.
                await sqlite.CancelFocusAsync(sessionId, true);
                Phase = FocusPhase.Interrupted; Message = ErrorMessage = fetched.Message ?? "Could not read the saved Focus session."; Changed?.Invoke(); return false;
            }
            var receipt = fetched.Value;
            Options = draft;
            Options.questTitle = receipt.questTitle; Options.occurrenceDay = receipt.occurrenceDay;
            Options.tagIds = receipt.tagIds.ToList(); Options.tagNames = receipt.tagNames.ToList();
            Phase = FocusPhase.Focusing; ElapsedSeconds = 0; restElapsed = 0; LastResult = null;
            ErrorMessage = ""; Message = "Stay focused. Your cat is training with you."; Changed?.Invoke(); return true;
        } finally { operationPending = false; Changed?.Invoke(); }
    }
    public Task<bool> EndEarlyAsync() => EndEarlyAsync(skipRestAfterSave: false);
    public Task<bool> EndEarlyAsync(bool skipRestAfterSave)
    {
        if (Phase != FocusPhase.Focusing) return Task.FromResult(false);
        return sqlite == null ? Task.FromResult(Settle(!CountsUp, false, false, skipRestAfterSave))
            : SettleAsync(!CountsUp, false, false, skipRestAfterSave);
    }
    public Task<bool> CancelAsync(bool invalidate = false) => sqlite == null ? Task.FromResult(Cancel(invalidate))
        : Phase == FocusPhase.Focusing ? SettleAsync(false, true, invalidate) : Task.FromResult(false);
    private Task<bool> SettleAsync(bool endedEarly, bool cancelled, bool invalidated, bool skipRestAfterSave = false)
    {
        if (operationPending) return Task.FromResult(false);
        early = endedEarly; cancel = cancelled; invalid = invalidated;
        skipRest = skipRestAfterSave;
        Phase = FocusPhase.Saving; Changed?.Invoke();
        return RetrySettlementAsync();
    }
    public async Task<bool> RetrySettlementAsync()
    {
        if (sqlite == null) return RetrySettlement();
        if (operationPending || Phase != FocusPhase.Saving || string.IsNullOrEmpty(sessionId)) return false;
        operationPending = true;
        try {
            var saved = cancel ? await sqlite.CancelFocusAsync(sessionId, invalid) : await sqlite.FinishFocusAsync(sessionId, ElapsedSeconds, early);
            if (!saved.Succeeded) { ErrorMessage = saved.Message; Message = ErrorMessage + " Retry to save this result."; Changed?.Invoke(); return false; }
            return ApplySettlement(saved.Value);
        } finally { operationPending = false; Changed?.Invoke(); }
    }
    public void EndRest() => FinishRest(false);
    private void FinishRest(bool elapsed)
    {
        if (Phase != FocusPhase.Resting) return;
        string completedId = sessionId;
        Phase = FocusPhase.Finished; Message = "Rest finished. Start another Focus or return to Dashboard.";
        Changed?.Invoke();
        if (elapsed) RestCompleted?.Invoke(completedId);
    }
}
