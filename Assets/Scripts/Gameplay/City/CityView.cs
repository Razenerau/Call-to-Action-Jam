using System.Collections;
using System.Collections.Generic;
using BreakInfinity;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The city view (see "NPC: City view screen", "NPC: City view controller" and "NPC: Ghost towns"
// in the planner doc). Tapping an empty part of the laptop monitor swaps the clicker for the city;
// a controller with a joystick, a map button and a back button covers the keyboard while it is open.
// You walk the streets up close (StreetView) as a pigeon. The round minimap in the corner shows the area
// around you and any protests; tap it for the big map, which you drag around and where you tap a pigeon in
// an unlocked district to teleport there. Locked areas only show as fading outlines (MapPainter).
// News pops up like ads: a window at a random spot with a bar on top that runs down until it closes
// (ShowAd). While humans protest, small "!" windows keep popping up over the clicker screen, and every
// second of stealing shakes the data counter and drops a red "-amount" under it. A row of timers shows the
// active power-ups. All art is placeholder shapes made in code.
//
// The fixed objects (phone, minimap, map, controller, popup...) can sit in the scene, so they can be moved,
// restyled and switched on or off in the Inspector: AI Takeover > Place script-made objects in the scene.
// The ones in the scene are used as they are; if they aren't there, they're made when the game starts.
public class CityView : MonoBehaviour
{
    // Everything to tune, shown on CityManager in the Inspector (City View) and changeable while playing.
    [System.Serializable]
    public class Settings
    {
        [Header("Map")]
        [Tooltip("Size of the pigeon (teleport) buttons on the big map.")]
        public float PigeonIconSize = 84f;
        [Tooltip("Size of the protest markers on the big map.")]
        public float ProtestMarkerSize = 54f;
        [Tooltip("Size of the protest markers on the round minimap.")]
        public float MinimapMarkerSize = 28f;
        [Tooltip("Size of your own marker on the big map.")]
        public float PlayerMarkerSize = 34f;
        [Tooltip("Canvas units across the round minimap. Not used while the Minimap is in the scene: resize its Mask there.")]
        public float MinimapSize = 250f;
        [Tooltip("Meters from the pigeon to the edge of the minimap.")]
        public float MinimapRadius = 80f;
        [Tooltip("Canvas units per meter on the big map (takes effect in the next city).")]
        public float BigMapScale = 1.6f;
        [Tooltip("With the research tree: what no placed pigeon sees, and you don't either, is grayed out on the round minimap.")]
        public bool SightFogOnMinimap = true;
        [Tooltip("The same on the big map.")]
        public bool SightFogOnBigMap = true;
        [Tooltip("The gray over what nobody sees (its see-through-ness too).")]
        public Color SightFogColor = new Color(0.42f, 0.42f, 0.45f, 0.72f);
        [Tooltip("Meters per pixel of the gray (bigger: blockier edges, less work).")]
        [Range(1f, 8f)] public float SightFogMetersPerPixel = 3f;

        [Header("Phone")]
        [Tooltip("Share of the phone screen used by the joystick and buttons at the bottom. Not used while the phone is in the scene: resize City View and City Controller there.")]
        [Range(0.15f, 0.5f)] public float ControllerShare = 0.27f;
        [Tooltip("Not used while the phone is in the scene: resize the Joystick there.")]
        public float JoystickSize = 280f;
        [Tooltip("Seconds the phone takes to slide up, and back down.")]
        public float OpenSeconds = 0.38f;
        public float CloseSeconds = 0.3f;
        [Tooltip("How dark the game behind the phone gets.")]
        [Range(0f, 1f)] public float BackgroundDim = 0.65f;

        [Header("Notifications")]
        [Tooltip("The background color of the notification windows and messages (its see-through-ness is set below).")]
        public Color WindowColor = new Color(0.04f, 0.04f, 0.07f, 1f);
        [Tooltip("How solid the notification windows are: 0 = see-through, 1 = solid. The uprising and \"Welcome back\" " +
                 "windows are always solid and stay until tapped.")]
        [Range(0f, 1f)] public float NotificationOpacity = 0.8f;
        [Tooltip("Off: tapping a notification just closes it. On: it also takes you to the city.")]
        public bool TapOpensCity = false;
        [Tooltip("A window when the city opens (Key Loggers) and when a new area unlocks.")]
        public bool UnlockNotifications = true;
        [Tooltip("A window when a protest starts while you're on the clicker screen.")]
        public bool ProtestNotifications = true;
        [Tooltip("While data is stolen: the counter shakes and a red \"-amount\" floats away from it.")]
        public bool StolenDataEffects = true;
        [Tooltip("Where the red \"-amount\" appears: its right end this far from the left end of the data counter " +
                 "(x: right +, y: up +), so it stays clear of the data per second counter under it.")]
        public Vector2 StolenNumberOffset = new Vector2(-16f, 0f);
        [Tooltip("How far the red \"-amount\" floats while it fades (x: right +, y: up +).")]
        public Vector2 StolenNumberMove = new Vector2(-30f, 45f);
        [Tooltip("Size of the red \"-amount\" compared to the data counter's text.")]
        public float StolenNumberSize = 0.6f;

        [Header("\"!\" alert windows")]
        public bool ProtestAlerts = true;
        [Tooltip("They only show once a protest has gone on this many seconds without you stopping it...")]
        public float AlertAfterSeconds = 300f;
        [Tooltip("...and at least this share of the humans left in the open areas are protesting.")]
        [Range(0f, 1f)] public float AlertShare = 0.75f;
        [Tooltip("While humans protest, the footer City button pulses in size and blinks this color.")]
        public bool CityButtonAlarm = true;
        [Tooltip("The BACK button next to MAP on the phone. Off: the footer City button closes the city instead.")]
        public bool ShowBackButton = false;
        public Color CityButtonAlarmColor = new Color(0.95f, 0.1f, 0.1f, 0.85f);
        [Tooltip("Blinks per second.")]
        public float CityButtonBlinkSpeed = 2f;
        [Tooltip("At most this many \"!\" windows at once.")]
        public int MaxAlertWindows = 2;
        [Tooltip("Seconds between two \"!\" windows.")]
        public float AlertInterval = 3f;
    }

    [System.NonSerialized] public Settings Config = new Settings();   // CityManager's View Settings

    private float MinimapSize => _minimapMask != null ? _minimapMask.rect.width : Config.MinimapSize;
    private float MinimapRadius => Config.MinimapRadius;
    private float BigMapScale => Config.BigMapScale;
    private float ControllerShare => Config.ControllerShare;
    private Color WindowBack => WindowBackground(false);
    private Color WindowBackground(bool solid)
    {
        Color c = Config.WindowColor;
        c.a = solid ? 1f : Mathf.Clamp01(Config.NotificationOpacity);
        return c;
    }

    public bool IsOpen { get; private set; }
    public bool IsMapOpen => _bigMap != null && _bigMap.gameObject.activeSelf;
    public Canvas Canvas => _canvas;
    public TMP_FontAsset Font => _font;
    public StreetView Street => _street;
    public RectTransform UiRoot => _uiRoot;
    public CityPicker Picker => _picker;   // null when it isn't in the scene

    private CityManager _city;
    private Canvas _canvas;
    private RectTransform _background;
    private TMP_FontAsset _font;
    private bool _placed;                 // the objects below were in the scene already
    private CanvasGroup _cityButtonGroup;

    [Header("Objects in the scene (filled in by AI Takeover > Place script-made objects in the scene)")]
    [SerializeField] private RectTransform _monitorArea;   // follows the laptop screen
    [SerializeField] private RectTransform _uiRoot;        // "City UI": everything below, right above MainGame
    [SerializeField] private RectTransform _phoneHolder;   // dims the game behind the phone and catches taps
    [SerializeField] private Image _phoneDim;
    [SerializeField] private RectTransform _phone;         // the in-game phone the city view is shown on, full screen
    [SerializeField] private Image _phoneWake;             // the screen's black "waking up" cover
    [SerializeField] private RectTransform _root;          // the city view, on the top part of the phone screen
    [SerializeField] private StreetView _street;
    [SerializeField] private RectTransform _bigMap;        // full map panel
    [SerializeField] private ScrollRect _bigMapScroll;
    [SerializeField] private RectTransform _map;           // the map itself, inside the panel (dragged around)
    [SerializeField] private TextMeshProUGUI _header;
    [SerializeField] private TextMeshProUGUI _credit;
    [SerializeField] private RectTransform _minimap;
    [SerializeField] private RectTransform _minimapMask;
    [SerializeField] private RawImage _minimapImage;
    [SerializeField] private RectTransform _minimapMarkers;
    [SerializeField] private RectTransform _adLayer;
    [SerializeField] private RectTransform _boostBar;
    [SerializeField] private List<Image> _boostBacks = new List<Image>();   // one per power-up, in the order of Boosts.Names
    [SerializeField] private List<TextMeshProUGUI> _boostTexts = new List<TextMeshProUGUI>();
    [SerializeField] private RectTransform _controller;
    [SerializeField] private VirtualJoystick _stick;
    [SerializeField] private RectTransform _popup;
    [SerializeField] private TextMeshProUGUI _popupText, _popupButtonText;
    [SerializeField] private TextMeshProUGUI _toast;
    [SerializeField] private RectTransform _toastBox;
    [SerializeField] private CanvasGroup _toastGroup;
    [SerializeField] private Button _mapButton, _backButton, _minimapButton, _closeMapButton, _popupButton;
    [SerializeField] private CityPicker _picker;
    [Tooltip("The bar at the bottom of the big map for placing pigeons (Deploy Drones research).")]
    [SerializeField] private RectTransform _placeBar;
    [SerializeField] private TextMeshProUGUI _placeText;
    [SerializeField] private Button _placeButton;

    private RectTransform _labelLayer, _pigeonLayer, _markerLayer, _droneLayer;
    private RectTransform _placePreview;
    private Vector2 _placeAt;
    private bool _hasPlaceAt;
    private string _droneState;
    private TextMeshProUGUI _mapTitle;
    private readonly List<Color> _labelColors = new List<Color>();
    private readonly HashSet<int> _hiddenProtestDistricts = new HashSet<int>();
    private RectTransform _mapPlayer;
    private Texture2D _mapTexture;
    private MapImage _mapImage;
    private uint[] _mapPixels;
    private Color32[] _mapColors;
    private string _mapState;             // which districts were unlocked/empty when the map was last painted

    private readonly List<Vector2> _protesters = new List<Vector2>();
    private readonly List<RectTransform> _miniDots = new List<RectTransform>();
    private readonly List<RectTransform> _bigDots = new List<RectTransform>();

    private readonly List<RectTransform> _alerts = new List<RectTransform>();
    private float _alertTimer;
    private BigDouble _stolenSinceShake;
    private float _stealTimer;
    private readonly List<RectTransform> _keys = new List<RectTransform>();   // the laptop keys (notifications stay above them)

    private readonly List<TextMeshProUGUI> _labels = new List<TextMeshProUGUI>();
    private readonly List<Image> _labelBacks = new List<Image>();
    private readonly List<(Image icon, int district)> _pigeons = new List<(Image, int)>();

    private bool _dirty = true;

    #region Setup

    // Gets the city view going: with the objects from the scene, or new ones when they aren't there.
    public static CityView Create(CityManager city)
    {
        CityView view = Prepare(city, KeyboardManager.Instance);
        if (view == null) return null;
        view._placed = view._uiRoot != null;
        if (!view._placed) view.BuildObjects();
        view.enabled = true;
        view.Connect();
        return view;
    }

#if UNITY_EDITOR
    // In the editor, not playing: makes the objects in the scene, if they aren't there yet. City.Host has to be
    // an object in the scene. True when something was made.
    public static bool PlaceInScene(CityManager city, KeyboardManager keyboard)
    {
        CityView view = Prepare(city, keyboard);
        if (view == null || view._uiRoot != null) return false;
        view.BuildObjects();
        view._picker = CityPicker.Build(view._uiRoot, view._font);
        view._picker.gameObject.SetActive(false);
        UnityEditor.EditorUtility.SetDirty(view);
        return true;
    }
#endif

    private static CityView Prepare(CityManager city, KeyboardManager keyboard)
    {
        TextMeshProUGUI letter = keyboard != null ? keyboard.ScreenLetter : null;
        Canvas canvas = letter != null ? letter.canvas : null;
        if (canvas == null) canvas = FindObjectOfType<Canvas>();
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;

        var background = canvas.transform.Find("Background") as RectTransform;
        if (background == null)
        {
            Debug.LogWarning("City view: no 'Background' object under the canvas, so there is no monitor to open it from.");
            return null;
        }

        // On the city's runner, so it keeps updating while the upgrade menus are open.
        var view = city.Host.GetComponent<CityView>();
        if (view == null) view = city.Host.AddComponent<CityView>();
        view._city = city;
        if (city.ViewSettings != null) view.Config = city.ViewSettings;
        view._canvas = canvas;
        view._background = background;
        if (letter != null) view._font = letter.font;
        return view;
    }

    // Makes the objects. Nothing here may depend on the game running: it's also used to put them in the scene.
    private void BuildObjects()
    {
        // An invisible rect that matches the laptop screen.
        _monitorArea = PlaceholderShapes.AddEmpty(_background, "Monitor Area", Vector2.zero);
        _monitorArea.anchorMin = StreakBackground.DesktopMin;
        _monitorArea.anchorMax = StreakBackground.DesktopMax;
        _monitorArea.offsetMin = _monitorArea.offsetMax = Vector2.zero;

        if (_city.CityButton == null) _city.CityButton = MakeCityButton();

        // All the city's UI in one object, right above MainGame and below the upgrade screens, so the
        // upgrade screens cover it (power-ups, notifications) like the rest of the clicker screen.
        Transform mainGame = _canvas.transform.Find("MainGame");
        _uiRoot = NewRect(_canvas.transform, "City UI");
        Stretch(_uiRoot);
        _uiRoot.SetSiblingIndex(mainGame != null ? mainGame.GetSiblingIndex() + 1 : _canvas.transform.childCount - 1);

        // The city view lives on an in-game phone that fills the screen (see "NPC: City view screen").
        RectTransform screen = BuildPhone();
        _root = NewRect(screen, "City View");
        _root.anchorMin = new Vector2(0f, ControllerShare);
        _root.anchorMax = Vector2.one;
        _root.offsetMin = _root.offsetMax = Vector2.zero;
        var back = _root.gameObject.AddComponent<Image>();
        back.color = new Color(0.05f, 0.05f, 0.07f, 1f);
        _root.gameObject.AddComponent<RectMask2D>();

        _street = StreetView.Create(_city, _root);

        _header = NewText(_root, "Header", 30, TextAlignmentOptions.Top);
        _header.rectTransform.anchorMin = new Vector2(0f, 1f);
        _header.rectTransform.anchorMax = new Vector2(1f, 1f);
        _header.rectTransform.pivot = new Vector2(0.5f, 1f);
        _header.rectTransform.sizeDelta = new Vector2(0f, 50f);
        _header.rectTransform.anchoredPosition = new Vector2(0f, -8f);
        var headerBack = PlaceholderShapes.AddImage(_root, "Header Back", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.55f), Vector2.zero, Vector2.zero);
        headerBack.rectTransform.anchorMin = new Vector2(0f, 1f);
        headerBack.rectTransform.anchorMax = new Vector2(1f, 1f);
        headerBack.rectTransform.pivot = new Vector2(0.5f, 1f);
        headerBack.rectTransform.sizeDelta = new Vector2(0f, 60f);
        headerBack.transform.SetSiblingIndex(_header.transform.GetSiblingIndex());

        _credit = NewText(_root, "OpenStreetMap Credit", 20, TextAlignmentOptions.BottomRight);
        _credit.text = "\u00a9 OpenStreetMap contributors, Overture Maps Foundation";
        _credit.color = new Color(1f, 1f, 1f, 0.75f);
        _credit.rectTransform.anchorMin = new Vector2(0f, 0f);
        _credit.rectTransform.anchorMax = new Vector2(1f, 0f);
        _credit.rectTransform.pivot = new Vector2(1f, 0f);
        _credit.rectTransform.sizeDelta = new Vector2(-16f, 34f);
        _credit.rectTransform.anchoredPosition = new Vector2(-8f, 6f);

        BuildMinimap();
        BuildBigMap();
        BuildController(screen);
        _phoneWake.transform.SetAsLastSibling();
        BuildBannerAndBoosts();
        BuildPopupAndToast();

        _phoneHolder.gameObject.SetActive(false);
    }

    // Hooks the objects up to the game: buttons, events, and everything that starts out hidden.
    // (So it doesn't matter if something was left switched on in the scene to look at it.)
    private void Connect()
    {
        if (_placed) _street = StreetView.Create(_city, _root);
        _street.Toast = ShowToast;
        _street.Font = _font;

        Button cityButton = _city.CityButton;
        // Opens the city, and closes it again (it reads "Return" while the city is open).
        OnClick(cityButton, ToggleCity);
        if (cityButton != null) FooterButtonLook.On(cityButton);
        if (_backButton != null && !Config.ShowBackButton) _backButton.gameObject.SetActive(false);
        if (cityButton != null)
        {
            _cityButtonGroup = cityButton.GetComponent<CanvasGroup>();
            if (_cityButtonGroup == null) _cityButtonGroup = cityButton.gameObject.AddComponent<CanvasGroup>();
            if (_placed && _city.ArrangeFooterButtons) FitFooter((RectTransform)cityButton.transform);
        }
        OnClick(_mapButton, ToggleMap);
        OnClick(_backButton, Close);
        OnClick(_minimapButton, OpenMap);
        OnClick(_closeMapButton, CloseMap);
        EnsurePlacementBar();
        ResearchTree.Changed += OnResearchChanged;
        OnClick(_popupButton, () =>
        {
            _popup.gameObject.SetActive(false);
            _city.MoveToNextCity();
        });

        if (KeyboardManager.Instance != null)
        {
            foreach (GameObject key in KeyboardManager.Instance.KeyList)
                if (key != null && key.transform is RectTransform rt) _keys.Add(rt);
        }
        EnemyController.ProtestStarted += OnProtestStarted;
        EnemyController.DataStolen += OnDataStolen;
        Boosts.Started += OnBoostStarted;

        _phoneHolder.gameObject.SetActive(false);
        _bigMap.gameObject.SetActive(false);
        _popup.gameObject.SetActive(false);
        foreach (Image back in _boostBacks) if (back != null) back.gameObject.SetActive(false);
        _toastGroup.alpha = 0f;

        BuildProgressBars();
        if (_city.Map != null) BuildCity();
    }

    // Progress bars: one at the top of the city for the area you're in, filling as its humans die, and a big
    // one for the whole neighborhood on the full map. Made here, so they're there with scene-placed objects too.
    private RectTransform _areaBar, _cityBar;
    private Image _areaFill, _cityFill;
    private TextMeshProUGUI _areaText, _cityText;

    private void BuildProgressBars()
    {
        if (_areaBar == null && _root != null)
        {
            _areaBar = MakeBar(_root, "Area Progress", 34f, out _areaFill, out _areaText);
            _areaBar.anchorMin = new Vector2(0.06f, 1f);
            _areaBar.anchorMax = new Vector2(0.94f, 1f);
            _areaBar.pivot = new Vector2(0.5f, 1f);
            _areaBar.anchoredPosition = new Vector2(0f, -66f);
            if (_bigMap != null) _areaBar.SetSiblingIndex(_bigMap.GetSiblingIndex()); // under the full map
        }
        if (_cityBar == null && _bigMap != null)
        {
            // Room for it under the map.
            var viewport = _bigMap.Find("Viewport") as RectTransform;
            if (viewport != null) viewport.offsetMin = new Vector2(viewport.offsetMin.x, 80f);
            _cityBar = MakeBar(_bigMap, "Neighborhood Progress", 54f, out _cityFill, out _cityText);
            _cityBar.anchorMin = new Vector2(0.03f, 0f);
            _cityBar.anchorMax = new Vector2(0.97f, 0f);
            _cityBar.pivot = new Vector2(0.5f, 0f);
            _cityBar.anchoredPosition = new Vector2(0f, 14f);
        }
    }

    private RectTransform MakeBar(Transform parent, string name, float height, out Image fill, out TextMeshProUGUI text)
    {
        Image back = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, new Color(0.05f, 0.05f, 0.08f, 0.85f), Vector2.zero, Vector2.zero);
        RectTransform rt = back.rectTransform;
        rt.sizeDelta = new Vector2(0f, height);
        AddBorder(rt, new Color(1f, 1f, 1f, 0.6f), 3f);
        fill = PlaceholderShapes.AddImage(rt, "Fill", PlaceholderShapes.Square, new Color(0.85f, 0.15f, 0.15f, 0.95f), Vector2.zero, Vector2.zero);
        RectTransform f = fill.rectTransform;
        f.anchorMin = Vector2.zero;
        f.anchorMax = new Vector2(0f, 1f);
        f.pivot = new Vector2(0f, 0.5f);
        f.offsetMin = new Vector2(3f, 3f);
        f.offsetMax = new Vector2(-3f, -3f);
        text = NewText(rt, "Text", height * 0.62f, TextAlignmentOptions.Center);
        Stretch(text.rectTransform);
        return rt;
    }

    private static void SetBar(Image fill, int done, int total)
    {
        if (fill == null) return;
        float k = total > 0 ? Mathf.Clamp01(done / (float)total) : 0f;
        RectTransform f = fill.rectTransform;
        f.anchorMax = new Vector2(k, 1f);
    }

    private void UpdateProgressBars()
    {
        CityModel model = _city.Model;
        if (model == null) return;
        int here = _street != null ? _street.PlayerDistrict : -1;
        if (_areaBar != null)
        {
            bool show = here >= 0 && here < model.Districts.Count && model.Districts[here].Population > 0;
            if (_areaBar.gameObject.activeSelf != show) _areaBar.gameObject.SetActive(show);
            if (show)
            {
                CityDistrict d = model.Districts[here];
                int killed = d.Population - d.Alive;
                SetBar(_areaFill, killed, d.Population);
                _areaText.text = d.IsGhostTown ? $"{d.Name}: cleared" : $"{d.Name}: {killed} / {d.Population} humans";
            }
        }
        if (_cityBar != null && IsMapOpen)
        {
            int population = 0, alive = 0;
            foreach (CityDistrict d in model.Districts) { population += d.Population; alive += d.Alive; }
            SetBar(_cityFill, population - alive, population);
            _cityText.text = $"{model.CityName}: {population - alive} / {population} humans";
        }
    }

    private static void OnClick(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null) button.onClick.AddListener(action);
    }

    // The "City" button in the footer, in a row with Hack and Automate (see "NPC: City view screen").
    // CityManager's City Button slot can hold a button made in the scene instead; then it's only hooked up.
    private Button MakeCityButton()
    {
        Transform mainGame = _canvas.transform.Find("MainGame");
        RectTransform hack = FindChild(mainGame, "CodeUpgradeScreenButton");
        RectTransform automate = FindChild(mainGame, "AIUpgradeScreenButton");
        if (hack == null)
        {
            // GameManager may already have moved the footer out of MainGame (see KeepFooterVisible).
            Transform footer = _canvas.transform.Find("Footer");
            hack = FindChild(footer, "CodeUpgradeScreenButton");
            automate = FindChild(footer, "AIUpgradeScreenButton");
        }
        if (hack == null)
        {
            Debug.LogWarning("City view: no CodeUpgradeScreenButton under MainGame to copy, so there is no City button. Put a button in CityManager's City Button slot.");
            return null;
        }
        GameObject copy = Instantiate(hack.gameObject, hack.parent, false);
        copy.name = "CityScreenButton";
        copy.transform.SetSiblingIndex(hack.GetSiblingIndex() + 1);
        var animator = copy.GetComponent<Animator>();   // the Hack button's old pulse
        if (animator != null)
        {
            if (Application.isPlaying) Destroy(animator); else DestroyImmediate(animator);
        }
        var button = copy.GetComponent<Button>();
        if (button == null) button = copy.AddComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent(); // drops the copied "open the Hack menu"
        TextMeshProUGUI label = copy.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = "City";
        if (_city.ArrangeFooterButtons) ArrangeFooter(hack, (RectTransform)copy.transform, automate);
        return button;
    }

    // Buttons placed in the scene stay where they are, unless the row is wider than this screen.
    private void FitFooter(RectTransform city)
    {
        RectTransform hack = FindChild(city.parent, "CodeUpgradeScreenButton");
        RectTransform automate = FindChild(city.parent, "AIUpgradeScreenButton");
        if (hack == null || automate == null) return;
        float edge = ((RectTransform)_canvas.transform).rect.width * 0.5f;
        foreach (RectTransform button in new[] { hack, city, automate })
            if (Mathf.Abs(button.anchoredPosition.x) + button.rect.width * Mathf.Abs(button.localScale.x) * 0.5f > edge)
            {
                ArrangeFooter(hack, city, automate);
                return;
            }
    }

    private static RectTransform FindChild(Transform parent, string name)
    {
        if (parent == null) return null;
        foreach (Transform child in parent)
            if (child.name.Trim() == name) return child as RectTransform;
        return null;
    }

    // Hack | City | Automate, the same size, evenly across the bottom of the screen.
    private void ArrangeFooter(RectTransform hack, RectTransform city, RectTransform automate)
    {
        float width = ((RectTransform)_canvas.transform).rect.width;
        const float margin = 24f, gap = 18f;
        float scale = Mathf.Abs(hack.localScale.x);
        float buttonWidth = hack.rect.width * scale;
        float fit = (width - 2f * margin - 2f * gap) / 3f;
        if (buttonWidth > fit) scale *= fit / buttonWidth;
        buttonWidth = hack.rect.width * scale;
        float step = buttonWidth + gap;
        RectTransform[] row = { hack, city, automate };
        for (int i = 0; i < row.Length; i++)
        {
            if (row[i] == null) continue;
            row[i].localScale = new Vector3(Mathf.Sign(row[i].localScale.x) * scale, scale, row[i].localScale.z);
            row[i].anchoredPosition = new Vector2((i - 1) * step, hack.anchoredPosition.y);
        }
    }

    // A phone held up in front of the laptop: dark body with round corners, a speaker slot on top
    // and a home bar under the screen. Returns the screen.
    private RectTransform BuildPhone()
    {
        _phoneHolder = NewRect(_uiRoot, "City Phone");
        Stretch(_phoneHolder);
        _phoneDim = _phoneHolder.gameObject.AddComponent<Image>();
        _phoneDim.color = new Color(0f, 0f, 0f, Config.BackgroundDim);
        _phoneDim.raycastTarget = true; // the game behind the phone can't be tapped

        // A light rim, with the dark body inside it.
        Image body = PlaceholderShapes.AddImage(_phoneHolder, "Phone", PlaceholderShapes.RoundedSquare, new Color(0.32f, 0.33f, 0.38f, 1f), Vector2.zero, Vector2.zero);
        body.type = Image.Type.Sliced;
        body.pixelsPerUnitMultiplier = PlaceholderShapes.RoundedCorner / 70f;
        body.raycastTarget = true;
        _phone = body.rectTransform;
        _phone.anchorMin = Vector2.zero;
        _phone.anchorMax = Vector2.one;
        _phone.offsetMin = new Vector2(24f, 24f);
        _phone.offsetMax = new Vector2(-24f, -24f);

        Image inner = PlaceholderShapes.AddImage(_phone, "Body", PlaceholderShapes.RoundedSquare, new Color(0.07f, 0.07f, 0.09f, 1f), Vector2.zero, Vector2.zero);
        inner.type = Image.Type.Sliced;
        inner.pixelsPerUnitMultiplier = PlaceholderShapes.RoundedCorner / 65f;
        Stretch(inner.rectTransform);
        inner.rectTransform.offsetMin = new Vector2(5f, 5f);
        inner.rectTransform.offsetMax = new Vector2(-5f, -5f);

        Image speaker = PlaceholderShapes.AddImage(_phone, "Speaker", PlaceholderShapes.RoundedSquare, new Color(0.2f, 0.2f, 0.24f), new Vector2(160f, 14f), Vector2.zero);
        speaker.type = Image.Type.Sliced;
        speaker.pixelsPerUnitMultiplier = PlaceholderShapes.RoundedCorner / 7f;
        speaker.rectTransform.anchorMin = speaker.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        speaker.rectTransform.anchoredPosition = new Vector2(0f, -32f);
        Image camera = PlaceholderShapes.AddImage(_phone, "Camera", PlaceholderShapes.Circle, new Color(0.15f, 0.17f, 0.25f), new Vector2(18f, 18f), Vector2.zero);
        camera.rectTransform.anchorMin = camera.rectTransform.anchorMax = new Vector2(0.5f, 1f);
        camera.rectTransform.anchoredPosition = new Vector2(115f, -32f);

        Image home = PlaceholderShapes.AddImage(_phone, "Home Bar", PlaceholderShapes.RoundedSquare, new Color(1f, 1f, 1f, 0.35f), new Vector2(220f, 10f), Vector2.zero);
        home.type = Image.Type.Sliced;
        home.pixelsPerUnitMultiplier = PlaceholderShapes.RoundedCorner / 5f;
        home.rectTransform.anchorMin = home.rectTransform.anchorMax = new Vector2(0.5f, 0f);
        home.rectTransform.anchoredPosition = new Vector2(0f, 24f);

        RectTransform screen = NewRect(_phone, "Screen");
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.offsetMin = new Vector2(22f, 50f);
        screen.offsetMax = new Vector2(-22f, -60f);
        var screenBack = screen.gameObject.AddComponent<Image>();
        screenBack.color = Color.black;
        screen.gameObject.AddComponent<RectMask2D>();

        _phoneWake = PlaceholderShapes.AddImage(screen, "Wake", PlaceholderShapes.Square, Color.black, Vector2.zero, Vector2.zero);
        Stretch(_phoneWake.rectTransform);
        return screen;
    }

    private void BuildController(RectTransform screen)
    {
        // The joystick and buttons on the bottom of the phone screen.
        _controller = NewRect(screen, "City Controller");
        _controller.anchorMin = Vector2.zero;
        _controller.anchorMax = new Vector2(1f, ControllerShare);
        _controller.offsetMin = _controller.offsetMax = Vector2.zero;
        var panel = _controller.gameObject.AddComponent<Image>();
        panel.sprite = PlaceholderShapes.Square;
        panel.color = new Color(0.12f, 0.12f, 0.15f, 1f);
        panel.raycastTarget = true;

        _stick = VirtualJoystick.Create(_controller, Vector2.zero, Config.JoystickSize);
        var stickRect = (RectTransform)_stick.transform;
        stickRect.anchorMin = stickRect.anchorMax = new Vector2(0.24f, 0.5f);

        Image mapButton = PlaceholderShapes.AddImage(_controller, "Map Button", PlaceholderShapes.Square, new Color(0.25f, 0.5f, 0.8f), new Vector2(200f, 140f), Vector2.zero);
        mapButton.raycastTarget = true;
        mapButton.rectTransform.anchorMin = mapButton.rectTransform.anchorMax = new Vector2(0.62f, 0.5f);
        _mapButton = mapButton.gameObject.AddComponent<Button>();
        TextMeshProUGUI mapText = NewText(mapButton.transform, "Text", 44, TextAlignmentOptions.Center);
        mapText.text = "MAP";
        Stretch(mapText.rectTransform);

        Image backButton = PlaceholderShapes.AddImage(_controller, "Back Button", PlaceholderShapes.Square, new Color(0.75f, 0.2f, 0.25f), new Vector2(200f, 140f), Vector2.zero);
        backButton.raycastTarget = true;
        backButton.rectTransform.anchorMin = backButton.rectTransform.anchorMax = new Vector2(0.85f, 0.5f);
        _backButton = backButton.gameObject.AddComponent<Button>();
        TextMeshProUGUI backText = NewText(backButton.transform, "Text", 44, TextAlignmentOptions.Center);
        backText.text = "BACK";
        Stretch(backText.rectTransform);
    }

    private void BuildPopupAndToast()
    {
        // "No humans left" prompt: dims the whole game so the only thing left to do is move on.
        _popup = NewRect(_uiRoot, "No Humans Left");
        Stretch(_popup);
        var dim = _popup.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.7f);
        dim.raycastTarget = true;
        Image box = PlaceholderShapes.AddImage(_popup, "Box", PlaceholderShapes.Square, new Color(0.1f, 0.1f, 0.13f, 1f), new Vector2(820f, 420f), new Vector2(0f, 250f));
        TextMeshProUGUI text = NewText(box.transform, "Text", 40, TextAlignmentOptions.Center);
        text.text = "There are no humans left.\nMove to the next city?";
        _popupText = text;
        text.rectTransform.anchorMin = new Vector2(0f, 0.4f);
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(30f, 0f);
        text.rectTransform.offsetMax = new Vector2(-30f, -20f);
        Image button = PlaceholderShapes.AddImage(box.transform, "Move On", PlaceholderShapes.Square, new Color(0.2f, 0.65f, 0.3f), new Vector2(500f, 110f), new Vector2(0f, -120f));
        button.raycastTarget = true;
        _popupButton = button.gameObject.AddComponent<Button>();
        TextMeshProUGUI buttonText = NewText(button.transform, "Text", 38, TextAlignmentOptions.Center);
        buttonText.text = "Next city";
        _popupButtonText = buttonText;
        Stretch(buttonText.rectTransform);
        _popup.gameObject.SetActive(false);

        // Short messages, on the same see-through box as the other notifications.
        Image toastBox = PlaceholderShapes.AddImage(_uiRoot, "City Toast", PlaceholderShapes.Square, WindowBack, new Vector2(900f, 80f), Vector2.zero);
        toastBox.raycastTarget = false;
        AddBorder(toastBox.rectTransform, new Color(1f, 0.92f, 0.3f, 0.8f), 3f);
        _toastBox = toastBox.rectTransform;
        _toastGroup = toastBox.gameObject.AddComponent<CanvasGroup>();
        _toastGroup.alpha = 0f;
        _toastGroup.blocksRaycasts = false;
        _toastGroup.interactable = false;
        _toast = NewText(_toastBox, "Text", 36, TextAlignmentOptions.Center);
        Stretch(_toast.rectTransform);
        _toast.rectTransform.offsetMin = new Vector2(20f, 8f);
        _toast.rectTransform.offsetMax = new Vector2(-20f, -8f);
        _toast.color = new Color(1f, 0.92f, 0.3f, 1f);
    }

    private void BuildMinimap()
    {
        // Top-right corner, under the header: a round window on the area around the pigeon. Tapping it opens the big map.
        Image frame = PlaceholderShapes.AddImage(_root, "Minimap", PlaceholderShapes.Circle, new Color(0.9f, 0.9f, 0.95f, 0.9f),
            new Vector2(MinimapSize + 10f, MinimapSize + 10f), Vector2.zero);
        frame.raycastTarget = true;
        _minimap = frame.rectTransform;
        _minimap.anchorMin = _minimap.anchorMax = _minimap.pivot = new Vector2(1f, 1f);
        _minimap.anchoredPosition = new Vector2(-12f, -72f);
        _minimapButton = frame.gameObject.AddComponent<Button>();

        Image mask = PlaceholderShapes.AddImage(_minimap, "Mask", PlaceholderShapes.Circle, new Color(0.08f, 0.09f, 0.11f, 1f), new Vector2(MinimapSize, MinimapSize), Vector2.zero);
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        _minimapMask = mask.rectTransform;

        RectTransform inner = NewRect(mask.transform, "Map");
        Stretch(inner);
        _minimapImage = inner.gameObject.AddComponent<RawImage>();
        _minimapImage.raycastTarget = false;

        // Protest markers sit on top of the frame, so ones out of range can be pinned to its edge.
        _minimapMarkers = NewRect(_minimap, "Markers");
        _minimapMarkers.anchorMin = _minimapMarkers.anchorMax = new Vector2(0.5f, 0.5f);
        _minimapMarkers.sizeDelta = Vector2.zero;

        Image you = PlaceholderShapes.AddImage(_minimap, "You", PlaceholderShapes.Circle, new Color(0.3f, 0.85f, 1f), new Vector2(16f, 16f), Vector2.zero);
        PlaceholderShapes.AddImage(you.transform, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(20f, 20f), Vector2.zero);

        TextMeshProUGUI hint = NewText(_minimap, "Hint", 20, TextAlignmentOptions.Bottom);
        hint.text = "tap: map";
        hint.rectTransform.anchorMin = new Vector2(0f, 0f);
        hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        hint.rectTransform.pivot = new Vector2(0.5f, 1f);
        hint.rectTransform.sizeDelta = new Vector2(0f, 28f);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -2f);
    }

    private void BuildBigMap()
    {
        _bigMap = NewRect(_root, "Big Map");
        Stretch(_bigMap);
        var dim = _bigMap.gameObject.AddComponent<Image>();
        dim.color = new Color(0.03f, 0.03f, 0.05f, 0.97f);
        dim.raycastTarget = true;

        // Drag to look around.
        RectTransform viewport = NewRect(_bigMap, "Viewport");
        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;
        viewport.offsetMin = new Vector2(12f, 12f);
        viewport.offsetMax = new Vector2(-12f, -64f);
        var viewportImage = viewport.gameObject.AddComponent<Image>();
        viewportImage.color = new Color(MapPainter.Background >> 16 & 0xFF, MapPainter.Background >> 8 & 0xFF, MapPainter.Background & 0xFF, 255f) / 255f;
        viewportImage.raycastTarget = true;
        viewport.gameObject.AddComponent<RectMask2D>();

        _map = NewRect(viewport, "Map");
        _map.anchorMin = _map.anchorMax = _map.pivot = Vector2.zero;

        _bigMapScroll = viewport.gameObject.AddComponent<ScrollRect>();
        _bigMapScroll.viewport = viewport;
        _bigMapScroll.content = _map;
        _bigMapScroll.movementType = ScrollRect.MovementType.Clamped;
        _bigMapScroll.inertia = true;
        _bigMapScroll.decelerationRate = 0.12f;
        _bigMapScroll.scrollSensitivity = 30f;

        TextMeshProUGUI title = NewText(_bigMap, "Title", 30, TextAlignmentOptions.Top);
        title.text = "Drag to look around. Tap a pigeon to teleport there.";
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.sizeDelta = new Vector2(-140f, 44f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -10f);

        Image close = PlaceholderShapes.AddImage(_bigMap, "Close", PlaceholderShapes.Square, new Color(0.75f, 0.2f, 0.25f), new Vector2(56f, 56f), Vector2.zero);
        close.raycastTarget = true;
        close.rectTransform.anchorMin = close.rectTransform.anchorMax = close.rectTransform.pivot = new Vector2(1f, 1f);
        close.rectTransform.anchoredPosition = new Vector2(-6f, -4f);
        _closeMapButton = close.gameObject.AddComponent<Button>();
        TextMeshProUGUI x = NewText(close.transform, "X", 36, TextAlignmentOptions.Center);
        x.text = "X";
        Stretch(x.rectTransform);

        _bigMap.gameObject.SetActive(false);
    }

    // The layer the ads and "!" windows pop up on, and the power-up timers.
    private void BuildBannerAndBoosts()
    {
        _adLayer = NewRect(_uiRoot, "Notifications");
        Stretch(_adLayer);

        _boostBar = NewRect(_uiRoot, "Power-ups");
        _boostBar.sizeDelta = new Vector2(700f, 54f);
        for (int i = 0; i < Boosts.Names.Length; i++)
        {
            Image back = PlaceholderShapes.AddImage(_boostBar, Boosts.Names[i], PlaceholderShapes.Square, Boosts.Colors[i], new Vector2(170f, 48f), Vector2.zero);
            back.rectTransform.anchorMin = back.rectTransform.anchorMax = back.rectTransform.pivot = new Vector2(0f, 0.5f);
            TextMeshProUGUI text = NewText(back.transform, "Text", 22, TextAlignmentOptions.Center);
            text.color = new Color(0.08f, 0.08f, 0.1f);
            Stretch(text.rectTransform);
            back.gameObject.SetActive(false);
            _boostBacks.Add(back);
            _boostTexts.Add(text);
        }
    }

    private void OnBoostStarted(BoostType type) => PunchBoostBar();

    private void OnDestroy()
    {
        EnemyController.ProtestStarted -= OnProtestStarted;
        EnemyController.DataStolen -= OnDataStolen;
        ResearchTree.Changed -= OnResearchChanged;
        Boosts.Started -= OnBoostStarted;
    }

    private void OnProtestStarted()
    {
        if (_city == null || _city.UprisingActive) return;
        if (IsOpen)
        {
            ShowToast("Protest detected! Check the map");
            return;
        }
        if (!Config.ProtestNotifications) return;
        int protests = _street != null ? _street.ProtesterCount : 1;
        string who = protests == 1 ? "1 human is" : $"{protests} humans are";
        ShowAd("PROTEST DETECTED", $"{who} stealing your data.\n{(Config.TapOpensCity ? "Tap here" : "Open City")} to stop them!", new Color(0.85f, 0.12f, 0.12f), 6f, _city.OpenCity);
    }

    private void PunchBoostBar()
    {
        if (_boostBar != null) _boostBar.DOPunchScale(Vector3.one * 0.1f, 0.3f, 6);
    }

    // (Re)builds the street view and the maps for the current city.
    public void BuildCity()
    {
        if (_city.Map == null || _city.Street == null) return;
        _labels.Clear();
        _labelBacks.Clear();
        _pigeons.Clear();
        _bigDots.Clear();
        for (int i = _map.childCount - 1; i >= 0; i--) Destroy(_map.GetChild(i).gameObject);
        if (_mapTexture != null) Destroy(_mapTexture);

        CityMap map = _city.Map;
        StreetMap street = _city.Street;
        _credit.gameObject.SetActive(map.FromOpenStreetMap);

        // One map picture for both maps, 2 m per pixel, repainted when districts unlock or empty.
        _mapImage = MapPainter.Paint(street);
        int n = _mapImage.Size;
        _mapPixels = new uint[n * n];
        _mapColors = new Color32[n * n];
        _mapTexture = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "City Map"
        };
        _mapState = null;
        _minimapImage.texture = _mapTexture;

        float k = BigMapScale;
        _map.sizeDelta = new Vector2(street.Size, street.Size) * k;
        var ground = NewLayer("Ground").gameObject.AddComponent<RawImage>();
        ground.texture = _mapTexture;
        ground.raycastTarget = false;
        BuildSightFog(street);
        _labelLayer = NewLayer("District Names");
        _droneLayer = NewLayer("Placed Pigeons");
        _pigeonLayer = NewLayer("Teleport Pigeons");
        _markerLayer = NewLayer("Protests");
        _droneState = null;
        _placePreview = null;
        _hasPlaceAt = false;

        for (int d = 0; d < map.Districts.Count; d++)
        {
            CityRect a = map.Districts[d].Area;
            float s = StreetMap.MetersPerMapTile * k;
            TextMeshProUGUI label = NewText(_labelLayer, "Label " + map.Districts[d].Name, 26, TextAlignmentOptions.Center);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(a.W * s - 30f, 90f);
            label.rectTransform.anchoredPosition = new Vector2((a.X + a.W * 0.5f) * s, (a.Y + a.H * 0.5f) * s);
            // A dark band behind the name so it reads on any part of the map. (No TextMeshPro outline:
            // the big map is hidden while it's built, and changing the outline of hidden text throws.)
            Image back = PlaceholderShapes.AddImage(_labelLayer, "Label Back", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.5f), new Vector2(a.W * s - 60f, 64f), Vector2.zero);
            back.rectTransform.anchorMin = back.rectTransform.anchorMax = Vector2.zero;
            back.rectTransform.anchoredPosition = label.rectTransform.anchoredPosition;
            back.transform.SetSiblingIndex(label.transform.GetSiblingIndex());
            _labelBacks.Add(back);
            _labels.Add(label);
        }

        // Pigeons: the teleport points (only shown in unlocked districts).
        foreach (StreetSpot spot in street.Spots)
        {
            if (spot.Type != CityMapGenerator.KillPigeon || !_street.Config.PremadePigeons) continue;
            float icon = Config.PigeonIconSize;
            Image button = PlaceholderShapes.AddImage(_pigeonLayer, "Pigeon", PlaceholderShapes.Circle, new Color(1f, 0.85f, 0.2f, 0.95f), new Vector2(icon, icon), Vector2.zero);
            button.raycastTarget = true;
            button.rectTransform.anchorMin = button.rectTransform.anchorMax = Vector2.zero;
            button.rectTransform.anchoredPosition = new Vector2(spot.X, spot.Y) * k;
            PlaceholderShapes.BuildPigeon(button.transform, "Icon", icon * 0.58f, new Vector2(-icon * 0.04f, 0f));
            StreetSpot target = spot;
            button.gameObject.AddComponent<Button>().onClick.AddListener(() => OnPigeonTapped(target));
            _pigeons.Add((button, spot.District));
        }

        float you = Config.PlayerMarkerSize;
        Image marker = PlaceholderShapes.AddImage(_markerLayer, "You", PlaceholderShapes.Circle, new Color(0.3f, 0.85f, 1f), new Vector2(you, you), Vector2.zero);
        PlaceholderShapes.AddImage(marker.transform, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(you + 6f, you + 6f), Vector2.zero);
        marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = Vector2.zero;
        _mapPlayer = marker.rectTransform;

        _street.SetMap(street);

        _city.Model.Changed += () => _dirty = true;
        _dirty = true;
        RefreshDistricts();
        RefreshDrones();
    }

    #endregion

    #region Open and close

    public void Open()
    {
        if (IsOpen || !SceneTimer.timerIsRunning || _city.Model == null || _city.Map == null || !_city.CityAvailable) return;
        IsOpen = true;
        _phoneHolder.SetAsLastSibling();
        _phoneHolder.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        _bigMap.gameObject.SetActive(false);
        AnimatePhone(true);
        _street.ShowNow();
        _dirty = true;
        RefreshDistricts();
        ClearAlerts();
        // Protest rounds: no streets to walk, so no joystick and no MAP button (the map is all there is).
        if (_stick != null) _stick.gameObject.SetActive(!MapOnly);
        if (_mapButton != null) _mapButton.gameObject.SetActive(!MapOnly);
        if (_fogTexture != null) _fogState = null;
        // Nothing open yet: the city is only the big map, to place the first pigeon.
        if (NothingOpenYet) OpenMap();
    }

    // No area is open and the first pigeon isn't placed: the streets can't be entered yet.
    // With protest rounds (ProtestRound) the city is only the big map, showing which areas are cleared.
    private bool NothingOpenYet => MapOnly || (FirstPigeonAnywhere && _city.Model.UnlockedCount == 0);
    private static bool MapOnly => ProtestRound.ReplacesCity;

    private void ToggleCity()
    {
        if (IsOpen)
        {
            Close();
            return;
        }
        if (GameManager.instance != null && _city.CityAvailable) GameManager.instance.CloseUpgradeScreens();
        _city.OpenCity();
    }

    public void Close()
    {
        if (!IsOpen) return;
        KillZone.SetAllHighlighted(false, 1);
        IsOpen = false;
        AnimatePhone(false);
    }

    // Taking the phone out: it slides up from below, turning straight, and the screen lights up.
    // Putting it away: it slides back down.
    private void AnimatePhone(bool open)
    {
        DOTween.Kill(_phoneHolder);
        float height = ((RectTransform)_canvas.transform).rect.height;
        if (open)
        {
            _phone.anchoredPosition = new Vector2(0f, -height);
            _phone.localRotation = Quaternion.Euler(0f, 0f, -7f);
            _phoneDim.color = new Color(0f, 0f, 0f, 0f);
            _phoneWake.color = Color.black;
            _phoneWake.raycastTarget = false;
            DOTween.Sequence()
                .Append(_phone.DOAnchorPos(Vector2.zero, Config.OpenSeconds).SetEase(Ease.OutCubic))
                .Join(_phone.DOLocalRotate(Vector3.zero, Config.OpenSeconds * 1.1f).SetEase(Ease.OutBack))
                .Join(_phoneDim.DOFade(Config.BackgroundDim, Config.OpenSeconds * 0.8f))
                .Append(_phoneWake.DOFade(0f, 0.22f))
                .SetTarget(_phoneHolder);
        }
        else
        {
            DOTween.Sequence()
                .Append(_phoneWake.DOFade(1f, 0.08f))
                .Append(_phone.DOAnchorPos(new Vector2(0f, -height), Config.CloseSeconds).SetEase(Ease.InCubic))
                .Join(_phone.DOLocalRotate(new Vector3(0f, 0f, 6f), Config.CloseSeconds))
                .Join(_phoneDim.DOFade(0f, Config.CloseSeconds))
                .OnComplete(() => { if (!IsOpen) _phoneHolder.gameObject.SetActive(false); })
                .SetTarget(_phoneHolder);
        }
    }

    public void ToggleMap()
    {
        if (IsMapOpen) CloseMap(); else OpenMap();
    }

    public void OpenMap()
    {
        if (!IsOpen || _city.Map == null) return;
        KillZone.SetAllHighlighted(false, 1);
        _bigMap.gameObject.SetActive(true);
        _bigMap.SetAsLastSibling();
        EnsurePlacementBar();
        _hasPlaceAt = false;
        RefreshDrones();
        Canvas.ForceUpdateCanvases();
        KeepClearOfMenu(_mapTitle);
        CenterBigMap(_street.PlayerPosition);
        UpdateMarkers();
    }

    public void CloseMap()
    {
        _bigMap.gameObject.SetActive(false);
        if (NothingOpenYet) Close();   // back to the clicker: no streets to walk yet
    }

    private void OnPigeonTapped(StreetSpot spot)
    {
        if (MapOnly) return;   // protest rounds: no streets to go to
        CityDistrict district = _city.Model.Districts[spot.District];
        if (!district.Unlocked)
        {
            bool pigeon = _city.CanOpen(spot.District);
            ShowToast(district.UnlockAt > MinedSoFar() ? $"{district.Name} is locked: mine {Adding.FormatBytesTitle(district.UnlockAt)} in total" +
                                                         (pigeon ? "" : " and place a pigeon there")
                      : pigeon ? $"{district.Name} opens soon" : $"{district.Name} is locked: place a pigeon there");
            return;
        }
        CloseMap();
        _street.TeleportTo(new Vector2(spot.X, spot.Y), _root);
    }

    // Puts this spot (meters) in the middle of the big map, as far as its edges allow.
    private void CenterBigMap(Vector2 meters)
    {
        _bigMapScroll.StopMovement();
        Vector2 view = _bigMapScroll.viewport.rect.size;
        Vector2 content = _map.sizeDelta;
        Vector2 pos = view * 0.5f - meters * BigMapScale;
        pos.x = content.x <= view.x ? (view.x - content.x) * 0.5f : Mathf.Clamp(pos.x, view.x - content.x, 0f);
        pos.y = content.y <= view.y ? (view.y - content.y) * 0.5f : Mathf.Clamp(pos.y, view.y - content.y, 0f);
        // A map narrower (or shorter) than the window stays in the middle: the scroll view would otherwise pin
        // it to the left (or bottom) edge, so it only scrolls the ways the map is bigger than the window.
        _bigMapScroll.horizontal = content.x > view.x;
        _bigMapScroll.vertical = content.y > view.y;
        _map.anchoredPosition = pos;
        _bigMapViewSize = view;
    }

    private Vector2 _bigMapViewSize;

    // The window was resized while the big map is open: center it again around what was in the middle.
    private void RefitBigMap()
    {
        if (_bigMapScroll == null || _map == null) return;
        Vector2 view = _bigMapScroll.viewport.rect.size;
        if ((view - _bigMapViewSize).sqrMagnitude < 1f) return;
        Vector2 middle = (_bigMapViewSize * 0.5f - _map.anchoredPosition) / Mathf.Max(0.0001f, BigMapScale);
        CenterBigMap(middle);
    }

    // The pigeon and the protests on both maps. Protests out of the minimap's range are pinned to its edge.
    private void UpdateMarkers()
    {
        if (_city.Map == null || _mapTexture == null) return;
        Vector2 p = _street.PlayerPosition;
        float size = _city.Street.Size;
        float r = MinimapRadius;
        _minimapImage.uvRect = new Rect((p.x - r) / size, (p.y - r) / size, 2f * r / size, 2f * r / size);
        UpdateSightFog(p);

        _street.GetProtesters(_protesters);
        // With the research tree, only protests close to you or to a placed pigeon show. The areas with
        // protests nobody sees flash red on the big map instead.
        _hiddenProtestDistricts.Clear();
        for (int i = _protesters.Count - 1; i >= 0; i--)
        {
            if (ResearchTree.Spotted(_protesters[i], p)) continue;
            int d = _city.Street.DistrictAt(_protesters[i].x, _protesters[i].y);
            if (d >= 0) _hiddenProtestDistricts.Add(d);
            _protesters.RemoveAt(i);
        }
        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 8f);
        float half = MinimapSize * 0.5f;
        for (int i = 0; i < _protesters.Count; i++)
        {
            if (i >= _miniDots.Count) _miniDots.Add(MakeProtestDot(_minimapMarkers, 1f));
            _miniDots[i].sizeDelta = Vector2.one * Config.MinimapMarkerSize;
            Vector2 offset = (_protesters[i] - p) / r * half;
            float edge = half - Config.MinimapMarkerSize * 0.5f;
            bool outside = offset.magnitude > edge;
            if (outside) offset = offset.normalized * edge;
            _miniDots[i].gameObject.SetActive(true);
            _miniDots[i].anchoredPosition = offset;
            _miniDots[i].localScale = Vector3.one * (outside ? 0.8f : pulse * 1.1f);
        }
        for (int i = _protesters.Count; i < _miniDots.Count; i++) _miniDots[i].gameObject.SetActive(false);

        if (!IsMapOpen) return;
        RefitBigMap();
        if (_mapPlayer != null)
        {
            _mapPlayer.anchoredPosition = p * BigMapScale;
            // Not in the city yet before the first pigeon.
            bool show = !NothingOpenYet;
            if (_mapPlayer.gameObject.activeSelf != show) _mapPlayer.gameObject.SetActive(show);
        }
        for (int i = 0; i < _protesters.Count; i++)
        {
            if (i >= _bigDots.Count) _bigDots.Add(MakeProtestDot(_markerLayer, 1f));
            _bigDots[i].sizeDelta = Vector2.one * Config.ProtestMarkerSize;
            _bigDots[i].gameObject.SetActive(true);
            _bigDots[i].anchoredPosition = _protesters[i] * BigMapScale;
            _bigDots[i].localScale = Vector3.one * pulse;
        }
        for (int i = _protesters.Count; i < _bigDots.Count; i++) _bigDots[i].gameObject.SetActive(false);
        if (_mapPlayer != null) _mapPlayer.SetAsLastSibling();

        float flash = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7f);
        for (int d = 0; d < _labels.Count && d < _labelColors.Count; d++)
        {
            bool hidden = _hiddenProtestDistricts.Contains(d);
            _labels[d].color = hidden ? Color.Lerp(Color.white, new Color(1f, 0.2f, 0.15f), flash) : _labelColors[d];
            if (d < _labelBacks.Count)
            {
                if (hidden && _labels[d].text.Length == 0) _labels[d].text = "PROTEST";
                else if (!hidden && _labels[d].text == "PROTEST") _labels[d].text = "";
                _labelBacks[d].enabled = _labels[d].text.Length > 0;
                _labelBacks[d].color = hidden ? new Color(0.6f * flash, 0f, 0f, 0.5f + 0.3f * flash) : new Color(0f, 0f, 0f, 0.5f);
            }
        }
        if (_placePreview != null) _placePreview.SetAsLastSibling();
    }

    #region Placing pigeons (Deploy Drones research)

    // The bar at the bottom of the big map that says how many pigeons are left to place, with the button that
    // confirms the spot. Made here when it isn't in the scene (AI Takeover > Make research tree puts it there).
    private void EnsurePlacementBar()
    {
        if (_bigMap == null) return;
        if (_mapTitle == null)
        {
            Transform title = _bigMap.Find("Title");
            if (title != null) _mapTitle = title.GetComponent<TextMeshProUGUI>();
        }
        if (_bigMapScroll != null && _bigMapScroll.viewport != null)
        {
            MapTap tap = _bigMapScroll.viewport.GetComponent<MapTap>();
            if (tap == null) tap = _bigMapScroll.viewport.gameObject.AddComponent<MapTap>();
            tap.Tapped = OnMapTapped;
        }
        if (_placeBar == null) BuildPlacementBar();
        // The big map covers the city completely (its header shouldn't show through)...
        var backdrop = _bigMap.GetComponent<Image>();
        if (backdrop != null && backdrop.color.a < 1f) { Color c = backdrop.color; c.a = 1f; backdrop.color = c; }
        // ...and the placement bar sits above the neighborhood progress bar.
        BuildProgressBars();
        if (_cityBar != null && _placeBar != null && _placeBar.anchorMin.y == 0f && _placeBar.anchorMax.y == 0f)
        {
            float top = _cityBar.anchoredPosition.y + _cityBar.rect.height * (1f - _cityBar.pivot.y) + 10f;
            float bottom = _placeBar.anchoredPosition.y - _placeBar.rect.height * _placeBar.pivot.y;
            if (bottom < top) _placeBar.anchoredPosition += new Vector2(0f, top - bottom);
        }
        if (_placeButton != null)
        {
            _placeButton.onClick.RemoveListener(ConfirmPigeon);
            _placeButton.onClick.AddListener(ConfirmPigeon);
        }
        UpdatePlacementBar();
    }

    private void BuildPlacementBar()
    {
        Image bar = PlaceholderShapes.AddImage(_bigMap, "Pigeon Placement", PlaceholderShapes.Square, new Color(0.04f, 0.04f, 0.07f, 0.92f), Vector2.zero, Vector2.zero);
        bar.raycastTarget = true;
        _placeBar = bar.rectTransform;
        _placeBar.anchorMin = new Vector2(0f, 0f);
        _placeBar.anchorMax = new Vector2(1f, 0f);
        _placeBar.pivot = new Vector2(0.5f, 0f);
        _placeBar.sizeDelta = new Vector2(-24f, 150f);
        _placeBar.anchoredPosition = new Vector2(0f, 12f);

        _placeText = NewText(_placeBar, "Text", 30, TextAlignmentOptions.MidlineLeft);
        _placeText.rectTransform.anchorMin = Vector2.zero;
        _placeText.rectTransform.anchorMax = new Vector2(0.62f, 1f);
        _placeText.rectTransform.offsetMin = new Vector2(24f, 10f);
        _placeText.rectTransform.offsetMax = new Vector2(-10f, -10f);

        Image button = PlaceholderShapes.AddImage(_placeBar, "Place Button", PlaceholderShapes.Square, new Color(0.25f, 0.75f, 0.35f), Vector2.zero, Vector2.zero);
        button.raycastTarget = true;
        button.rectTransform.anchorMin = new Vector2(0.64f, 0f);
        button.rectTransform.anchorMax = new Vector2(1f, 1f);
        button.rectTransform.offsetMin = new Vector2(0f, 20f);
        button.rectTransform.offsetMax = new Vector2(-20f, -20f);
        _placeButton = button.gameObject.AddComponent<Button>();
        TextMeshProUGUI label = NewText(button.transform, "Label", 32, TextAlignmentOptions.Center);
        label.text = "PLACE\nPIGEON";
        label.color = new Color(0.05f, 0.08f, 0.05f);
        Stretch(label.rectTransform);
        label.rectTransform.offsetMin = new Vector2(8f, 6f);
        label.rectTransform.offsetMax = new Vector2(-8f, -6f);
        _placeBar.gameObject.SetActive(false);
    }

#if UNITY_EDITOR
    // In the editor, not playing: puts the pigeon placement bar on the big map in the scene. True when made.
    public static bool PlacePigeonBarInScene(CityManager city, KeyboardManager keyboard)
    {
        CityView view = city != null && city.Host != null ? city.Host.GetComponent<CityView>() : null;
        if (view == null || view._bigMap == null || view._placeBar != null) return false;
        Prepare(city, keyboard);
        view.BuildPlacementBar();
        UnityEditor.EditorUtility.SetDirty(view);
        return true;
    }
#endif

    private static int ToPlace => !MapOnly && ResearchTree.Instance != null ? ResearchTree.Instance.PigeonsToPlace : 0;

    private void OnResearchChanged()
    {
        if (IsMapOpen) RefreshDrones();
        _dirty = true;   // a pigeon placed: the area labels say what's still needed
    }

    private void UpdatePlacementBar()
    {
        int left = ToPlace;
        bool placing = left > 0 && IsMapOpen;
        if (_placeBar != null) _placeBar.gameObject.SetActive(placing);
        if (_mapTitle != null)
            _mapTitle.text = placing ? "Tap the map where your pigeon should go."
                           : MapOnly ? "Gray areas are cleared. Protests break out in the others."
                                     : "Drag to look around. Tap a pigeon to teleport there.";
        // No spot chosen (yet, or any more): no preview pigeon.
        if (!placing || !_hasPlaceAt)
        {
            if (!placing) _hasPlaceAt = false;
            if (_placePreview != null) _placePreview.gameObject.SetActive(false);
            if (!placing) return;
        }
        string count = left == 1 ? "1 pigeon" : $"{left} pigeons";
        if (_placeText != null)
            _placeText.text = _hasPlaceAt ? $"{count} to place.\n<size=75%>Tap PLACE PIGEON to put one here.</size>"
                                          : $"{count} to place.\n<size=75%>{WhereToPlace()}</size>";
        if (_placeButton != null) _placeButton.interactable = _hasPlaceAt;
    }

    private string WhereToPlace()
    {
        ResearchTree tree = ResearchTree.Instance;
        if (FirstPigeonAnywhere) return "Tap anywhere: its area opens first.";
        if (tree != null && tree.FirstPigeonInOpenArea && tree.PlacedPigeons.Count == 0) return "Tap an open area.";
        if (tree != null && !tree.PlaceNextToOpenAreas) return "Tap an open area.";
        return "Tap an open area, or one right next to it.";
    }

    private void OnMapTapped(UnityEngine.EventSystems.PointerEventData data)
    {
        if (ToPlace <= 0 || _map == null || _city.Street == null) return;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_map, data.position, data.pressEventCamera, out Vector2 local)) return;
        Vector2 meters = (local - _map.rect.min) / BigMapScale;
        int d = _city.Street.DistrictAt(meters.x, meters.y);
        ResearchTree tree = ResearchTree.Instance;
        if (FirstPigeonAnywhere)
        {
            if (d < 0 || d >= _city.Model.Districts.Count || _city.Model.Districts[d].Population <= 0)
            {
                ShowToast("Nobody lives there: pick another spot");
                return;
            }
            if (FreeSpotNear(meters, i => i == d || IsFirstPigeonArea(i), out Vector2 land)) PickPlace(land);
            else ShowToast("No room for a pigeon there: pick another spot");
            return;
        }
        bool first = tree != null && tree.FirstPigeonInOpenArea && tree.PlacedPigeons.Count == 0;
        if (first && (d < 0 || d >= _city.Model.Districts.Count || !_city.Model.Districts[d].Unlocked))
        {
            ShowToast("Your first pigeon goes in an open area");
            return;
        }
        if (!CanPlaceIn(d))
        {
            ShowToast("Pigeons go in open areas, or right next to one");
            return;
        }
        if (FreeSpotNear(meters, CanPlaceIn, out Vector2 spot)) PickPlace(spot);
        else ShowToast("No room for a pigeon there: pick another spot");
    }

    private bool IsFirstPigeonArea(int d) =>
        _city.Model != null && d >= 0 && d < _city.Model.Districts.Count && _city.Model.Districts[d].Population > 0;

    // A pigeon dropped on a building, a road (cars), a tree, a parked car, a kill spot or another pigeon goes to
    // the nearest free spot of pavement or grass instead, in an area it may go in.
    // Searches farther and farther (rings around the tap) until it finds land a pigeon can stand on; the tapped
    // spot itself only when it's free. False when there's none in an area it may go in.
    private bool FreeSpotNear(Vector2 meters, System.Func<int, bool> areaOk, out Vector2 found)
    {
        found = meters;
        StreetMap street = _city.Street;
        if (street == null) return false;
        int x0 = Mathf.FloorToInt(meters.x), y0 = Mathf.FloorToInt(meters.y);
        int window = 0;
        for (int r = 0; r <= street.Size; r++)
        {
            // The kill spots and pigeons near the rings being checked (gathered again as the rings grow).
            if (r + 6 > window)
            {
                window = Mathf.Max(64, window * 2);
                GatherNearThings(street, meters, window + 6);
            }
            float best = float.MaxValue;
            for (int i = 0; i < Mathf.Max(1, 8 * r); i++)
            {
                // The i-th cell along the edge of the square ring r.
                int dx, dy, side = r == 0 ? 0 : i / (2 * r), along = r == 0 ? 0 : i % (2 * r);
                switch (side)
                {
                    case 0: dx = -r + along; dy = -r; break;
                    case 1: dx = r; dy = -r + along; break;
                    case 2: dx = r - along; dy = r; break;
                    default: dx = -r; dy = r - along; break;
                }
                if (!FreeForPigeon(street, x0 + dx, y0 + dy, areaOk)) continue;
                Vector2 p = r == 0 ? meters : new Vector2(x0 + dx + 0.5f, y0 + dy + 0.5f);
                float dist = (p - meters).sqrMagnitude;
                if (dist < best) { best = dist; found = p; }
            }
            if (best < float.MaxValue) return true;
        }
        return false;
    }

    private void GatherNearThings(StreetMap street, Vector2 meters, float range)
    {
        _nearThings.Clear();
        bool premade = _street != null && _street.Config.PremadePigeons;
        foreach (StreetSpot spot in street.Spots)
            if ((spot.Type != CityMapGenerator.KillPigeon || premade) && Mathf.Abs(spot.X - meters.x) < range && Mathf.Abs(spot.Y - meters.y) < range)
                _nearThings.Add(new Vector3(spot.X, spot.Y, 3f));
        if (ResearchTree.Instance != null)
            foreach (Vector2 other in ResearchTree.Instance.PlacedPigeons) _nearThings.Add(new Vector3(other.x, other.y, 4f));
    }

    private bool FreeForPigeon(StreetMap street, int x, int y, System.Func<int, bool> areaOk)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (!street.IsFootpath(x + dx, y + dy)) return false;
        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
        if (!areaOk(street.DistrictAt(p.x, p.y))) return false;
        foreach (Vector3 t in _nearThings)
            if (Mathf.Abs(t.x - p.x) < t.z && Mathf.Abs(t.y - p.y) < t.z) return false;
        return true;
    }

    // Kill spots (x, y, how close a pigeon may get) near the spot being checked.
    private readonly List<Vector3> _nearThings = new List<Vector3>();

    private void PickPlace(Vector2 meters)
    {
        _placeAt = meters;
        _hasPlaceAt = true;
        ShowPreview(meters);
        UpdatePlacementBar();
    }

    // The first pigeon of a city can go anywhere (its area opens first), unless several areas are open already.
    private bool FirstPigeonAnywhere
    {
        get
        {
            ResearchTree tree = ResearchTree.Instance;
            return tree != null && tree.FirstPigeonOpensItsArea && tree.PlacedPigeons.Count == 0
                && _city.Model != null && _city.Model.UnlockedCount <= 1;
        }
    }

    private bool CanPlaceIn(int d)
    {
        CityModel model = _city.Model;
        if (model == null || d < 0 || d >= model.Districts.Count) return false;
        if (model.Districts[d].Unlocked) return true;
        if (ResearchTree.Instance == null || !ResearchTree.Instance.PlaceNextToOpenAreas) return false;
        var unlocked = new bool[model.Districts.Count];
        for (int i = 0; i < unlocked.Length; i++) unlocked[i] = model.Districts[i].Unlocked;
        return NextToUnlocked(d, unlocked);
    }

    private void ConfirmPigeon()
    {
        if (!_hasPlaceAt || ResearchTree.Instance == null || ToPlace <= 0) return;
        ResearchTree.Instance.PlacePigeon(_placeAt);
        _hasPlaceAt = false;
        if (_placePreview != null) _placePreview.gameObject.SetActive(false);
        ShowToast(ToPlace > 0 ? "Pigeon deployed! Place the next one" : "Pigeon deployed!");
        RefreshDrones();
    }

    private void ShowPreview(Vector2 meters)
    {
        if (_markerLayer == null) return;
        if (_placePreview == null)
        {
            _placePreview = NewRect(_markerLayer, "Pigeon Preview");
            _placePreview.anchorMin = _placePreview.anchorMax = Vector2.zero;
            MakeDrone(_placePreview, 0.75f);
        }
        _placePreview.gameObject.SetActive(true);
        _placePreview.anchoredPosition = meters * BigMapScale;
        SizeSpotArea(_placePreview);
        _placePreview.DOKill();
        _placePreview.localScale = Vector3.one;
        _placePreview.DOPunchScale(Vector3.one * 0.2f, 0.25f, 6);
    }

    // The placed pigeons on the big map, each with the circle it spots protests in. Tap one to go there.
    private void RefreshDrones()
    {
        if (_droneLayer == null) return;
        ResearchTree tree = ResearchTree.Instance;
        int count = tree != null && !MapOnly ? tree.PlacedPigeons.Count : 0;
        float radius = tree != null ? tree.SpotRadius : 0f;
        string state = count + "/" + radius;
        if (state != _droneState)
        {
            _droneState = state;
            for (int i = _droneLayer.childCount - 1; i >= 0; i--) Destroy(_droneLayer.GetChild(i).gameObject);
            for (int i = 0; i < count; i++)
            {
                Vector2 at = tree.PlacedPigeons[i];
                RectTransform drone = NewRect(_droneLayer, "Pigeon " + (i + 1));
                drone.anchorMin = drone.anchorMax = Vector2.zero;
                drone.anchoredPosition = at * BigMapScale;
                Image icon = MakeDrone(drone, 1f);
                icon.raycastTarget = true;
                icon.gameObject.AddComponent<Button>().onClick.AddListener(() =>
                {
                    if (ToPlace > 0) return;
                    CloseMap();
                    _street.TeleportTo(at, _root);
                });
                SizeSpotArea(drone);
            }
        }
        UpdatePlacementBar();
    }

    // A pigeon icon over its spotting circle (sized by SizeSpotArea).
    private Image MakeDrone(RectTransform holder, float alpha)
    {
        ResearchTree tree = ResearchTree.Instance;
        Color area = tree != null ? tree.SpotAreaColor : new Color(0.3f, 0.85f, 1f, 0.18f);
        PlaceholderShapes.AddImage(holder, "Spot Area", PlaceholderShapes.Circle, new Color(area.r, area.g, area.b, area.a * alpha), Vector2.zero, Vector2.zero);
        float size = tree != null ? tree.PlacedPigeonIconSize : Config.PigeonIconSize * 0.6f;
        Image icon = PlaceholderShapes.AddImage(holder, "Icon", PlaceholderShapes.Circle, new Color(0.3f, 0.85f, 1f, 0.95f * alpha), new Vector2(size, size), Vector2.zero);
        if (tree != null && tree.PlacedPigeonIcon != null)
        {
            icon.sprite = tree.PlacedPigeonIcon;
            icon.color = new Color(1f, 1f, 1f, alpha);
            icon.preserveAspect = true;
        }
        else PlaceholderShapes.BuildPigeon(icon.transform, "Pigeon", size * 0.58f, new Vector2(-size * 0.04f, 0f));
        // The circle's edge on top, so it shows even when the circle is barely bigger than the icon.
        PlaceholderShapes.AddImage(holder, "Spot Edge", PlaceholderShapes.Ring, new Color(area.r, area.g, area.b, Mathf.Min(1f, Mathf.Max(0.7f, area.a * 4f)) * alpha), Vector2.zero, Vector2.zero);
        return icon;
    }

    private void SizeSpotArea(RectTransform holder)
    {
        float radius = ResearchTree.Instance != null ? ResearchTree.Instance.SpotRadius : 0f;
        foreach (string part in new[] { "Spot Area", "Spot Edge" })
        {
            Transform circle = holder.Find(part);
            if (circle == null) continue;
            circle.gameObject.SetActive(radius > 0f);
            ((RectTransform)circle).sizeDelta = Vector2.one * radius * 2f * BigMapScale;
        }
    }

    #endregion

    // A red dot with a white ring and "!" that all follow the dot's size (set from the settings each frame).
    private RectTransform MakeProtestDot(RectTransform parent, float size)
    {
        Image dot = PlaceholderShapes.AddImage(parent, "Protest", PlaceholderShapes.Circle, new Color(1f, 0.15f, 0.12f), new Vector2(size, size), Vector2.zero);
        Image ring = PlaceholderShapes.AddImage(dot.transform, "Ring", PlaceholderShapes.Ring, Color.white, Vector2.zero, Vector2.zero);
        Stretch(ring.rectTransform);
        ring.rectTransform.offsetMin = new Vector2(-3f, -3f);
        ring.rectTransform.offsetMax = new Vector2(3f, 3f);
        TextMeshProUGUI mark = NewText(dot.transform, "!", 40f, TextAlignmentOptions.Center);
        mark.text = "!";
        mark.fontStyle = FontStyles.Bold;
        mark.enableAutoSizing = true;
        mark.fontSizeMin = 4f;
        mark.fontSizeMax = 200f;
        Stretch(mark.rectTransform);
        if (parent == _markerLayer) dot.rectTransform.anchorMin = dot.rectTransform.anchorMax = Vector2.zero;
        return dot.rectTransform;
    }

    public void ShowNoHumansLeft()
    {
        if (_popup.gameObject.activeSelf) return;
        _popupText.text = _city.ClearedMessage(out string button);
        _popupButtonText.text = button;
        _popup.SetAsLastSibling();
        _popup.gameObject.SetActive(true);
    }

    public void ShowToast(string message)
    {
        _toastBox.SetAsLastSibling();
        _toast.text = message;
        Vector2 fit = _toast.GetPreferredValues(message, 860f, 0f);
        _toastBox.sizeDelta = new Vector2(Mathf.Clamp(fit.x + 48f, 300f, 900f), Mathf.Clamp(fit.y + 24f, 70f, 200f));
        MatchWorldRect(_toastBox, IsOpen ? _root : _monitorArea, keepSize: true);
        _toastBox.anchoredPosition += new Vector2(0f, 120f);
        DOTween.Kill(_toastGroup);
        _toastGroup.alpha = 0f;
        DOTween.Sequence()
            .Append(_toastGroup.DOFade(1f, 0.25f))
            .AppendInterval(2.2f)
            .Append(_toastGroup.DOFade(0f, 0.6f))
            .SetTarget(_toastGroup);
    }

    private static void MatchWorldRect(RectTransform rt, RectTransform target, bool keepSize)
    {
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        var parent = (RectTransform)rt.parent;
        Vector2 a = parent.InverseTransformPoint(corners[0]);
        Vector2 b = parent.InverseTransformPoint(corners[2]);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        if (!keepSize) rt.sizeDelta = b - a;
        rt.anchoredPosition = (a + b) * 0.5f - parent.rect.center;
    }

    #endregion

    #region Update

    private void Update()
    {
        // A City View added to an object by hand does nothing: CityManager makes the one that's used.
        if (_city == null) { enabled = false; return; }
        UpdateBannerAndBoosts();
        ShowWelcomeBack();
        UpdateAlerts(Time.deltaTime);
        UpdateStealFeedback(Time.deltaTime);
        if (!IsOpen) return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (IsMapOpen) CloseMap(); else Close();
            return;
        }
        if (Input.GetKeyDown(KeyCode.M)) ToggleMap();
        if (IsMapOpen)
        {
            UpdateMarkers();
            // The map may have opened while the phone was still sliding in: keep the title clear of MENU.
            KeepClearOfMenu(_mapTitle);
            return;
        }

        // Walk with the joystick (or the arrow keys / WASD on a computer).
        Vector2 move = _stick != null ? _stick.Value : Vector2.zero;
        Vector2 keys = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        if (keys.sqrMagnitude > 0.01f) move = Vector2.ClampMagnitude(keys, 1f);
        _street.Tick(move, Time.deltaTime);
        UpdateMarkers();
        UpdateHeader();
    }

    private float _labelsCheckAt;

    private void LateUpdate()
    {
        if (_city == null) return;
        // Mining changes what the locked areas still need: their labels are checked again now and then.
        if (IsMapOpen && Time.unscaledTime >= _labelsCheckAt)
        {
            _labelsCheckAt = Time.unscaledTime + 1f;
            _dirty = true;
        }
        if (_dirty && _city.Model != null) RefreshDistricts();
        if (!_placed && _root != null && !Mathf.Approximately(_root.anchorMin.y, ControllerShare))
        {
            _root.anchorMin = new Vector2(0f, ControllerShare);
            _controller.anchorMax = new Vector2(1f, ControllerShare);
        }
    }

    // The power-up timers (and the "tap the screen" hint, only once the city is open to the player).
    // Once, after a saved game is loaded: what the automations mined while the game was closed.
    // Protesters don't steal until that window has been shown and closed (EnemyController.FixedTick).
    private bool _welcomeShown;
    private RectTransform _welcomeWindow;

    private float _welcomeClosedAt = -1f;

    public bool HoldsStealing => !_welcomeShown || _welcomeWindow != null;
    // Seconds since "Welcome back" was closed, or -1 if it wasn't shown (EnemyController's break after it).
    public float SecondsSinceWelcomeClosed => _welcomeClosedAt < 0f ? -1f : Time.time - _welcomeClosedAt;

    private void ShowWelcomeBack()
    {
        if (_welcomeShown || !SceneTimer.timerIsRunning || GameManager.instance == null) return;
        _welcomeShown = true;
        GameManager game = GameManager.instance;
        if (game.EarnedWhileAway <= 0)
        {
            // Loaded without a "Welcome back" window (nothing mined while away): the protesters coming back
            // still take the same break before they steal, counted from the load.
            if (game.SaveProgress && SaveGame.Loaded != null) _welcomeClosedAt = Time.time;
            return;
        }
        System.TimeSpan away = System.TimeSpan.FromSeconds(game.SecondsAway);
        string time = away.TotalDays >= 1 ? $"{(int)away.TotalDays} d {away.Hours} h"
                    : away.TotalHours >= 1 ? $"{(int)away.TotalHours} h {away.Minutes} min"
                    : away.TotalMinutes >= 1 ? $"{(int)away.TotalMinutes} min" : $"{(int)away.TotalSeconds} s";
        _welcomeWindow = ShowAd("WELCOME BACK", $"You were away for {time}.\nYour automations mined {Adding.FormatBytesTitle(game.EarnedWhileAway)}.",
            new Color(0.25f, 0.55f, 0.95f), 0f, null);
        if (_welcomeWindow != null) _welcomeWindow.GetComponent<Button>().onClick.AddListener(() =>
        {
            _welcomeWindow = null;
            _welcomeClosedAt = Time.time;
        });
    }

    // During a protest the City button pulses exactly like Hack and Automate do (GameManager.PulseButton, with
    // the GameManager's Pulse Amount and Pulse Speed), and blinks red.
    private bool _cityButtonAlarm;
    private Vector3 _cityButtonScale = Vector3.one;
    private Image _cityButtonBlink;

    private void UpdateCityButtonAlarm()
    {
        Button button = _city.CityButton;
        if (button == null) return;
        var rt = (RectTransform)button.transform;
        bool alarm = Config.CityButtonAlarm && _city.CityAvailable && !IsOpen && _street != null && _street.ProtesterCount > 0;
        if (GameManager.instance != null) GameManager.instance.PulseButton(rt, alarm, ref _cityButtonScale, ref _cityButtonAlarm);
        if (alarm)
        {
            if (_cityButtonBlink == null)
            {
                // A red copy of the button's background, under its label.
                var background = button.targetGraphic as Image;
                _cityButtonBlink = PlaceholderShapes.AddImage(rt, "Protest Blink", background != null && background.sprite != null ? background.sprite : PlaceholderShapes.Square,
                    Color.clear, Vector2.zero, Vector2.zero);
                if (background != null) _cityButtonBlink.type = background.type;
                RectTransform b = _cityButtonBlink.rectTransform;
                b.anchorMin = Vector2.zero;
                b.anchorMax = Vector2.one;
                b.sizeDelta = Vector2.zero;
                b.SetSiblingIndex(0);
                _cityButtonBlink.raycastTarget = false;
            }
            Color c = Config.CityButtonAlarmColor;
            c.a *= 0.5f * (1f - Mathf.Cos(Time.unscaledTime * Config.CityButtonBlinkSpeed * 2f * Mathf.PI));
            _cityButtonBlink.color = c;
        }
        else if (_cityButtonBlink != null && _cityButtonBlink.color.a != 0f) _cityButtonBlink.color = Color.clear;
    }

    private void UpdateBannerAndBoosts()
    {
        // The City button looks switched off until the player buys Key Loggers. With the research tree it is
        // hidden until Deploy Drones I instead. With Show City Button off it stays hidden (Automate takes its place).
        if (_city.CityButton != null && !_city.ShowCityButton)
        {
            if (_city.CityButton.gameObject.activeSelf) _city.CityButton.gameObject.SetActive(false);
        }
        else if (ResearchTree.Instance != null && _city.CityButton != null)
        {
            if (_city.CityButton.gameObject.activeSelf != _city.CityAvailable) _city.CityButton.gameObject.SetActive(_city.CityAvailable);
            if (_cityButtonGroup != null) _cityButtonGroup.alpha = 1f;
        }
        else if (_cityButtonGroup != null) _cityButtonGroup.alpha = _city.CityAvailable ? 1f : 0.45f;
        UpdateCityButtonAlarm();
        if (_city.CityButton != null) FooterButtonLook.On(_city.CityButton).SetReturning(IsOpen);

        // The research tree covers the whole screen: the power-up timers and pop-ups wait behind it.
        bool research = ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen;
        if (_adLayer != null && _adLayer.gameObject.activeSelf == research) _adLayer.gameObject.SetActive(!research);
        bool any = false;
        float x = 0f;
        for (int i = 0; i < _boostBacks.Count && !research; i++)
        {
            var type = (BoostType)i;
            bool on = Boosts.IsActive(type);
            Image back = _boostBacks[i];
            TextMeshProUGUI text = _boostTexts[i];
            if (back.gameObject.activeSelf != on) back.gameObject.SetActive(on);
            if (!on) continue;
            any = true;
            text.text = $"{Boosts.Names[i]} {Mathf.CeilToInt(Boosts.Remaining(type))}s";
            back.rectTransform.anchoredPosition = new Vector2(x, 0f);
            x += back.rectTransform.sizeDelta.x + 10f;
        }
        if (any)
        {
            _boostBar.anchorMin = _boostBar.anchorMax = new Vector2(0.5f, 0.5f);
            PlaceOnMonitor(_boostBar, new Vector2(0f, 0f), new Vector2(16f, IsOpen ? 70f : 50f));
            _boostBar.SetAsLastSibling();
        }
        if (_boostBar.gameObject.activeSelf != any) _boostBar.gameObject.SetActive(any);
    }

    // Puts rt (pivot at its left/top/...) at a spot on the laptop screen (or the phone, while it's open):
    // where is 0..1 across the screen.
    private void PlaceOnMonitor(RectTransform rt, Vector2 where, Vector2 offset)
    {
        var corners = new Vector3[4];
        (IsOpen ? _root : _monitorArea).GetWorldCorners(corners);
        var parent = (RectTransform)rt.parent;
        Vector2 a = parent.InverseTransformPoint(corners[0]);
        Vector2 b = parent.InverseTransformPoint(corners[2]);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(where.x, where.y);
        rt.anchoredPosition = Vector2.Lerp(a, b, 0f) + new Vector2((b.x - a.x) * where.x, (b.y - a.y) * where.y) + offset - parent.rect.center;
    }

    private void RefreshDistricts()
    {
        _dirty = false;
        CityModel model = _city.Model;
        if (model == null || _city.Map == null) return;
        int count = model.Districts.Count;
        var unlocked = new bool[count];
        var ghost = new bool[count];
        var state = new System.Text.StringBuilder(count);
        for (int d = 0; d < count; d++)
        {
            unlocked[d] = model.Districts[d].Unlocked;
            ghost[d] = model.Districts[d].IsGhostTown;
            state.Append(unlocked[d] ? (ghost[d] ? 'g' : 'u') : 'l');
        }

        // Repaint the map when the known area changes.
        if (_mapImage != null && state.ToString() != _mapState)
        {
            _mapState = state.ToString();
            MapPainter.Compose(_mapImage, _city.Street, unlocked, ghost, _mapPixels);
            for (int i = 0; i < _mapPixels.Length; i++)
            {
                uint c = _mapPixels[i];
                _mapColors[i] = new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, (byte)(c >> 24));
            }
            _mapTexture.SetPixels32(_mapColors);
            _mapTexture.Apply(false);
        }

        // Names on the big map. Locked districts right next to yours say what they cost; the rest stay hidden.
        for (int d = 0; d < count && d < _labels.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            TextMeshProUGUI label = _labels[d];
            if (district.Unlocked && district.Population <= 0)
            {
                label.text = "";   // nobody lives there (water): no name, never "cleared"
            }
            else if (district.IsGhostTown)
            {
                label.text = $"{district.Name}\n<size=75%>{(MapOnly ? "cleared" : "empty")}</size>";
                label.color = new Color(0.75f, 0.75f, 0.85f, 0.8f);
            }
            else if (district.Unlocked)
            {
                label.text = $"{district.Name}\n<size=75%>{district.Alive} humans</size>";
                label.color = Color.white;
            }
            else if (NextToUnlocked(d, unlocked))
            {
                double left = district.UnlockAt - MinedSoFar();
                // Already paid for but waiting its turn (areas open one at a time).
                bool pigeon = _city.CanOpen(d);
                label.text = left > 0 ? $"Locked\n<size=75%>{(pigeon ? "" : "pigeon + ")}mine {Adding.FormatBytesTitle(left)} more</size>"
                           : pigeon ? "Locked\n<size=75%>opening soon</size>" : "Locked\n<size=75%>needs a pigeon</size>";
                label.color = new Color(1f, 1f, 1f, 0.45f);
            }
            else label.text = "";
            if (d < _labelBacks.Count) _labelBacks[d].enabled = label.text.Length > 0;
            while (_labelColors.Count <= d) _labelColors.Add(Color.white);
            _labelColors[d] = label.color;
        }

        foreach (var (icon, district) in _pigeons)
            icon.gameObject.SetActive(!MapOnly && model.Districts[district].Unlocked);

        _street.RefreshDistricts();
        UpdateHeader();
    }

    private static double MinedSoFar() =>
        GameManager.instance != null ? GameManager.instance.TotalResourceCount.ToDouble() : 0.0;

    private bool NextToUnlocked(int d, bool[] unlocked)
    {
        CityRect a = _city.Map.Districts[d].Area;
        for (int o = 0; o < unlocked.Length; o++)
        {
            if (!unlocked[o]) continue;
            CityRect b = _city.Map.Districts[o].Area;
            if (a.X <= b.X + b.W && b.X <= a.X + a.W && a.Y <= b.Y + b.H && b.Y <= a.Y + a.H) return true;
        }
        return false;
    }

    private void UpdateHeader()
    {
        CityModel model = _city.Model;
        if (_header == null || model == null) return;
        int total = 0;
        foreach (CityDistrict district in model.Districts) total += district.Alive;
        int protests = _street.ProtesterCount;
        string alarm = protests > 0 ? $"   <color=#FF5544>PROTEST: {protests}</color>" : "";
        // The area you're in has its own progress bar under this (see UpdateProgressBars).
        _header.text = $"{model.CityName}: {total} humans left{alarm}";
        KeepHeaderClearOfMenu();
        UpdateProgressBars();
    }

    // The MENU button sits over the top corner of the screen, wherever it was put in the scene. When it
    // covers the header, the header's text moves over (a margin on that side) so the city name shows in full.
    // Only measured once the phone has stopped moving.
    private GameMenu _menu;

    private void KeepHeaderClearOfMenu()
    {
        KeepClearOfMenu(_header);
        if (IsMapOpen) KeepClearOfMenu(_mapTitle);
    }

    private void KeepClearOfMenu(TextMeshProUGUI text)
    {
        if (text == null || DOTween.IsTweening(_phoneHolder)) return;
        if (_menu == null) _menu = FindObjectOfType<GameMenu>();
        RectTransform button = _menu != null ? _menu.MenuButton : null;
        float left = 0f, right = 0f;
        if (button != null && button.gameObject.activeInHierarchy)
        {
            RectTransform header = text.rectTransform;
            Rect area = header.rect;
            var corners = new Vector3[4];
            button.GetWorldCorners(corners);
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (Vector3 corner in corners)
            {
                Vector3 p = header.InverseTransformPoint(corner);
                xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
            }
            const float gap = 12f;
            bool overlaps = xMax > area.xMin && xMin < area.xMax && yMax > area.yMin && yMin < area.yMax;
            if (overlaps)
            {
                if (xMin + xMax < area.xMin + area.xMax) left = xMax - area.xMin + gap;
                else right = area.xMax - xMin + gap;
            }
        }
        Vector4 margin = text.margin;
        if (Mathf.Abs(margin.x - left) > 1f || Mathf.Abs(margin.z - right) > 1f)
            text.margin = new Vector4(left, margin.y, right, margin.w);
    }

    #endregion

    #region Ads, alerts and the data counter

    // News pops up like an ad: a window at a random spot over the game, with a bar on top that runs down
    // until it closes. Tapping it runs onTap (if any) and closes it. With a lifetime of 0 it is solid and
    // stays until tapped, in the middle of the screen.
    public RectTransform ShowAd(string title, string message, Color color, float lifetime, System.Action onTap)
    {
        if (_adLayer == null) return null;
        Vector2 size = new Vector2(640f, 280f);
        bool stays = lifetime <= 0f;
        RectTransform ad = MakeWindow("Ad: " + title, title, size, color, lifetime, 30f, out RectTransform body, solid: stays);
        TextMeshProUGUI text = NewText(body, "Message", 36, TextAlignmentOptions.Center);
        text.text = message;
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(24f, 14f);
        text.rectTransform.offsetMax = new Vector2(-24f, -10f);
        ad.GetComponent<Button>().onClick.AddListener(() =>
        {
            if (Config.TapOpensCity) onTap?.Invoke();
            CloseWindow(ad);
        });
        if (stays) ad.anchoredPosition = new Vector2(0f, _adLayer.rect.height * 0.08f);
        else PlaceRandomly(ad, size);
        return ad;
    }

    // The end of a map: everyone left protests. A bigger message in the middle of the screen with a special
    // frame: a thick gold frame and a red one around it, flashing, and the window shakes as it appears.
    // It's solid and stays until it's tapped.
    public void ShowUprising(int humans)
    {
        if (_adLayer == null) return;
        Vector2 size = new Vector2(780f, 380f);
        RectTransform window = MakeWindow("Uprising", "UPRISING", size, new Color(0.8f, 0.05f, 0.08f), 0f, 36f, out RectTransform body, solid: true);
        TextMeshProUGUI text = NewText(body, "Message", 40, TextAlignmentOptions.Center);
        text.text = $"<b>All {humans} humans left are protesting!</b>\n<size=80%>Open City and stop them before they take all your data.</size>";
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(30f, 20f);
        text.rectTransform.offsetMax = new Vector2(-30f, -14f);

        Color gold = new Color(1f, 0.82f, 0.2f), red = new Color(1f, 0.1f, 0.1f);
        RectTransform goldFrame = AddBorder(window, gold, 10f);
        RectTransform outside = NewRect(window, "Outer Edge");
        outside.anchorMin = Vector2.zero;
        outside.anchorMax = Vector2.one;
        outside.offsetMin = new Vector2(-10f, -10f);
        outside.offsetMax = new Vector2(10f, 10f);
        RectTransform redFrame = AddBorder(outside, red, 5f);
        foreach (Image edge in goldFrame.GetComponentsInChildren<Image>())
            edge.DOColor(Color.white, 0.3f).SetLoops(-1, LoopType.Yoyo).SetTarget(window);
        foreach (Image edge in redFrame.GetComponentsInChildren<Image>())
            edge.DOColor(new Color(0.35f, 0f, 0f), 0.3f).SetLoops(-1, LoopType.Yoyo).SetTarget(window);
        window.DOShakeAnchorPos(0.6f, 18f, 25).SetDelay(0.25f).SetTarget(window);

        window.GetComponent<Button>().onClick.AddListener(() =>
        {
            if (Config.TapOpensCity) _city.OpenCity();
            CloseWindow(window);
        });
        window.anchoredPosition = new Vector2(0f, _adLayer.rect.height * 0.08f);
    }

    // Small "!" windows keep popping up over the clicker screen while anyone is protesting.
    private void UpdateAlerts(float dt)
    {
        _alerts.RemoveAll(a => a == null);
        bool show = Config.ProtestAlerts && !IsOpen && SceneTimer.timerIsRunning && _city.CityAvailable && AlertsDue();
        if (!show)
        {
            _alertTimer = 0.4f;
            return;
        }
        _alertTimer -= dt;
        if (_alertTimer > 0f || _alerts.Count >= Mathf.Max(1, Config.MaxAlertWindows)) return;
        _alertTimer = Config.AlertInterval * Random.Range(0.8f, 1.25f);

        Vector2 size = new Vector2(170f, 150f);
        RectTransform alert = MakeWindow("Protest Alert", "", size, new Color(0.9f, 0.15f, 0.12f), Random.Range(2.5f, 3.8f), 22f, out RectTransform body);
        TextMeshProUGUI mark = NewText(body, "!", 96, TextAlignmentOptions.Center);
        mark.text = "!";
        mark.fontStyle = FontStyles.Bold;
        mark.color = new Color(1f, 0.85f, 0.2f);
        Stretch(mark.rectTransform);
        mark.rectTransform.DOScale(1.15f, 0.3f).SetLoops(-1, LoopType.Yoyo).SetTarget(alert);
        alert.GetComponent<Button>().onClick.AddListener(() =>
        {
            CloseWindow(alert);
            if (Config.TapOpensCity) _city.OpenCity();
        });
        PlaceRandomly(alert, size);
        _alerts.Add(alert);
    }

    // A protest has gone on for AlertAfterSeconds without being stopped, and most of the humans left in the
    // open areas (AlertShare) are protesting.
    private bool AlertsDue()
    {
        if (_city.Model == null || _street == null) return false;
        int protesters = _street.ProtesterCount;
        if (protesters > 0 && _city.UprisingActive) return true;
        if (protesters == 0 || _street.OldestProtestSeconds < Config.AlertAfterSeconds) return false;
        int alive = 0;
        foreach (CityDistrict d in _city.Model.Districts) if (d.Unlocked) alive += d.Alive;
        return alive > 0 && protesters >= Config.AlertShare * alive;
    }

    private void ClearAlerts()
    {
        // CloseWindow takes each one off the list, so go through a copy.
        foreach (RectTransform alert in _alerts.ToArray()) CloseWindow(alert);
        _alerts.Clear();
    }

    // A window: a dark box (as solid as Notification Opacity) with a colored title bar and, on top, a bar that
    // runs down over `lifetime` seconds before the window closes by itself. With a lifetime of 0 there's no
    // bar and the window stays until it's tapped. Solid windows ignore Notification Opacity.
    private RectTransform MakeWindow(string name, string title, Vector2 size, Color color, float lifetime, float titleSize, out RectTransform body, bool solid = false)
    {
        _adLayer.SetAsLastSibling();
        Image back = PlaceholderShapes.AddImage(_adLayer, name, PlaceholderShapes.Square, WindowBackground(solid), size, Vector2.zero);
        back.raycastTarget = true;
        RectTransform window = back.rectTransform;
        window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
        back.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
        var group = back.gameObject.AddComponent<CanvasGroup>();

        bool timed = lifetime > 0f;
        float lifeHeight = timed ? 10f : 0f;
        float barHeight = titleSize + 18f;
        float barAlpha = solid ? 1f : Mathf.Lerp(0.75f, 1f, Config.NotificationOpacity);
        Image bar = PlaceholderShapes.AddImage(window, "Title Bar", PlaceholderShapes.Square, new Color(color.r, color.g, color.b, barAlpha), Vector2.zero, Vector2.zero);
        bar.rectTransform.anchorMin = new Vector2(0f, 1f);
        bar.rectTransform.anchorMax = new Vector2(1f, 1f);
        bar.rectTransform.pivot = new Vector2(0.5f, 1f);
        bar.rectTransform.sizeDelta = new Vector2(0f, barHeight);
        bar.rectTransform.anchoredPosition = new Vector2(0f, -lifeHeight);
        if (!string.IsNullOrEmpty(title))
        {
            TextMeshProUGUI titleText = NewText(bar.transform, "Title", titleSize, TextAlignmentOptions.Left);
            titleText.text = $"<b>{title}</b>";
            Stretch(titleText.rectTransform);
            titleText.rectTransform.offsetMin = new Vector2(16f, 0f);
            titleText.rectTransform.offsetMax = new Vector2(-60f, 0f);
        }
        TextMeshProUGUI x = NewText(bar.transform, "X", titleSize, TextAlignmentOptions.Right);
        x.text = "x";
        Stretch(x.rectTransform);
        x.rectTransform.offsetMax = new Vector2(-12f, 0f);

        // The lifetime bar: full when the window appears, empty when it goes.
        if (timed)
        {
            Image track = PlaceholderShapes.AddImage(window, "Lifetime", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.6f), Vector2.zero, Vector2.zero);
            track.rectTransform.anchorMin = new Vector2(0f, 1f);
            track.rectTransform.anchorMax = new Vector2(1f, 1f);
            track.rectTransform.pivot = new Vector2(0.5f, 1f);
            track.rectTransform.sizeDelta = new Vector2(0f, lifeHeight);
            Image fill = PlaceholderShapes.AddImage(track.transform, "Fill", PlaceholderShapes.Square, new Color(1f, 0.95f, 0.5f), Vector2.zero, Vector2.zero);
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.pivot = new Vector2(0f, 0.5f);
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            fill.rectTransform.DOScaleX(0f, lifetime).SetEase(Ease.Linear).SetTarget(window).OnComplete(() => CloseWindow(window));
        }

        body = NewRect(window, "Body");
        body.anchorMin = Vector2.zero;
        body.anchorMax = Vector2.one;
        body.offsetMin = Vector2.zero;
        body.offsetMax = new Vector2(0f, -(lifeHeight + barHeight));
        AddBorder(window, new Color(color.r, color.g, color.b, 0.9f), 3f);

        // Pops in.
        window.localScale = Vector3.one * 0.4f;
        group.alpha = 0f;
        window.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetTarget(window);
        group.DOFade(1f, 0.12f).SetTarget(window);
        return window;
    }

    private void CloseWindow(RectTransform window)
    {
        if (window == null) return;
        var group = window.GetComponent<CanvasGroup>();
        if (group != null)
        {
            if (!group.blocksRaycasts) return; // already closing
            group.blocksRaycasts = false;
        }
        DOTween.Kill(window);
        if (group != null) group.DOFade(0f, 0.15f);
        window.DOScale(0.7f, 0.15f).OnComplete(() => { if (window != null) Destroy(window.gameObject); });
        _alerts.Remove(window);
    }

    // Somewhere over the game above the keyboard, trying not to cover the other windows.
    private void PlaceRandomly(RectTransform window, Vector2 size)
    {
        Rect area = _adLayer.rect;
        float bottom = area.yMin + area.height * 0.35f;
        if (_keys.Count > 0)
        {
            float top = float.MinValue;
            var corners = new Vector3[4];
            foreach (RectTransform key in _keys)
            {
                if (key == null) continue;
                key.GetWorldCorners(corners);
                top = Mathf.Max(top, _adLayer.InverseTransformPoint(corners[1]).y);
            }
            if (top > float.MinValue) bottom = top + 10f;
        }
        float xMin = area.xMin + size.x * 0.5f + 20f, xMax = area.xMax - size.x * 0.5f - 20f;
        float yMin = bottom + size.y * 0.5f, yMax = area.yMax - size.y * 0.5f - 30f;
        if (xMax < xMin) xMin = xMax = area.center.x;
        if (yMax < yMin) yMin = yMax = (area.center.y + area.yMax) * 0.5f;

        Vector2 best = new Vector2(Random.Range(xMin, xMax), Random.Range(yMin, yMax));
        float bestOverlap = float.MaxValue;
        for (int attempt = 0; attempt < 10 && bestOverlap > 0f; attempt++)
        {
            Vector2 p = new Vector2(Random.Range(xMin, xMax), Random.Range(yMin, yMax));
            var r = new Rect(p - size * 0.5f, size);
            float overlap = 0f;
            for (int i = 0; i < _adLayer.childCount; i++)
            {
                var other = _adLayer.GetChild(i) as RectTransform;
                if (other == null || other == window) continue;
                var o = new Rect(other.anchoredPosition - other.sizeDelta * 0.5f, other.sizeDelta);
                float w = Mathf.Min(r.xMax, o.xMax) - Mathf.Max(r.xMin, o.xMin), h = Mathf.Min(r.yMax, o.yMax) - Mathf.Max(r.yMin, o.yMin);
                if (w > 0f && h > 0f) overlap += w * h;
            }
            if (overlap < bestOverlap) { bestOverlap = overlap; best = p; }
        }
        window.anchoredPosition = best;
    }

    private void OnDataStolen(BigDouble amount)
    {
        _stolenSinceShake += amount;
    }

    // Once a second while data is being stolen: the counter shakes and a red "-amount" drops out of it.
    private void UpdateStealFeedback(float dt)
    {
        _stealTimer -= dt;
        if (_stealTimer > 0f || _stolenSinceShake <= 0) return;
        _stealTimer = 1f;
        BigDouble amount = _stolenSinceShake;
        _stolenSinceShake = 0;
        if (!Config.StolenDataEffects) return;

        TextMeshProUGUI counter = GameManager.instance != null ? GameManager.instance.ResourceCountText : null;
        if (counter == null || !counter.gameObject.activeInHierarchy) return;
        RectTransform rt = counter.rectTransform;
        DOTween.Kill(rt, true);
        Vector2 home = rt.anchoredPosition;
        Color color = counter.color;
        rt.DOShakeAnchorPos(0.35f, new Vector2(16f, 7f), 30).SetTarget(rt);
        counter.color = Color.Lerp(color, new Color(1f, 0.2f, 0.2f, color.a), 0.8f);
        counter.DOColor(color, 0.4f).SetTarget(rt);

        // On the notifications layer, on top of everything, and upright: the counter sits under mirrored
        // parents in the scene, so a copy made next to it came out backwards and behind other things.
        if (_adLayer == null) return;
        // Not over the research screen's header, which sits right next to the counter.
        if (ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen) return;
        _adLayer.SetAsLastSibling();
        var corners = new Vector3[4];
        rt.GetWorldCorners(corners);
        Vector2 a = _adLayer.InverseTransformPoint(corners[0]), b = _adLayer.InverseTransformPoint(corners[2]);
        Vector2 center = (a + b) * 0.5f, extent = new Vector2(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        var go = new GameObject("Stolen Data", typeof(RectTransform));
        var drop = go.AddComponent<TextMeshProUGUI>();
        RectTransform d = drop.rectTransform;
        d.SetParent(_adLayer, false);
        d.localRotation = Quaternion.identity;
        d.localScale = Vector3.one;
        // Its right end next to the left end of the counter, at the counter's height: beside it, not over the
        // data per second counter below it.
        d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
        d.pivot = new Vector2(1f, 0.5f);
        d.sizeDelta = new Vector2(420f, extent.y);
        Vector2 layerCenter = _adLayer.rect.center;
        float left = Mathf.Min(a.x, b.x);
        d.anchoredPosition = new Vector2(left, center.y) - layerCenter + Config.StolenNumberOffset;
        float scale = rt.rect.height > 0f ? extent.y / rt.rect.height : 1f;
        drop.font = counter.font;
        drop.fontSize = counter.fontSize * scale * Config.StolenNumberSize;
        drop.enableAutoSizing = false;
        drop.enableWordWrapping = false;
        drop.alignment = TextAlignmentOptions.MidlineRight;
        drop.raycastTarget = false;
        drop.color = new Color(1f, 0.25f, 0.2f);
        drop.text = "-" + Adding.FormatBytes(amount);
        d.DOAnchorPos(d.anchoredPosition + Config.StolenNumberMove, 1.1f).SetEase(Ease.OutQuad);
        drop.DOFade(0f, 0.5f).SetDelay(0.6f).OnComplete(() => { if (go != null) Destroy(go); });
    }

    #endregion

    #region Helpers

    // A thin frame of four bars just outside the box. (Unity's Outline effect can't be used for this: it draws
    // four solid copies of the whole box behind it, so a see-through box stops being see-through.)
    private static RectTransform AddBorder(RectTransform box, Color color, float thickness)
    {
        var frame = NewRect(box, "Border");
        frame.anchorMin = Vector2.zero;
        frame.anchorMax = Vector2.one;
        frame.offsetMin = frame.offsetMax = Vector2.zero;
        for (int side = 0; side < 4; side++)
        {
            Image bar = PlaceholderShapes.AddImage(frame, "Edge", PlaceholderShapes.Square, color, Vector2.zero, Vector2.zero);
            RectTransform r = bar.rectTransform;
            bool horizontal = side < 2;
            float edge = side % 2 == 0 ? 0f : 1f;
            r.anchorMin = horizontal ? new Vector2(0f, edge) : new Vector2(edge, 0f);
            r.anchorMax = horizontal ? new Vector2(1f, edge) : new Vector2(edge, 1f);
            r.pivot = horizontal ? new Vector2(0.5f, 1f - edge) : new Vector2(1f - edge, 0.5f);
            r.anchoredPosition = Vector2.zero;
            r.sizeDelta = horizontal ? new Vector2(thickness * 2f, thickness) : new Vector2(thickness, 0f);
        }
        return frame;
    }

    #region Sight fog

    // What no placed pigeon sees, and you don't either, grayed out on the maps: a small picture, repainted a few
    // times a second, over the map picture on both maps.
    private Texture2D _fogTexture;
    private Color32[] _fogPixels;
    private int[] _fogDistrict;
    private bool[] _fogOpen;
    private RawImage _miniFog, _bigFog;
    private float _fogNext;
    private string _fogState;

    private void BuildSightFog(StreetMap street)
    {
        if (_fogTexture != null) Destroy(_fogTexture);
        _fogTexture = null;
        _fogState = null;
        bool on = ResearchTree.Instance != null && (Config.SightFogOnMinimap || Config.SightFogOnBigMap);
        if (_miniFog == null && _minimapImage != null)
        {
            Transform found = _minimapImage.transform.parent.Find("Sight Fog");
            _miniFog = found != null ? found.GetComponent<RawImage>() : null;
            if (_miniFog == null)
            {
                RectTransform rt = NewRect(_minimapImage.transform.parent, "Sight Fog");
                rt.SetSiblingIndex(_minimapImage.transform.GetSiblingIndex() + 1);
                Stretch(rt);
                _miniFog = rt.gameObject.AddComponent<RawImage>();
                _miniFog.raycastTarget = false;
            }
        }
        _bigFog = NewLayer("Sight Fog").gameObject.AddComponent<RawImage>();
        _bigFog.raycastTarget = false;
        if (!on)
        {
            if (_miniFog != null) _miniFog.enabled = false;
            _bigFog.enabled = false;
            return;
        }
        int n = Mathf.Max(8, Mathf.CeilToInt(street.Size / Mathf.Max(1f, Config.SightFogMetersPerPixel)));
        _fogTexture = new Texture2D(n, n, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "Sight Fog"
        };
        _fogPixels = new Color32[n * n];
        // The district under each pixel: only open areas get the gray (locked ones are dark already, and a
        // seen circle there mustn't look darker than the gray around it).
        _fogDistrict = new int[n * n];
        float step = street.Size / (float)n;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                _fogDistrict[y * n + x] = street.DistrictAt((x + 0.5f) * step, (y + 0.5f) * step);
        if (_miniFog != null) { _miniFog.texture = _fogTexture; _miniFog.enabled = Config.SightFogOnMinimap; }
        _bigFog.texture = _fogTexture;
        _bigFog.enabled = Config.SightFogOnBigMap;
        _fogNext = 0f;
    }

    private void UpdateSightFog(Vector2 player)
    {
        if (_fogTexture == null || _city.Street == null) return;
        // Protest rounds: no pigeons walk the streets, so there is no "what no pigeon sees" gray. Only cleared areas
        // are gray (drawn by the area overlay).
        if (_bigFog != null) _bigFog.enabled = !MapOnly && Config.SightFogOnBigMap;
        if (_miniFog != null) _miniFog.enabled = !MapOnly && Config.SightFogOnMinimap;
        if (MapOnly) return;
        if (_miniFog != null) _miniFog.uvRect = _minimapImage.uvRect;
        ResearchTree tree = ResearchTree.Instance;
        if (tree == null) return;
        float pigeonR = tree.SpotRadius, playerR = tree.PlayerSpotRadius;
        string state = tree.PlacedPigeons.Count + "/" + pigeonR + "/" + playerR + "/" + _city.Model.UnlockedCount;
        if (state == _fogState && Time.unscaledTime < _fogNext) return;
        _fogState = state;
        _fogNext = Time.unscaledTime + 0.2f;

        int n = _fogTexture.width;
        float mpp = _city.Street.Size / (float)n;
        Color32 fog = Config.SightFogColor;
        Color32 clear = new Color32(fog.r, fog.g, fog.b, 0);
        int count = _city.Model.Districts.Count;
        if (_fogOpen == null || _fogOpen.Length != count) _fogOpen = new bool[count];
        for (int d = 0; d < count; d++) _fogOpen[d] = _city.Model.Districts[d].Unlocked;
        for (int i = 0; i < _fogPixels.Length; i++)
        {
            int d = _fogDistrict[i];
            _fogPixels[i] = d >= 0 && d < count && _fogOpen[d] ? fog : clear;
        }
        if (!NothingOpenYet) ClearCircle(player, playerR, mpp, n, fog);
        if (pigeonR > 0f)
            foreach (Vector2 p in tree.PlacedPigeons) ClearCircle(p, pigeonR, mpp, n, fog);
        _fogTexture.SetPixels32(_fogPixels);
        _fogTexture.Apply(false);
    }

    // Clears the gray inside a circle (meters), with a soft edge a pixel wide.
    private void ClearCircle(Vector2 at, float radius, float mpp, int n, Color32 fog)
    {
        if (radius <= 0f) return;
        float cx = at.x / mpp, cy = at.y / mpp, r = radius / mpp;
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r - 1)), x1 = Mathf.Min(n - 1, Mathf.CeilToInt(cx + r + 1));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r - 1)), y1 = Mathf.Min(n - 1, Mathf.CeilToInt(cy + r + 1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float edge = Mathf.Sqrt(dx * dx + dy * dy) - r;   // < 0 inside
                if (edge >= 1f) continue;
                int i = y * n + x;
                byte a = (byte)(fog.a * Mathf.Clamp01(edge));
                if (a < _fogPixels[i].a) _fogPixels[i].a = a;
            }
    }

    #endregion

    private RectTransform NewLayer(string name)
    {
        RectTransform rt = NewRect(_map, name);
        Stretch(rt);
        rt.pivot = Vector2.zero;
        return rt;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private TextMeshProUGUI NewText(Transform parent, string name, float size, TextAlignmentOptions alignment)
    {
        RectTransform rt = NewRect(parent, name);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = size;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.color = Color.white;
        return text;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    #endregion
}
