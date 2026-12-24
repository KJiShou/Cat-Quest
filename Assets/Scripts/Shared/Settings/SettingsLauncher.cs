using UnityEngine;

public sealed class SettingsLauncher : MonoBehaviour
{
    public SettingsPanelUI settingsPrefab;
    [SerializeField] SettingsPanelUI instance;
    public void Open() => OpenFrom(gameObject);

    public void OpenFrom(GameObject opener)
    {
        if (instance) instance.Open(opener);
    }
    public void OpenUpdates(GameObject opener)
    {
        if (!instance || !instance.TryGetComponent<AppUpdatePanel>(out var updates)) return;
        instance.Open(opener);
        updates.Open();
    }
    public void OpenAIFromChat(GameObject opener)
    {
        if (instance) instance.OpenAIFromChat(opener);
    }
    public void OpenAccountFromPage(GameObject opener)
    {
        if (instance) instance.OpenAccountFromPage(opener);
    }
    internal void ReviewTask(GameObject opener, string taskId)
    {
        if (instance) instance.OpenTaskReview(opener, taskId);
    }
}
