using System;
using System.Collections.Generic;
using System.Globalization;
using BreakInfinity;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The secret developer panel: type the code (QUIRKY) on the in-game keyboard, or on the computer's keyboard,
// and it opens over the game. It sets data, the data per second, research, upgrade levels, pigeons, protests,
// spawn rates, boosts and the game speed, for testing.
// The window, its title, the close button and the scrolling list are in the scene (AI Takeover > Place
// script-made objects in the scene puts it at the end of the game's Canvas, as "Developer Panel"), so they can be
// moved and restyled in the Inspector. The rows inside the list are made when it opens, from the game's own
// lists (research items, upgrades), with the look set under Row Look below.
public class DevPanel : MonoBehaviour
{
    public static DevPanel Instance { get; private set; }

    [Tooltip("Typing this opens the panel (letters only, any case).")]
    public string Code = "QUIRKY";
    [Tooltip("Off: it only opens in the Unity editor. On: in built games too (browser and others). " +
             "A save where the panel changed something no longer sends scores to the leaderboard, and its statistics " +
             "are marked \"(dev panel)\" in the platform column.")]
    public bool WorksOutsideEditor = true;
    // Settings that changed after the scene was saved are brought up to date once.
    [SerializeField, HideInInspector] private int _settingsVersion;

    // Version 1: the panel opens in the browser build too.
    private bool UpgradeSettings()
    {
        if (_settingsVersion >= 1) return false;
        WorksOutsideEditor = true;
        _settingsVersion = 1;
        return true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (UpgradeSettings()) SoundManager.MarkChanged(this);
    }
#endif
    [Tooltip("The computer's keyboard can type the code too, not only the in-game keyboard.")]
    public bool ComputerKeyboardToo = true;

    [Header("Row Look")]
    public float RowHeight = 64f;
    public float FontSize = 22f;
    public float LabelWidth = 330f;
    public float ValueWidth = 230f;
    public float InputWidth = 200f;
    public float ButtonWidth = 120f;
    public Color SectionColor = new Color(0.22f, 1f, 0f, 1f);
    public Color RowColor = new Color(1f, 1f, 1f, 0.05f);
    public Color ButtonColor = new Color(0.25f, 0.4f, 0.7f, 1f);
    public Color DangerColor = new Color(0.7f, 0.15f, 0.15f, 1f);
    public Color InputColor = new Color(0.16f, 0.16f, 0.2f, 1f);

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private RectTransform _panel;
    [SerializeField] private RectTransform _content;
    [SerializeField] private Button _close;
    [SerializeField] private TMP_FontAsset _font;

    private readonly List<(TextMeshProUGUI text, Func<string> value)> _live = new List<(TextMeshProUGUI, Func<string>)>();
    private string _typed = "";
    private bool _wired, _built;
    private float _refreshAt;
    private ResourcePerSecondTimer _devIncome;

    public bool IsOpen => _panel != null && _panel.gameObject.activeSelf;

    #region Making it

    // The panel in the scene, or a new one made over the game.
    public static DevPanel Create(Canvas gameCanvas)
    {
        DevPanel existing = FindObjectOfType<DevPanel>(true);
        if (existing != null)
        {
            existing.Wire();
            return existing;
        }
        var go = new GameObject("Developer Panel (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var panel = go.AddComponent<DevPanel>();
        panel.MakeCanvas(gameCanvas, overlay: true);
        panel.Build(gameCanvas);
        panel.Wire();
        return panel;
    }

    // Puts the panel at the end of the game's canvas, in the editor. Returns false when it's there already.
    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<DevPanel>(true) != null) return false;
        var go = new GameObject("Developer Panel", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var panel = go.AddComponent<DevPanel>();
        panel.MakeCanvas(gameCanvas, overlay: false);
        panel.Build(gameCanvas);
        return true;
    }

    private void MakeCanvas(Canvas gameCanvas, bool overlay)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        if (overlay)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            CanvasScaler gameScaler = gameCanvas != null ? gameCanvas.GetComponent<CanvasScaler>() : null;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = gameScaler != null ? gameScaler.referenceResolution : new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = gameScaler != null ? gameScaler.matchWidthOrHeight : 0.5f;
            scaler.screenMatchMode = gameScaler != null ? gameScaler.screenMatchMode : CanvasScaler.ScreenMatchMode.Expand;
        }
        canvas.overrideSorting = true;
        canvas.sortingOrder = 2100;   // above the MENU (2000)
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private void Build(Canvas gameCanvas)
    {
        TextMeshProUGUI any = gameCanvas != null ? gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        _font = any != null ? any.font : null;
        var root = (RectTransform)transform;

        _panel = NewRect(root, "Panel");
        Stretch(_panel);
        Image dim = _panel.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.75f);
        dim.raycastTarget = true;   // nothing under it can be tapped

        Image edge = PlaceholderShapes.AddImage(_panel, "Window Edge", PlaceholderShapes.Square, new Color(0.22f, 1f, 0f, 0.5f), new Vector2(1012f, 1792f), Vector2.zero);
        Image window = PlaceholderShapes.AddImage(_panel, "Window", PlaceholderShapes.Square, new Color(0.05f, 0.05f, 0.07f, 0.98f), new Vector2(1000f, 1780f), Vector2.zero);
        edge.raycastTarget = window.raycastTarget = true;
        RectTransform w = window.rectTransform;

        TextMeshProUGUI title = MakeText(w, "Title", "DEVELOPER PANEL", 40f, TextAlignmentOptions.Left);
        title.color = SectionColor;
        Place(title.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -24f), new Vector2(760f, 70f));

        Image close = PlaceholderShapes.AddImage(w, "Close", PlaceholderShapes.Square, DangerColor, new Vector2(110f, 80f), Vector2.zero);
        close.raycastTarget = true;
        _close = close.gameObject.AddComponent<Button>();
        TextMeshProUGUI x = MakeText(close.rectTransform, "Text", "X", 40f, TextAlignmentOptions.Center);
        Stretch(x.rectTransform);
        Place(close.rectTransform, new Vector2(1f, 1f), new Vector2(-24f, -20f), new Vector2(110f, 80f));

        // The scrolling list the rows go in.
        RectTransform scroll = NewRect(w, "Scroll View");
        scroll.anchorMin = Vector2.zero;
        scroll.anchorMax = Vector2.one;
        scroll.offsetMin = new Vector2(24f, 24f);
        scroll.offsetMax = new Vector2(-24f, -120f);
        Image scrollBack = scroll.gameObject.AddComponent<Image>();
        scrollBack.color = new Color(1f, 1f, 1f, 0.02f);
        var rect = scroll.gameObject.AddComponent<ScrollRect>();
        rect.horizontal = false;
        rect.movementType = ScrollRect.MovementType.Clamped;
        rect.scrollSensitivity = 40f;

        RectTransform viewport = NewRect(scroll, "Viewport");
        Stretch(viewport);
        viewport.gameObject.AddComponent<RectMask2D>();
        Image viewBack = viewport.gameObject.AddComponent<Image>();
        viewBack.color = new Color(0f, 0f, 0f, 0.001f);   // catches drags between the rows

        _content = NewRect(viewport, "Content");
        _content.anchorMin = new Vector2(0f, 1f);
        _content.anchorMax = new Vector2(1f, 1f);
        _content.pivot = new Vector2(0.5f, 1f);
        _content.offsetMin = _content.offsetMax = Vector2.zero;
        var list = _content.gameObject.AddComponent<VerticalLayoutGroup>();
        list.padding = new RectOffset(10, 10, 10, 30);
        list.spacing = 8f;
        list.childControlWidth = list.childControlHeight = true;
        list.childForceExpandWidth = true;
        list.childForceExpandHeight = false;
        var fit = _content.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        rect.viewport = viewport;
        rect.content = _content;

        _panel.gameObject.SetActive(false);
    }

    private void Wire()
    {
        if (_wired || _panel == null) return;
        _wired = true;
        if (_close != null) _close.onClick.AddListener(Close);
        _panel.gameObject.SetActive(false);
    }

    #endregion

    #region Opening

    private void Awake()
    {
        UpgradeSettings();
        if (Instance == null || Instance == this) Instance = this;
        Wire();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable() => KeyboardManager.KeyTyped += OnKeyTyped;
    private void OnDisable() => KeyboardManager.KeyTyped -= OnKeyTyped;

    private bool Allowed => WorksOutsideEditor || Application.isEditor;

    private void OnKeyTyped(string letter)
    {
        if (!Allowed || IsOpen || string.IsNullOrEmpty(Code) || string.IsNullOrEmpty(letter)) return;
        _typed = (_typed + letter.Trim().ToUpperInvariant());
        string code = Code.Trim().ToUpperInvariant();
        if (_typed.Length > code.Length) _typed = _typed.Substring(_typed.Length - code.Length);
        if (_typed == code)
        {
            _typed = "";
            Open();
        }
    }

    private void Update()
    {
        if (ComputerKeyboardToo && KeyboardManager.ComputerKeysWork && !KeyboardManager.TypingInField && !IsOpen && !string.IsNullOrEmpty(Input.inputString))
            foreach (char c in Input.inputString)
                if (char.IsLetter(c)) OnKeyTyped(c.ToString());

        if (!IsOpen || Time.unscaledTime < _refreshAt) return;
        _refreshAt = Time.unscaledTime + 0.25f;
        Refresh();
    }

    public void Open()
    {
        if (_panel == null) return;
        if (!_built) BuildRows();
        _panel.gameObject.SetActive(true);
        Refresh();
    }

    public void Close()
    {
        if (_panel != null) _panel.gameObject.SetActive(false);
        SaveGame.SaveSoon();
    }

    private void Refresh()
    {
        foreach (var (text, value) in _live)
        {
            if (text == null) continue;
            string s;
            try { s = value(); } catch (Exception) { s = "-"; }
            if (text.text != s) text.text = s;
        }
    }

    #endregion

    #region The rows

    private void BuildRows()
    {
        _built = true;
        _live.Clear();
        for (int i = _content.childCount - 1; i >= 0; i--) Destroy(_content.GetChild(i).gameObject);

        GameManager game = GameManager.instance;
        ResearchTree tree = ResearchTree.Instance;

        Section("DATA");
        BytesRow("Data", () => game.CurrentResourceCount, v => { game.CurrentResourceCount = v; game.RefreshResourceTexts(); });
        BytesRow("Total mined", () => game.TotalResourceCount, v =>
        {
            game.TotalResourceCount = v;
            if (tree != null) tree.DevIgnoreMined();   // a typed total isn't counted as mined for research
            game.RefreshResourceTexts();
        });
        BytesRow("Data per second", () => game.CurrentResourcePerSecond, SetPerSecond);
        BytesRow("Data per key (upgrades)", () => game.ResourcePerClickUpgrade, v => game.ResourcePerClickUpgrade = v);
        Buttons("Skip time", null, ("+1 MIN", () => Skip(60)), ("+10 MIN", () => Skip(600)), ("+1 HOUR", () => Skip(3600)));
        Buttons("Game speed", () => $"{Time.timeScale:0.#}x", ("1x", () => Time.timeScale = 1f), ("2x", () => Time.timeScale = 2f),
            ("5x", () => Time.timeScale = 5f), ("10x", () => Time.timeScale = 10f));

        Section("UPGRADES (free, adds levels)");
        foreach (var (_, upgrade) in game.AllUpgrades())
        {
            ResourceUpgrade u = upgrade;
            Buttons(u.Title, () => $"Lvl {u.Level}  {Adding.FormatBytes(u.CurrentUpgradeCost)}",
                ("+1", () => game.DevGiveUpgrade(u, 1)), ("+10", () => game.DevGiveUpgrade(u, 10)), ("+100", () => game.DevGiveUpgrade(u, 100)));
        }

        if (tree != null)
        {
            Section("RESEARCH");
            Buttons("Research tree", () => tree.Unlocked ? "Unlocked" : "Locked", ("UNLOCK", tree.DevUnlock),
                ("FINISH ACTIVE", () => { if (tree.Active != null) tree.DevSetDone(tree.Active, true); }),
                ("ALL", () => { foreach (ResearchItem i in tree.Items) if (i != null) tree.DevSetDone(i, true); }));
            NumberRow("Protesters killed to spend", () => tree.KillsToSpend.ToString(CultureInfo.InvariantCulture), v => tree.DevSetKillsToSpend((int)v));
            Buttons("Takeover ending", () => $"Prestige {GamePrestige.Number}, data x{GamePrestige.DataBonus:0.##}",
                ("SHOW", () => { if (GamePrestige.Instance != null) GamePrestige.Instance.ShowEnding(); }));
            foreach (ResearchItem item in tree.Items)
            {
                if (item == null) continue;
                ResearchItem it = item;
                Buttons(it.Title, () => tree.IsDone(it) ? "Done" : tree.Active == it ? $"Researching {tree.Fraction(it) * 100f:0}%" :
                        tree.CanResearch(it) ? "Can research" : "Locked",
                    ("DONE", () => tree.DevSetDone(it, true)), ("UNDO", () => tree.DevSetDone(it, false)),
                    ("PICK", () => { tree.DevUnlock(); tree.Choose(it); }));
            }

            Section("PIGEONS");
            Buttons("Pigeons", () => $"{tree.PlacedPigeons.Count} placed, {tree.PigeonsToPlace} to place, {tree.PigeonsTotal} in city",
                ("+1", () => tree.DevGivePigeons(1)), ("+5", () => tree.DevGivePigeons(5)),
                ("PLACE", () => { Close(); CityManager.Instance?.DevPlacePigeon(); }), ("CLEAR", tree.DevRemovePlacedPigeons));
            NumberRow("Bytes per pigeon /s", () => tree.PigeonBytesPerSecond.ToString("0.##", CultureInfo.InvariantCulture), v =>
            {
                tree.PigeonBytesPerSecond = v;
                tree.UpdatePigeonIncome();
            });
        }

        Section("CITY AND PROTESTS");
        Buttons("City", () =>
            {
                CityManager c = CityManager.Instance;
                return c == null ? "None" : c.CityAvailable ? (c.Model != null ? c.Model.CityName : "Unlocked") : "Locked";
            },
            ("UNLOCK", () => CityManager.Instance?.DevUnlockCity()), ("OPEN", () => { Close(); CityManager.Instance?.OpenCity(); }));
        Buttons("Protest round", () => ProtestRound.Instance != null ? ProtestRound.Instance.DevState : "None",
            ("START", () => { Close(); ProtestRound.Instance?.StartSoon(); }),
            ("END", () => { Close(); ProtestRound.Instance?.DevEndRound(); }));
        ProtestRound round = ProtestRound.Instance;
        if (round != null)
        {
            NumberRow("Rounds won (board size)", () => round.DevRoundsWon.ToString(CultureInfo.InvariantCulture), v => round.DevRoundsWon = Mathf.Max(0, (int)v));
            NumberRow("Upgrade: battery per pigeon (0-11)", () => round.BatteryLevel.ToString(CultureInfo.InvariantCulture), v => round.BatteryLevel = Mathf.Clamp((int)v, 0, 11));
            NumberRow("Upgrade: extra pigeons (0-3)", () => round.ExtraPigeonLevel.ToString(CultureInfo.InvariantCulture), v => round.ExtraPigeonLevel = Mathf.Clamp((int)v, 0, 3));
            NumberRow("Unlock hydrants (0-1)", () => round.HydrantsUnlocked.ToString(CultureInfo.InvariantCulture), v => round.HydrantsUnlocked = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Unlock cars (0-1)", () => round.CarsUnlocked.ToString(CultureInfo.InvariantCulture), v => round.CarsUnlocked = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Unlock trash cans (0-1)", () => round.TrashcansUnlocked.ToString(CultureInfo.InvariantCulture), v => round.TrashcansUnlocked = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Unlock lawn mowers (0-1)", () => round.MowersUnlocked.ToString(CultureInfo.InvariantCulture), v => round.MowersUnlocked = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Unlock oil trucks (0-1)", () => round.OilTrucksUnlocked.ToString(CultureInfo.InvariantCulture), v => round.OilTrucksUnlocked = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Upgrade: lure 7x7 (0-1)", () => round.LureLevel.ToString(CultureInfo.InvariantCulture), v => round.LureLevel = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Upgrade: explosion 5x5 (0-1)", () => round.ExplosionLevel.ToString(CultureInfo.InvariantCulture), v => round.ExplosionLevel = Mathf.Clamp((int)v, 0, 1));
            NumberRow("Upgrade: hydrant range (0-4)", () => round.HydrantLevel.ToString(CultureInfo.InvariantCulture), v => round.HydrantLevel = Mathf.Clamp((int)v, 0, 4));
            NumberRow("Upgrade: gas 5x5 (0-1)", () => round.GasLevel.ToString(CultureInfo.InvariantCulture), v => round.GasLevel = Mathf.Clamp((int)v, 0, 1));
        }
        Buttons("Protesting now", () =>
            {
                StreetView street = Street();
                return street == null ? "City not loaded" : $"{street.ProtesterCount} people, {street.ActiveProtestGroups} protests";
            },
            ("+1", () => StartProtest(1)), ("+3", () => StartProtest(3)), ("+6", () => StartProtest(6)), ("+10", () => StartProtest(10)));
        EnemyController enemies = EnemyController.Instance;
        if (enemies != null)
        {
            Buttons("Protest clock", () => enemies.UseProtestClock ? "On" : "Off",
                ("ON", () => enemies.UseProtestClock = true), ("OFF", () => enemies.UseProtestClock = false));
            if (enemies.ProtestsByDronesLevel != null && enemies.ProtestsByDronesLevel.Length > 0 && tree != null)
            {
                NumberRow("Protest every (min minutes)", () => Fmt(enemies.CurrentDroneProtests?.MinMinutes), v => Drones(d => d.MinMinutes = (float)v));
                NumberRow("Protest every (max minutes)", () => Fmt(enemies.CurrentDroneProtests?.MaxMinutes), v => Drones(d => d.MaxMinutes = (float)v));
                NumberRow("People per protest (min)", () => Fmt(enemies.CurrentDroneProtests?.MinPeople), v => Drones(d => d.MinPeople = Mathf.Max(1, (int)v)));
                NumberRow("People per protest (max)", () => Fmt(enemies.CurrentDroneProtests?.MaxPeople), v => Drones(d => d.MaxPeople = Mathf.Max(1, (int)v)));
                NumberRow("Protests at once (max)", () => Fmt(enemies.CurrentDroneProtests?.MaxAtOnce), v => Drones(d => d.MaxAtOnce = Mathf.Max(1, (int)v)));
            }
            else
            {
                NumberRow("Protest every (min seconds)", () => Fmt(enemies.MinSecondsBetweenProtests), v => enemies.MinSecondsBetweenProtests = (float)v);
                NumberRow("Protest every (max seconds)", () => Fmt(enemies.MaxSecondsBetweenProtests), v => enemies.MaxSecondsBetweenProtests = (float)v);
            }
            NumberRow("Stolen per second (%)", () => Fmt(enemies.StealPerSecond * 100f), v => enemies.StealPerSecond = (float)v / 100f);
            NumberRow("Kill refund multiplier", () => Fmt(enemies.KillRefundMultiplier), v => enemies.KillRefundMultiplier = (float)v);
        }
        CityManager city = CityManager.Instance;
        if (city != null && city.StreetSettings != null)
        {
            NumberRow("Power-up drop chance (%)", () => Fmt(city.StreetSettings.DropChance * 100f), v => city.StreetSettings.DropChance = Mathf.Clamp01((float)v / 100f));
            NumberRow("Synthesis V extra chance (%)", () => Fmt(city.StreetSettings.SynthesisVExtraChance * 100f), v => city.StreetSettings.SynthesisVExtraChance = Mathf.Clamp01((float)v / 100f));
        }

        Section("CAPTCHAS");
        Buttons("Open a captcha", null, ("SNAKE", () => { Close(); CaptchaManager.Instance?.Open(0); }),
            ("FLAPPER", () => { Close(); CaptchaManager.Instance?.Open(1); }), ("BRICKS", () => { Close(); CaptchaManager.Instance?.Open(2); }));
        Buttons("More captchas", null, ("PIGEON", () => { Close(); CaptchaManager.Instance?.Open(3); }),
            ("BUGS", () => { Close(); CaptchaManager.Instance?.Open(4); }), ("STACK", () => { Close(); CaptchaManager.Instance?.Open(5); }),
            ("CRUSHER", () => { Close(); CaptchaManager.Instance?.OpenCrusher(); }));

        Section("BOOSTS");
        Buttons("Start a boost", null, ("SPEED", () => Boosts.Activate(BoostType.Speed)), ("TAP KILL", () => Boosts.Activate(BoostType.TapToKill)),
            ("DATA x2", () => Boosts.Activate(BoostType.DataMultiplier)), ("KILL x3", () => Boosts.Activate(BoostType.KillMultiplier)));
        Buttons("Welcome back bonus", null, ("START", WelcomeBackBonus.Give));

        Section("SAVE");
        Buttons("Saved progress", null, ("SAVE NOW", () => SaveGame.Save()), ("ERASE + RESTART", EraseAndRestart));
        Buttons("Save code", () => OnlineSave.DevState, ("OFFER", () => { Close(); OnlineSave.DevAsk(false); }),
            ("REMINDER", () => { Close(); OnlineSave.DevAsk(true); }));
    }

    private void SetPerSecond(BigDouble target)
    {
        GameManager game = GameManager.instance;
        BigDouble change = target - game.CurrentResourcePerSecond;
        if (change.ToDouble() == 0) return;
        if (_devIncome == null)
        {
            var go = game.ResourcePerSecondObjectToSpawn != null
                ? Instantiate(game.ResourcePerSecondObjectToSpawn, RuntimeObjects.Group("Passive Income Timers"))
                : new GameObject("Developer Income", typeof(ResourcePerSecondTimer));
            go.name = "Developer Income";
            go.transform.SetParent(RuntimeObjects.Group("Passive Income Timers"), false);
            _devIncome = go.GetComponent<ResourcePerSecondTimer>();
        }
        _devIncome.ResourcePerSecond += change;
        game.SimpleResourcePerSecondIncrease(change);
    }

    private static void Skip(double seconds)
    {
        GameManager game = GameManager.instance;
        BigDouble earned = game.CurrentResourcePerSecond * seconds;
        game.CurrentResourceCount += earned;
        game.TotalResourceCount += earned;
        game.RefreshResourceTexts();
    }

    private static StreetView Street()
    {
        CityManager city = CityManager.Instance;
        return city != null && city.View != null ? city.View.Street : null;
    }

    private static void StartProtest(int people)
    {
        CityManager city = CityManager.Instance;
        if (city == null || city.Model == null || EnemyController.Instance == null) return;
        int district = city.Model.PickBusyDistrict();
        if (district >= 0) EnemyController.Instance.StartGroupProtest(district, people);
    }

    private static void Drones(Action<EnemyController.DroneLevelProtests> change)
    {
        EnemyController.DroneLevelProtests d = EnemyController.Instance != null ? EnemyController.Instance.CurrentDroneProtests : null;
        if (d != null) change(d);
    }

    private static string Fmt(float? v) => v.HasValue ? v.Value.ToString("0.##", CultureInfo.InvariantCulture) : "-";
    private static string Fmt(int? v) => v.HasValue ? v.Value.ToString(CultureInfo.InvariantCulture) : "-";
    private static string Fmt(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

    private void EraseAndRestart()
    {
        SaveGame.Delete();
        GamePrestige.ForgetSession();   // like the menu's Erase Progress: back to the first city, no prestige bonus
        if (GameManager.instance != null) GameManager.instance.SaveProgress = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    #endregion

    #region Row building blocks

    private void Section(string title)
    {
        RectTransform row = Row("Section " + title, RowHeight * 0.9f, false);
        TextMeshProUGUI text = MakeText(row, "Title", title, FontSize * 1.25f, TextAlignmentOptions.BottomLeft);
        text.color = SectionColor;
        Flexible(text.gameObject);
    }

    // A row with a byte amount: what it is now, a box to type a new one in ("5 GB", "1.5e12", "300") and SET.
    private void BytesRow(string label, Func<BigDouble> now, Action<BigDouble> set)
    {
        RectTransform row = Row(label, RowHeight, true);
        Label(row, label);
        Value(row, () => Adding.FormatBytes(now()));
        TMP_InputField input = MakeInput(row, "e.g. 5 GB");
        MakeButton(row, "SET", ButtonColor, () =>
        {
            if (TryParseBytes(input.text, out BigDouble v)) { set(v); input.text = ""; Refresh(); }
        });
    }

    private void NumberRow(string label, Func<string> now, Action<double> set)
    {
        RectTransform row = Row(label, RowHeight, true);
        Label(row, label);
        Value(row, now);
        TMP_InputField input = MakeInput(row, "number");
        MakeButton(row, "SET", ButtonColor, () =>
        {
            if (double.TryParse(input.text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) { set(v); input.text = ""; Refresh(); }
        });
    }

    // A row with what something is now on top and its buttons under it (they share the width).
    private void Buttons(string label, Func<string> now, params (string text, Action click)[] buttons)
    {
        RectTransform row = NewRect(_content, label);
        Image back = row.gameObject.AddComponent<Image>();
        back.sprite = PlaceholderShapes.Square;
        back.color = RowColor;
        back.raycastTarget = false;
        var lines = row.gameObject.AddComponent<VerticalLayoutGroup>();
        lines.padding = new RectOffset(0, 0, 0, 6);
        lines.childControlWidth = lines.childControlHeight = true;
        lines.childForceExpandWidth = true;
        lines.childForceExpandHeight = false;

        RectTransform top = Line(row, "Top", RowHeight);
        Label(top, label);
        if (now != null)
        {
            Value(top, now);
            Flexible(top.GetChild(top.childCount - 1).gameObject);
        }
        RectTransform bottom = Line(row, "Buttons", RowHeight);
        foreach (var (text, click) in buttons)
        {
            Action c = click;
            bool danger = text.StartsWith("ERASE") || text == "UNDO" || text == "CLEAR";
            MakeButton(bottom, text, danger ? DangerColor : ButtonColor, () => { c(); Refresh(); });
            Flexible(bottom.GetChild(bottom.childCount - 1).gameObject);
        }
    }

    private RectTransform Row(string name, float height, bool background)
    {
        RectTransform row = Line(_content, name, height);
        if (background)
        {
            Image back = row.gameObject.AddComponent<Image>();
            back.sprite = PlaceholderShapes.Square;
            back.color = RowColor;
            back.raycastTarget = false;
        }
        return row;
    }

    private static RectTransform Line(Transform parent, string name, float height)
    {
        RectTransform row = NewRect(parent, name);
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = new RectOffset(10, 10, 6, 6);
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        var size = row.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = height;
        return row;
    }

    private void Label(RectTransform row, string text)
    {
        TextMeshProUGUI t = MakeText(row, "Label", text, FontSize, TextAlignmentOptions.Left);
        Width(t.gameObject, LabelWidth);
    }

    private void Value(RectTransform row, Func<string> value)
    {
        TextMeshProUGUI t = MakeText(row, "Value", "", FontSize, TextAlignmentOptions.Left);
        t.color = new Color(0.75f, 0.9f, 1f, 1f);
        Width(t.gameObject, ValueWidth);
        _live.Add((t, value));
    }

    private TMP_InputField MakeInput(RectTransform row, string hint)
    {
        Image box = PlaceholderShapes.AddImage(row, "Input", PlaceholderShapes.Square, InputColor, Vector2.zero, Vector2.zero);
        box.raycastTarget = true;
        Width(box.gameObject, InputWidth);
        RectTransform area = NewRect(box.rectTransform, "Text Area");
        Stretch(area);
        area.offsetMin = new Vector2(10f, 4f);
        area.offsetMax = new Vector2(-10f, -4f);
        area.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = MakeText(area, "Placeholder", hint, FontSize * 0.8f, TextAlignmentOptions.Left);
        placeholder.enableAutoSizing = false;
        placeholder.fontStyle = FontStyles.Italic;
        placeholder.color = new Color(1f, 1f, 1f, 0.35f);
        Stretch(placeholder.rectTransform);
        TextMeshProUGUI text = MakeText(area, "Text", "", FontSize * 0.9f, TextAlignmentOptions.Left);
        text.enableAutoSizing = false;
        Stretch(text.rectTransform);

        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.targetGraphic = box;
        if (_font != null) input.fontAsset = _font;
        input.pointSize = FontSize * 0.9f;
        input.lineType = TMP_InputField.LineType.SingleLine;
        return input;
    }

    private void MakeButton(RectTransform row, string label, Color color, Action click)
    {
        Image image = PlaceholderShapes.AddImage(row, label, PlaceholderShapes.Square, color, Vector2.zero, Vector2.zero);
        image.raycastTarget = true;
        Width(image.gameObject, ButtonWidth);
        var button = image.gameObject.AddComponent<Button>();
        TextMeshProUGUI text = MakeText(image.rectTransform, "Text", label, FontSize * 0.85f, TextAlignmentOptions.Center);
        Stretch(text.rectTransform);
        text.margin = new Vector4(4f, 2f, 4f, 2f);
        // Anything done here marks the save as changed by the panel (no more leaderboard scores from it).
        button.onClick.AddListener(() => { GameStats.DevPanelUsed(label); click(); });
    }

    private static void Width(GameObject go, float width)
    {
        var e = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        e.minWidth = e.preferredWidth = width;
        e.flexibleWidth = 0f;
    }

    private static void Flexible(GameObject go)
    {
        var e = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        e.minWidth = e.preferredWidth = 0f;
        e.flexibleWidth = 1f;
    }

    private TextMeshProUGUI MakeText(RectTransform parent, string name, string value, float size, TextAlignmentOptions align)
    {
        RectTransform rt = NewRect(parent, name);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 10f;
        text.fontSizeMax = size;
        text.alignment = align;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static void Place(RectTransform rt, Vector2 corner, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = corner;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    #endregion

    // "5 GB", "1.5 kb", "300", "2e12 B": bytes (1 KB = 1024 bytes, like the game shows).
    public static bool TryParseBytes(string s, out BigDouble value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim().ToUpperInvariant().Replace(",", "").Replace("/S", "").Replace("BYTES", "B").Trim();
        string[] units = { "B", "KB", "MB", "GB", "TB", "PB", "EB", "ZB", "YB" };
        int power = 0;
        for (int i = units.Length - 1; i >= 0; i--)
            if (s.EndsWith(units[i]))
            {
                power = i;
                s = s.Substring(0, s.Length - units[i].Length).Trim();
                break;
            }
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) || number < 0) return false;
        value = (BigDouble)number * BigDouble.Pow(1024, power);
        return true;
    }
}
