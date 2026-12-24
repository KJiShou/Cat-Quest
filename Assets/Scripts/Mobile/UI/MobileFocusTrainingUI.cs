using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class MobileFocusTrainingUI : MonoBehaviour
{
    [SerializeField] internal RectTransform scene, timer, action;
    [SerializeField] private RectTransform safeContent;
    [SerializeField] private GameObject presentation;
    [SerializeField] private CanvasGroup controls;
    [SerializeField] private Animator cover, reveal;
    [SerializeField] private TMP_Text feedback;
    // Opaque interior of ninja-idle_00, in sprite pixels measured from the bottom left.
    private static readonly Rect WipeOpaqueArea = new Rect(395, 413, 228, 228);
    private const float WipeFullScale = 10f; // EndTransition and StartingTransition clip endpoints.
    private Vector2 lastWipeSize;
    private Rect lastSafe;
    private Vector2Int lastViewport;
    private FocusPanelUI panel;
    public bool IsEntering { get; private set; }
    private Vector2 timerMin, timerMax, actionMin, actionMax, feedbackMin, feedbackMax;

    private void Awake()
    {
        timerMin = timer.anchorMin;
        timerMax = timer.anchorMax;
        actionMin = action.anchorMin;
        actionMax = action.anchorMax;
        feedbackMin = feedback.rectTransform.anchorMin;
        feedbackMax = feedback.rectTransform.anchorMax;
    }

    internal void Open(FocusPanelUI owner, MobileHomeUI home, Action showTraining)
    {
        panel = owner;
        transform.SetAsLastSibling();
        presentation.SetActive(false);
        controls.interactable = controls.blocksRaycasts = false;
        gameObject.SetActive(true);
        FitSafeArea();
        if (!home || UiMotion.Reduced)
        {
            Show(showTraining);
            EnableControls();
            return;
        }
        IsEntering = true;
        StartCoroutine(Enter(home, showTraining));
    }

    private IEnumerator Enter(MobileHomeUI home, Action showTraining)
    {
        // Give the newly activated forest camera a frame to fit the phone.
        yield return null;
        yield return home.Cat.Depart();
        FitWipes();
        var closing = BeginWipe(cover);
        yield return FinishWipe(cover, closing);
        Show(showTraining);
        // Render the new preview beneath a fully opaque frame before opening the wipe.
        yield return new WaitForEndOfFrame();
        var opening = BeginWipe(reveal);
        cover.gameObject.SetActive(false);
        yield return FinishWipe(reveal, opening);
        reveal.gameObject.SetActive(false);
        EnableControls();
    }

    private void Show(Action showTraining)
    {
        presentation.SetActive(true);
        showTraining();
    }

    private void EnableControls()
    {
        IsEntering = false;
        controls.interactable = controls.blocksRaycasts = true;
        var button = panel.Controller.Phase switch
        {
            FocusPhase.Focusing => panel.endEarly,
            FocusPhase.Resting => panel.endRest,
            _ => panel.retry
        };
        if (EventSystem.current && button && button.gameObject.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(button.gameObject);
    }

    private static AnimatorStateInfo BeginWipe(Animator wipe)
    {
        wipe.gameObject.SetActive(true);
        wipe.updateMode = AnimatorUpdateMode.UnscaledTime;
        wipe.Rebind();
        wipe.Update(0);
        return wipe.GetCurrentAnimatorStateInfo(0);
    }

    private static IEnumerator FinishWipe(Animator wipe, AnimatorStateInfo state)
    {
        yield return new WaitForSecondsRealtime(state.length);
        // The coroutine can resume before the animator has evaluated its final frame.
        wipe.Play(state.fullPathHash, 0, 1f);
        wipe.Update(0);
    }

    private void FitWipes()
    {
        var size = ((RectTransform)transform).rect.size;
        if (size == lastWipeSize || size.x <= 0 || size.y <= 0) return;
        lastWipeSize = size;
        FitWipe(cover, size);
        FitWipe(reveal, size);
    }

    private static void FitWipe(Animator wipe, Vector2 size)
    {
        var image = wipe.GetComponent<Image>();
        var spriteSize = image.sprite.rect.size;
        var rect = image.rectTransform;
        float scale = Mathf.Max(size.x / WipeOpaqueArea.width, size.y / WipeOpaqueArea.height)
            * (1.06f / WipeFullScale);

        rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
        rect.pivot = WipeOpaqueArea.center / spriteSize;
        rect.sizeDelta = spriteSize * scale;
        rect.anchoredPosition = Vector2.zero;
    }

    private void LateUpdate()
    {
        FitSafeArea();
        if (IsEntering) FitWipes();
        if (!panel || !presentation.activeSelf) return;
        string text = panel.Controller.Phase == FocusPhase.Saving ? panel.allowance.text : "";
        if (feedback.text != text) feedback.text = text;
    }

    private void FitSafeArea()
    {
        var size = new Vector2Int(Screen.width, Screen.height);
        var safe = Screen.safeArea;
        if (size.x <= 0 || size.y <= 0 || (size == lastViewport && safe == lastSafe)) return;
        lastViewport = size;
        lastSafe = safe;
        safeContent.anchorMin = new Vector2(safe.xMin / size.x, safe.yMin / size.y);
        safeContent.anchorMax = new Vector2(safe.xMax / size.x, safe.yMax / size.y);
        bool wide = safe.width > safe.height;
        timer.anchorMin = wide ? new Vector2(.37f, .80f) : timerMin;
        timer.anchorMax = wide ? new Vector2(.63f, .96f) : timerMax;
        action.anchorMin = wide ? new Vector2(.37f, .04f) : actionMin;
        action.anchorMax = wide ? new Vector2(.63f, .19f) : actionMax;
        feedback.rectTransform.anchorMin = wide ? new Vector2(.1f, .2f) : feedbackMin;
        feedback.rectTransform.anchorMax = wide ? new Vector2(.9f, .31f) : feedbackMax;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        IsEntering = false;
        cover.gameObject.SetActive(false);
        reveal.gameObject.SetActive(false);
    }
}
