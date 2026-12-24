using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

public enum MainMenuPage { Dashboard, Tasks, Focus, Boss, CatHome, Leaderboard, Chat }

// Left navigation switches page containers while keeping the shared header and sidebar alive.
public sealed class MainMenuNavigation : MonoBehaviour
{
    public Button[] buttons;
    public GameObject[] pages;
    public MainMenuPage initialPage=MainMenuPage.Tasks;
    public TaskSystemUI taskSystem;
    public TMP_Text fishCoins, tickets;
    [SerializeField] Button addBossTicket;
    [SerializeField] BossTicketExchangeUI ticketExchange;
    public MainMenuPage CurrentPage { get; private set; }
    public event System.Action<MainMenuPage> PageChanged;
    public event System.Action<string> AccessDenied;
    public bool CanOpen(MainMenuPage page)
    {
        var tasks = service ?? GameDataManager.EnsureInstance().Service;
        if (page == MainMenuPage.Focus)
            return tasks.CanAccess(ProgressionFeature.Focus) || FocusRunner.EnsureInstance().Controller.Phase is FocusPhase.Focusing or FocusPhase.Saving or FocusPhase.Resting;
        if (page == MainMenuPage.Boss)
            return tasks.CanAccess(ProgressionFeature.Boss) || tasks.HasActiveBattle;
        return page != MainMenuPage.Leaderboard || tasks.CanAccess(ProgressionFeature.Leaderboard);
    }
    private SqlitePlayerService service;
    private UnityAction[] listeners;
    private MobileMainNavigation mobileNavigation;
    private float nextClockCheck;
    private void Start()
    {
        TryGetComponent(out mobileNavigation);
        service=GameDataManager.EnsureInstance().Service;
        service.Changed+=RefreshHeader;
        if(addBossTicket) addBossTicket.onClick.AddListener(OpenTicketExchange);
        listeners=new UnityAction[buttons.Length];
        for(int i=0;i<buttons.Length;i++) {
            int index=i; listeners[i]=()=>ShowPage((MainMenuPage)index);
            buttons[i].onClick.AddListener(listeners[i]);
        }
        ShowPage(CanOpen(initialPage) ? initialPage : MainMenuPage.Dashboard); RefreshHeader();
    }

    public RectTransform GetVisibleTarget(MainMenuPage page)
    {
        var target = mobileNavigation ? mobileNavigation.GetVisibleTarget(page) : null;
        return target ? target : buttons[(int)page].transform as RectTransform;
    }
    public bool ShowPage(MainMenuPage page)
    {
        int index=(int)page;
        if(index<0 || index>=pages.Length || !pages[index]) return false;
        if (!CanOpen(page)) { AccessDenied?.Invoke("Unlocks at Lv." + (page == MainMenuPage.Focus ? 2 : 5)); return false; }
        if(taskSystem.gameObject.activeInHierarchy && taskSystem.Service!=null && page!=MainMenuPage.Tasks)
            if(!taskSystem.PrepareToLeavePage(()=>ShowPage(page))) return false;
        if(CurrentPage==MainMenuPage.Boss && page!=MainMenuPage.Boss && pages[(int)MainMenuPage.Boss].activeInHierarchy)
        {
            var boss=pages[(int)MainMenuPage.Boss].GetComponent<BossPageUI>();
            if(boss && !boss.PrepareToLeavePage(()=>ShowPage(page))) return false;
        }
        if(CurrentPage==MainMenuPage.Dashboard && page!=MainMenuPage.Dashboard && pages[0].activeInHierarchy)
        {
            var dashboard=pages[0].GetComponentInChildren<DashboardTasksUI>();
            if(dashboard && !dashboard.PrepareToLeavePage(()=>ShowPage(page))) return false;
        }
        // Mounted timer and dialog controls must return to the page before
        // Unity starts deactivating its hierarchy.
        if (CurrentPage == MainMenuPage.Focus && page != CurrentPage &&
            pages[(int)CurrentPage].TryGetComponent<FocusPanelUI>(out var focus))
            focus.CloseMobilePresentation();
        if (service != null) _ = service.RefreshDateAsync();
        if (page == MainMenuPage.Boss && CurrentPage != page && MobileMainNavigation.UseAdaptiveLayout)
            bossOrigin = CurrentPage;
        CurrentPage=page;
        for(int i=0;i<pages.Length;i++) {
            pages[i].SetActive(i==index);
            ((SidebarNavigationButton)buttons[i]).SetPageSelected(i==index);
        }
        RefreshHeader(); PageChanged?.Invoke(page); return true;
    }
    private void Update()
    {
        // Daily state still changes at midnight while a different page is visible.
        if(service!=null && Time.unscaledTime>=nextClockCheck) { nextClockCheck=Time.unscaledTime+1; _ = service.RefreshDateAsync(); }
    }
    private void RefreshHeader()
    {
        if(service==null) return;
        fishCoins.text=service.FishCoins.ToString(); tickets.text=service.Tickets.ToString();
        if(addBossTicket) addBossTicket.interactable=service.IsReady;
    }
    MainMenuPage bossOrigin;
    internal void LeaveMobileBoss()
    {
        if (!ShowPage(bossOrigin)) ShowPage(MainMenuPage.Dashboard);
    }

    internal void OpenBossTickets(Button source) => ticketExchange.Open(service, source);
    private void OpenTicketExchange() => ticketExchange.Open(service, addBossTicket);
    private void OnApplicationFocus(bool focus)
    {
        // Let Update check the date after Windows finishes activating the window.
        if (focus) nextClockCheck = 0;
    }
    private void OnDestroy()
    {
        if(service!=null) service.Changed-=RefreshHeader;
        if(addBossTicket) addBossTicket.onClick.RemoveListener(OpenTicketExchange);
        if(listeners!=null) for(int i=0;i<listeners.Length;i++)
            if(buttons[i]) buttons[i].onClick.RemoveListener(listeners[i]);
    }
}
