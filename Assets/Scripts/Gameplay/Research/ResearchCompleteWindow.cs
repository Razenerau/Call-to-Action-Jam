using TMPro;
using UnityEngine;
using UnityEngine.UI;

// When a research item is done, this window opens straight away and the game pauses: it shows the item's
// name, picture and description, and a RESEARCH button that opens the research tree to choose the next item.
// The tree can't be closed again until something is chosen (unless nothing can be researched yet).
// The window is in the scene (AI Takeover > Place script-made objects in the scene puts it at the end of the
// game's Canvas, as "Research Complete"), so it can be moved and restyled in the Inspector.
public class ResearchCompleteWindow : MonoBehaviour
{
    public static ResearchCompleteWindow Instance { get; private set; }

    // True while the window is up (the game is paused).
    public static bool Showing => Instance != null && Instance._panel != null && Instance._panel.activeSelf;

    // The developer panel finishes items without the window.
    public static bool Quiet;

    // The item whose window is up, or whose next pick is still owed (saved, so it's asked again after a load).
    public static string PickOwed { get; private set; }
    private bool _askedAfterLoad;

    [Tooltip("Pause the game (Time Scale 0) while the window is up and until the next item is chosen.")]
    public bool PauseGame = true;
    public string TitleText = "RESEARCH COMPLETE";
    public string ButtonText = "RESEARCH";
    [Tooltip("The button's text when nothing can be researched next.")]
    public string NothingNextText = "CONTINUE";
    public AudioClip CompleteSound;
    public float CompleteVolume = 1f;

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private TextMeshProUGUI _title, _name, _description, _buttonLabel;
    [SerializeField] private Image _icon;
    [SerializeField] private Button _button;

    private float _timeScaleBefore = 1f;
    private bool _paused;
    private ResearchItem _waiting;   // done while something covered the clicker: its window comes after

    // A protest round (its warning, the round, its results) or a captcha is up: the window waits until it's over,
    // since both sit above the game's canvas and would take the taps meant for the window and the tree.
    private static bool Covered =>
        ProtestRound.Busy || (CaptchaManager.Instance != null && CaptchaManager.Instance.IsOpen);

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (SoundManager.FillClip(ref CompleteSound, "Assets/SFX/Research/Research Complete - Reverb + Ping Pong.mp3"))
            SoundManager.MarkChanged(this);
    }
#endif

    #region Making it

    public static ResearchCompleteWindow Create(Canvas gameCanvas)
    {
        ResearchCompleteWindow existing = FindObjectOfType<ResearchCompleteWindow>(true);
        if (existing != null) return existing;
        var go = new GameObject("Research Complete (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var window = go.AddComponent<ResearchCompleteWindow>();
        window.MakeCanvas(gameCanvas, overlay: true);
        window.Build(gameCanvas);
        return window;
    }

    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<ResearchCompleteWindow>(true) != null) return false;
        var go = new GameObject("Research Complete", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var window = go.AddComponent<ResearchCompleteWindow>();
        window.MakeCanvas(gameCanvas, overlay: false);
        window.Build(gameCanvas);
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
        canvas.sortingOrder = 1800;   // over the game and the captchas, under the MENU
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
        dim.color = new Color(0f, 0f, 0f, 0.8f);
        dim.raycastTarget = true;   // nothing under it can be tapped
        _panel = panel.gameObject;

        Image edge = PlaceholderShapes.AddImage(panel, "Window Edge", PlaceholderShapes.Square, new Color(0.22f, 1f, 0f, 0.7f), new Vector2(872f, 1172f), Vector2.zero);
        Image window = PlaceholderShapes.AddImage(panel, "Window", PlaceholderShapes.Square, new Color(0.06f, 0.06f, 0.09f, 1f), new Vector2(860f, 1160f), Vector2.zero);
        edge.raycastTarget = window.raycastTarget = true;
        RectTransform w = window.rectTransform;

        _title = Text(w, "Title", TitleText, 46f, font, new Vector2(0f, 500f), new Vector2(780f, 80f));
        _title.color = new Color(0.22f, 1f, 0f, 1f);
        _name = Text(w, "Item Name", "", 40f, font, new Vector2(0f, 400f), new Vector2(780f, 70f));

        Image iconBack = PlaceholderShapes.AddImage(w, "Icon Back", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.06f), new Vector2(380f, 380f), new Vector2(0f, 140f));
        _icon = PlaceholderShapes.AddImage(iconBack.rectTransform, "Icon", null, Color.white, new Vector2(340f, 340f), Vector2.zero);
        _icon.preserveAspect = true;

        _description = Text(w, "Description", "", 28f, font, new Vector2(0f, -200f), new Vector2(760f, 260f));
        _description.alignment = TextAlignmentOptions.Top;

        Image button = PlaceholderShapes.AddImage(w, "Research Button", PlaceholderShapes.Square, new Color(0.2f, 0.55f, 0.3f, 1f), new Vector2(460f, 120f), new Vector2(0f, -470f));
        button.raycastTarget = true;
        _button = button.gameObject.AddComponent<Button>();
        _buttonLabel = Text(button.rectTransform, "Text", ButtonText, 44f, font, Vector2.zero, new Vector2(440f, 110f));

        _panel.SetActive(false);
    }

    #endregion

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        PickOwed = null;
        if (_button != null) _button.onClick.AddListener(OnButton);
        if (_panel != null) _panel.SetActive(false);
    }

    private void OnEnable() => ResearchTree.Completed += OnCompleted;
    private void OnDisable() => ResearchTree.Completed -= OnCompleted;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        // Leaving the scene (MENU > Main Menu): the next scene runs at normal speed.
        if (_paused) Time.timeScale = 1f;
        _paused = false;
    }

    // A pick owed from before the game was closed: the window again, as soon as the game is running.
    private void Update()
    {
        if (_waiting != null && !Covered && SceneTimer.timerIsRunning)
        {
            ResearchItem item = _waiting;
            _waiting = null;
            Show(item);
        }
        if (_askedAfterLoad || Covered) return;
        GameManager game = GameManager.instance;
        ResearchTree tree = ResearchTree.Instance;
        if (game == null || !game.ProgressLoaded || tree == null || !SceneTimer.timerIsRunning) return;
        _askedAfterLoad = true;
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        string owed = saved != null ? saved.ResearchPickOwed : null;
        if (string.IsNullOrEmpty(owed) || !SomethingToResearch()) return;
        foreach (ResearchItem item in tree.Items)
            if (item != null && item.Id == owed) { Show(item); return; }
    }

    private void OnCompleted(ResearchItem item)
    {
        if (Quiet || item == null || _panel == null || GameManager.instance == null || !GameManager.instance.ProgressLoaded) return;
        // Takeover ends the game: its own ending screen comes instead (GamePrestige).
        if (item.Effect == ResearchEffect.GameTakeover && GamePrestige.Instance != null) return;
        if (Covered)
        {
            // Owed straight away (so it's saved), shown once the protest or the captcha is over.
            PickOwed = item.Id;
            _waiting = item;
            return;
        }
        Show(item);
    }

    private void Show(ResearchItem item)
    {
        PickOwed = item.Id;
        if (_title != null) _title.text = TitleText;
        if (_name != null) _name.text = item.Title;
        if (_description != null) _description.text = item.ShownDescription;
        if (_icon != null)
        {
            _icon.sprite = item.Illustration;
            _icon.enabled = item.Illustration != null;
        }
        if (_buttonLabel != null) _buttonLabel.text = SomethingToResearch() ? ButtonText : NothingNextText;
        _panel.SetActive(true);
        _panel.transform.SetAsLastSibling();
        Pause();
        SoundManager.PlayClip(CompleteSound, CompleteVolume, 1f, "Research");
    }

    private void OnButton()
    {
        if (_panel != null) _panel.SetActive(false);
        if (!SomethingToResearch())
        {
            PickOwed = null;
            Unpause();
            return;
        }
        // The tree opens, and stays open (and the game paused) until the next item is chosen.
        ResearchScreen screen = ResearchScreen.Instance;
        if (screen == null)
        {
            PickOwed = null;
            Unpause();
            return;
        }
        screen.OpenToChoose(() =>
        {
            PickOwed = null;
            SaveGame.SaveSoon();
            Unpause();
        });
    }

    public static bool SomethingToResearch()
    {
        ResearchTree tree = ResearchTree.Instance;
        if (tree == null || tree.Active != null) return false;
        foreach (ResearchItem item in tree.Items)
            if (tree.CanMine(item)) return true;   // the ones bought with kills don't hold the tree open
        return false;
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
}
