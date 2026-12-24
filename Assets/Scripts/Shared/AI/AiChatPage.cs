using System;
using System.Linq;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

public sealed class AiChatPage : MonoBehaviour
{
    public TMP_InputField input;
    public TMP_Text status, empty;
    public TMP_Text reviewStatus;
    public AiThinkingWave thinking;
    public Button send, stop, retry, clear, settings, today, plan;
    public GameObject replyActions;
    public RectTransform content;
    public ScrollRect scroll;
    public AiChatRow messageTemplate;
    public AiChatDraftCard draftTemplate;
    public EditTaskDetailsUI editor;
    public Button saveDraft, cancelDraft;
    public GameObject editorOverlay, clearDialog;
    public Button confirmClear, cancelClear;
    ChatGptClient client;
    AiChatSession session;
    AiTaskDraft editing;
    readonly List<AiChatMessage> renderedMessages = new List<AiChatMessage>();
    readonly Dictionary<AiTaskDraft, (AiChatDraftCard card, string state, QuestTask task)> draftCards =
        new Dictionary<AiTaskDraft, (AiChatDraftCard, string, QuestTask)>();
    readonly List<AiChatRow> rows = new List<AiChatRow>();
    AiChatRow previewRow;
    string renderedPreview;
    bool backfilling;
    int nextMessage;
    bool requestedModels;
    Keyboard imeKeyboard;
    bool composing;
    void Awake()
    {
        var canvas = GetComponentInParent<Canvas>().rootCanvas.transform;
        editorOverlay.transform.SetParent(canvas, false); TaskUIBuilder.Stretch((RectTransform)editorOverlay.transform);
        send.onClick.AddListener(Send);
        stop.onClick.AddListener(() => session?.StopReply());
        retry.onClick.AddListener(() => {
            if (session == null || !session.CanRegenerate) return;
            CloseDraft();
            session.Regenerate();
        });
        clear.onClick.AddListener(() => {
            clearDialog.SetActive(true);
            MobilePopupLayout.Apply(clearDialog.transform.Find("Dialog") as RectTransform);
            Focus(cancelClear.gameObject);
        });
        cancelClear.onClick.AddListener(() => clearDialog.SetActive(false));
        confirmClear.onClick.AddListener(() => { CloseDraft(); session?.Clear(); clearDialog.SetActive(false); });
        today.onClick.AddListener(() => SendText("What tasks do I have today?"));
        plan.onClick.AddListener(() => { input.text = "Help me plan tasks for "; input.ActivateInputField(); });
        settings.onClick.AddListener(() => {
            FindFirstObjectByType<SettingsLauncher>().OpenAIFromChat(settings.gameObject);
        });
        saveDraft.onClick.AddListener(async () => {
            if (editing == null || !saveDraft.interactable) return;
            var draft = editor.ReadDraft(out _);
            var currentSession = session; var currentDraft = editing;
            saveDraft.interactable = false;
            bool saved = await currentSession.ConfirmAsync(currentDraft, draft);
            if (!this || !isActiveAndEnabled || session != currentSession || editing != currentDraft) return;
            saveDraft.interactable = true;
            if (saved) CloseDraft();
            else { reviewStatus.text = session.Status; reviewStatus.gameObject.SetActive(true); }
        });
        cancelDraft.onClick.AddListener(CloseDraft);
        editor.transform.Find("Header/Close").GetComponent<Button>().onClick.AddListener(CloseDraft);
        input.onSelect.AddListener(_ => ListenToIme(Keyboard.current));
        input.onDeselect.AddListener(_ => ListenToIme(null));
        input.onSubmit.AddListener(_ => { if (!composing) Send(); });
        input.lineType = TMP_InputField.LineType.MultiLineSubmit;
        input.characterLimit = 2000;
        input.onValueChanged.AddListener(_ => RefreshSendAvailability());
        float units = MobileDesignTokens.Units(transform);
        if (units > 0)
        {
            if (messageTemplate && messageTemplate.text)
                messageTemplate.text.fontSize = Mathf.Max(messageTemplate.text.fontSize, MobileDesignTokens.FontBody * units);
            if (draftTemplate && draftTemplate.summary)
                draftTemplate.summary.fontSize = Mathf.Max(draftTemplate.summary.fontSize, MobileDesignTokens.FontBody * units);
            if (input.textComponent)
                input.textComponent.fontSize = Mathf.Max(input.textComponent.fontSize, MobileDesignTokens.FontBody * units);
            if (input.placeholder is TMP_Text ph)
                ph.fontSize = Mathf.Max(ph.fontSize, MobileDesignTokens.FontBody * units);
            var inputLe = input.GetComponent<LayoutElement>();
            if (inputLe) inputLe.minHeight = Mathf.Max(inputLe.minHeight, MobileDesignTokens.ListRowHeight * units);
            if (send && send.TryGetComponent<LayoutElement>(out var sendLe))
            {
                sendLe.minWidth = Mathf.Max(sendLe.minWidth, MobileDesignTokens.MinTouchTarget * units);
                sendLe.minHeight = Mathf.Max(sendLe.minHeight, MobileDesignTokens.ListRowHeight * units);
            }
        }
    }
    void OnEnable() { client = ChatGptClient.EnsureInstance(); client.Changed += Refresh; Refresh(); }
    void ListenToIme(Keyboard keyboard)
    {
        if (imeKeyboard != null) imeKeyboard.onIMECompositionChange -= OnComposition;
        imeKeyboard = keyboard;
        composing = false;
        if (imeKeyboard != null) imeKeyboard.onIMECompositionChange += OnComposition;
    }
    void OnComposition(IMECompositionString value) => composing = value.Count > 0;
    void OnDisable()
    {
        ListenToIme(null);
        if (client) client.Changed -= Refresh;
        if (session != null) session.Changed -= Refresh;
        session = null; CloseDraft(); clearDialog.SetActive(false);
    }
    public void SendText(string text)
    {
        if (!client.Enabled || session == null || session.Busy) return;
        session.Send(text); Refresh();
    }
    void Send()
    {
        if (!send.isActiveAndEnabled || !send.interactable) return;
        int count = session.History.messages.Count;
        SendText(input.text);
        if (session.History.messages.Count > count) input.text = "";
    }
    void RefreshSendAvailability()
    {
        send.interactable = AppPlatform.WindowsDesktop && client && client.Enabled
            && session != null && session.Loaded && !session.Busy && !string.IsNullOrWhiteSpace(input.text);
    }
    void Refresh()
    {
        if (!client) return;
        if (!AppPlatform.WindowsDesktop) {
            status.text = "AI Chat is available in the Windows desktop version.";
            status.gameObject.SetActive(true);
            empty.text = "Create and manage your tasks on the Tasks page.";
            empty.gameObject.SetActive(true);
            input.interactable = send.interactable = today.interactable = plan.interactable = clear.interactable = false;
            stop.gameObject.SetActive(false); replyActions.SetActive(false); thinking.enabled = false;
            return;
        }
        if (client.Ready && !client.Busy && client.Connection.Connected && string.IsNullOrEmpty(client.Connection.Model) && !requestedModels) {
            requestedModels=true; client.LoadModels(); return;
        }
        if (session != client.Chat) {
            if (session != null) session.Changed -= Refresh;
            session = client.Chat; if (session != null) session.Changed += Refresh;
        }
        bool ready = client.Enabled && session != null && session.Loaded;
        bool busy = session != null && session.Busy;
        var events = UnityEngine.EventSystems.EventSystem.current;
        var selected = events ? events.currentSelectedGameObject : null;
        RefreshStatus();
        RefreshSendAvailability();
        today.interactable = plan.interactable = ready && !busy;
        send.gameObject.SetActive(!busy);
        stop.gameObject.SetActive(busy);
        if (busy && (selected == send.gameObject || selected == retry.gameObject)) Focus(stop.gameObject);
        if (!busy && selected == stop.gameObject) Focus(send.interactable ? send.gameObject : input.gameObject);
        retry.interactable = ready;
        clear.interactable = session != null;
        if (session == null) { replyActions.SetActive(false); return; }

        bool followBottom = AtBottom();
        var messages = session.History.messages;
        int count = session.VisibleMessageCount;
        int common = 0;
        while (common < renderedMessages.Count && common < count &&
            ReferenceEquals(renderedMessages[common], messages[common])) common++;
        bool changed = common != renderedMessages.Count || common != count;
        if (common < renderedMessages.Count) RemoveTail(common);
        empty.gameObject.SetActive(messages.Count == 0 && !string.IsNullOrWhiteSpace(empty.text));
        for (int i = common; i < count; i++) renderedMessages.Add(messages[i]);
        if (changed) AppendBatch();
        foreach (var message in messages)
            foreach (var draft in message.drafts) {
                if (!draftCards.TryGetValue(draft, out var previous)) continue;
                if (previous.state == draft.state && previous.task == draft.task) continue;
                BindCard(previous.card, draft);
            }
        SyncPreview(out bool previewLayoutChanged);
        changed |= previewLayoutChanged;
        changed |= SyncReplyActions();
        if (changed) KeepScroll(followBottom);
    }

    void RefreshStatus()
    {
        bool showingPreview = !string.IsNullOrEmpty(session?.PreviewText);
        status.text = !client.Ready ? "Loading AI connection…" : !client.Connection.Connected
            ? "Connect ChatGPT in AI Settings to start chatting." : session?.Status;
        status.gameObject.SetActive(!showingPreview && !string.IsNullOrEmpty(status.text));
        thinking.enabled = session != null && session.Busy && !showingPreview;
    }

    void RemoveTail(int common)
    {
        for (int i = common; i < nextMessage; i++) {
            Remove(rows[i].gameObject);
            foreach (var draft in renderedMessages[i].drafts) {
                if (draftCards.TryGetValue(draft, out var entry)) Remove(entry.card.gameObject);
                draftCards.Remove(draft);
            }
        }
        if (common < nextMessage) rows.RemoveRange(common, nextMessage - common);
        nextMessage = Math.Min(nextMessage, common);
        renderedMessages.RemoveRange(common, renderedMessages.Count - common);
    }

    static void Remove(GameObject item)
    {
        item.SetActive(false);
        Destroy(item);
    }

    bool AtBottom() => content.rect.height <= scroll.viewport.rect.height + 1 || scroll.verticalNormalizedPosition <= .02f;

    void KeepScroll(bool followBottom)
    {
        if (!followBottom) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(content);
        scroll.verticalNormalizedPosition = 0;
    }

    bool SyncPreview(out bool layoutChanged)
    {
        layoutChanged = false;
        string value = session.PreviewText;
        if (string.IsNullOrEmpty(value)) {
            if (!previewRow) return false;
            Remove(previewRow.gameObject);
            previewRow = null;
            renderedPreview = null;
            layoutChanged = true;
            return true;
        }
        if (backfilling || value == renderedPreview) return false;
        if (!previewRow) {
            previewRow = Instantiate(messageTemplate, content);
            previewRow.text.font = status.font;
            previewRow.gameObject.SetActive(true);
            layoutChanged = true;
        }
        float oldHeight = previewRow.bubble.sizeDelta.y;
        previewRow.ShowPreview(value);
        layoutChanged |= !Mathf.Approximately(oldHeight, previewRow.bubble.sizeDelta.y);
        renderedPreview = value;
        return true;
    }

    bool SyncReplyActions()
    {
        bool visible = !backfilling && session.CanRegenerate;
        bool changed = replyActions.activeSelf != visible;
        replyActions.SetActive(visible);
        if (visible) replyActions.transform.SetAsLastSibling();
        return changed;
    }

    void BindCard(AiChatDraftCard card, AiTaskDraft draft)
    {
        card.Bind(draft, () => OpenDraft(draft), () => session.Dismiss(draft));
        draftCards[draft] = (card, draft.state, draft.task);
    }
    void AppendBatch()
    {
        int end = Math.Min(nextMessage + 8, renderedMessages.Count);
        while (nextMessage < end) {
            var message = renderedMessages[nextMessage++];
            var row = previewRow && nextMessage == renderedMessages.Count && message.role == "assistant"
                ? previewRow : Instantiate(messageTemplate, content);
            if (row == previewRow) {
                previewRow = null;
                renderedPreview = null;
            }
            rows.Add(row);
            row.text.font = status.font; row.gameObject.SetActive(true); row.Bind(message);
            foreach (var draft in message.drafts) {
                var card = Instantiate(draftTemplate, content);
                card.summary.font = status.font; card.gameObject.SetActive(true); BindCard(card,draft);
            }
        }
        backfilling = nextMessage < renderedMessages.Count;
    }
    void LateUpdate()
    {
        LayoutMobileEditor();
        if (session == null || !backfilling && session.PreviewText == renderedPreview) return;
        bool followBottom = AtBottom();
        bool changed = backfilling;
        if (backfilling) AppendBatch();
        if (SyncPreview(out bool previewLayoutChanged)) RefreshStatus();
        changed |= previewLayoutChanged;
        changed |= SyncReplyActions();
        if (changed) KeepScroll(followBottom);
    }
    public void OpenDraft(AiTaskDraft draft)
    {
        if (draft.state != "pending") return;
        saveDraft.interactable=true;
        editing = draft; editorOverlay.transform.SetAsLastSibling(); editorOverlay.SetActive(true); editor.gameObject.SetActive(true);
        editor.LoadDraft(PlayerDataStore.Copy(draft.task), GameDataManager.EnsureInstance().Service.TagCatalog, draft.completed);
        editor.transform.Find("Header/Heading").GetComponent<TMP_Text>().text = string.IsNullOrEmpty(draft.targetId) ? "Review New Task" : "Review Task Changes";
        saveDraft.GetComponentInChildren<TMP_Text>().text = "Confirm & Save";
        if(reviewStatus) { reviewStatus.text=""; reviewStatus.gameObject.SetActive(false); }
        foreach(var toggle in editor.subtaskContent.GetComponentsInChildren<Toggle>(true)) toggle.interactable=false;
        Focus(editor.taskTitle.gameObject);
    }
    static void Focus(GameObject target) { if(UnityEngine.EventSystems.EventSystem.current) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(target); }
    void Update()
    {
        if(!UiInput.TabPressed && !UiInput.BackPressed) return;
        if(FindFirstObjectByType<SettingsPanelUI>()) return;
        if(UiInput.BackPressed) {
            if(clearDialog.activeSelf) { clearDialog.SetActive(false); Focus(clear.gameObject); }
            else if(editorOverlay.activeSelf) {
                if (MobileMainNavigation.UseAdaptiveLayout
                    && (TouchScreenKeyboard.visible || editor.DismissMobileSelection())) return;
                if(editor.datePicker.overlay.activeSelf) editor.datePicker.overlay.SetActive(false);
                else if(editor.timePicker.overlay.activeSelf) editor.timePicker.overlay.SetActive(false);
                else { CloseDraft(); Focus(input.gameObject); }
            }
            return;
        }
        var root=clearDialog.activeSelf?clearDialog:editorOverlay.activeSelf?editorOverlay:gameObject;
        var controls=root.GetComponentsInChildren<Selectable>().Where(s=>s.IsInteractable()).ToArray();
        if(controls.Length==0 || !UnityEngine.EventSystems.EventSystem.current)return;
        int current=Array.FindIndex(controls,s=>s.gameObject==UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject);
        int direction=UiInput.ShiftHeld?-1:1;
        Focus(controls[(current+direction+controls.Length)%controls.Length].gameObject);
    }
    private void LayoutMobileEditor()
    {
        if (!MobileMainNavigation.UseAdaptiveLayout || !editorOverlay.activeSelf || Screen.width < 1 || Screen.height < 1) return;
        var safe = Screen.safeArea;
        if (TouchScreenKeyboard.visible)
            safe.yMin = Mathf.Min(safe.yMax, Mathf.Max(safe.yMin, TouchScreenKeyboard.area.yMax));
        var form = (RectTransform)editor.transform;
        var min = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        var max = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        if (form.anchorMin != min) form.anchorMin = min;
        if (form.anchorMax != max) form.anchorMax = max;
    }

    void OnDestroy() { if(editorOverlay) Destroy(editorOverlay); }
    void CloseDraft()
    {
        editing = null;
        if (editor) { if(editor.datePicker.overlay) editor.datePicker.overlay.SetActive(false); if(editor.timePicker.overlay) editor.timePicker.overlay.SetActive(false); }
        if (editorOverlay) editorOverlay.SetActive(false);
    }
}
