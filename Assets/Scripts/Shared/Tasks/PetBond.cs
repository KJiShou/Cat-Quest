using System;
using System.Threading.Tasks;

// A value-type record stays with the existing SQLite profile and backup snapshot.
// Local play credits the profile directly. A shared save uses the server's receipts.
[Serializable]
public struct PetBond {
    public bool initialized;
    public int points, touches;
    public string day, touchIds;
    public double seconds;
    public int Rank => points >= 300 ? 4 : points >= 150 ? 3 : points >= 60 ? 2 : points >= 20 ? 1 : 0;

    public void Inherit(long tasks, double focusSeconds) {
        if (initialized) return;
        points = (int)Math.Min(20, Math.Max(0, tasks) * 3d + 2 * Math.Floor(Math.Max(0, focusSeconds) / 600));
        initialized = true;
    }

    public void AwardTask() => points = Math.Min(300, points + 3);

    void EnterDay(string today) {
        if (day == today) return;
        day = today;
        seconds = 0;
        touches = 0;
        touchIds = "";
    }

    public void Focus(string today, double duration) {
        EnterDay(today);
        seconds += duration;
        int units = (int)Math.Floor(seconds / 600);
        seconds -= units * 600;
        points = Math.Min(300, points + 2 * units);
    }

    public bool Touch(string today, string id) {
        if (string.IsNullOrEmpty(id) || id.Length > 80 || id.Contains("|")) return false;
        string token = "|" + id + "|";
        if (touchIds?.Contains(token) == true) return false;
        EnterDay(today);
        if (touches >= 5 || points >= 300) return false;
        touchIds += token;
        touches++;
        points++;
        return true;
    }
}

internal interface IPetHistory {
    PetBond InitialBond();
}

public sealed partial class SqlitePlayerService {
    public PetBond Bond => presentation?.petBond ?? default;

    static void LoadBond(PlayerData profile, IPlayerTransaction tx) {
        if (!profile.petBond.initialized && tx is IPetHistory history) profile.petBond = history.InitialBond();
    }

    public Task<OperationResult<bool>> PetTouchAsync(string id) {
        string today = TaskService.DateKey(clock.LocalNow);
        return ExecuteCommandAsync(tx => {
            var profile = tx.Read<PlayerData>(PlayerRecordKind.Profile, "profile");
            // An older server rejects this command and would block the entire offline journal.
            if (CloudEnabled && cloud.petBondVersion < 1) return false;
            if (!CloudEnabled) LoadBond(profile, tx);
            if (!profile.petBond.Touch(today, id)) return false;
            tx.Put(PlayerRecordKind.Profile, profile);
            return true;
        });
    }
}
