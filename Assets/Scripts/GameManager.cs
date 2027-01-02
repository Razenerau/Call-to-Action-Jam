using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using DG.Tweening;
using BreakInfinity;
using System.Linq.Expressions; // Used for smooth animations (tweens)

// The central hub of the game. It controls game state, resources, and main UI screens.
public class GameManager : MonoBehaviour {

    // Singleton pattern: Allows any script to easily access GameManager using GameManager.instance
    public static GameManager instance;
    
    // References to UI screens (Canvases)
    public GameObject MainGameCanvas;
    [SerializeField] private GameObject _codeUpgradeCanvas;
    [SerializeField] private GameObject _AIUpgradeCanvas;

    // References to text displays on the screen
    [SerializeField] private TextMeshProUGUI _resourceCountText;
    [SerializeField] private TextMeshProUGUI _endScreenDataText;
    [SerializeField] private TextMeshProUGUI _resourcePerSecondCountText;

    // Visual objects used for click animations
    [SerializeField] private GameObject _resourceObject;
    [SerializeField] private GameObject _backgroundObject;
    
    // Reference to the helper script that sets up upgrade buttons
    private InitializeUpgrades _initializeUpgrades;

    [Space]
    // Array holding all available upgrades created in the Unity Inspector
    public ResourceUpgrade[] CodingUpgrades;

    [Space]
    // Array holding all available upgrades created in the Unity Inspector
    public ResourceUpgrade[] AIUpgrades;

    // Prefab and parent transform for creating upgrade UI buttons dynamically
    [SerializeField] private GameObject _upgradeUIToSpawn;
    [SerializeField] private Transform _codingUpgradeUIParent;
    [SerializeField] private Transform _AIUpgradeUIParent;
    public GameObject ResourcePerSecondObjectToSpawn;

    // Player stats (using double for handling very large numbers)
    public BigDouble CurrentResourceCount { get; set; }
    public BigDouble TotalResourceCount { get; set; }
    public BigDouble CurrentResourcePerSecond { get;  set; }
    
    // Bonus resources added to every manual click
    public BigDouble ResourcePerClickUpgrade; //{ get;  set; }

    [Header("Saving")]
    [Tooltip("Save progress (data, upgrades, city) and load it when the game starts. Untick to always start a new game. " +
             "To wipe the save: AI Takeover > Delete saved progress.")]
    public bool SaveProgress = true;
    [Tooltip("Seconds between automatic saves (it also saves after each upgrade and when the game is closed).")]
    public float AutosaveSeconds = 5f;

    [Header("Hack and Automate buttons")]
    [Tooltip("Hack and Automate grow and shrink while one of their upgrades is affordable, and go back to normal when none is.")]
    public bool PulseUpgradeButtons = true;
    [Tooltip("How much bigger they get at the top of each pulse (0.08 = 8%).")]
    public float PulseAmount = 0.08f;
    [Tooltip("Pulses per second.")]
    public float PulseSpeed = 1.5f;
    [Tooltip("Optional. Empty: the CodeUpgradeScreenButton and AIUpgradeScreenButton on the canvas are used, wherever they are.")]
    public RectTransform HackButton, AutomateButton;

    [Header("Automate screen")]
    [Tooltip("The line at the top of the Automate screen with the number of active pigeons (research tree only). " +
             "Made by AI Takeover > Make research tree; empty: made when the game starts.")]
    public TextMeshProUGUI PigeonsActiveText;
    private Vector3 _hackScale, _automateScale;
    private bool _hackPulsing, _automatePulsing;

    // True once the saved game (if any) has been loaded, so saving can't overwrite it with a blank game.
    public bool ProgressLoaded { get; private set; }

    // How many times each upgrade was bought.
    private readonly Dictionary<ResourceUpgrade, int> _timesBought = new Dictionary<ResourceUpgrade, int>();

    // Fired after every upgrade purchase (the city opens when "Key Loggers" is bought, see CityManager).
    public static event System.Action<ResourceUpgrade> UpgradeBought;
    // The last purchase (for the statistics): how many were bought, and what they cost together.
    public struct Purchase { public int Count; public double Cost; }
    public static Purchase LastPurchase;

    // The data counter at the top of the screen (shaken when protesters steal data).
    public TextMeshProUGUI ResourceCountText => _resourceCountText;
    // The data per second under it, and the pigeon (the captcha window keeps clear of them).
    public TextMeshProUGUI ResourcePerSecondText => _resourcePerSecondCountText;
    public GameObject ResourceObject => _resourceObject;
    public GameObject AutomateScreen => _AIUpgradeCanvas;

    // Awake runs before Start when the scene loads
    private void Awake()
    {
        UpgradePrestigeLook();
        // Enforce the Singleton pattern so there is only ever one GameManager
        if (instance == null) {
            instance = this;
        }
        
        // Refresh text displays on screen launch
        UpdateResourceUI();
        UpdateResourcePerSecond();
        
        // Ensure player starts on the main game screen, not the upgrade menu
        _codeUpgradeCanvas.SetActive(false);
        if (_AIUpgradeCanvas != null) _AIUpgradeCanvas.SetActive(false);
        MainGameCanvas.SetActive(true);
        
        // Fetch the component and create all upgrade buttons on startup
        _initializeUpgrades = GetComponent<InitializeUpgrades>();
        _initializeUpgrades.Initialize(CodingUpgrades, _upgradeUIToSpawn, _codingUpgradeUIParent);

        _initializeUpgrades.Initialize(AIUpgrades, _upgradeUIToSpawn, _AIUpgradeUIParent);

        LoadProgress();

        KeepFooterVisible();
        if (HackButton == null) HackButton = FindFooterButton("CodeUpgradeScreenButton");
        if (AutomateButton == null) AutomateButton = FindFooterButton("AIUpgradeScreenButton");
        // The footer buttons' old Animators would set their size every frame (and leave them too big):
        // the pulse in PulseButton does that job now, so they're switched off before they first run.
        foreach (string name in FooterButtonNames)
        {
            RectTransform button = FindFooterButton(name);
            Animator animator = button != null ? button.GetComponent<Animator>() : null;
            if (animator != null) animator.enabled = false;
        }

        // The MENU button in the top left corner (title screen, volume, erase progress).
        GameMenu.ApplySavedVolume();
        if (ShowMenuButton)
        {
            Canvas canvas = MainGameCanvas != null ? MainGameCanvas.GetComponentInParent<Canvas>() : null;
            GameMenu.Create(canvas != null ? canvas.rootCanvas : null);
        }

        // The secret developer panel (type QUIRKY).
        {
            Canvas canvas = MainGameCanvas != null ? MainGameCanvas.GetComponentInParent<Canvas>() : null;
            DevPanel.Create(canvas != null ? canvas.rootCanvas : null);
            OnlineGame.Create();
            CaptchaManager.Create(canvas != null ? canvas.rootCanvas : null);
            ProtestRound.Create(canvas != null ? canvas.rootCanvas : null);
            if (ResearchTree.Instance != null || FindObjectOfType<ResearchTree>(true) != null)
            {
                ResearchCompleteWindow.Create(canvas != null ? canvas.rootCanvas : null);
                GamePrestige.Create(canvas != null ? canvas.rootCanvas : null);
            }
        }
    }

    #region Saving

    public int TimesBought(ResourceUpgrade upgrade) =>
        upgrade != null && _timesBought.TryGetValue(upgrade, out int n) ? n : 0;

    // Every upgrade with a name that stays the same when upgrades are added or moved around.
    public IEnumerable<(string id, ResourceUpgrade upgrade)> AllUpgrades()
    {
        var seen = new HashSet<string>();
        foreach (var (list, upgrades) in new[] { ("Code", CodingUpgrades), ("AI", AIUpgrades) })
        {
            if (upgrades == null) continue;
            foreach (ResourceUpgrade upgrade in upgrades)
            {
                if (upgrade == null) continue;
                string id = $"{list}:{upgrade.Title}";
                for (int n = 2; !seen.Add(id); n++) id = $"{list}:{upgrade.Title}#{n}";
                yield return (id, upgrade);
            }
        }
    }

    [Tooltip("While the game is closed, the automation upgrades keep mining: the time away times the data per second " +
             "is added when a saved game is loaded.")]
    public bool EarnWhileAway = true;
    [Tooltip("The MENU button in the top left corner: back to the title screen, volume, erase progress.")]
    public bool ShowMenuButton = true;
    [Tooltip("At most this many hours away count (0 = no limit). Only used when there's no research tree in the scene.")]
    public float MaxHoursAway = 0f;
    [Tooltip("With the research tree: minutes away that count, for each Cloud Computing level (first: none researched).")]
    public float[] CloudComputingMinutes = { 0f, 30f, 60f, 120f };
    [Tooltip("Coming back to the game at least this many hours after the last welcome back bonus gives a new one: all data " +
             "times the multiplier for a few minutes. Only while Cloud Computing isn't researched.")]
    public float WelcomeBackHours = 3f;
    [Tooltip("How many minutes it lasts (real time, also while the game is paused or closed). 0 = no bonus.")]
    public float WelcomeBackMinutes = 5f;
    public float WelcomeBackMultiplier = 2f;
    // What the automations mined while the game was closed (shown in a "Welcome back" message).
    public double SecondsAway { get; private set; }
    public BigDouble EarnedWhileAway { get; private set; }

    private void LoadProgress()
    {
        SaveGame.Reload();
        // A fresh start after Takeover (the next prestige) keeps the starting data and upgrades set in the scene.
        if (SaveProgress && SaveGame.Loaded != null && !SaveGame.Loaded.FreshStart)
        {
            SaveData data = SaveGame.Loaded;
            CurrentResourceCount = SaveGame.Join(data.DataM, data.DataE);
            TotalResourceCount = SaveGame.Join(data.TotalM, data.TotalE);
            BigDouble startPerClick = ResourcePerClickUpgrade;   // what a key gives without upgrades
            ResourcePerClickUpgrade = SaveGame.Join(data.PerClickM, data.PerClickE);
            BigDouble perSecond = SaveGame.Join(data.PerSecondM, data.PerSecondE);

            var saved = new Dictionary<string, UpgradeSave>();
            foreach (UpgradeSave u in data.Upgrades) saved[u.Id] = u;
            foreach (var (id, upgrade) in AllUpgrades())
            {
                if (!saved.TryGetValue(id, out UpgradeSave u)) continue;
                _timesBought[upgrade] = u.Bought;
                upgrade.Level = u.Bought;
                upgrade.CurrentUpgradeCost = upgrade.PriceAt(u.Bought);   // by today's prices, not the saved one
            }
            RefreshUpgradeButtons();

            // The placed pigeons' part of it gets a timer of its own (it changes when the city does).
            ResearchTree tree = ResearchTree.Instance != null ? ResearchTree.Instance : FindObjectOfType<ResearchTree>(true);
            BigDouble pigeons = tree != null && data.Pigeons != null ? (BigDouble)(data.Pigeons.Count * tree.PigeonBytesPerSecond) : 0;
            if (pigeons > perSecond) pigeons = perSecond;
            BigDouble bought = perSecond - pigeons;
            // A save from before the upgrades' formula changed: what its levels give now (once).
            if (data.UpgradeFormula != SaveData.CurrentUpgradeFormula)
            {
                ResourcePerClickUpgrade = startPerClick;
                bought = 0;
                foreach (var (_, upgrade) in AllUpgrades())
                {
                    BigDouble total = upgrade.TotalAt(upgrade.Level);
                    if (upgrade is ResourceUpgradePerSecondPerClick) bought += total;
                    else ResourcePerClickUpgrade += total;
                }
                perSecond = bought + pigeons;
            }

            // All the passive income bought so far, from one timer.
            if (bought > 0 && ResourcePerSecondObjectToSpawn != null)
            {
                GameObject timer = Instantiate(ResourcePerSecondObjectToSpawn, Vector3.zero, Quaternion.identity, RuntimeObjects.Group("Passive Income Timers"));
                timer.GetComponent<ResourcePerSecondTimer>().ResourcePerSecond = bought;
            }
            PigeonIncome = pigeons;
            if (pigeons > 0) PigeonTimer().ResourcePerSecond = pigeons;
            CurrentResourcePerSecond = perSecond;

            // The automations kept mining while the game was closed.
            if (EarnWhileAway && perSecond > 0 && System.DateTime.TryParse(data.SavedAt, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out System.DateTime savedAt))
            {
                double seconds = (System.DateTime.UtcNow - savedAt.ToUniversalTime()).TotalSeconds;
                int cloud = ResearchTree.SavedLevel(data, ResearchEffect.CloudComputing);
                if (cloud >= 0 && CloudComputingMinutes != null && CloudComputingMinutes.Length > 0)
                    seconds = System.Math.Min(seconds, CloudComputingMinutes[Mathf.Min(cloud, CloudComputingMinutes.Length - 1)] * 60.0);
                else if (MaxHoursAway > 0f) seconds = System.Math.Min(seconds, MaxHoursAway * 3600.0);
                if (seconds > 1.0)
                {
                    BigDouble earned = perSecond * seconds;
                    CurrentResourceCount += earned;
                    TotalResourceCount += earned;
                    SecondsAway = seconds;
                    EarnedWhileAway = earned;
                }
            }
            UpdateResourceUI();
            UpdateResourcePerSecond();
        }
        ProgressLoaded = true;

        if (SaveProgress)
        {
            var runner = new GameObject("Save (runtime)").AddComponent<SaveGameRunner>();
            runner.transform.SetParent(RuntimeObjects.Root, false);
            runner.Interval = Mathf.Max(1f, AutosaveSeconds);
            new GameObject("Welcome Back Bonus (runtime)").AddComponent<WelcomeBackBonus>().transform.SetParent(RuntimeObjects.Root, false);
        }
    }

    [ContextMenu("Delete saved progress")]
    private void DeleteSavedProgress() => SaveGame.Delete();

    #endregion

    private bool _countersFitted;

    [Tooltip("The Hack and Automate lists stop at their first and last upgrade instead of scrolling off the " +
             "screen (their Scroll View's Movement Type becomes Clamped and the list's height fits its upgrades).")]
    public bool KeepUpgradeListsOnScreen = true;
    [Tooltip("Empty room under the last upgrade, so its buttons can be scrolled up above the footer buttons.")]
    public float UpgradeListRoomAtBottom = 320f;
    [Tooltip("Hides the scrollbars of the Hack and Automate lists.")]
    public bool HideUpgradeListScrollbars = true;
    [Tooltip("While a research pick is needed (Research Complete, then the research screen until one is chosen), " +
             "the footer buttons (Hack, City, Automate, Research) slide down off the screen, and back up after.")]
    public bool HideFooterWhilePicking = true;
    [Tooltip("A shade behind the footer buttons that's much wider than the game (like Menu Buttons > Gradient) is " +
             "made as wide as the screen, so wide browser windows don't show its edges.")]
    public bool WidenFooterShade = true;
    public float FooterSlideSeconds = 0.35f;
    private float _listsFitAt;

    private void FitUpgradeLists()
    {
        if (!KeepUpgradeListsOnScreen || Time.unscaledTime < _listsFitAt) return;
        _listsFitAt = Time.unscaledTime + 0.5f;
        foreach (Transform parent in new[] { _codingUpgradeUIParent, _AIUpgradeUIParent })
        {
            if (parent == null || !parent.gameObject.activeInHierarchy) continue;
            var content = parent as RectTransform;
            var scroll = parent.GetComponentInParent<UnityEngine.UI.ScrollRect>();
            if (content == null || scroll == null) continue;
            if (scroll.movementType == UnityEngine.UI.ScrollRect.MovementType.Unrestricted)
                scroll.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
            if (HideUpgradeListScrollbars)
            {
                foreach (UnityEngine.UI.Scrollbar bar in new[] { scroll.verticalScrollbar, scroll.horizontalScrollbar })
                    if (bar != null) bar.gameObject.SetActive(false);
                scroll.verticalScrollbar = scroll.horizontalScrollbar = null;
            }
            UnityEngine.UI.LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float height = UnityEngine.UI.LayoutUtility.GetPreferredHeight(content) + Mathf.Max(0f, UpgradeListRoomAtBottom);
            if (height > 0f && Mathf.Abs(content.sizeDelta.y - height) > 1f)
                content.sizeDelta = new Vector2(content.sizeDelta.x, height);
        }
    }

    private void Update()
    {
        UpdatePixelLook();
        SlideFooter();
        WidenFooterShades();
        FitUpgradeLists();
        if (!_countersFitted)
        {
            // Once the canvas has its size: the data counters may not run past the edge of the screen.
            _countersFitted = true;
            KeepInsideCanvas(_resourceCountText);
            KeepInsideCanvas(_resourcePerSecondCountText);
            ShrinkToFit(_resourceCountText);
            ShrinkToFit(_resourcePerSecondCountText);
            KeepInsideBox(_resourceCountText);
            KeepInsideBox(_resourcePerSecondCountText);
        }
        if (HackButton == null) HackButton = FindFooterButton("CodeUpgradeScreenButton");
        if (AutomateButton == null) AutomateButton = FindFooterButton("AIUpgradeScreenButton");
        // With the research tree, Automate (what the pigeons mine) shows once Deploy Drones I is done.
        if (AutomateButton != null && ResearchTree.Instance != null)
        {
            bool show = ResearchTree.Has(ResearchEffect.DeployDrones, 1);
            if (AutomateButton.gameObject.activeSelf != show) AutomateButton.gameObject.SetActive(show);
        }
        bool hackOpen = HackScreenOpen;
        bool automateOpen = AutomateScreenOpen;
        if (automateOpen) UpdatePigeonsActive();
        Pulse(HackButton, hackOpen ? null : CodingUpgrades, ref _hackScale, ref _hackPulsing);
        Pulse(AutomateButton, automateOpen ? null : AIUpgrades, ref _automateScale, ref _automatePulsing);
        // The button of the open screen reads "Return" in red (see FooterButtonLook).
        if (HackButton != null) FooterButtonLook.On(HackButton).SetReturning(hackOpen);
        if (AutomateButton != null) FooterButtonLook.On(AutomateButton).SetReturning(automateOpen);
        // One screen at a time: opening an upgrade screen puts the city away.
        if ((hackOpen || automateOpen) && CityManager.Instance != null && CityManager.Instance.IsOpen)
            CityManager.Instance.View.Close();
    }

    // The footer buttons (Hack, City, Automate) sit in MainGame, which is switched off while an upgrade
    // screen is open. So that they can still be pressed to close it, they're moved into a "Footer" object of
    // their own next to MainGame, laid out exactly as before.
    private void KeepFooterVisible()
    {
        if (MainGameCanvas == null) return;
        var mainGame = MainGameCanvas.transform as RectTransform;
        if (mainGame == null || mainGame.parent == null) return;
        RectTransform hack = FindFooterButton("CodeUpgradeScreenButton");
        RectTransform automate = FindFooterButton("AIUpgradeScreenButton");
        RectTransform city = FindFooterButton("CityScreenButton");
        if (hack == null && automate == null && city == null) return;
        // Only the ones inside MainGame need moving (in the scene they may already sit elsewhere, like "Menu Buttons").
        bool inside = false;
        foreach (RectTransform button in new[] { hack, city, automate })
            if (button != null && button.parent == mainGame) inside = true;
        if (!inside)
        {
            HackButton = hack != null ? hack : HackButton;
            AutomateButton = automate != null ? automate : AutomateButton;
            return;
        }

        Transform existing = mainGame.parent.Find("Footer");
        RectTransform footer = existing as RectTransform;
        if (footer == null)
        {
            footer = new GameObject("Footer", typeof(RectTransform)).GetComponent<RectTransform>();
            footer.SetParent(mainGame.parent, false);
            footer.anchorMin = mainGame.anchorMin;
            footer.anchorMax = mainGame.anchorMax;
            footer.pivot = mainGame.pivot;
            footer.offsetMin = mainGame.offsetMin;
            footer.offsetMax = mainGame.offsetMax;
            footer.localScale = mainGame.localScale;
            footer.SetSiblingIndex(mainGame.GetSiblingIndex() + 1);
        }
        foreach (RectTransform button in new[] { hack, city, automate })
            if (button != null && button.parent == mainGame) button.SetParent(footer, false);
        HackButton = hack != null ? hack : HackButton;
        AutomateButton = automate != null ? automate : AutomateButton;
    }

    // Closes the upgrade screens (when the city opens).
    // Hack or Automate is open.
    public bool UpgradeScreenOpen => (_codeUpgradeCanvas != null && _codeUpgradeCanvas.activeSelf) || (_AIUpgradeCanvas != null && _AIUpgradeCanvas.activeSelf);

    public void CloseUpgradeScreens()
    {
        bool open = (_codeUpgradeCanvas != null && _codeUpgradeCanvas.activeSelf) || (_AIUpgradeCanvas != null && _AIUpgradeCanvas.activeSelf);
        if (open) OnResumeClicked();
    }

    // The footer buttons slide off the bottom of the screen while a research pick is needed, and back after.
    private readonly List<(RectTransform button, Vector2 home)> _footerHomes = new List<(RectTransform, Vector2)>();
    private bool _footerAway;

    private void SlideFooter()
    {
        bool away = HideFooterWhilePicking && (!string.IsNullOrEmpty(ResearchCompleteWindow.PickOwed) ||
                                                (ResearchScreen.Instance != null && ResearchScreen.Instance.MustChoose));
        if (away == _footerAway) return;
        _footerAway = away;
        if (away)
        {
            // Where they are now is where they come back to.
            _footerHomes.Clear();
            foreach (string name in FooterButtonNames)
            {
                RectTransform button = FindFooterButton(name);
                if (button == null) continue;
                button.DOKill();
                _footerHomes.Add((button, button.anchoredPosition));
            }
        }
        Canvas canvas = MainGameCanvas != null ? MainGameCanvas.GetComponentInParent<Canvas>(true) : null;
        var root = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
        var corners = new Vector3[4];
        foreach (var (button, home) in _footerHomes)
        {
            if (button == null) continue;
            Vector2 target = home;
            if (away && root != null && button.parent != null)
            {
                // Down by as much as it takes for its top to pass the bottom of the screen.
                button.GetWorldCorners(corners);
                Vector3 rootBottom = root.TransformPoint(new Vector3(0f, root.rect.yMin, 0f));
                float worldDrop = corners[1].y - rootBottom.y + 40f * root.lossyScale.y;
                float drop = worldDrop / Mathf.Max(0.0001f, button.parent.lossyScale.y);
                target = home - new Vector2(0f, Mathf.Max(0f, drop));
            }
            button.DOKill();
            button.DOAnchorPos(target, FooterSlideSeconds).SetEase(away ? Ease.InBack : Ease.OutBack).SetUpdate(true);
        }
        if (!away) _footerHomes.Clear();
    }

    // Shades in the footer's part of the canvas wider than 1.5 times the game's width, with their widths in the scene.
    private List<(RectTransform shade, float width)> _footerShades;
    private float _shadeCanvasWidth = -1f;

    private void WidenFooterShades()
    {
        if (!WidenFooterShade || MainGameCanvas == null) return;
        Canvas canvas = MainGameCanvas.GetComponentInParent<Canvas>(true);
        var root = canvas != null ? canvas.rootCanvas.transform as RectTransform : null;
        if (root == null) return;
        float width = root.rect.width;
        if (Mathf.Abs(width - _shadeCanvasWidth) < 1f) return;
        _shadeCanvasWidth = width;
        if (_footerShades == null)
        {
            _footerShades = new List<(RectTransform, float)>();
            RectTransform button = FindFooterButton(FooterButtonNames[0]);
            Transform top = button;
            while (top != null && top.parent != null && top.parent != root) top = top.parent;
            if (top == null || top == root || top == MainGameCanvas.transform) return;
            var scaler = canvas.rootCanvas.GetComponent<UnityEngine.UI.CanvasScaler>();
            float game = scaler != null ? scaler.referenceResolution.x : 1080f;
            foreach (UnityEngine.UI.Image image in top.GetComponentsInChildren<UnityEngine.UI.Image>(true))
            {
                RectTransform rt = image.rectTransform;
                if (image.GetComponent<UnityEngine.UI.Selectable>() != null || !Mathf.Approximately(rt.anchorMin.x, rt.anchorMax.x)) continue;
                float scale = rt.lossyScale.x / Mathf.Max(0.0001f, root.lossyScale.x);
                if (rt.sizeDelta.x * scale >= game * 1.5f) _footerShades.Add((rt, rt.sizeDelta.x));
            }
        }
        foreach (var (shade, sceneWidth) in _footerShades)
        {
            if (shade == null) continue;
            float scale = shade.lossyScale.x / Mathf.Max(0.0001f, root.lossyScale.x);
            float need = (width + 40f) / Mathf.Max(0.0001f, scale);
            shade.sizeDelta = new Vector2(Mathf.Max(sceneWidth, need), shade.sizeDelta.y);
        }
    }

    // The Hack or Automate upgrade screen is open.
    public bool HackScreenOpen => _codeUpgradeCanvas != null && _codeUpgradeCanvas.activeInHierarchy;
    public bool AutomateScreenOpen => _AIUpgradeCanvas != null && _AIUpgradeCanvas.activeInHierarchy;

    private static readonly string[] FooterButtonNames = { "CodeUpgradeScreenButton", "AIUpgradeScreenButton", "CityScreenButton", "ResearchScreenButton" };

    // A footer button by name (spaces around it ignored), anywhere on the canvas, switched on or off.
    private RectTransform FindFooterButton(string name)
    {
        if (MainGameCanvas == null) return null;
        foreach (Transform child in MainGameCanvas.transform)
            if (child.name.Trim() == name) return child as RectTransform;
        Canvas canvas = MainGameCanvas.GetComponentInParent<Canvas>(true);
        if (canvas == null) return null;
        foreach (RectTransform rt in canvas.rootCanvas.GetComponentsInChildren<RectTransform>(true))
            if (rt.name.Trim() == name && rt.GetComponent<UnityEngine.UI.Button>() != null) return rt;
        return null;
    }

    // While one of the button's upgrades is affordable it pulses around its normal size; otherwise it is
    // put back to exactly its normal size. (The buttons' old Animator is switched off so it can't leave them big.)
    private void Pulse(RectTransform button, ResourceUpgrade[] upgrades, ref Vector3 normal, ref bool pulsing)
    {
        bool affordable = false;
        if (PulseUpgradeButtons && upgrades != null)
            foreach (ResourceUpgrade u in upgrades)
                if (u != null && CurrentResourceCount >= u.CurrentUpgradeCost && u.HasEnoughPigeons) { affordable = true; break; }
        PulseButton(button, affordable, ref normal, ref pulsing);
    }

    // The footer buttons' pulse, the same for Hack, Automate and City (during a protest): it grows by Pulse
    // Amount and back, Pulse Speed times a second, all in step. When it stops, the button is put back to its
    // normal size.
    public void PulseButton(RectTransform button, bool on, ref Vector3 normal, ref bool pulsing)
    {
        if (button == null) return;
        var animator = button.GetComponent<Animator>();
        if (animator != null && animator.enabled) animator.enabled = false;

        if (!pulsing) normal = button.localScale; // follows any change made while it's still
        if (on)
        {
            pulsing = true;
            float k = 1f + PulseAmount * 0.5f * (1f - Mathf.Cos(Time.unscaledTime * PulseSpeed * 2f * Mathf.PI));
            button.localScale = normal * k;
        }
        else if (pulsing)
        {
            pulsing = false;
            button.localScale = normal;
        }
    }

    #region Click Actions and Animations

    // Called whenever the player clicks the main resource button
    public void OnResourceClicked() {
        IncreaseCount();

        // DOTween animations: Scale up slightly on click, then shrink back to normal size
        _resourceObject.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(ResourceScaleBack);
        _backgroundObject.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(BackgroundScaleBack);
    }

    // Helper method to reset resource size after click animation
    private void ResourceScaleBack() {
        _resourceObject.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
    }
    
    // Helper method to reset background size after click animation
    private void BackgroundScaleBack() {
        _backgroundObject.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
    }

    // Adds base click value (1) plus any upgrades, then updates the UI
    public void IncreaseCount() {
        IncreaseCount(1.0);
    }

    // Same as IncreaseCount, with a multiplier (e.g. the typing streak). Returns the data added.
    public BigDouble IncreaseCount(double multiplier) {
        BigDouble gained = ResourcePerClickUpgrade * multiplier * Boosts.Data;
        CurrentResourceCount += gained;
        TotalResourceCount += gained;
        UpdateResourceUI();
        return gained;
    }

    #endregion

    #region Update View 

    // Shows the current data count again (after it went down, for example).
    public void RefreshResourceUI() {
        UpdateResourceUI();
    }
    
    // Updates screen text with current total resources
    private void UpdateResourceUI() {
        //_resourceCountText.text = CurrentResourceCount.ToString
        _resourceCountText.text = Adding.FormatBytesTitle(CurrentResourceCount);
        

        if (!SceneTimer.timerIsRunning) return;
        _endScreenDataText.text = Adding.FormatBytesTitle(TotalResourceCount);
    }

    // Updates screen text with current passive generation rate
    private void UpdateResourcePerSecond() {
        _resourcePerSecondCountText.text = Adding.FormatBytes(CurrentResourcePerSecond) + "/s";
    }
    
    // When a text's box (with its margins) reaches past the left or right edge of its canvas, the margin on
    // that side is pulled in so it ends padding units inside the edge. Auto-sized text then shrinks to fit
    // instead of being cut off. Texts that already fit are left as they are.
    // A long number gets smaller instead of running out of its box (down to half its size, on one line).
    public static void ShrinkToFit(TMP_Text text)
    {
        if (text == null || text.enableAutoSizing) return;
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = Mathf.Max(6f, text.fontSize * 0.5f);
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
    }

    // Keeps the text inside the picture of the box it sits on (its parent's Image, or else a sibling's): the
    // margins grow until the text area ends this far (canvas units) inside the box's edges. Works with
    // mirrored or scaled parents, since it measures in the text's own space.
    public static void KeepInsideBox(TMP_Text text, float padding = 16f)
    {
        if (text == null || text.transform.parent == null) return;
        UnityEngine.UI.Image box = text.transform.parent.GetComponent<UnityEngine.UI.Image>();
        if (box == null)
            foreach (Transform sibling in text.transform.parent)
                if (sibling != text.transform && sibling.TryGetComponent(out UnityEngine.UI.Image image) && image.enabled) { box = image; break; }
        if (box == null) return;
        RectTransform rt = text.rectTransform;
        var corners = new Vector3[4];
        box.rectTransform.GetWorldCorners(corners);
        float boxMin = float.MaxValue, boxMax = float.MinValue;
        foreach (Vector3 corner in corners)
        {
            float x = rt.InverseTransformPoint(corner).x;
            boxMin = Mathf.Min(boxMin, x);
            boxMax = Mathf.Max(boxMax, x);
        }
        // Canvas units to the text's own units.
        Vector3 a = rt.InverseTransformPoint(text.canvas != null ? text.canvas.rootCanvas.transform.TransformPoint(Vector3.zero) : Vector3.zero);
        Vector3 b = rt.InverseTransformPoint(text.canvas != null ? text.canvas.rootCanvas.transform.TransformPoint(Vector3.right) : Vector3.right);
        float pad = padding * Mathf.Max(0.0001f, Mathf.Abs(b.x - a.x));
        Rect area = rt.rect;
        Vector4 margin = text.margin;
        margin.x = Mathf.Max(margin.x, boxMin + pad - area.xMin);
        margin.z = Mathf.Max(margin.z, area.xMax - (boxMax - pad));
        if (area.width - margin.x - margin.z < area.width * 0.3f) return;   // the box is far smaller: leave it
        text.margin = margin;
    }

    public static void KeepInsideCanvas(TMP_Text text, float padding = 12f)
    {
        if (text == null || text.canvas == null) return;
        var screen = (RectTransform)text.canvas.rootCanvas.transform;
        RectTransform rt = text.rectTransform;
        Rect box = rt.rect;
        Vector4 margin = text.margin;
        float yMid = box.center.y;
        float left = screen.InverseTransformPoint(rt.TransformPoint(new Vector3(box.xMin + margin.x, yMid))).x;
        float right = screen.InverseTransformPoint(rt.TransformPoint(new Vector3(box.xMax - margin.z, yMid))).x;
        float width = box.width - margin.x - margin.z;
        if (Mathf.Abs(width) < 0.01f) return;
        // How many screen units one unit of the text's own box is (negative when it's flipped).
        float scale = (right - left) / width;
        if (Mathf.Abs(scale) < 0.0001f) return;
        Rect edges = screen.rect;
        float overRight = Mathf.Max(left, right) - (edges.xMax - padding);
        float overLeft = (edges.xMin + padding) - Mathf.Min(left, right);
        if (overRight > 0f)
        {
            if (scale > 0f) margin.z += overRight / scale; else margin.x += overRight / -scale;
        }
        if (overLeft > 0f)
        {
            if (scale > 0f) margin.x += overLeft / scale; else margin.z += overLeft / -scale;
        }
        text.margin = margin;
    }

    #endregion

    #region Navigation Buttons

    // Opens the upgrade menu screen
    public void OnCodeUpgradeClicked() {
        if (!SceneTimer.timerIsRunning) return;
        if (ResearchScreen.Instance != null) ResearchScreen.Instance.Hide();

        // Pressing the button again closes the screen (the button reads "Return" while it's open).
        if (!_codeUpgradeCanvas.activeSelf)
        {
            MainGameCanvas.SetActive(false);
            _AIUpgradeCanvas.SetActive(false);
            _codeUpgradeCanvas.SetActive(true);
        }
        else
            OnResumeClicked();
        
    }
    public void OnAIUpgradeClicked()
    {
        if (!SceneTimer.timerIsRunning) return;
        if (ResearchScreen.Instance != null) ResearchScreen.Instance.Hide();

        if(!_AIUpgradeCanvas.activeSelf)
        {
            MainGameCanvas.SetActive(false);
            _codeUpgradeCanvas.SetActive(false);
            _AIUpgradeCanvas.SetActive(true);
        }
        else
            OnResumeClicked();
    }

    // Returns to the main gameplay screen
    public void OnResumeClicked() {
        MainGameCanvas.SetActive(true);
        _codeUpgradeCanvas.SetActive(false);
        _AIUpgradeCanvas.SetActive(false);
    }

    #endregion

    #region Direct Resource Adjustments

    // Adds a specific amount of resources (used by passive timers or events)
    public void SimpleResourceIncrease(BigDouble amount) {
        amount *= Boosts.Data;
        CurrentResourceCount += amount;
        TotalResourceCount += amount;
        UpdateResourceUI();
    }
    
    // Gives back data an NPC stole, plus the kill bonus (refund > stolen).
    // Only the bonus counts as newly mined data.
    public void RecoverStolenData(BigDouble stolen, BigDouble refund) {
        CurrentResourceCount += refund;
        if (refund > stolen) TotalResourceCount += refund - stolen;
        UpdateResourceUI();
    }

    // "PIGEONS ACTIVE: n" at the top of the Automate screen, and how many are still waiting to be placed.
    private void UpdatePigeonsActive()
    {
        ResearchTree tree = ResearchTree.Instance;
        if (tree == null) return;
        if (PigeonsActiveText == null) PigeonsActiveText = MakePigeonsActiveText(_AIUpgradeCanvas, _resourceCountText != null ? _resourceCountText.font : null);
        if (PigeonsActiveText == null) return;
        if (_AIUpgradeCanvas != null) PutAtTopOfList(PigeonsActiveText.rectTransform, _AIUpgradeCanvas);
        // With protest rounds: the pigeons unlocked for protests (what the upgrades here need).
        int active = ProtestRound.ReplacesCity ? ProtestRound.PigeonsUnlocked : tree.PlacedPigeons.Count, waiting = tree.PigeonsToPlace;
        string text = $"PIGEONS ACTIVE: {active}";
        // With protest rounds the pigeons place themselves (ProtestRound), so none wait for the map.
        if (waiting > 0 && !ProtestRound.ReplacesCity) text += $"\n<size=60%>{waiting} more to place on the City map</size>";
        if (PigeonsActiveText.text != text) PigeonsActiveText.text = text;
    }

    // The pigeons line at the top of the Automate screen's list (inside its Scroll View, above the upgrades).
    // Also used by AI Takeover > Make research tree to put it in the scene. Finds the one already there first.
    public static TextMeshProUGUI MakePigeonsActiveText(GameObject automateScreen, TMP_FontAsset font)
    {
        if (automateScreen == null) return null;
        foreach (TextMeshProUGUI found in automateScreen.GetComponentsInChildren<TextMeshProUGUI>(true))
            if (found.name == "Pigeons Active")
            {
                PutAtTopOfList(found.rectTransform, automateScreen);
                return found;
            }
        Transform scroll = automateScreen.transform.Find("Scroll View");
        Transform parent = scroll != null ? scroll : automateScreen.transform;
        var go = new GameObject("Pigeons Active", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        PutAtTopOfList(rt, automateScreen);
        var text = go.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = "PIGEONS ACTIVE: 0";
        text.fontSize = 44f;
        text.enableAutoSizing = true;
        text.fontSizeMin = 16f;
        text.fontSizeMax = 44f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(0.3f, 0.85f, 1f);
        text.raycastTarget = false;
        return text;
    }

    // Room for the pigeons line above the first upgrade (canvas units).
    public const float PigeonsActiveHeight = 110f;

    // Puts the pigeons line at the top of the upgrade list (Scroll View > Viewport > Content), so it scrolls
    // with the list, stays inside the screen's window and pushes the first upgrade down to make room.
    // When the line sits on a panel of its own (Content > a panel > Pigeons Active), the panel goes there instead,
    // centered at the top with the size it has in the scene, and the line fills it.
    private static void PutAtTopOfList(RectTransform rt, GameObject automateScreen)
    {
        Transform content = automateScreen.transform.Find("Scroll View/Viewport/Content");
        if (content == null) return;
        bool onPanel = rt.parent != null && rt.parent != content && rt.parent.parent == content;
        if (!onPanel)
        {
            if (rt.parent == content) return;
            rt.SetParent(content, false);
            rt.SetAsFirstSibling();
            IgnoreLayout(rt);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(-40f, PigeonsActiveHeight - 10f);
            rt.anchoredPosition = new Vector2(0f, -5f);
            MakeRoom(content, Mathf.RoundToInt(PigeonsActiveHeight), true);
            return;
        }
        var panel = (RectTransform)rt.parent;
        var placed = panel.GetComponent<UnityEngine.UI.LayoutElement>();
        if (placed != null && placed.ignoreLayout) return;   // done already
        panel.SetAsFirstSibling();
        IgnoreLayout(panel);
        // Its size in the scene. A grid on the list may have squeezed it into an upgrade card's cell already: then
        // it gets the width of the list (less a margin) and the line's height instead.
        Vector2 size = panel.rect.size;
        var grid = content.GetComponent<UnityEngine.UI.GridLayoutGroup>();
        bool squeezed = grid != null && grid.enabled && Vector2.Distance(size, grid.cellSize) < 1f;
        if (squeezed || size.x < 10f || size.y < 10f)
        {
            float width = ((RectTransform)content).rect.width;
            size = new Vector2(width > 100f ? Mathf.Min(825f, width - 40f) : 800f, Mathf.Max(PigeonsActiveHeight, 131f));
        }
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.sizeDelta = size;
        panel.anchoredPosition = new Vector2(0f, -10f);
        // The line fills its panel, a little in from the edges.
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(16f, 8f);
        rt.offsetMax = new Vector2(-16f, -8f);
        // The first upgrade starts under the panel (the room made for the line before is replaced).
        MakeRoom(content, Mathf.RoundToInt(size.y + 20f), false);
    }

    private static void IgnoreLayout(RectTransform rt)
    {
        var layout = rt.GetComponent<UnityEngine.UI.LayoutElement>();
        if (layout == null) layout = rt.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
        layout.ignoreLayout = true;
    }

    // Room at the top of the list: added to what's there, or (add = false) set to this much.
    private static void MakeRoom(Transform content, int room, bool add)
    {
        var grid = content.GetComponent<UnityEngine.UI.LayoutGroup>();
        int before = grid != null ? grid.padding.top : 0;
        int after = add ? before + room : room;
        if (grid != null) grid.padding.top = after;
        var list = (RectTransform)content;
        list.sizeDelta += new Vector2(0f, after - before);
    }

    // What the placed pigeons mine per second. Counted in the data per second (so it's saved and mined while
    // away like the Automate upgrades), with a timer of its own so it can go down again: in a new city no
    // pigeons are placed yet.
    public BigDouble PigeonIncome { get; private set; }
    private ResourcePerSecondTimer _pigeonTimer;

    public void SetPigeonIncome(BigDouble amount)
    {
        if (amount < 0) amount = 0;
        BigDouble change = amount - PigeonIncome;
        if (change.ToDouble() == 0) return;
        PigeonIncome = amount;
        PigeonTimer().ResourcePerSecond = amount;
        SimpleResourcePerSecondIncrease(change);
    }

    private ResourcePerSecondTimer PigeonTimer()
    {
        if (_pigeonTimer == null)
        {
            var go = ResourcePerSecondObjectToSpawn != null
                ? Instantiate(ResourcePerSecondObjectToSpawn, Vector3.zero, Quaternion.identity, RuntimeObjects.Group("Passive Income Timers"))
                : new GameObject("Pigeon Income", typeof(ResourcePerSecondTimer));
            go.name = "Pigeon Income";
            if (go.transform.parent == null) go.transform.SetParent(RuntimeObjects.Group("Passive Income Timers"), false);
            _pigeonTimer = go.GetComponent<ResourcePerSecondTimer>();
        }
        return _pigeonTimer;
    }

    // Adds to the passive income per second value
    public void SimpleResourcePerSecondIncrease(BigDouble amount) {
        CurrentResourcePerSecond += amount;
        UpdateResourcePerSecond();
    }

    #endregion

    #region Purchasing Upgrades

    // The price and level on every upgrade button.
    public void RefreshUpgradeButtons()
    {
        foreach (Transform parent in new[] { _codingUpgradeUIParent, _AIUpgradeUIParent })
        {
            if (parent == null) continue;
            foreach (UpgradeButtonReferences button in parent.GetComponentsInChildren<UpgradeButtonReferences>(true))
            {
                if (button.ResourceUpgrade == null) continue;
                // Same format as after buying (Phishing's price of 1.16 B was shown as "1 Bytes" after a load).
                if (button.UpgradeButtonText != null)
                    button.UpgradeButtonText.text = Adding.FormatBytes(button.ResourceUpgrade.CurrentUpgradeCost);
                if (button.UpgradeButtonLevelText != null) button.UpgradeButtonLevelText.text = "Lvl: " + button.ResourceUpgrade.Level;
            }
        }
    }

    // The developer panel: buys an upgrade `count` times for free (the price goes up as if it was paid).
    public void DevGiveUpgrade(ResourceUpgrade upgrade, int count)
    {
        if (upgrade == null || count <= 0) return;
        upgrade.ApplyUpgrade(count);
        _timesBought[upgrade] = TimesBought(upgrade) + count;
        upgrade.CurrentUpgradeCost = upgrade.PriceAt(upgrade.Level);
        RefreshUpgradeButtons();
        RefreshResourceTexts();
        LastPurchase = new Purchase { Count = count, Cost = 0 };
        UpgradeBought?.Invoke(upgrade);
    }

    public void RefreshResourceTexts()
    {
        UpdateResourceUI();
        UpdateResourcePerSecond();
    }

    // Called when player attempts to buy an upgrade
    public void OnUpgradeButtonClick(ResourceUpgrade upgrade, UpgradeButtonReferences buttonRef)
    {
        Buy(upgrade, buttonRef, 1);
    }

    // Buys as many as the player can afford, in one go: one sound, one update of the texts.
    public void OnBuyMaxButton(ResourceUpgrade upgrade, UpgradeButtonReferences buttonRef)
    {
        Buy(upgrade, buttonRef, MaxBuyAtOnce);
    }

    [Tooltip("Buy Max buys at most this many at once.")]
    public int MaxBuyAtOnce = 10000;

    [Header("Early upgrade prices")]
    [Tooltip("On: the first levels of every upgrade are cheaper, because each one gives less than it did before the 1.5x " +
             "milestones. Off: the upgrades' own prices from the start.")]
    public bool CheaperEarlyLevels = true;
    [Tooltip("The first level's share of its own price (0.1: a tenth). It rises a little each level. 0.1 gets to the first " +
             "protest about as fast as before the milestones; higher is slower.")]
    [Range(0.01f, 1f)] public float FirstLevelPriceShare = 0.1f;
    [Tooltip("From this level on, upgrades cost their own price.")]
    public int FullPriceLevel = 100;

    // The share of its own price an upgrade costs at this level.
    public double EarlyPriceShare(int level) =>
        !CheaperEarlyLevels || level >= FullPriceLevel ? 1.0
            : System.Math.Pow(Mathf.Clamp(FirstLevelPriceShare, 0.01f, 1f), 1.0 - level / (double)FullPriceLevel);

    [Header("Pixel look (shows in a browser build, not in the editor)")]
    [Tooltip("The whole game, every screen and window, is drawn with fewer, bigger pixels that the browser scales up " +
             "sharp, for a chunky retro pixel look.")]
    public bool PixelLookOn = true;
    [Tooltip("How many of the layout's units (the 1080 x 1920 design the screens are made in) one pixel covers. " +
             "2: 540 pixels across, small texts (upgrade descriptions, the leaderboard) still read well. 3 and up: " +
             "chunkier, the smallest texts get hard to read. 1: no pixel look.")]
    [Range(1f, 6f)] public float PixelSize = 2f;

    [Header("Upgrade prestige")]
    [Tooltip("The Upgrade Panel's picture at each prestige: the first before any prestige, the second from the first " +
             "prestige (level 100; see Prestige Every on the upgrade), and so on. Past the last one, the last one " +
             "stays. The pictures show in their own colors. Empty: one picture that changes color (Prestige Colors).")]
    public PrestigeDesign[] PrestigeDesigns;

    [System.Serializable]
    public class PrestigeDesign
    {
        public string Name;
        [Tooltip("The picture. More than one: an animation, played in this order over and over.")]
        public Sprite[] Frames;
        [Tooltip("Pictures per second, when there's more than one.")]
        public float FramesPerSecond = 12f;
        [Tooltip("A moving rainbow behind the picture, which shows through its transparent parts.")]
        public bool RainbowBehind;
        [Tooltip("The picture's color behind the description, and behind the title: each text keeps its own color, or " +
                 "turns black or white where that reads better.")]
        public Color DescriptionBack = Color.white, TitleBack = Color.white;
        [Tooltip("Color of the confetti and the \"PRESTIGE\" text when an upgrade gets this picture.")]
        public Color EffectColor = Color.white;
    }

    // The design at this prestige tier (0: before the first prestige), or null without any.
    public PrestigeDesign DesignAt(int tier)
    {
        if (PrestigeDesigns == null || PrestigeDesigns.Length == 0) return null;
        PrestigeDesign design = PrestigeDesigns[Mathf.Clamp(tier, 0, PrestigeDesigns.Length - 1)];
        return design != null && design.Frames != null && design.Frames.Length > 0 && design.Frames[0] != null ? design : null;
    }

    [Tooltip("The rainbow behind a picture (Rainbow Behind): its saturation and brightness, how fast it moves " +
             "(rainbows per second) and how many rainbows fit across the panel.")]
    [Range(0f, 1f)] public float GlowSaturation = 0.85f, GlowBrightness = 1f;
    public float GlowSpeed = 0.4f, GlowCopies = 1f;
    private Texture2D _glow;
    private float _glowS, _glowV;

    public Texture2D GlowTexture
    {
        get
        {
            if (_glow == null) _glow = NewRainbowTexture("Prestige Glow");
            else if (Mathf.Approximately(_glowS, GlowSaturation) && Mathf.Approximately(_glowV, GlowBrightness)) return _glow;
            _glowS = GlowSaturation;
            _glowV = GlowBrightness;
            PaintRainbow(_glow, _glowS, _glowV);
            return _glow;
        }
    }

    [Tooltip("Only without Prestige Designs. On: the Upgrade Panel takes the roulette's rarity colors in order, as the roulette after a captcha has " +
             "them (Captcha Manager > Rarities): gray (the panel as it is) > blue > purple > pink > rainbow. Off: the " +
             "Prestige Colors below.")]
    public bool PrestigeColorsFromRoulette = true;
    [Tooltip("The Upgrade Panel's color after each prestige (level 100, 200, 300...; see Prestige Every on the " +
             "upgrade), when Prestige Colors From Roulette is off or there's no roulette. Its alpha is how strongly it " +
             "covers the panel's own color. Past the end of the list, each prestige gets a new color of its own.")]
    public Color[] PrestigeColors =
    {
        new Color(0.3f, 0.65f, 1f, 1f), new Color(0.75f, 0.35f, 1f, 1f), new Color(1f, 0.6f, 0.1f, 1f), new Color(1f, 0.2f, 0.75f, 1f),
    };
    [SerializeField, HideInInspector] private int _prestigeLookVersion;
    [Tooltip("Every prestige after the last color (pink) covers the Upgrade Panel with a moving rainbow instead of a " +
             "new color. Its saturation and brightness (dark enough that white text reads on every hue: 5.8 or more), " +
             "how strongly it covers the panel, how fast it moves (rainbows per second) and how many rainbows fit " +
             "across the panel.")]
    public bool RainbowAfterLastColor = true;
    [Range(0f, 1f)] public float RainbowSaturation = 0.8f, RainbowBrightness = 0.4f, RainbowCover = 0.9f;
    public float RainbowSpeed = 0.25f, RainbowCopies = 1f;
    private Texture2D _rainbow;

    // True when this prestige gets the moving rainbow (past the last rarity, or the last of Prestige Colors).
    public bool IsRainbowTier(int tier)
    {
        if (!RainbowAfterLastColor || tier < 1) return false;
        if (PrestigeColorsFromRoulette && CaptchaManager.Instance != null && CaptchaManager.Instance.Rarities != null)
        {
            CaptchaManager.Rarity[] rarities = CaptchaManager.Instance.Rarities;
            // A rainbow rarity (QUIRKY) is the rainbow here too: gray > blue > purple > pink > rainbow.
            if (tier < rarities.Length && rarities[tier] != null && rarities[tier].Rainbow) return true;
            return tier >= rarities.Length;
        }
        return tier > (PrestigeColors != null ? PrestigeColors.Length : 0);
    }

    // The rainbow, one row of hues that repeats sideways.
    public Texture2D RainbowTexture
    {
        get
        {
            if (_rainbow != null) return _rainbow;
            _rainbow = NewRainbowTexture("Prestige Rainbow");
            PaintRainbow(_rainbow, RainbowSaturation, RainbowBrightness);
            return _rainbow;
        }
    }

    private static Texture2D NewRainbowTexture(string name) =>
        new Texture2D(128, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = name };

    private static void PaintRainbow(Texture2D texture, float saturation, float brightness)
    {
        var pixels = new Color[texture.width];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.HSVToRGB(i / (float)pixels.Length, saturation, brightness);
        texture.SetPixels(pixels);
        texture.Apply(false);
    }

    public Color RainbowAt(float hue) => Color.HSVToRGB(Mathf.Repeat(hue, 1f), RainbowSaturation, RainbowBrightness);
    [Tooltip("No longer used: the prestige color now goes on the panel the upgrade is written on, not on the button.")]
    [HideInInspector] public float PrestigeInset = 6f;
    [Tooltip("The numbers in \"Add +1.2 KB/click\" and \"Total: ...\" are bold.")]
    public bool BoldIncreaseNumber = true;
    [Tooltip("Size of those numbers compared to the rest of the text (1.2: 20% bigger).")]
    public float IncreaseNumberSize = 1.2f;
    [Tooltip("On: those numbers have a color of their own (Increase Number Color). Off: the same color as the rest of their line.")]
    public bool ColorIncreaseNumber = false;
    [Tooltip("Color of those numbers: the same at every prestige (plain, colored and rainbow panels).")]
    public Color IncreaseNumberColor = new Color(0.4f, 1f, 0.3f, 1f);
    [Tooltip("A dark outline around the upgrade's description text (0: none), so the number reads on every panel, " +
             "light gray or dark, in one color. On the black text it hardly shows.")]
    [Range(0f, 0.5f)] public float DescriptionOutlineWidth = 0.2f;
    public Color DescriptionOutlineColor = new Color(0.05f, 0.05f, 0.05f, 1f);
    [Tooltip("On: the number's color changes with the panel, picked by measured contrast from Increase Number Color " +
             "and the colors below. Off: always Increase Number Color.")]
    public bool IncreaseNumberByContrast = false;
    [Tooltip("Only with Increase Number By Contrast: colors to try next, in order: the first that " +
             "does and isn't the text's own color is used (none: the one with the most contrast). With the defaults: " +
             "navy on the plain gray panel (black text), light green on the blue, purple, orange and pink ones (white " +
             "text there).")]
    public Color[] IncreaseNumberColors =
    {
        new Color(0f, 0.3f, 0.05f, 1f), new Color(0.32f, 0f, 0.08f, 1f), new Color(0f, 0f, 0.3f, 1f),
        new Color(0.55f, 1f, 0.45f, 1f), new Color(1f, 0.92f, 0.3f, 1f), Color.white, Color.black,
    };
    [Tooltip("Contrast ratio the number needs against its panel, measured as WCAG does (4.5 or more reads comfortably; " +
             "black on the plain gray panel is 5.2, white is 4.0).")]
    public float IncreaseNumberMinContrast = 4.5f;
    [Tooltip("No longer used: the Upgrade Panel keeps its own look before the first prestige.")]
    [HideInInspector] public Color PlainPanelColor = new Color(0.85f, 0.87f, 0.83f, 0f);
    [Tooltip("No longer used: the number's color is now picked by its measured contrast (Increase Number Colors).")]
    [HideInInspector] public bool IncreaseNumberContrast = true;
    [HideInInspector, Range(0.2f, 1f)] public float IncreaseNumberDarkness = 0.5f;

    [Header("Prestige unlock effects (when an upgrade reaches level 100, 200...)")]
    [Tooltip("The panel flashes white, then fades into its new color over this many seconds.")]
    public bool PrestigeFlash = true;
    public float PrestigeFlashSeconds = 0.6f;
    [Tooltip("How much the upgrade jumps (0.2: 20% bigger for a moment), and how far it shakes (degrees).")]
    public float PrestigePunch = 0.2f, PrestigeShakeDegrees = 6f;
    [Tooltip("A bright bar runs across the panel.")]
    public bool PrestigeShine = true;
    [Tooltip("Confetti bits that burst out of the panel (0: none), their size and how far they fly.")]
    public int PrestigeConfetti = 22;
    public float PrestigeConfettiSize = 16f, PrestigeConfettiDistance = 320f;
    [Tooltip("Text that pops up over the upgrade ({0}: the prestige number, {1}: how much this milestone multiplies the total by). " +
             "Empty: none.")]
    public string PrestigeTitle = "PRESTIGE {0}!\n<size=60%>x{1} TOTAL</size>";
    [Tooltip("The upgrade sound plays this many times, each a little higher (a rising chord), this many seconds apart.")]
    public int PrestigeSoundSteps = 3;
    public float PrestigeSoundPitch = 1.2f, PrestigeSoundPitchStep = 0.25f, PrestigeSoundGap = 0.12f;

    // Scenes saved with the round 54 prestige colors and the round 55 number colors get the rarity colors and the
    // number colors that also read on dark panels (once; colors changed by hand stay).
    private bool UpgradePrestigeLook()
    {
        if (_prestigeLookVersion >= 2) return false;
        // v2: one number color at every prestige (bright green with an outline), not the round 55 dark green.
        if (Mathf.Abs(IncreaseNumberColor.r - 0.05f) + Mathf.Abs(IncreaseNumberColor.g - 0.5f) + Mathf.Abs(IncreaseNumberColor.b - 0.1f) < 0.01f)
            IncreaseNumberColor = new Color(0.4f, 1f, 0.3f, 1f);
        if (_prestigeLookVersion >= 1) { _prestigeLookVersion = 2; return true; }
        var round54 = new[] { new Color(1f, 0.8f, 0.1f, 0.85f), new Color(0.75f, 0.35f, 1f, 0.85f), new Color(0.2f, 0.85f, 1f, 0.85f), new Color(1f, 0.3f, 0.65f, 0.85f), new Color(1f, 0.4f, 0.1f, 0.85f) };
        if (SameColors(PrestigeColors, round54))
            PrestigeColors = new[] { new Color(0.3f, 0.65f, 1f, 1f), new Color(0.75f, 0.35f, 1f, 1f), new Color(1f, 0.6f, 0.1f, 1f), new Color(1f, 0.2f, 0.75f, 1f) };
        var round55 = new[] { new Color(0f, 0.3f, 0.05f, 1f), new Color(0.32f, 0f, 0.08f, 1f), new Color(0f, 0f, 0.3f, 1f), Color.black };
        if (SameColors(IncreaseNumberColors, round55))
            IncreaseNumberColors = new[]
            {
                new Color(0f, 0.3f, 0.05f, 1f), new Color(0.32f, 0f, 0.08f, 1f), new Color(0f, 0f, 0.3f, 1f),
                new Color(0.55f, 1f, 0.45f, 1f), new Color(1f, 0.92f, 0.3f, 1f), Color.white, Color.black,
            };
        _prestigeLookVersion = 2;
        return true;
    }

    private static bool SameColors(Color[] a, Color[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b) + Mathf.Abs(a[i].a - b[i].a) > 0.01f) return false;
        return true;
    }

    // Sends the pixel look's settings to the page when they change (also while playing in a browser build).
    private UnityEngine.UI.CanvasScaler _pixelScaler;
    private void UpdatePixelLook()
    {
        if (_pixelScaler == null && MainGameCanvas != null)
        {
            Canvas canvas = MainGameCanvas.GetComponentInParent<Canvas>(true);
            if (canvas != null) _pixelScaler = canvas.rootCanvas.GetComponent<UnityEngine.UI.CanvasScaler>();
        }
        PixelLook.Apply(PixelLookOn, PixelSize, _pixelScaler);
    }

#if UNITY_EDITOR
    // Scenes saved with the first prestige colors (four, fully opaque) get the newer ones.
    private void OnValidate()
    {
        if (UpgradePrestigeLook()) UnityEditor.EditorUtility.SetDirty(this);
        var first = new[] { new Color(1f, 0.78f, 0.15f, 1f), new Color(0.75f, 0.35f, 1f, 1f), new Color(0.2f, 0.85f, 1f, 1f), new Color(1f, 0.3f, 0.65f, 1f) };
        if (PrestigeColors == null || PrestigeColors.Length != first.Length) return;
        for (int i = 0; i < first.Length; i++)
            if (!Mathf.Approximately(PrestigeColors[i].r, first[i].r) || !Mathf.Approximately(PrestigeColors[i].g, first[i].g) ||
                !Mathf.Approximately(PrestigeColors[i].b, first[i].b) || !Mathf.Approximately(PrestigeColors[i].a, first[i].a)) return;
        PrestigeColors = new[]
        {
            new Color(1f, 0.8f, 0.1f, 0.85f), new Color(0.75f, 0.35f, 1f, 0.85f), new Color(0.2f, 0.85f, 1f, 0.85f), new Color(1f, 0.3f, 0.65f, 0.85f),
            new Color(1f, 0.4f, 0.1f, 0.85f),
        };
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif

    // The color of a prestige tier (1: level 100): from the list, then new hues past its end.
    public Color PrestigeColor(int tier)
    {
        if (PrestigeColorsFromRoulette && CaptchaManager.Instance != null && CaptchaManager.Instance.Rarities != null)
        {
            CaptchaManager.Rarity[] rarities = CaptchaManager.Instance.Rarities;
            // Rarity 0 (common, gray) is the panel as it is; prestige 1 is the next rarity, and so on.
            if (tier >= 1 && tier < rarities.Length && rarities[tier] != null)
            {
                Color r = rarities[tier].Color;
                return new Color(r.r, r.g, r.b, 1f);
            }
            if (tier >= rarities.Length)
            {
                Color n = Color.HSVToRGB(Mathf.Repeat(0.13f + (tier - rarities.Length + 1) * 0.29f, 1f), 0.75f, 1f);
                return new Color(n.r, n.g, n.b, 1f);
            }
        }
        if (PrestigeColors != null && tier >= 1 && tier <= PrestigeColors.Length) return PrestigeColors[tier - 1];
        int past = tier - (PrestigeColors != null ? PrestigeColors.Length : 0);
        Color c = Color.HSVToRGB(Mathf.Repeat(0.13f + past * 0.29f, 1f), 0.75f, 1f);
        c.a = PrestigeColors != null && PrestigeColors.Length > 0 ? PrestigeColors[PrestigeColors.Length - 1].a : 0.85f;
        return c;
    }

    // Buys the upgrade up to `most` times, as many as the player can afford. Returns how many were bought.
    private int Buy(ResourceUpgrade upgrade, UpgradeButtonReferences buttonRef, int most)
    {
        // Count what fits first, using only numbers (each one costs more than the one before).
        BigDouble cost = upgrade.CurrentUpgradeCost, total = 0, left = CurrentResourceCount;
        int count = 0;
        if (!upgrade.HasEnoughPigeons) return 0;
        while (count < most && left >= cost - 0.001f)
        {
            left -= cost;
            total += cost;
            count++;
            cost = upgrade.PriceAt(upgrade.Level + count);
        }
        if (count == 0) return 0;

        // Then buy them all at once.
        upgrade.ApplyUpgrade(count);
        _timesBought[upgrade] = TimesBought(upgrade) + count;
        CurrentResourceCount -= total;
        upgrade.CurrentUpgradeCost = cost;
        UpdateResourceUI();

        if (buttonRef != null)
        {
            buttonRef.UpgradeButtonText.text = Adding.FormatBytes(upgrade.CurrentUpgradeCost);
            if (buttonRef.UpgradeButtonLevelText != null) buttonRef.UpgradeButtonLevelText.text = "Lvl: " + upgrade.Level;
        }
        SoundManager.PlaySound(SoundType.UPGRADE);
        LastPurchase = new Purchase { Count = count, Cost = total.ToDouble() };
        UpgradeBought?.Invoke(upgrade);
        return count;
    }

    #endregion
}