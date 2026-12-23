#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN
using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

public static class MacPetVerification {
    static int checks;
    static void Check(bool valid, string label) {
        if (!valid) throw new Exception(label);
        checks++;
    }
    public static async void Run() {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use batch mode without -quit.");
        string folder = Path.GetFullPath("Library/MacPetVerification/" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            Check(CompanionHost.PreferDesktopPet(-1, false), "New Windows player prefers the desktop pet");
            Check(!CompanionHost.PreferDesktopPet(-1, true), "Legacy widget setting retains the training window");
            Check(CompanionHost.PreferDesktopPet(1, true) && !CompanionHost.PreferDesktopPet(0, false),
                "Explicit widget selection wins");
            var b = new PetBond();
            b.Inherit(100, 6000);
            b.Inherit(0, 0);
            Check(b.points == 20, "Inheritance cap");
            int[] thresholds = { 0, 20, 60, 150, 300 };
            for (int i = 0; i < thresholds.Length; ++i) {
                b.points = thresholds[i];
                Check(b.Rank == i, "Rank boundary");
                if (i > 0) {
                    b.points--;
                    Check(b.Rank == i - 1, "Previous rank");
                }
            }
            b = new PetBond();
            for (int i = 0; i < 7; ++i)
                b.Touch("d1", i.ToString());
            Check(b.points == 5 && b.Touch("d2", "new") && b.points == 6, "Daily limit");
            await CheckStorage(folder);
            Debug.Log("Pet storage and timing passed: " + checks);
            FocusImplementationVerification.Run();
            Debug.Log("Focus implementation passed");
            await SqliteFocusStatisticsVerification.Run(folder, Check);
            Debug.Log("Focus statistics passed");
            await SqliteMigrationSafetyVerification.Run(folder, Check);
            Debug.Log("PET PASS " + checks + " checks");
            EditorApplication.Exit(0);
        } catch (Exception ex) {
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    static async Task CheckStorage(string folder) {
        string db = Path.Combine(folder, "pet.sqlite3"), backup = Path.Combine(folder, "backup.sqlite3");
        var data = new PlayerData { username = "Pet test", experience = 100 };
        PlayerDataStore.Normalize(data);
        File.WriteAllText(Path.Combine(folder, "old.json"), JsonUtility.ToJson(data));
        var service = new SqlitePlayerService(new SqlitePlayerRepository(db, Path.Combine(folder, "old.json")),
                                              new SystemTaskClock());
        try {
            Check((await service.InitializeAsync()).Succeeded, "Initialize");
            Check(service.Bond.initialized && service.Bond.points == 0, "Fresh profile");
            for (int i = 0; i < 3; i++)
                Check((await service.PetTouchAsync(i.ToString())).Value, "Touch");
            Check(!(await service.PetTouchAsync("2")).Value, "Duplicate touch");
            Check(!(await service.PetTouchAsync("0")).Value, "Delayed duplicate");
            for (int i = 0; i < 2; i++) {
                var created = await service.UpsertAsync(new QuestTask { title = "Sample " + i }, Array.Empty<string>());
                Check(created.Succeeded, "Create task " + created.Message);
                var receipt = await service.CompleteAsync(created.Value);
                Check(receipt.Succeeded, "Complete task " + receipt.Message);
                Check((await service.UndoCompletionAsync(receipt.Value.id)).Succeeded, "Undo");
                Check((await service.CompleteAsync(created.Value)).Succeeded, "Redo");
                var session =
                    await service.BeginFocusAsync(new FocusSessionOptions { mode = FocusTimerMode.Stopwatch });
                Check(session.Succeeded, "Start " + session.Message);
                for (int j = 0; j < 2; j++)
                    Check((await service.FinishFocusAsync(session.Value, 900, true)).Succeeded, "Settle");
            }
            Check(service.Bond.points == 15, "Expected 15 got " + service.Bond.points);
            Check((await service.TransferBackupAsync(backup, true)).Succeeded, "Backup");
            await service.PetTouchAsync("extra");
            for (int i = 0; i < 2; i++) {
                var restore = await service.TransferBackupAsync(backup, false);
                Check(restore.Succeeded && service.Bond.points == 15, "Restore " + restore.Message);
            }
            var legacy = (await service.ReadVerificationSnapshotAsync()).Value;
            legacy.petBond = default;
            string old = Path.Combine(folder, "prior.json");
            File.WriteAllText(old, JsonUtility.ToJson(legacy));
            for (int i = 0; i < 2; i++) {
                var imported = await service.TransferBackupAsync(old, false);
                Check(imported.Succeeded && service.Bond.points == 12, "Legacy import " + imported.Message);
            }
            var focus = new FocusController(service);
            foreach (var mode in new[] { FocusTimerMode.Pomodoro, FocusTimerMode.Countdown,
                                         FocusTimerMode.Stopwatch }) {
                Check(await focus.StartAsync(
                          new FocusSessionOptions { mode = mode,
                                                    focusMinutes = mode == FocusTimerMode.Pomodoro ? 25 : 5 }),
                      "Focus " + mode);
                int duration = mode == FocusTimerMode.Pomodoro ? 1500 : 300;
                for (int i = 0; i < duration; i++)
                    focus.Advance(1);
                if (mode == FocusTimerMode.Stopwatch) Check(await focus.EndEarlyAsync(), "Stopwatch end");
                while (focus.OperationPending)
                    await Task.Delay(15);
                Check(focus.LastResult?.status == FocusSessionStatus.Completed,
                      "Completion " + mode + " " + focus.Phase);
                if (focus.Phase == FocusPhase.Resting) focus.EndRest();
            }
        } finally {
            await service.CloseAsync();
        }
        service = new SqlitePlayerService(new SqlitePlayerRepository(db, Path.Combine(folder, "old.json")),
                                          new SystemTaskClock());
        try {
            Check((await service.InitializeAsync()).Succeeded, "Reopen");
            Check(service.Bond.points == 18, "Reopen after 35 min, got " + service.Bond.points);
        } finally {
            await service.CloseAsync();
        }
    }
}
#endif
