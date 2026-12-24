using UnityEngine;

// Touch instructions use the phone controls and text-only pacing. Shared story
// and desktop dialogue stay in the recorded voice catalogue.
public sealed partial class TutorialController
{
    const string PhoneWelcome = "Welcome, {playerName}! Give your cat a goal. Let's add one thing you want to do today.";
    const string PhoneOpenTasks = "Tap Tasks to open your list.";
    const string PhoneRewards = "Tap Rewards on Home to claim your daily goals. The first claim unlocks equipment management.";
    const string PhoneInbox = "Tap Inbox on Home to read mail and claim gifts. Deleting a letter also removes any unclaimed gift.";

    static string PhoneUnlock(int level, string feature) => $"You reached Lv. {level}! {feature} unlocked.";

    void ShowPhoneTasks(int step)
    {
        bool saved = progress.taskStep == 3;
        var (anchor, text) = step switch
        {
            5 => (tasks.TutorialAddTarget, saved ? "Tap + whenever you want to add another task." :
                tasks.QuickAddInput ? "Your draft is still here. Continue to finish it." : "Tap + to add a task. Start with something small."),
            6 when saved => (tasks.TutorialTaskTarget(progress.taskId), "Saved! Tap the task later to edit it, add notes or set a date."),
            6 => (tasks.TutorialAddTarget, "Give your task a name, then tap Save."),
            7 => (tasks.TutorialCompletionTarget(progress.taskId), "When you finish the task, tick its box to earn rewards for your cat."),
            0 => ((RectTransform)tasks.tabButtons[0].transform, "Today shows what's due. Use Daily for routines and Todo for one-off tasks."),
            4 => (tasks.TutorialSearchTarget, "Tap the magnifying glass to search titles, notes and tags."),
            27 => ((RectTransform)tasks.calendar.calendarMode.transform, "Open the calendar to plan ahead. Tap a date to see its tasks or add one."),
            _ => (tasks.TutorialMoreTarget, "Find Tags and History here. You can undo eligible completions in History.")
        };
        Show("task-page-" + step + (step == 6 && saved ? "-saved" : ""), text, anchor, step == 8 ? "Done" : "Continue");
    }

    string PhoneFocusHint(int step) => step switch
    {
        0 => "Pomodoro pairs a focus session with a break. Try 25 minutes of work and 5 minutes of rest.",
        1 => "Choose Pomodoro, Stopwatch to count up, or Countdown to work toward a time limit.",
        2 => focusPage.focusDurationCard.activeInHierarchy ? "Adjust your focus time here." : "Stopwatch counts up without a time limit.",
        3 => focusPage.restDurationCard.activeInHierarchy ? "Choose a break length. Rest starts after your Pomodoro is saved." : "Only Pomodoro schedules a break.",
        4 => "Choose a tag to track how you spend your time. You can also leave it blank.",
        5 => "End Focus saves your time and earned rewards. Every full 25 minutes earns a ticket, up to the daily limit.",
        _ => "Tap Start Focus when you're ready. You can return to a running timer from Home."
    };

    static string PhoneEquipmentHint(int step) => step switch
    {
        0 => "Your gear lives here. Earn pieces from Boss wins or open a chest in Shop.",
        1 => "Equip one item per slot to improve attack, defence and speed.",
        2 => "Use the tabs to see all gear, head accessories, weapons or armour.",
        3 => "Tap an item to check its stats. Choose Equip to wear it.",
        4 => "Tap Upgrade on an item to review the cost. You choose how many levels to buy.",
        5 => "Auto Select equips the best combination for your current Boss.",
        _ => "Wear two or three pieces from one Boss set to earn bonuses."
    };

    static string PhoneBossHint(int step) => step switch
    {
        0 => "Earn Boss Tickets from Focus and daily rewards. Tap + by your tickets to buy more with Fish Coins.",
        1 => "Your level and gear affect your health, attack, defence and speed.",
        2 => "Tap Stages & Gear to preview bosses and rewards. Browsing costs no tickets.",
        3 => "Beat the previous boss and reach the required level to open the next stage.",
        4 => "Win 5, 10 and 15 times to unlock the weapon, armour and head accessory. Tap Claim to collect each piece.",
        5 => "Beat the third boss to open the Master Stage.",
        _ => "Tap Challenge to review the fight. One ticket is spent when you confirm."
    };

    void ShowPhoneSettings()
    {
        var (control, hint) = settingsStep switch
        {
            0 => (settings.sound.transform.parent, "Adjust sound effects and music separately. Tap a speaker to mute it."),
            1 => (settings.reduceMotion.transform.parent, "Turn on Reduce motion for fewer decorative effects."),
            2 => (settings.tagsButton.transform, "Manage tags for tasks and Focus. Choose a name and colour for each tag."),
            3 => (settings.defaultTaskTabs[0].transform.parent, "Choose which tab to open when you first visit Tasks."),
            _ => (settings.showDashboardTasks.transform.parent, "Choose which cards appear on Home and Rewards. Hiding a card keeps its data.")
        };
        Show("help-settings-" + settingsStep, hint, (RectTransform)control, settingsStep == 4 ? "Done" : "Continue");
    }
}
