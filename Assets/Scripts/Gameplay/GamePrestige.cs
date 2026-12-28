using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The end of the game and the next prestige. Researching Takeover (the top of the research tree, once both of its
// sides are done) opens the ending screen: how the run went, and a NEXT CITY button. After the player confirms,
// the game starts over in the next city of the campaign (the next borough: Brooklyn, then Queens...; after the last
// one, Brooklyn again): data, upgrades,
// research and kill upgrades start over, protests start right away with their difficulty back at the beginning,
// and the kill upgrades are open from the start. The player keeps the leaderboard, the lifetime stats and a
// permanent bonus to all data mined, which grows with each prestige. Each city has its own colors (City Looks).
// Nothing resets until the player confirms.
// The window is in the scene (AI Takeover > Place script-made objects in the scene puts it at the end of the game's
// Canvas, as "Takeover Ending"), so it can be moved and restyled in the Inspector.
public class GamePrestige : MonoBehaviour
{
    public static GamePrestige Instance { get; private set; }

    [Header("The next prestige (after Takeover)")]
    [Tooltip("A bonus to all data mined, for good, for every prestige done (0.5: +50% after the first, +100% after " +
             "the second...). Off: no bonus.")]
    public bool DataBonusOn = true;
    public float DataBonusPerPrestige = 0.5f;
    [Tooltip("In a new city protests happen from the start (no waiting for Deploy Drones I).")]
    public bool ProtestsFromStart = true;
    [Tooltip("Seconds before the first protest in a new city.")]
    public float FirstProtestSeconds = 20f;
    [Tooltip("In a new city the protest upgrades (paid with kills) are open from the start: they don't wait for " +
             "Deploy Drones I, only for the protest upgrades before them.")]
    public bool KillUpgradesFromStart = true;
    [Tooltip("Protests start easy again in a new city (the board is small again). Off: they stay as hard as they were.")]
    public bool ResetProtestDifficulty = true;

    [Header("City looks")]
    [Tooltip("Each city after Takeover looks different: the protest board and the city map take the next look on " +
             "this list (the first city keeps the colors set on Protest Round). With 4 looks each of the 5 boroughs has " +
             "its own; after the last look, the first city's colors come back, then this list again.")]
    public CityLook[] CityLooks = CityLook.Defaults();

    [Header("Ending screen")]
    public string TitleText = "TAKEOVER COMPLETE";
    [Tooltip("Under the title ({0}: the city).")]
    public string SubtitleText = "{0} is yours.";
    public string NextButtonText = "NEXT CITY";
    public string KeepPlayingText = "KEEP PLAYING";
    [Tooltip("The Takeover box's button in the research tree, to open this screen again.")]
    public string ReopenButtonText = "NEXT CITY";
    [Tooltip("The question before anything resets ({0}: the next city, {1}: the data bonus after it).")]
    [TextArea(2, 6)]
    public string ConfirmText = "<b>Move to {0}?</b>\n<size=75%>Your data, upgrades and research start over, and protests " +
                                "start easy again. You keep your leaderboard scores, your stats and a +{1} bonus to all data you mine.</size>";
    public string ConfirmButtonText = "START OVER";
    public string CancelButtonText = "NOT YET";
    [Tooltip("Pause the game while the ending screen is up.")]
    public bool PauseGame = true;
    public AudioClip EndingSound;
    public float EndingVolume = 1f;
    public Color AccentColor = new Color(1f, 0.82f, 0.15f, 1f);

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private RectTransform _window;
    [SerializeField] private TextMeshProUGUI _title, _subtitle, _stats, _next;
    [SerializeField] private Button _nextButton, _keepPlaying;
    [SerializeField] private GameObject _confirm;
    [SerializeField] private TextMeshProUGUI _confirmText;
    [SerializeField] private Button _yes, _no;

    // The prestige and city carried over a scene load when saving is off (testing in the editor).
    private static int _sessionNumber = -1, _sessionStage = -1;
    private static double _runSeconds;
    private bool _waiting, _paused;
    private float _timeScaleBefore = 1f;

    // Prestiges done (0 in the first run).
    public static int Number
    {
        get
        {
            if (_sessionNumber >= 0) return _sessionNumber;
            SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
            return saved != null ? Mathf.Max(0, saved.GamePrestige) : 0;
        }
    }

    // Seconds played in this run.
    public static double RunSeconds => _runSeconds;

    // The campaign neighborhood a game without a saved city starts in.
    public static int StartStage => Mathf.Max(0, _sessionStage);

    // All data mined is multiplied by this.
    public static double DataBonus => Instance == null || !Instance.DataBonusOn ? 1.0 : BonusAfter(Number);

    private static double BonusAfter(int prestiges) =>
        1.0 + Mathf.Max(0f, Instance != null ? Instance.DataBonusPerPrestige : 0f) * Mathf.Max(0, prestiges);

    public static bool ProtestsFromStartNow => Instance != null && Instance.ProtestsFromStart && Number > 0;
    public static bool KillUpgradesOpenNow => Instance != null && Instance.KillUpgradesFromStart && Number > 0;

    // Erase Progress: back to the first city with no bonus.
    public static void ForgetSession()
    {
        _sessionNumber = -1;
        _sessionStage = -1;
        _runSeconds = 0;
    }

    public static bool Showing => Instance != null && Instance._panel != null && Instance._panel.activeSelf;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (SoundManager.FillClip(ref EndingSound, "Assets/SFX/Research/Research Complete - Reverb + Ping Pong.mp3"))
            SoundManager.MarkChanged(this);
    }
#endif

    #region Making it

    public static GamePrestige Create(Canvas gameCanvas)
    {
        GamePrestige existing = FindObjectOfType<GamePrestige>(true);
        if (existing != null) return existing;
        var go = new GameObject("Takeover Ending (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var ending = go.AddComponent<GamePrestige>();
        ending.MakeCanvas(gameCanvas, overlay: true);
        ending.Build(gameCanvas);
        return ending;
    }

    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<GamePrestige>(true) != null) return false;
        var go = new GameObject("Takeover Ending", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var ending = go.AddComponent<GamePrestige>();
        ending.MakeCanvas(gameCanvas, overlay: false);
        ending.Build(gameCanvas);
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
        canvas.sortingOrder = 1850;   // over the game, the captchas and the research window, under the MENU
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private void Build(Canvas gameCanvas)
    {
        TextMeshProUGUI any = gameCanvas != null ? gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        TMP_FontAsset font = any != null ? any.font : null;
        var root = (RectTransform)transform;

        var panel = NewRect(root, "Panel");
        Stretch(panel);
        Image dim = panel.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.85f);
        dim.raycastTarget = true;
        _panel = panel.gameObject;

        Image edge = PlaceholderShapes.AddImage(panel, "Window Edge", PlaceholderShapes.Square, new Color(AccentColor.r, AccentColor.g, AccentColor.b, 0.8f), new Vector2(892f, 1312f), Vector2.zero);
        Image window = PlaceholderShapes.AddImage(panel, "Window", PlaceholderShapes.Square, new Color(0.06f, 0.06f, 0.09f, 1f), new Vector2(880f, 1300f), Vector2.zero);
        edge.raycastTarget = window.raycastTarget = true;
        _window = window.rectTransform;

        _title = Text(_window, "Title", TitleText, 64f, font, new Vector2(0f, 560f), new Vector2(820f, 100f));
        _title.color = AccentColor;
        _title.fontStyle = FontStyles.Bold;
        _subtitle = Text(_window, "Subtitle", "", 36f, font, new Vector2(0f, 470f), new Vector2(820f, 60f));
        _stats = Text(_window, "Your Run", "", 34f, font, new Vector2(0f, 120f), new Vector2(760f, 560f));
        _stats.alignment = TextAlignmentOptions.Top;
        _next = Text(_window, "Next City", "", 32f, font, new Vector2(0f, -300f), new Vector2(780f, 150f));
        _next.color = new Color(0.22f, 1f, 0f, 1f);

        _nextButton = MakeButton(_window, "Next City Button", NextButtonText, new Color(0.2f, 0.55f, 0.3f, 1f), new Vector2(520f, 130f), new Vector2(0f, -460f), font);
        _keepPlaying = MakeButton(_window, "Keep Playing Button", KeepPlayingText, new Color(0.3f, 0.3f, 0.36f, 1f), new Vector2(420f, 90f), new Vector2(0f, -585f), font);

        var confirm = NewRect(panel, "Are You Sure");
        Stretch(confirm);
        Image shade = confirm.gameObject.AddComponent<Image>();
        shade.color = new Color(0f, 0f, 0f, 0.6f);
        shade.raycastTarget = true;
        Image askEdge = PlaceholderShapes.AddImage(confirm, "Question Edge", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.25f), new Vector2(812f, 612f), Vector2.zero);
        Image ask = PlaceholderShapes.AddImage(confirm, "Question", PlaceholderShapes.Square, new Color(0.08f, 0.08f, 0.11f, 1f), new Vector2(800f, 600f), Vector2.zero);
        askEdge.raycastTarget = ask.raycastTarget = true;
        _confirmText = Text(ask.rectTransform, "Text", "", 40f, font, new Vector2(0f, 90f), new Vector2(720f, 360f));
        _yes = MakeButton(ask.rectTransform, "Start Over", ConfirmButtonText, new Color(0.2f, 0.55f, 0.3f, 1f), new Vector2(330f, 110f), new Vector2(-180f, -200f), font);
        _no = MakeButton(ask.rectTransform, "Not Yet", CancelButtonText, new Color(0.3f, 0.3f, 0.36f, 1f), new Vector2(330f, 110f), new Vector2(180f, -200f), font);
        _confirm = confirm.gameObject;
        _confirm.SetActive(false);

        _panel.SetActive(false);
    }

    #endregion

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        _runSeconds = saved != null ? System.Math.Max(0.0, saved.RunSeconds) : 0.0;
        if (_nextButton != null) _nextButton.onClick.AddListener(AskToStartOver);
        if (_keepPlaying != null) _keepPlaying.onClick.AddListener(Hide);
        if (_yes != null) _yes.onClick.AddListener(StartNextPrestige);
        if (_no != null) _no.onClick.AddListener(() => { if (_confirm != null) _confirm.SetActive(false); });
        if (_panel != null) _panel.SetActive(false);
        UseCityLook();
    }

    private void Start() => UseCityLook();

    private void OnEnable() => ResearchTree.Completed += OnCompleted;
    private void OnDisable() => ResearchTree.Completed -= OnCompleted;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (_paused) Time.timeScale = 1f;
        _paused = false;
    }

    private void Update()
    {
        if (SceneTimer.timerIsRunning && Time.timeScale > 0f) _runSeconds += Time.deltaTime;
        // Takeover was done while a protest or a captcha was up: the ending comes once it's over.
        if (_waiting && !Covered && SceneTimer.timerIsRunning && !ResearchCompleteWindow.Showing)
        {
            _waiting = false;
            ShowEnding();
        }
    }

    private static bool Covered => ProtestRound.Busy || (CaptchaManager.Instance != null && CaptchaManager.Instance.IsOpen);

    private void OnCompleted(ResearchItem item)
    {
        if (item == null || item.Effect != ResearchEffect.GameTakeover) return;
        if (GameManager.instance == null || !GameManager.instance.ProgressLoaded) return;
        _waiting = true;   // shown in Update, as soon as nothing covers the game
    }

    #region The ending screen

    public void ShowEnding()
    {
        if (_panel == null) return;
        if (ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen && !ResearchScreen.Instance.MustChoose) ResearchScreen.Instance.Hide();
        CityManager city = CityManager.Instance;
        string here = city != null && city.Model != null ? city.Model.CityName : "The city";
        if (_title != null) _title.text = TitleText;
        if (_subtitle != null) _subtitle.text = string.Format(SubtitleText, here);
        if (_stats != null) _stats.text = RunText();
        if (_next != null)
        {
            string bonus = DataBonusOn ? $"\n<size=80%>Data bonus: +{Percent(BonusAfter(Number))} now, +{Percent(BonusAfter(Number + 1))} in the next city</size>" : "";
            _next.text = $"Next: {NextCityName()}{bonus}";
        }
        if (_confirm != null) _confirm.SetActive(false);
        _panel.SetActive(true);
        _panel.transform.SetAsLastSibling();
        if (_window != null)
        {
            DOTween.Kill(_window);
            _window.localScale = Vector3.one * 0.6f;
            _window.DOScale(1f, 0.5f).SetEase(Ease.OutBack).SetUpdate(true).SetTarget(_window);
        }
        if (_title != null)
        {
            DOTween.Kill(_title.transform);
            _title.transform.localScale = Vector3.one;
            _title.transform.DOScale(1.08f, 0.6f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true).SetTarget(_title.transform);
        }
        SoundManager.PlayClip(EndingSound, EndingVolume, 1f, "Takeover");
        Pause();
    }

    public void Hide()
    {
        if (_panel != null) _panel.SetActive(false);
        if (_title != null) DOTween.Kill(_title.transform);
        Unpause();
    }

    // How the run went.
    private string RunText()
    {
        GameManager game = GameManager.instance;
        ResearchTree tree = ResearchTree.Instance;
        var t = new System.Text.StringBuilder();
        t.Append($"<color=#{ColorUtility.ToHtmlStringRGB(AccentColor)}>YOUR TAKEOVER</color>\n");
        t.Append($"Prestige: {Number + 1}\n");
        t.Append($"Time: {Duration(_runSeconds)}\n");
        if (game != null) t.Append($"Data mined: {Adding.FormatBytes(game.TotalResourceCount, false)}\n");
        if (tree != null)
        {
            t.Append($"Protesters killed: {Mathf.Max(tree.KillsMade, tree.KillsEarned):N0}\n");
            int done = 0, all = 0;
            foreach (ResearchItem item in tree.Items) { if (item == null) continue; all++; if (tree.IsDone(item)) done++; }
            t.Append($"Research done: {done}/{all}\n");
        }
        t.Append($"Protests won: {ProtestRound.RoundsWon:N0}\n");
        t.Append($"Best typing streak: {GameStats.BestStreak:N0}");
        return t.ToString();
    }

    private static string Duration(double seconds)
    {
        int s = Mathf.Max(0, (int)seconds);
        int h = s / 3600, m = s / 60 % 60;
        return h > 0 ? $"{h} h {m:00} min" : $"{m} min {s % 60:00} s";
    }

    private static string Percent(double bonus) => $"{Mathf.RoundToInt((float)((bonus - 1.0) * 100.0))}%";

    // The next city: the first neighborhood of the next borough (Brooklyn, then Queens, Manhattan, the Bronx and
    // Staten Island; after the last, Brooklyn again).
    private static int NextStage()
    {
        CityManager city = CityManager.Instance;
        int now = city != null ? city.Stage : StartStage;
        int first = 0;
        var boroughs = NycCampaign.Boroughs;
        for (int b = 0; b < boroughs.Length; b++)
        {
            int count = boroughs[b].Neighborhoods.Length;
            if (now < first + count) return b + 1 < boroughs.Length ? first + count : 0;
            first += count;
        }
        return 0;
    }

    private static string NextCityName()
    {
        CityChoice next = NycCampaign.Stage(NextStage(), out CampaignBorough borough, out _);
        return next == null ? "a new city" : borough != null ? $"{next.CityName}, {borough.Name}" : next.CityName;
    }

    private void AskToStartOver()
    {
        if (_confirm == null) { StartNextPrestige(); return; }
        if (_confirmText != null) _confirmText.text = string.Format(ConfirmText, NextCityName(), Percent(BonusAfter(Number + 1)));
        _confirm.SetActive(true);
        _confirm.transform.SetAsLastSibling();
    }

    // The player said yes: a fresh save in the next city, with what's kept, and the game starts again.
    private void StartNextPrestige()
    {
        int next = Number + 1;
        int stage = NextStage();
        var data = new SaveData { SavedAt = System.DateTime.UtcNow.ToString("o") };
        data.FreshStart = true;
        data.GamePrestige = next;
        data.HasCity = true;
        data.Stage = stage;
        if (ProtestRound.Instance != null)
        {
            // Kept: which tutorials were seen (the rounds played), and the difficulty if it doesn't reset.
            ProtestRound.Instance.Capture(data);
            if (ResetProtestDifficulty) data.ProtestRoundsWon = 0;
            data.ProtestRoundsThisRun = 0;
            data.ProtestLostInARow = 0;
        }
        GameStats.Event("prestige", NextCityName(), next);
        GameStats.Save();
        SaveGame.Write(data);
        _sessionNumber = next;
        _sessionStage = stage;
        _runSeconds = 0;
        if (GameManager.instance != null) GameManager.instance.SaveProgress = false;   // no autosave on the way out
        _paused = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    private void Pause()
    {
        if (!PauseGame || _paused) return;
        _paused = true;
        _timeScaleBefore = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
    }

    private void Unpause()
    {
        if (!_paused) return;
        _paused = false;
        Time.timeScale = _timeScaleBefore;
    }

    #endregion

    #region City looks

    // This city's colors: the protest board (Protest Round) and the city map.
    private void UseCityLook()
    {
        int looks = CityLooks != null ? CityLooks.Length : 0;
        int index = looks == 0 ? 0 : Number % (looks + 1);
        if (index == 0)
        {
            MapPainter.UseFirstColors();
            return;
        }
        CityLook look = CityLooks[index - 1];
        if (look == null) return;
        MapPainter.GroundColor = Hex(look.MapGround);
        MapPainter.ParkColor = Hex(look.MapPark);
        MapPainter.SidewalkColor = Hex(look.MapSidewalk);
        MapPainter.PlazaColor = Hex(look.MapPlaza);
        MapPainter.RoadColor = Hex(look.MapRoad);
        MapPainter.WaterColor = Hex(look.MapWater);
        MapPainter.SandColor = Hex(look.MapSand);
        MapPainter.BuildingTint = Hex(look.MapBuildings);
        ProtestRound round = ProtestRound.Instance != null ? ProtestRound.Instance : FindObjectOfType<ProtestRound>(true);
        if (round == null) return;
        round.Grass = look.Grass;
        round.Sidewalk = look.Sidewalk;
        round.Road = look.Road;
        round.RoadLine = look.RoadLine;
        round.TreeColor = look.Trees;
        round.BenchColor = look.Benches;
    }

    private static uint Hex(Color c)
    {
        Color32 c32 = c;
        return ((uint)c32.r << 16) | ((uint)c32.g << 8) | c32.b;
    }

    #endregion

    #region Building blocks

    private static Button MakeButton(RectTransform parent, string name, string label, Color color, Vector2 size, Vector2 position, TMP_FontAsset font)
    {
        Image image = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, size, position);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        TextMeshProUGUI text = Text(image.rectTransform, "Text", label, size.y * 0.4f, font, Vector2.zero, size - new Vector2(20f, 10f));
        text.fontStyle = FontStyles.Bold;
        return button;
    }

    private static TextMeshProUGUI Text(RectTransform parent, string name, string value, float size, TMP_FontAsset font, Vector2 position, Vector2 box)
    {
        RectTransform rt = NewRect(parent, name);
        rt.sizeDelta = box;
        rt.anchoredPosition = position;
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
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
}

// The colors of one city: its protest board and its map. Ground colors stay away from the red and yellow of the
// pigeon highlights and the protesters' shirts, so they stay easy to see.
[System.Serializable]
public class CityLook
{
    public string Name;
    [Header("Protest board")]
    public Color Grass, Sidewalk, Road, RoadLine, Trees, Benches;
    [Header("City map")]
    public Color MapGround, MapPark, MapSidewalk, MapPlaza, MapRoad, MapWater, MapSand, MapBuildings;

    private static Color C(uint hex, float a = 1f) => new Color(((hex >> 16) & 0xFF) / 255f, ((hex >> 8) & 0xFF) / 255f, (hex & 0xFF) / 255f, a);

    public static CityLook[] Defaults() => new[]
    {
        new CityLook
        {
            Name = "Night",
            Grass = C(0x22335F), Sidewalk = C(0x6A719A), Road = C(0x14151F), RoadLine = C(0x4DE6FF, 0.85f), Trees = C(0x0F4D66), Benches = C(0x8C73BF),
            MapGround = C(0x24345E), MapPark = C(0x1C5C6E), MapSidewalk = C(0x7480A8), MapPlaza = C(0x8A86B0),
            MapRoad = C(0x353B57), MapWater = C(0x0E9BD0), MapSand = C(0x9C8FC0), MapBuildings = C(0x6E64A6),
        },
        new CityLook
        {
            Name = "Desert",
            Grass = C(0xC78A62), Sidewalk = C(0xEBD8B8), Road = C(0x553D33), RoadLine = C(0xFFFFFF, 0.75f), Trees = C(0x4D7333), Benches = C(0x734026),
            MapGround = C(0xC98E62), MapPark = C(0x8A9A4A), MapSidewalk = C(0xEAD7B5), MapPlaza = C(0xE8C79A),
            MapRoad = C(0x6E4E3E), MapWater = C(0x2FA7B5), MapSand = C(0xF0D49A), MapBuildings = C(0xB3703E),
        },
        new CityLook
        {
            Name = "Teal",
            Grass = C(0x17706B), Sidewalk = C(0x9CC9C2), Road = C(0x1E2A33), RoadLine = C(0xFFFFFF, 0.8f), Trees = C(0x0B3D3A), Benches = C(0xC28A52),
            MapGround = C(0x1F7A72), MapPark = C(0x2E9E6E), MapSidewalk = C(0xA9D3CC), MapPlaza = C(0xC7E0D8),
            MapRoad = C(0x2C3E4A), MapWater = C(0x1F4FA8), MapSand = C(0xE3D6A8), MapBuildings = C(0x4FA3A0),
        },
        new CityLook
        {
            Name = "Neon",
            Grass = C(0x1A1A21), Sidewalk = C(0x47475A), Road = C(0x2E0F3D), RoadLine = C(0xFF4DD9, 0.9f), Trees = C(0x0D8C73), Benches = C(0xE666E6),
            MapGround = C(0x1D1D26), MapPark = C(0x0E6E5C), MapSidewalk = C(0x4A4A5C), MapPlaza = C(0x5A3F6E),
            MapRoad = C(0x50206A), MapWater = C(0x1C5CFF), MapSand = C(0x6E5A2A), MapBuildings = C(0xD04FC8),
        },
    };
}
