using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The city view (see "NPC: City view screen", "NPC: City view controller" and "NPC: Ghost towns"
// in the planner doc). Tapping an empty part of the laptop monitor swaps the clicker for the city;
// a controller with a joystick, a map button and a back button covers the keyboard while it is open.
// You walk the streets up close (StreetView). The minimap in the corner opens the big map, where you
// tap a pigeon in an unlocked district to teleport there. All art is placeholder shapes made in code.
public class CityView : MonoBehaviour
{
    public const float Tile = 12f;                 // canvas units per map tile on the big map
    public const float MinimapSize = 230f;

    public bool IsOpen { get; private set; }
    public bool IsMapOpen => _bigMap != null && _bigMap.gameObject.activeSelf;
    public Canvas Canvas => _canvas;
    public TMP_FontAsset Font => _font;
    public StreetView Street => _street;

    private CityManager _city;
    private Canvas _canvas;
    private RectTransform _background;
    private RectTransform _monitorArea;   // follows the laptop screen
    private TMP_FontAsset _font;

    private RectTransform _root;          // the city view, laid over the monitor
    private StreetView _street;
    private RectTransform _bigMap;        // full map panel
    private RectTransform _map;           // the map itself, inside the panel
    private RectTransform _overlayLayer, _labelLayer, _pigeonLayer;
    private RectTransform _mapPlayer;
    private Texture2D _mapTexture;
    private TextMeshProUGUI _header;
    private TextMeshProUGUI _credit;

    private RectTransform _minimap;
    private RawImage _minimapImage;
    private RectTransform _minimapPlayer;
    private readonly List<Image> _minimapFog = new List<Image>();

    private RectTransform _controller;
    private VirtualJoystick _stick;
    private readonly List<RectTransform> _keys = new List<RectTransform>();

    private RectTransform _popup;
    private TextMeshProUGUI _toast;

    private readonly List<Image> _overlays = new List<Image>();
    private readonly List<TextMeshProUGUI> _labels = new List<TextMeshProUGUI>();
    private readonly List<Image> _labelBacks = new List<Image>();
    private readonly List<(Image icon, int district)> _pigeons = new List<(Image, int)>();

    private bool _dirty = true;

    #region Setup

    public static CityView Create(CityManager city)
    {
        Canvas canvas = null;
        if (KeyboardManager.Instance != null && KeyboardManager.Instance.ScreenLetter != null)
            canvas = KeyboardManager.Instance.ScreenLetter.canvas;
        if (canvas == null) canvas = FindObjectOfType<Canvas>();
        if (canvas == null) return null;
        canvas = canvas.rootCanvas;

        var background = canvas.transform.Find("Background") as RectTransform;
        if (background == null)
        {
            Debug.LogWarning("City view: no 'Background' object under the canvas, so there is no monitor to open it from.");
            return null;
        }

        var view = city.gameObject.AddComponent<CityView>();
        view._city = city;
        view._canvas = canvas;
        view._background = background;
        if (KeyboardManager.Instance != null && KeyboardManager.Instance.ScreenLetter != null)
            view._font = KeyboardManager.Instance.ScreenLetter.font;
        view.Build();
        return view;
    }

    private void Build()
    {
        // An invisible rect that matches the laptop screen.
        _monitorArea = PlaceholderShapes.AddEmpty(_background, "Monitor Area", Vector2.zero);
        _monitorArea.anchorMin = StreakBackground.DesktopMin;
        _monitorArea.anchorMax = StreakBackground.DesktopMax;
        _monitorArea.offsetMin = _monitorArea.offsetMax = Vector2.zero;

        BuildOpenButton();

        Transform mainGame = _canvas.transform.Find("MainGame");
        int index = mainGame != null ? mainGame.GetSiblingIndex() + 1 : _canvas.transform.childCount;

        // The city view itself, drawn over the monitor (above the letter window and NPCs).
        _root = NewRect(_canvas.transform, "City View (placeholder)");
        _root.SetSiblingIndex(index);
        var back = _root.gameObject.AddComponent<Image>();
        back.color = new Color(0.05f, 0.05f, 0.07f, 1f);
        _root.gameObject.AddComponent<RectMask2D>();

        _street = StreetView.Create(_city, _root);
        _street.Toast = ShowToast;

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
        _credit.text = "\u00a9 OpenStreetMap contributors";
        _credit.color = new Color(1f, 1f, 1f, 0.75f);
        _credit.rectTransform.anchorMin = new Vector2(0f, 0f);
        _credit.rectTransform.anchorMax = new Vector2(1f, 0f);
        _credit.rectTransform.pivot = new Vector2(1f, 0f);
        _credit.rectTransform.sizeDelta = new Vector2(-16f, 34f);
        _credit.rectTransform.anchoredPosition = new Vector2(-8f, 6f);

        BuildMinimap();
        BuildBigMap();
        BuildController(index + 1);
        BuildPopupAndToast();

        _root.gameObject.SetActive(false);
        _controller.gameObject.SetActive(false);

        if (_city.Map != null) BuildCity();
    }

    private void BuildOpenButton()
    {
        // Covers the monitor under everything else, so taps on NPCs and the letter window still go to them.
        var open = PlaceholderShapes.AddImage(_background, "Open City View", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0f), Vector2.zero, Vector2.zero);
        open.raycastTarget = true;
        open.rectTransform.anchorMin = StreakBackground.DesktopMin;
        open.rectTransform.anchorMax = StreakBackground.DesktopMax;
        open.rectTransform.offsetMin = open.rectTransform.offsetMax = Vector2.zero;
        open.gameObject.AddComponent<Button>().onClick.AddListener(Open);

        TextMeshProUGUI hint = NewText(open.transform, "Hint", 22, TextAlignmentOptions.BottomLeft);
        hint.text = "tap the screen: city view";
        hint.color = new Color(1f, 1f, 1f, 0.55f);
        hint.rectTransform.anchorMin = Vector2.zero;
        hint.rectTransform.anchorMax = new Vector2(1f, 0f);
        hint.rectTransform.pivot = Vector2.zero;
        hint.rectTransform.sizeDelta = new Vector2(-20f, 40f);
        hint.rectTransform.anchoredPosition = new Vector2(10f, 6f);
    }

    private void BuildController(int siblingIndex)
    {
        if (KeyboardManager.Instance != null)
        {
            foreach (GameObject key in KeyboardManager.Instance.KeyList)
                if (key != null && key.transform is RectTransform rt) _keys.Add(rt);
        }

        _controller = NewRect(_canvas.transform, "City Controller (placeholder)");
        _controller.SetSiblingIndex(siblingIndex);
        var panel = _controller.gameObject.AddComponent<Image>();
        panel.sprite = PlaceholderShapes.Square;
        panel.color = new Color(0.12f, 0.12f, 0.15f, 0.97f);
        panel.raycastTarget = true; // keeps the keys from being pressed while the city view is open

        _stick = VirtualJoystick.Create(_controller, Vector2.zero, 300f);
        var stickRect = (RectTransform)_stick.transform;
        stickRect.anchorMin = stickRect.anchorMax = new Vector2(0.25f, 0.5f);

        Image mapButton = PlaceholderShapes.AddImage(_controller, "Map Button", PlaceholderShapes.Square, new Color(0.25f, 0.5f, 0.8f), new Vector2(200f, 140f), Vector2.zero);
        mapButton.raycastTarget = true;
        mapButton.rectTransform.anchorMin = mapButton.rectTransform.anchorMax = new Vector2(0.62f, 0.5f);
        mapButton.gameObject.AddComponent<Button>().onClick.AddListener(ToggleMap);
        TextMeshProUGUI mapText = NewText(mapButton.transform, "Text", 44, TextAlignmentOptions.Center);
        mapText.text = "MAP";
        Stretch(mapText.rectTransform);

        Image backButton = PlaceholderShapes.AddImage(_controller, "Back Button", PlaceholderShapes.Square, new Color(0.75f, 0.2f, 0.25f), new Vector2(200f, 140f), Vector2.zero);
        backButton.raycastTarget = true;
        backButton.rectTransform.anchorMin = backButton.rectTransform.anchorMax = new Vector2(0.85f, 0.5f);
        backButton.gameObject.AddComponent<Button>().onClick.AddListener(Close);
        TextMeshProUGUI backText = NewText(backButton.transform, "Text", 44, TextAlignmentOptions.Center);
        backText.text = "BACK";
        Stretch(backText.rectTransform);
    }

    private void BuildPopupAndToast()
    {
        // "No humans left" prompt: dims the whole game so the only thing left to do is move on.
        _popup = NewRect(_canvas.transform, "No Humans Left (placeholder)");
        Stretch(_popup);
        var dim = _popup.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.7f);
        dim.raycastTarget = true;
        Image box = PlaceholderShapes.AddImage(_popup, "Box", PlaceholderShapes.Square, new Color(0.1f, 0.1f, 0.13f, 1f), new Vector2(820f, 420f), new Vector2(0f, 250f));
        TextMeshProUGUI text = NewText(box.transform, "Text", 40, TextAlignmentOptions.Center);
        text.text = "There are no humans left.\nMove to the next city?";
        text.rectTransform.anchorMin = new Vector2(0f, 0.4f);
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(30f, 0f);
        text.rectTransform.offsetMax = new Vector2(-30f, -20f);
        Image button = PlaceholderShapes.AddImage(box.transform, "Move On", PlaceholderShapes.Square, new Color(0.2f, 0.65f, 0.3f), new Vector2(500f, 110f), new Vector2(0f, -120f));
        button.raycastTarget = true;
        button.gameObject.AddComponent<Button>().onClick.AddListener(() =>
        {
            _popup.gameObject.SetActive(false);
            _city.MoveToNextCity();
        });
        TextMeshProUGUI buttonText = NewText(button.transform, "Text", 38, TextAlignmentOptions.Center);
        buttonText.text = "Next city";
        Stretch(buttonText.rectTransform);
        _popup.gameObject.SetActive(false);

        _toast = NewText(_canvas.transform, "City Toast (placeholder)", 36, TextAlignmentOptions.Center);
        _toast.rectTransform.sizeDelta = new Vector2(900f, 60f);
        _toast.color = new Color(1f, 0.92f, 0.3f, 0f);
        _toast.raycastTarget = false;
    }

    private void BuildMinimap()
    {
        // Top-right corner, under the header. Tapping it opens the big map.
        Image frame = PlaceholderShapes.AddImage(_root, "Minimap", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.7f),
            new Vector2(MinimapSize + 8f, MinimapSize + 8f), Vector2.zero);
        frame.raycastTarget = true;
        _minimap = frame.rectTransform;
        _minimap.anchorMin = _minimap.anchorMax = _minimap.pivot = new Vector2(1f, 1f);
        _minimap.anchoredPosition = new Vector2(-10f, -70f);
        frame.gameObject.AddComponent<Button>().onClick.AddListener(OpenMap);

        RectTransform inner = NewRect(_minimap, "Map");
        inner.anchorMin = inner.anchorMax = new Vector2(0.5f, 0.5f);
        inner.sizeDelta = new Vector2(MinimapSize, MinimapSize);
        _minimapImage = inner.gameObject.AddComponent<RawImage>();
        _minimapImage.raycastTarget = false;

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
        dim.color = new Color(0.03f, 0.03f, 0.05f, 0.96f);
        dim.raycastTarget = true;

        _map = NewRect(_bigMap, "Map");
        _map.anchorMin = _map.anchorMax = new Vector2(0.5f, 0.5f);
        _map.pivot = new Vector2(0.5f, 0.5f);

        TextMeshProUGUI title = NewText(_bigMap, "Title", 30, TextAlignmentOptions.Top);
        title.text = "Tap a pigeon to teleport there";
        title.rectTransform.anchorMin = new Vector2(0f, 1f);
        title.rectTransform.anchorMax = new Vector2(1f, 1f);
        title.rectTransform.pivot = new Vector2(0.5f, 1f);
        title.rectTransform.sizeDelta = new Vector2(-140f, 44f);
        title.rectTransform.anchoredPosition = new Vector2(0f, -10f);

        Image close = PlaceholderShapes.AddImage(_bigMap, "Close", PlaceholderShapes.Square, new Color(0.75f, 0.2f, 0.25f), new Vector2(70f, 70f), Vector2.zero);
        close.raycastTarget = true;
        close.rectTransform.anchorMin = close.rectTransform.anchorMax = close.rectTransform.pivot = new Vector2(1f, 1f);
        close.rectTransform.anchoredPosition = new Vector2(-8f, -8f);
        close.gameObject.AddComponent<Button>().onClick.AddListener(CloseMap);
        TextMeshProUGUI x = NewText(close.transform, "X", 40, TextAlignmentOptions.Center);
        x.text = "X";
        Stretch(x.rectTransform);

        _bigMap.gameObject.SetActive(false);
    }

    // (Re)builds the street view, the minimap and the big map for the current city.
    public void BuildCity()
    {
        if (_city.Map == null) return;
        _overlays.Clear();
        _labels.Clear();
        _labelBacks.Clear();
        _pigeons.Clear();
        foreach (Image f in _minimapFog) if (f != null) Destroy(f.gameObject);
        _minimapFog.Clear();
        for (int i = _map.childCount - 1; i >= 0; i--) Destroy(_map.GetChild(i).gameObject);
        if (_minimapPlayer != null) Destroy(_minimapPlayer.gameObject);
        if (_mapTexture != null) Destroy(_mapTexture);

        CityMap map = _city.Map;
        _credit.gameObject.SetActive(map.FromOpenStreetMap);
        _map.sizeDelta = new Vector2(map.Width * Tile, map.Height * Tile);

        // The overview: one pixel per 15 m tile, drawn sharp so it looks like pixel art.
        _mapTexture = new Texture2D(map.Width, map.Height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "City Map"
        };
        var pixels = new Color32[map.Width * map.Height];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint c = map.Pixels[i];
            pixels[i] = new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        }
        _mapTexture.SetPixels32(pixels);
        _mapTexture.Apply(false);
        var ground = NewLayer("Ground").gameObject.AddComponent<RawImage>();
        ground.texture = _mapTexture;
        ground.raycastTarget = false;
        _minimapImage.texture = _mapTexture;

        _overlayLayer = NewLayer("District Overlays");
        _labelLayer = NewLayer("District Labels");
        _pigeonLayer = NewLayer("Teleport Pigeons");

        for (int d = 0; d < map.Districts.Count; d++)
        {
            CityRect a = map.Districts[d].Area;
            Image overlay = PlaceholderShapes.AddImage(_overlayLayer, "District " + map.Districts[d].Name, PlaceholderShapes.Square, Color.clear, Vector2.zero, Vector2.zero);
            overlay.rectTransform.anchorMin = overlay.rectTransform.anchorMax = Vector2.zero;
            overlay.rectTransform.pivot = Vector2.zero;
            overlay.rectTransform.anchoredPosition = new Vector2(a.X * Tile, a.Y * Tile);
            overlay.rectTransform.sizeDelta = new Vector2(a.W * Tile, a.H * Tile);
            _overlays.Add(overlay);
            AddBorder(overlay.rectTransform);

            Image labelBack = PlaceholderShapes.AddImage(_labelLayer, "Label Back", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.55f), new Vector2(a.W * Tile - 40f, 46f), Vector2.zero);
            labelBack.rectTransform.anchorMin = labelBack.rectTransform.anchorMax = Vector2.zero;
            labelBack.rectTransform.anchoredPosition = new Vector2((a.X + a.W * 0.5f) * Tile, (a.Y + a.H) * Tile - 36f);
            _labelBacks.Add(labelBack);

            TextMeshProUGUI label = NewText(_labelLayer, "Label " + map.Districts[d].Name, 26, TextAlignmentOptions.Center);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(a.W * Tile - 40f, a.H * Tile - 40f);
            label.rectTransform.anchoredPosition = new Vector2((a.X + a.W * 0.5f) * Tile, (a.Y + a.H * 0.5f) * Tile);
            _labels.Add(label);

            // Locked districts are dark on the minimap too.
            Image mini = PlaceholderShapes.AddImage(_minimapImage.transform, "Fog", PlaceholderShapes.Square, Color.clear, Vector2.zero, Vector2.zero);
            float k = MinimapSize / map.Width;
            mini.rectTransform.anchorMin = mini.rectTransform.anchorMax = mini.rectTransform.pivot = Vector2.zero;
            mini.rectTransform.anchoredPosition = new Vector2(a.X, a.Y) * k;
            mini.rectTransform.sizeDelta = new Vector2(a.W, a.H) * k;
            _minimapFog.Add(mini);
        }

        // Pigeons: the teleport points.
        StreetMap street = _city.Street;
        if (street != null)
        {
            float k = Tile / StreetMap.MetersPerMapTile;
            foreach (StreetSpot spot in street.Spots)
            {
                if (spot.Type != CityMapGenerator.KillPigeon) continue;
                Vector2 at = new Vector2(spot.X, spot.Y) * k;
                Image button = PlaceholderShapes.AddImage(_pigeonLayer, "Pigeon", PlaceholderShapes.Circle, new Color(1f, 0.85f, 0.2f, 0.9f), new Vector2(46f, 46f), Vector2.zero);
                button.raycastTarget = true;
                button.rectTransform.anchorMin = button.rectTransform.anchorMax = Vector2.zero;
                button.rectTransform.anchoredPosition = at;
                PlaceholderShapes.BuildPigeon(button.transform, "Icon", 26f, new Vector2(-2f, 0f));
                StreetSpot target = spot;
                button.gameObject.AddComponent<Button>().onClick.AddListener(() => OnPigeonTapped(target));
                _pigeons.Add((button, spot.District));
            }
        }

        Image marker = PlaceholderShapes.AddImage(_pigeonLayer, "You", PlaceholderShapes.Circle, new Color(1f, 0.25f, 0.25f), new Vector2(26f, 26f), Vector2.zero);
        PlaceholderShapes.AddImage(marker.transform, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(30f, 30f), Vector2.zero);
        marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = Vector2.zero;
        _mapPlayer = marker.rectTransform;
        Image miniMarker = PlaceholderShapes.AddImage(_minimapImage.transform, "You", PlaceholderShapes.Circle, new Color(1f, 0.25f, 0.25f), new Vector2(12f, 12f), Vector2.zero);
        PlaceholderShapes.AddImage(miniMarker.transform, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(14f, 14f), Vector2.zero);
        miniMarker.rectTransform.anchorMin = miniMarker.rectTransform.anchorMax = Vector2.zero;
        _minimapPlayer = miniMarker.rectTransform;

        _street.SetMap(street);

        _city.Model.Changed += () => _dirty = true;
        _dirty = true;
        RefreshDistricts();
    }

    private void AddBorder(RectTransform area)
    {
        var color = new Color(1f, 1f, 1f, 0.25f);
        foreach (var (min, max, size) in new[]
        {
            (new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 2)),
            (new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, 2)),
            (new Vector2(0, 0), new Vector2(0, 1), new Vector2(2, 0)),
            (new Vector2(1, 0), new Vector2(1, 1), new Vector2(2, 0)),
        })
        {
            Image line = PlaceholderShapes.AddImage(area, "Border", PlaceholderShapes.Square, color, size, Vector2.zero);
            line.rectTransform.anchorMin = min;
            line.rectTransform.anchorMax = max;
        }
    }

    #endregion

    #region Open and close

    public void Open()
    {
        if (IsOpen || !SceneTimer.timerIsRunning || _city.Model == null || _city.Map == null) return;
        IsOpen = true;
        _root.gameObject.SetActive(true);
        _controller.gameObject.SetActive(true);
        FitToScreen();
        _bigMap.gameObject.SetActive(false);
        _street.ShowNow();
        _dirty = true;
        RefreshDistricts();
    }

    public void Close()
    {
        if (!IsOpen) return;
        KillZone.SetAllHighlighted(false, 1);
        IsOpen = false;
        _root.gameObject.SetActive(false);
        _controller.gameObject.SetActive(false);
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
        FitBigMap();
        UpdateMarkers();
    }

    public void CloseMap()
    {
        _bigMap.gameObject.SetActive(false);
    }

    private void OnPigeonTapped(StreetSpot spot)
    {
        CityDistrict district = _city.Model.Districts[spot.District];
        if (!district.Unlocked)
        {
            ShowToast($"{district.Name} is locked: mine {Adding.FormatBytesTitle(district.UnlockAt)} in total");
            return;
        }
        CloseMap();
        _street.TeleportTo(new Vector2(spot.X, spot.Y), _root);
    }

    // Shrinks the whole map to fit the screen.
    private void FitBigMap()
    {
        Vector2 room = _root.rect.size - new Vector2(30f, 130f);
        float scale = Mathf.Min(room.x / Mathf.Max(1f, _map.sizeDelta.x), room.y / Mathf.Max(1f, _map.sizeDelta.y));
        _map.localScale = Vector3.one * Mathf.Max(0.1f, scale);
        _map.anchoredPosition = new Vector2(0f, -30f);
    }

    private void UpdateMarkers()
    {
        if (_city.Map == null) return;
        Vector2 p = _street.PlayerPosition / StreetMap.MetersPerMapTile;
        if (_mapPlayer != null) _mapPlayer.anchoredPosition = p * Tile;
        if (_minimapPlayer != null) _minimapPlayer.anchoredPosition = p * (MinimapSize / _city.Map.Width);
    }

    public void ShowNoHumansLeft()
    {
        if (_popup.gameObject.activeSelf) return;
        _popup.SetAsLastSibling();
        _popup.gameObject.SetActive(true);
    }

    public void ShowToast(string message)
    {
        _toast.transform.SetAsLastSibling();
        MatchWorldRect(_toast.rectTransform, _monitorArea, keepSize: true);
        _toast.rectTransform.anchoredPosition += new Vector2(0f, 120f);
        _toast.text = message;
        _toast.DOKill();
        _toast.alpha = 0f;
        DOTween.Sequence()
            .Append(_toast.DOFade(1f, 0.25f))
            .AppendInterval(2.2f)
            .Append(_toast.DOFade(0f, 0.6f))
            .SetTarget(_toast);
    }

    // Lays the city view over the monitor and the controller over the keys.
    private void FitToScreen()
    {
        MatchWorldRect(_root, _monitorArea, keepSize: false);

        if (_keys.Count > 0)
        {
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
            var corners = new Vector3[4];
            var parent = (RectTransform)_controller.parent;
            foreach (RectTransform key in _keys)
            {
                key.GetWorldCorners(corners);
                foreach (Vector3 c in corners)
                {
                    Vector2 p = parent.InverseTransformPoint(c);
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
            }
            Rect canvasRect = parent.rect;
            min.x = canvasRect.xMin + 20f;
            max.x = canvasRect.xMax - 20f;
            min.y -= 20f;
            max.y += 20f;
            _controller.anchorMin = _controller.anchorMax = new Vector2(0.5f, 0.5f);
            _controller.pivot = new Vector2(0.5f, 0.5f);
            _controller.sizeDelta = max - min;
            _controller.anchoredPosition = (min + max) * 0.5f - canvasRect.center;
        }
        else
        {
            _controller.anchorMin = new Vector2(0f, 0f);
            _controller.anchorMax = new Vector2(1f, 0.35f);
            _controller.offsetMin = _controller.offsetMax = Vector2.zero;
        }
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
        if (!IsOpen) return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (IsMapOpen) CloseMap(); else Close();
            return;
        }
        if (Input.GetKeyDown(KeyCode.M)) ToggleMap();
        if (IsMapOpen) return;

        // Walk with the joystick (or the arrow keys / WASD on a computer).
        Vector2 move = _stick != null ? _stick.Value : Vector2.zero;
        Vector2 keys = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        if (keys.sqrMagnitude > 0.01f) move = Vector2.ClampMagnitude(keys, 1f);
        _street.Tick(move, Time.deltaTime);
        UpdateMarkers();
        UpdateHeader();
    }

    private void LateUpdate()
    {
        if (IsOpen) FitToScreen();
        if (_dirty && _city.Model != null) RefreshDistricts();
    }

    private void RefreshDistricts()
    {
        _dirty = false;
        CityModel model = _city.Model;
        for (int d = 0; d < model.Districts.Count && d < _overlays.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            Image overlay = _overlays[d];
            TextMeshProUGUI label = _labels[d];

            if (!district.Unlocked)
            {
                overlay.color = new Color(0.3f, 0.3f, 0.33f, 0.85f);
                label.text = $"LOCKED\n{district.Name}\nMine {Adding.FormatBytesTitle(district.UnlockAt)} in total";
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color(1f, 1f, 1f, 0.8f);
                _labelBacks[d].enabled = false;
            }
            else if (district.IsGhostTown)
            {
                overlay.color = new Color(0.02f, 0.02f, 0.05f, 0.6f);
                label.text = $"{district.Name}\nGHOST TOWN\nno humans left";
                label.alignment = TextAlignmentOptions.Center;
                label.color = new Color(0.75f, 0.75f, 0.85f, 0.9f);
                _labelBacks[d].enabled = false;
            }
            else
            {
                overlay.color = Color.clear;
                label.text = $"{district.Name}: {district.Alive} humans";
                label.alignment = TextAlignmentOptions.Top;
                label.color = Color.white;
                _labelBacks[d].enabled = true;
            }

            if (d < _minimapFog.Count)
                _minimapFog[d].color = !district.Unlocked ? new Color(0.05f, 0.05f, 0.08f, 0.8f)
                    : district.IsGhostTown ? new Color(0.02f, 0.02f, 0.1f, 0.45f) : Color.clear;
        }

        foreach (var (icon, district) in _pigeons)
        {
            bool open = model.Districts[district].Unlocked;
            icon.color = open ? new Color(1f, 0.85f, 0.2f, 0.95f) : new Color(0.45f, 0.45f, 0.5f, 0.7f);
        }

        _street.RefreshDistricts();
        UpdateHeader();
    }

    private void UpdateHeader()
    {
        CityModel model = _city.Model;
        if (_header == null || model == null) return;
        int total = 0;
        foreach (CityDistrict district in model.Districts) total += district.Alive;
        int here = _street.PlayerDistrict;
        string place = here >= 0 && here < model.Districts.Count ? $"   |   {model.Districts[here].Name}: {model.Districts[here].Alive}" : "";
        _header.text = $"{model.CityName}: {total} humans left{place}";
    }

    #endregion

    #region Helpers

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
