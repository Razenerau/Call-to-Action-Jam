using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// The MENU button in the top left corner of the game, and the menu it opens: back to the title screen,
// the volume, and erasing the saved progress (after asking). It sits on its own canvas above everything else.
// It can be in the scene (AI Takeover > Place script-made objects in the scene puts it at the end of the game's
// Canvas, as "Menu"), so it can be moved and restyled in the Inspector. If it isn't, GameManager makes it when
// the Main scene starts (Show Menu Button on the GameManager).
public class GameMenu : MonoBehaviour
{
    public const string VolumeKey = "AITakeover.Volume";

    public string TitleScene = "Title";

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private Button _menuButton;
    [SerializeField] private RectTransform _panel, _confirm;
    [SerializeField] private Button _closeArea, _resume, _mainMenu, _erase, _eraseYes, _eraseNo;
    [SerializeField] private Slider _volume;
    [SerializeField] private TextMeshProUGUI _volumeText;
    [SerializeField] private Slider _effects;
    [SerializeField] private TextMeshProUGUI _effectsText;
    [SerializeField] private Button _leaderboardButton;
    [SerializeField] private LeaderboardWindow _leaderboard;
    [SerializeField] private Button _saveCodeButton;
    [SerializeField] private Image _menuDot, _saveCodeDot;

    [Tooltip("The game stands still while the menu is open (the streak, captchas, protests and income wait).")]
    public bool PauseWhileOpen = true;
    private bool _paused;
    private float _timeScaleBefore = 1f;

    private TMP_FontAsset _font;
    private bool _wired;

    // The menu in the scene, or a new one made over the game.
    public static GameMenu Create(Canvas gameCanvas)
    {
        GameMenu existing = FindObjectOfType<GameMenu>(true);
        if (existing != null)
        {
            existing.Wire();
            return existing;
        }
        var go = new GameObject("Menu (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var menu = go.AddComponent<GameMenu>();
        menu.MakeCanvas(gameCanvas, overlay: true);
        menu.Build(gameCanvas);
        menu.Wire();
        return menu;
    }

    // Puts the menu at the end of the game's canvas, in the editor. Returns false when it's there already.
    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<GameMenu>(true) != null) return false;
        var go = new GameObject("Menu", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        var rt = (RectTransform)go.transform;
        Stretch(rt);
        var menu = go.AddComponent<GameMenu>();
        menu.MakeCanvas(gameCanvas, overlay: false);
        menu.Build(gameCanvas);
        return true;
    }

    private void Awake() => Wire();

    // The MENU button (the city view keeps its header clear of it).
    public RectTransform MenuButton => _menuButton != null ? (RectTransform)_menuButton.transform : null;

    // The saved volume, applied as soon as the game starts.
    public static void ApplySavedVolume() => AudioListener.volume = PlayerPrefs.GetFloat(VolumeKey, 1f);

    // Its own canvas, drawn above everything else: a separate one when made while playing, or one inside the
    // game's canvas when it's in the scene.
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
        canvas.sortingOrder = 2000;
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private void Build(Canvas gameCanvas)
    {
        TextMeshProUGUI any = gameCanvas != null ? gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        _font = any != null ? any.font : null;
        var root = (RectTransform)transform;

        // The button.
        _menuButton = MakeButton(root, "Menu Button", "MENU", new Color(0.12f, 0.12f, 0.16f, 0.92f), new Vector2(170f, 74f), 34f);
        var openRect = (RectTransform)_menuButton.transform;
        openRect.anchorMin = openRect.anchorMax = openRect.pivot = new Vector2(0f, 1f);
        openRect.anchoredPosition = new Vector2(24f, -24f);

        // The menu: a dim over the game (tap it to close) and a window.
        _panel = NewRect(root, "Menu");
        Stretch(_panel);
        Image dim = _panel.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.7f);
        _closeArea = _panel.gameObject.AddComponent<Button>();
        _closeArea.transition = Selectable.Transition.None;

        RectTransform window = Window(_panel, "Window", new Vector2(780f, 980f));
        Text(window, "Title", "MENU", 64f, new Vector2(0f, 400f), new Vector2(700f, 90f));
        _resume = Place(MakeButton(window, "Resume", "RESUME", new Color(0.2f, 0.55f, 0.3f), new Vector2(560f, 110f), 44f), new Vector2(0f, 250f));
        _mainMenu = Place(MakeButton(window, "Main Menu", "MAIN MENU", new Color(0.25f, 0.4f, 0.7f), new Vector2(560f, 110f), 44f), new Vector2(0f, 110f));
        _volumeText = Text(window, "Volume Label", "VOLUME: 100%", 40f, new Vector2(0f, -20f), new Vector2(600f, 60f));
        _volume = MakeSlider(window, new Vector2(0f, -100f), new Vector2(560f, 50f));
        _volume.value = 1f;
        _volumeText.text = "MASTER VOLUME: 100%";
        _erase = Place(MakeButton(window, "Erase Progress", "ERASE PROGRESS", new Color(0.7f, 0.15f, 0.15f), new Vector2(560f, 110f), 40f), new Vector2(0f, -280f));

        // "Are you sure?"
        _confirm = NewRect(_panel, "Erase Progress?");
        Stretch(_confirm);
        Image confirmDim = _confirm.gameObject.AddComponent<Image>();
        confirmDim.color = new Color(0f, 0f, 0f, 0.6f);
        RectTransform ask = Window(_confirm, "Window", new Vector2(760f, 560f));
        Text(ask, "Question", "<b>Erase all progress?</b>\n<size=75%>Your data, upgrades, city and streak will be gone and the game starts over. This can't be undone.</size>",
            44f, new Vector2(0f, 110f), new Vector2(680f, 280f));
        _eraseYes = Place(MakeButton(ask, "Erase", "ERASE", new Color(0.75f, 0.15f, 0.15f), new Vector2(300f, 110f), 44f), new Vector2(-170f, -170f));
        _eraseNo = Place(MakeButton(ask, "Cancel", "CANCEL", new Color(0.3f, 0.3f, 0.36f), new Vector2(300f, 110f), 44f), new Vector2(170f, -170f));

        _confirm.gameObject.SetActive(false);
        AddEffectsSlider();
        AddLeaderboard();
        AddSaveCode();
        _panel.gameObject.SetActive(false);
    }

    // The LEADERBOARD button, under Erase Progress, and the leaderboard window it opens (added to menus made
    // before it existed). True if anything was made.
    public bool AddLeaderboard()
    {
        bool made = false;
        if (_font == null && _volumeText != null) _font = _volumeText.font;
        if (_leaderboardButton == null && _erase != null)
        {
            var erase = (RectTransform)_erase.transform;
            var window = (RectTransform)erase.parent;
            _leaderboardButton = Place(MakeButton(window, "Leaderboard", "LEADERBOARD", new Color(0.55f, 0.4f, 0.1f), erase.sizeDelta, 40f),
                                       erase.anchoredPosition - new Vector2(0f, erase.sizeDelta.y + 30f));
            var button = (RectTransform)_leaderboardButton.transform;
            float need = -(button.anchoredPosition.y - button.sizeDelta.y / 2f) + 50f;
            if (window.sizeDelta.y / 2f < need)
            {
                window.sizeDelta = new Vector2(window.sizeDelta.x, need * 2f);
                Transform edge = window.parent != null ? window.parent.Find(window.name + " Edge") : null;
                if (edge is RectTransform e) e.sizeDelta = window.sizeDelta + new Vector2(12f, 12f);
            }
            made = true;
        }
        if (_leaderboard == null)
        {
            _leaderboard = LeaderboardWindow.Build((RectTransform)transform, _font);
            made = true;
        }
        return made;
    }

    // The SAVE CODE button at the bottom (the online save, see OnlineSave), and the dots on it and on MENU while the
    // player hasn't put their code anywhere safe (added to menus made before it existed). True if anything was made.
    public bool AddSaveCode()
    {
        if (_saveCodeButton != null || _leaderboardButton == null) return false;
        if (_font == null && _volumeText != null) _font = _volumeText.font;
        var above = (RectTransform)_leaderboardButton.transform;
        var window = (RectTransform)above.parent;
        float step = above.sizeDelta.y + 30f;
        // The window grows by one button, and everything in it moves up half of that.
        window.sizeDelta += new Vector2(0f, step);
        foreach (Transform child in window)
            if (child is RectTransform part) part.anchoredPosition += new Vector2(0f, step / 2f);
        Transform edge = window.parent != null ? window.parent.Find(window.name + " Edge") : null;
        if (edge is RectTransform e) e.sizeDelta = window.sizeDelta + new Vector2(12f, 12f);
        _saveCodeButton = Place(MakeButton(window, "Save Code", "SAVE CODE", new Color(0.2f, 0.45f, 0.5f), above.sizeDelta, 40f),
                                above.anchoredPosition - new Vector2(0f, step));
        _saveCodeDot = Dot((RectTransform)_saveCodeButton.transform);
        if (_menuButton != null) _menuDot = Dot((RectTransform)_menuButton.transform);
        return true;
    }

    private static Image Dot(RectTransform button)
    {
        Image dot = PlaceholderShapes.AddImage(button, "Dot", PlaceholderShapes.Circle, new Color(1f, 0.82f, 0.15f), new Vector2(30f, 30f), Vector2.zero);
        dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = Vector2.one;
        dot.rectTransform.anchoredPosition = new Vector2(-8f, -8f);
        dot.raycastTarget = false;
        return dot;
    }

    private void Update()
    {
        // The code comes with Typing Streak II: before that there's nothing to show.
        Switch(_saveCodeButton, OnlineSave.Available && OnlineSave.Offered);
        bool dot = OnlineSave.NeedsKeeping;
        Switch(_saveCodeDot, dot);
        Switch(_menuDot, dot);
    }

    private static void Switch(Component part, bool on)
    {
        if (part != null && part.gameObject.activeSelf != on) part.gameObject.SetActive(on);
    }

    // The sound effects slider, under the volume slider (added to menus made before it existed). True if made.
    public bool AddEffectsSlider()
    {
        if (_effects != null || _volume == null || _volumeText == null) return false;
        if (_font == null) _font = _volumeText.font;
        var window = (RectTransform)_volume.transform.parent;
        Vector2 label = _volumeText.rectTransform.anchoredPosition, slider = ((RectTransform)_volume.transform).anchoredPosition;
        float step = label.y - slider.y + 80f;   // the same spacing again, plus a gap
        _effectsText = Text(window, "Effects Label", "SOUND EFFECTS: 100%", _volumeText.fontSize, label - new Vector2(0f, step), _volumeText.rectTransform.sizeDelta);
        _effects = MakeSlider(window, slider - new Vector2(0f, step), ((RectTransform)_volume.transform).sizeDelta);
        _effects.name = "Sound Effects";
        _effects.value = 1f;
        if (_volumeText.text.StartsWith("VOLUME")) _volumeText.text = "MASTER " + _volumeText.text;
        // Room for it: the Erase button moves down and the window grows if needed.
        if (_erase != null)
        {
            var erase = (RectTransform)_erase.transform;
            float bottomOfSlider = slider.y - step - ((RectTransform)_volume.transform).sizeDelta.y;
            if (erase.anchoredPosition.y + erase.sizeDelta.y / 2f > bottomOfSlider - 40f)
                erase.anchoredPosition = new Vector2(erase.anchoredPosition.x, bottomOfSlider - 40f - erase.sizeDelta.y / 2f);
            float need = -(erase.anchoredPosition.y - erase.sizeDelta.y / 2f) + 50f;
            if (window.sizeDelta.y / 2f < need)
            {
                window.sizeDelta = new Vector2(window.sizeDelta.x, need * 2f);
                Transform edge = window.parent != null ? window.parent.Find(window.name + " Edge") : null;
                if (edge is RectTransform e) e.sizeDelta = window.sizeDelta + new Vector2(12f, 12f);
            }
        }
        return true;
    }

    // Connects the buttons and the slider (once). Any part taken out in the scene is just skipped.
    private void Wire()
    {
        if (_wired || _menuButton == null) return;
        _wired = true;
        AddEffectsSlider();
        AddLeaderboard();
        AddSaveCode();
        if (_saveCodeButton != null) _saveCodeButton.onClick.AddListener(SaveCodeWindow.OpenFromMenu);
        if (_leaderboardButton != null && _leaderboard != null) _leaderboardButton.onClick.AddListener(_leaderboard.Open);
        if (_leaderboard != null) _leaderboard.gameObject.SetActive(false);
        if (_effects != null)
        {
            _effects.SetValueWithoutNotify(SoundManager.EffectsVolume);
            _effects.onValueChanged.AddListener(SetEffects);
            SetEffects(SoundManager.EffectsVolume);
        }
        _menuButton.onClick.AddListener(() => Show(true));
        if (_closeArea != null)
        {
            // Only a tap on the dim area itself closes the menu: taps (and slider drags) inside the window would
            // otherwise reach the dim's Button too, since the window is its child.
            _closeArea.enabled = false;
            BackdropClick backdrop = _closeArea.GetComponent<BackdropClick>();
            if (backdrop == null) backdrop = _closeArea.gameObject.AddComponent<BackdropClick>();
            backdrop.Clicked = () => Show(false);
        }
        if (_resume != null) _resume.onClick.AddListener(() => Show(false));
        if (_mainMenu != null) _mainMenu.onClick.AddListener(GoToTitle);
        if (_erase != null) _erase.onClick.AddListener(() => { if (_confirm != null) _confirm.gameObject.SetActive(true); });
        if (_eraseYes != null) _eraseYes.onClick.AddListener(EraseProgress);
        if (_eraseNo != null) _eraseNo.onClick.AddListener(() => { if (_confirm != null) _confirm.gameObject.SetActive(false); });
        if (_volume != null)
        {
            _volume.SetValueWithoutNotify(AudioListener.volume);
            _volume.onValueChanged.AddListener(SetVolume);
        }
        if (_volumeText != null) _volumeText.text = $"MASTER VOLUME: {Mathf.RoundToInt(AudioListener.volume * 100f)}%";
        if (_panel != null) _panel.gameObject.SetActive(false);
        if (_confirm != null) _confirm.gameObject.SetActive(false);
    }

    private void Show(bool on)
    {
        if (_panel == null) return;
        _panel.gameObject.SetActive(on);
        if (on && PauseWhileOpen && !_paused)
        {
            _paused = true;
            _timeScaleBefore = Time.timeScale;
            Time.timeScale = 0f;
        }
        else if (!on) Unpause();
        if (!on && _confirm != null) _confirm.gameObject.SetActive(false);
        if (!on && _leaderboard != null) _leaderboard.Close();
        else if (_volume != null) _volume.SetValueWithoutNotify(AudioListener.volume);
    }

    private void Unpause()
    {
        if (!_paused) return;
        _paused = false;
        Time.timeScale = _timeScaleBefore;
    }

    private void OnDestroy() => Unpause();

    private void SetEffects(float value)
    {
        SoundManager.EffectsVolume = value;
        if (_effectsText != null) _effectsText.text = $"SOUND EFFECTS: {Mathf.RoundToInt(value * 100f)}%";
    }

    private void SetVolume(float value)
    {
        AudioListener.volume = value;
        PlayerPrefs.SetFloat(VolumeKey, value);
        if (_volumeText != null) _volumeText.text = $"MASTER VOLUME: {Mathf.RoundToInt(value * 100f)}%";
    }

    private void GoToTitle()
    {
        SaveGame.Save();
        PlayerPrefs.Save();
        _paused = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(TitleScene);
    }

    private void EraseProgress()
    {
        SaveGame.Delete();
        GameStats.ResetProgress();
        GamePrestige.ForgetSession();   // back to the first city, no prestige bonus
        if (GameManager.instance != null) GameManager.instance.SaveProgress = false; // no autosave on the way out
        _paused = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    #region Building blocks

    private RectTransform Window(RectTransform parent, string name, Vector2 size)
    {
        Image edge = PlaceholderShapes.AddImage(parent, name + " Edge", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.18f), size + new Vector2(12f, 12f), Vector2.zero);
        Image back = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, new Color(0.08f, 0.08f, 0.11f, 0.98f), size, Vector2.zero);
        edge.raycastTarget = true;   // taps on the window don't close the menu
        back.raycastTarget = true;
        return back.rectTransform;
    }

    private Button MakeButton(RectTransform parent, string name, string label, Color color, Vector2 size, float fontSize)
    {
        Image image = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, size, Vector2.zero);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        TextMeshProUGUI text = Text(image.rectTransform, "Text", label, fontSize, Vector2.zero, size);
        Stretch(text.rectTransform);
        return button;
    }

    private static Button Place(Button button, Vector2 position)
    {
        ((RectTransform)button.transform).anchoredPosition = position;
        return button;
    }

    private Slider MakeSlider(RectTransform parent, Vector2 position, Vector2 size)
    {
        RectTransform rt = NewRect(parent, "Volume");
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        Image back = PlaceholderShapes.AddImage(rt, "Background", PlaceholderShapes.Square, new Color(0.25f, 0.25f, 0.3f), Vector2.zero, Vector2.zero);
        Stretch(back.rectTransform);
        back.rectTransform.anchorMin = new Vector2(0f, 0.3f);
        back.rectTransform.anchorMax = new Vector2(1f, 0.7f);
        RectTransform fillArea = NewRect(rt, "Fill Area");
        Stretch(fillArea);
        fillArea.anchorMin = new Vector2(0f, 0.3f);
        fillArea.anchorMax = new Vector2(1f, 0.7f);
        Image fill = PlaceholderShapes.AddImage(fillArea, "Fill", PlaceholderShapes.Square, new Color(0.35f, 0.8f, 0.45f), Vector2.zero, Vector2.zero);
        Stretch(fill.rectTransform);
        RectTransform handleArea = NewRect(rt, "Handle Area");
        Stretch(handleArea);
        handleArea.offsetMin = new Vector2(25f, 0f);
        handleArea.offsetMax = new Vector2(-25f, 0f);
        Image handle = PlaceholderShapes.AddImage(handleArea, "Handle", PlaceholderShapes.Circle, Color.white, new Vector2(60f, 60f), Vector2.zero);
        handle.raycastTarget = true;

        var slider = rt.gameObject.AddComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        return slider;
    }

    private TextMeshProUGUI Text(RectTransform parent, string name, string value, float size, Vector2 position, Vector2 box)
    {
        RectTransform rt = NewRect(parent, name);
        rt.sizeDelta = box;
        rt.anchoredPosition = position;
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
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
