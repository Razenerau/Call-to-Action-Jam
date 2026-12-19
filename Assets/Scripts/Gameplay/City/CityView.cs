using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The top-down city view (see "NPC: City view screen", "NPC: City view controller" and "NPC: Ghost towns"
// in the planner doc). Tapping an empty part of the laptop monitor swaps the clicker for the city map;
// a controller with a joystick and a back button covers the keyboard while it is open.
// Humans walk the streets of unlocked districts; carry one onto a kill spot (pigeon, trash can,
// manhole, water, car) to kill it. Locked districts are greyed out and can't be reached,
// emptied ones turn into ghost towns. All art is placeholder pixels and shapes made in code.
public class CityView : MonoBehaviour
{
    public const float Tile = 12f;                 // canvas units per map tile
    private const float KillZoneScale = 0.4f;      // kill spots are drawn smaller on the map
    private const int MaxHumansShownPerDistrict = 30;

    public float CameraSpeed = 500f;              // canvas units per second at full stick
    public float HumanSpeed = 2.2f;               // tiles per second

    public bool IsOpen { get; private set; }
    public Canvas Canvas => _canvas;
    public TMP_FontAsset Font => _font;

    private CityManager _city;
    private Canvas _canvas;
    private RectTransform _background;
    private RectTransform _monitorArea;   // follows the laptop screen
    private TMP_FontAsset _font;

    private RectTransform _root;          // the city view, laid over the monitor
    private RectTransform _map;
    private RectTransform _bloodLayer, _zoneLayer, _humanLayer, _overlayLayer, _labelLayer;
    private Texture2D _mapTexture;
    private TextMeshProUGUI _header;
    private TextMeshProUGUI _credit;

    private RectTransform _controller;
    private VirtualJoystick _stick;
    private readonly List<RectTransform> _keys = new List<RectTransform>();

    private RectTransform _popup;
    private TextMeshProUGUI _toast;

    private readonly List<Image> _overlays = new List<Image>();
    private readonly List<TextMeshProUGUI> _labels = new List<TextMeshProUGUI>();
    private readonly List<Image> _labelBacks = new List<Image>();
    private readonly List<KillZone> _zones = new List<KillZone>();
    private readonly List<int> _zoneDistricts = new List<int>();

    private class Human
    {
        public RectTransform Rect;
        public NpcDragKill Drag;
        public int District;
        public Vector2Int Tile;
        public Vector2Int Next;
        public Vector2Int Dir;
    }

    private readonly List<Human> _humans = new List<Human>();
    private Vector2 _camera;          // map units at the middle of the view
    private bool _dirty = true;
    private float _syncTimer;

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

        _map = NewRect(_root, "Map");
        _map.anchorMin = _map.anchorMax = new Vector2(0.5f, 0.5f);
        _map.pivot = Vector2.zero;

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

        Image backButton = PlaceholderShapes.AddImage(_controller, "Back Button", PlaceholderShapes.Square, new Color(0.75f, 0.2f, 0.25f), new Vector2(240f, 140f), Vector2.zero);
        backButton.raycastTarget = true;
        backButton.rectTransform.anchorMin = backButton.rectTransform.anchorMax = new Vector2(0.78f, 0.5f);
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

    // (Re)builds the map, kill spots and labels for the current city.
    public void BuildCity()
    {
        if (_city.Map == null) return;
        foreach (Human h in _humans) if (h.Rect != null) Destroy(h.Rect.gameObject);
        _humans.Clear();
        _zones.Clear();
        _zoneDistricts.Clear();
        _overlays.Clear();
        _labels.Clear();
        _labelBacks.Clear();
        for (int i = _map.childCount - 1; i >= 0; i--) Destroy(_map.GetChild(i).gameObject);
        if (_mapTexture != null) Destroy(_mapTexture);

        CityMap map = _city.Map;
        _credit.gameObject.SetActive(map.FromOpenStreetMap);
        _map.sizeDelta = new Vector2(map.Width * Tile, map.Height * Tile);

        // The ground: one pixel per tile, drawn sharp so it looks like pixel art.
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

        _bloodLayer = NewLayer("Blood");
        _zoneLayer = NewLayer("Kill Spots");
        _humanLayer = NewLayer("Humans");
        _overlayLayer = NewLayer("District Overlays");
        _labelLayer = NewLayer("District Labels");

        foreach (CityKillSpot spot in map.KillSpots)
        {
            KillZone zone = KillZone.Create(_zoneLayer, (KillZoneType)spot.Type, Vector2.zero);
            zone.Group = 1;
            var rt = (RectTransform)zone.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.anchoredPosition = new Vector2(spot.X * Tile, spot.Y * Tile);
            rt.localScale = Vector3.one * KillZoneScale;
            zone.Radius *= KillZoneScale;
            _zones.Add(zone);
            _zoneDistricts.Add(spot.District);
        }

        for (int d = 0; d < map.Districts.Count; d++)
        {
            CityRect a = map.Districts[d].Area;
            Image overlay = PlaceholderShapes.AddImage(_overlayLayer, "District " + map.Districts[d].Name, PlaceholderShapes.Square, Color.clear, Vector2.zero, Vector2.zero);
            overlay.rectTransform.anchorMin = overlay.rectTransform.anchorMax = Vector2.zero;
            overlay.rectTransform.pivot = Vector2.zero;
            overlay.rectTransform.anchoredPosition = new Vector2(a.X * Tile, a.Y * Tile);
            overlay.rectTransform.sizeDelta = new Vector2(a.W * Tile, a.H * Tile);
            _overlays.Add(overlay);

            // District borders.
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
        }

        CityRect start = map.Districts[map.StartDistrict].Area;
        _camera = new Vector2((start.X + start.W * 0.5f) * Tile, (start.Y + start.H * 0.5f) * Tile);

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
        _dirty = true;
        SyncHumans();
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

        if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }

        // Move around with the joystick (or the arrow keys / WASD on a computer).
        Vector2 move = _stick != null ? _stick.Value : Vector2.zero;
        Vector2 keys = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        if (keys.sqrMagnitude > 0.01f) move = Vector2.ClampMagnitude(keys, 1f);
        _camera += move * CameraSpeed * Time.unscaledDeltaTime;
        ClampCamera();
        _map.anchoredPosition = -_camera;

        _syncTimer -= Time.deltaTime;
        if (_syncTimer <= 0f)
        {
            _syncTimer = 0.5f;
            SyncHumans();
        }

        WalkHumans(Time.deltaTime);
    }

    private void LateUpdate()
    {
        if (IsOpen) FitToScreen();
        if (_dirty && _city.Model != null) RefreshDistricts();
    }

    // Keeps the view inside the unlocked districts; locked ones can be seen at the edges but not entered.
    private void ClampCamera()
    {
        CityMap map = _city.Map;
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int i = 0; i < map.Districts.Count; i++)
        {
            if (!_city.Model.Districts[i].Unlocked) continue;
            CityRect a = map.Districts[i].Area;
            minX = Mathf.Min(minX, a.X * Tile); minY = Mathf.Min(minY, a.Y * Tile);
            maxX = Mathf.Max(maxX, (a.X + a.W) * Tile); maxY = Mathf.Max(maxY, (a.Y + a.H) * Tile);
        }
        if (minX > maxX) return;

        Vector2 half = _root.rect.size * 0.5f;
        _camera.x = maxX - minX <= half.x * 2f ? (minX + maxX) * 0.5f : Mathf.Clamp(_camera.x, minX + half.x, maxX - half.x);
        _camera.y = maxY - minY <= half.y * 2f ? (minY + maxY) * 0.5f : Mathf.Clamp(_camera.y, minY + half.y, maxY - half.y);
    }

    private void RefreshDistricts()
    {
        _dirty = false;
        CityModel model = _city.Model;
        int total = 0;
        for (int d = 0; d < model.Districts.Count && d < _overlays.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            total += district.Alive;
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

            for (int z = 0; z < _zones.Count; z++)
            {
                if (_zoneDistricts[z] != d || _zones[z] == null) continue;
                _zones[z].gameObject.SetActive(district.Unlocked && !district.IsGhostTown);
            }
        }

        if (_header != null) _header.text = $"{model.CityName}: {total} humans left";
    }

    #endregion

    #region Humans

    // Keeps the walking humans in step with the population (humans out on the clicker aren't shown).
    private void SyncHumans()
    {
        CityModel model = _city.Model;
        for (int d = 0; d < model.Districts.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            int want = district.Unlocked ? Mathf.Min(district.InCity, MaxHumansShownPerDistrict) : 0;
            int have = 0;
            foreach (Human h in _humans) if (h.District == d && !h.Drag.IsDying) have++;

            for (int i = have; i < want; i++) SpawnHuman(d);
            for (int i = _humans.Count - 1; i >= 0 && have > want; i--)
            {
                Human h = _humans[i];
                if (h.District != d || h.Drag.IsHeld || h.Drag.IsDying) continue;
                Destroy(h.Rect.gameObject);
                _humans.RemoveAt(i);
                have--;
            }
        }
    }

    private void SpawnHuman(int district)
    {
        CityMap map = _city.Map;
        CityRect a = map.Districts[district].Area;
        Vector2Int tile = new Vector2Int(-1, -1);
        for (int attempt = 0; attempt < 200; attempt++)
        {
            int x = a.X + Random.Range(0, a.W), y = a.Y + Random.Range(0, a.H);
            if (map.IsRoad(x, y)) { tile = new Vector2Int(x, y); break; }
        }
        if (tile.x < 0) return;

        Color clothes = Color.HSVToRGB(Random.value, 0.55f, 0.95f);
        Image body = PlaceholderShapes.AddImage(_humanLayer, "Human", PlaceholderShapes.Circle, clothes, new Vector2(16f, 16f), Vector2.zero);
        body.raycastTarget = true;
        PlaceholderShapes.AddImage(body.transform, "Outline", PlaceholderShapes.Ring, new Color(0f, 0f, 0f, 0.6f), new Vector2(16f, 16f), Vector2.zero);
        PlaceholderShapes.AddImage(body.transform, "Head", PlaceholderShapes.Circle, new Color(0.96f, 0.82f, 0.68f), new Vector2(7f, 7f), new Vector2(0f, 1f));
        RectTransform rt = body.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.anchoredPosition = TileCenter(tile);

        var drag = body.gameObject.AddComponent<NpcDragKill>();
        drag.ZoneGroup = 1;
        drag.District = district;
        drag.HeldScale = 1.8f;
        drag.Init();
        drag.ResetForSpawn();
        drag.Killed = OnHumanKilled;
        drag.DeathEffects = OnDeathEffects;

        var human = new Human { Rect = rt, Drag = drag, District = district, Tile = tile, Next = tile, Dir = Vector2Int.zero };
        _humans.Add(human);
    }

    private static Vector2 TileCenter(Vector2Int t) => new Vector2((t.x + 0.5f) * Tile, (t.y + 0.5f) * Tile);

    private static readonly Vector2Int[] Directions = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

    // Humans walk along the roads of their own district, turning at random at crossings.
    private void WalkHumans(float dt)
    {
        CityMap map = _city.Map;
        float step = HumanSpeed * Tile * dt;
        foreach (Human h in _humans)
        {
            if (h.Drag.IsHeld || h.Drag.IsDying) continue;

            Vector2 target = TileCenter(h.Next);
            Vector2 pos = h.Rect.anchoredPosition;
            if ((target - pos).sqrMagnitude > step * step)
            {
                h.Rect.anchoredPosition = pos + (target - pos).normalized * step;
                continue;
            }

            h.Rect.anchoredPosition = target;
            h.Tile = h.Next;
            CityRect area = map.Districts[h.District].Area;

            var options = new List<Vector2Int>(4);
            foreach (Vector2Int dir in Directions)
            {
                Vector2Int n = h.Tile + dir;
                if (dir == -h.Dir) continue;
                if (map.IsRoad(n.x, n.y) && area.Contains(n.x, n.y)) options.Add(dir);
            }
            if (options.Count == 0)
            {
                Vector2Int back = h.Tile - h.Dir;
                if (h.Dir != Vector2Int.zero && map.IsRoad(back.x, back.y) && area.Contains(back.x, back.y)) options.Add(-h.Dir);
                else continue;
            }

            Vector2Int chosen = options.Contains(h.Dir) && Random.value < 0.8f ? h.Dir : options[Random.Range(0, options.Count)];
            h.Dir = chosen;
            h.Next = h.Tile + chosen;
        }
    }

    private void OnHumanKilled(NpcDragKill npc)
    {
        for (int i = _humans.Count - 1; i >= 0; i--)
        {
            if (_humans[i].Drag != npc) continue;
            _humans.RemoveAt(i);
            break;
        }
        _city.Model.Kill(npc.District, false);
        npc.DOKill();
        npc.transform.DOKill();
        Destroy(npc.gameObject);
    }

    private void OnDeathEffects(NpcDragKill npc, Vector3 worldPosition, bool blood)
    {
        SoundManager.PlaySound(SoundType.DEATH);
        if (!blood || EnemyController.Instance == null || EnemyController.Instance.BloodSplashPrefab == null) return;
        StartCoroutine(Blood(worldPosition));
    }

    private IEnumerator Blood(Vector3 worldPosition)
    {
        GameObject splash = Instantiate(EnemyController.Instance.BloodSplashPrefab, worldPosition, Quaternion.identity);
        splash.transform.SetParent(_bloodLayer, true);
        splash.transform.position = worldPosition;
        splash.transform.localScale *= 0.35f;
        yield return new WaitForSeconds(2f);
        if (splash != null) Destroy(splash);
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
