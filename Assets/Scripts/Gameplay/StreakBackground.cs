using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Changes the laptop's desktop background as the typing streak reaches each tier
// (see "Typing Streak" in the planner doc). Everything here is placeholder art made in code:
//   tier 1 (10 keys)  - the normal wallpaper, but animated
//   tier 2 (20 keys)  - the wallpaper keeps switching between rainbow colors
//   tier 3 (30 keys)  - dancing pigeons appear while the colors keep changing
//   tier 4 (50 keys)  - moving rainbow gradient
//   tier 5 (75 keys)  - rainbow 1s and 0s falling like in the Matrix
//   tier 6 (100 keys) - rainbow Mandelbrot set, zooming into its mini copy forever (a seamless loop)
// Every change of screen (losing the streak too) pixelates the monitor screen, flashes it white
// and fades into the next screen. Turn UseTransition off to switch straight away.
// The layers can sit in the scene (AI Takeover > Place script-made objects in the scene); if they aren't
// there, they're made the first time they're needed. The pictures on them are always made in code.
public class StreakBackground : MonoBehaviour
{
    // Where the desktop sits inside the Background sprite (IMG_3285, 134 x 226 px), as fractions.
    public static readonly Vector2 DesktopMin = new Vector2(5f / 134f, 1f - 120f / 226f);
    public static readonly Vector2 DesktopMax = new Vector2(129f / 134f, 1f - 39f / 226f);

    [Tooltip("Font for the falling 1s and 0s. Leave empty to use TextMeshPro's default font.")]
    public TMP_FontAsset Font;

    // Everything to tune, shown on KeyboardManager in the Inspector (Streak Background Effects).
    [System.Serializable]
    public class Settings
    {
        [Header("Transition between streak screens")]
        [Tooltip("Pixelate the monitor screen, flash it white, then fade into the next streak screen.")]
        public bool UseTransition = true;
        [Tooltip("Seconds for the screen to go from sharp to fully pixelated.")]
        public float PixelateTime = 0.35f;
        [Tooltip("How many big pixels fit across the monitor screen when it is fully pixelated.")]
        public int MinPixelsAcross = 12;
        [Tooltip("Seconds the screen stays fully white.")]
        public float FlashHoldTime = 0.06f;
        [Tooltip("Seconds for the white to fade out into the next screen.")]
        public float FadeTime = 0.45f;
        [Tooltip("Tick this if the frozen screen shows upside down during the transition.")]
        public bool FlipCapture;

        [Header("Tier-up frame burst")]
        [Tooltip("Seconds between frames.")]
        public float FrameBurstInterval = 0.12f;
        [Tooltip("Seconds for one frame to grow and fade out.")]
        public float FrameBurstDuration = 0.6f;
        [Tooltip("How big frames grow at tier 1 and at tier 5, compared to the monitor screen.")]
        public float FirstTierFrameScale = 1.08f;
        public float FifthTierFrameScale = 1.2f;
        [Tooltip("How big frames grow at the last tier. Its frames are also rainbow colored.")]
        public float MaxTierFrameScale = 1.35f;
        [Tooltip("Frame line thickness, in canvas units.")]
        public float FrameThickness = 6f;
        [Range(0f, 1f)] public float FrameStartAlpha = 0.9f;

        [Header("Mandelbrot (last tier)")]
        [Tooltip("Where the whole Mandelbrot shape sits on the monitor (0-1 across, 0-1 up). It's on the left by default, clear of the letter window.")]
        public Vector2 FractalFocus = new Vector2(0.03f, 0.5f);
        [Tooltip("How much of the set fits across the monitor at the start of each loop. Smaller shows a bigger shape.")]
        public float FractalStartWidth = 10f;
        [Tooltip("Seconds for one loop, from the whole shape to the mini copy that looks just like it.")]
        public float FractalLoopSeconds = 8f;

        [Header("Matrix 1s and 0s")]
        [Tooltip("How many times per second each column flips one of its 1s and 0s. 0 turns flipping off.")]
        public float MatrixFlipsPerSecond = 4f;
    }

    [System.NonSerialized] public Settings Config = new Settings();   // KeyboardManager's Streak Background Effects

    private bool UseTransition => Config.UseTransition;
    private float PixelateTime => Config.PixelateTime;
    private int MinPixelsAcross => Config.MinPixelsAcross;
    private float FlashHoldTime => Config.FlashHoldTime;
    private float FadeTime => Config.FadeTime;
    private bool FlipCapture => Config.FlipCapture;
    private float FrameBurstInterval => Config.FrameBurstInterval;
    private float FrameBurstDuration => Config.FrameBurstDuration;
    private float FirstTierFrameScale => Config.FirstTierFrameScale;
    private float FifthTierFrameScale => Config.FifthTierFrameScale;
    private float MaxTierFrameScale => Config.MaxTierFrameScale;
    private float FrameThickness => Config.FrameThickness;
    private float FrameStartAlpha => Config.FrameStartAlpha;
    private Vector2 FractalFocus => Config.FractalFocus;
    private float FractalStartWidth => Config.FractalStartWidth;
    private float FractalLoopSeconds => Config.FractalLoopSeconds;
    private float MatrixFlipsPerSecond => Config.MatrixFlipsPerSecond;

    // The streak screen that is showing now.
    public int Tier { get; private set; } = -1;

    private int _targetTier = -1;
    private bool _transitioning;
    private bool _ready;              // pictures made and everything hidden
    private RenderTexture _capture;
    private RenderTexture _pixelated;

    [Header("Objects in the scene (filled in by AI Takeover > Place script-made objects in the scene)")]
    [SerializeField] private GameObject _overlayCanvas;
    [SerializeField] private RectTransform _overlay;
    [SerializeField] private RawImage _overlayPixels;
    [SerializeField] private Image _overlayWhite;
    [SerializeField] private Image _background;
    [SerializeField] private RawImage _wallpaper;      // copy of the desktop part of the background sprite
    [SerializeField] private RawImage _gradient;
    [SerializeField] private Image _matrixBack;
    [SerializeField] private RawImage _fractal;
    [SerializeField] private RectTransform _pigeons;
    [SerializeField] private RectTransform _matrix;
    [SerializeField] private List<RectTransform> _pigeonList = new List<RectTransform>();
    [SerializeField] private List<TextMeshProUGUI> _matrixColumns = new List<TextMeshProUGUI>();
    private readonly List<float> _matrixSpeeds = new List<float>();
    private readonly List<char[]> _matrixBits = new List<char[]>();
    private readonly List<float> _matrixFlipTimers = new List<float>();

    private Rect _wallpaperUv;
    private Texture2D _gradientTexture;
    private Texture2D _fractalTexture;
    private Color32[] _fractalPixels;
    private float _fractalTime;
    private float _fractalTimer;

    private const int GradientSize = 256;
    private const int MatrixRows = 22;
    private const int FractalWidth = 120;
    private const int FractalHeight = 80;
    // The period-3 mini Mandelbrot on the antenna (nucleus -1.7549) is a 0.01812x copy of the whole set.
    // Zooming towards the point the two share (FractalFocusC) by 1 / 0.01812 = 55x turns the whole set
    // into the mini copy, so the zoom can start over from there.
    private const double FractalMiniScale = 0.01812;
    private const double FractalFocusC = -1.754877666246693 / (1.0 - FractalMiniScale); // -1.7873
    private const double FractalColorBand = 8.0;
    private const float FractalCrossfade = 0.25f; // last quarter of each loop blends back into the start

    // Creates the layer as the first child of the Background image so the window, keys and NPCs stay on top.
    public static StreakBackground Create(Image background)
    {
        var go = new GameObject("Streak Background", typeof(RectTransform));
        go.transform.SetParent(background.transform, false);
        go.transform.SetAsFirstSibling();
        var rt = (RectTransform)go.transform;
        rt.anchorMin = DesktopMin;
        rt.anchorMax = DesktopMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        go.AddComponent<RectMask2D>();

        var layer = go.AddComponent<StreakBackground>();
        layer._background = background;
        return layer;
    }

#if UNITY_EDITOR
    // In the editor, not playing: makes the layers and the transition's canvas in the scene.
    public static StreakBackground PlaceInScene(Image background, TMP_FontAsset font)
    {
        StreakBackground layer = Create(background);
        layer.Font = font;
        layer.BuildLayers();
        layer.HideLayers();
        layer.EnsureOverlay();
        layer._overlayCanvas.transform.SetParent(null, false);
        UnityEditor.EditorUtility.SetDirty(layer);
        return layer;
    }
#endif

    // Layers left switched on in the scene (to look at them) are hidden until their tier is reached.
    private void Awake()
    {
        if (_wallpaper != null) EnsureBuilt();
        if (_overlay != null) _overlay.gameObject.SetActive(false);
    }

    public void SetTier(int tier)
    {
        if (tier == _targetTier) return;
        _targetTier = tier;
        EnsureBuilt();

        if (!UseTransition || !isActiveAndEnabled)
        {
            ApplyTier(tier);
            return;
        }
        if (!_transitioning) StartCoroutine(Transition());
    }

    private void ApplyTier(int tier)
    {
        if (tier == Tier) return;
        Tier = tier;

        bool wallpaper = tier >= 0 && tier <= 2;
        _wallpaper.gameObject.SetActive(wallpaper && _wallpaper.texture != null);
        _wallpaper.color = Color.white;
        _pigeons.gameObject.SetActive(tier == 2);
        _gradient.gameObject.SetActive(tier == 3);
        _matrixBack.gameObject.SetActive(tier == 4);
        _matrix.gameObject.SetActive(tier == 4);
        if (tier == 4) foreach (TextMeshProUGUI col in _matrixColumns) col.ForceMeshUpdate();
        _fractal.gameObject.SetActive(tier >= 5);
        if (tier >= 5) _fractalTime = 0f;
    }

    // Pixelates a still of the monitor screen, flashes it white, switches the streak screen behind the white,
    // then fades the white out. If the streak changes again meanwhile, the newest screen is shown.
    private IEnumerator Transition()
    {
        _transitioning = true;
        EnsureOverlay();

        while (_targetTier != Tier)
        {
            // Take a still of the screen as it is now.
            yield return new WaitForEndOfFrame();
            bool captured = CaptureScreen();

            FitToMonitor(_overlay);
            _overlay.gameObject.SetActive(true);
            _overlayPixels.gameObject.SetActive(captured);
            _overlayWhite.color = new Color(1f, 1f, 1f, 0f);

            // Sharp to blocky, with the white creeping in towards the end.
            for (float t = 0f; t < PixelateTime; t += Time.unscaledDeltaTime)
            {
                float k = t / PixelateTime;
                if (captured) Pixelate(k * k);
                _overlayWhite.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, k)));
                yield return null;
            }

            // Full white: switch the screen behind it.
            _overlayWhite.color = Color.white;
            _overlayPixels.gameObject.SetActive(false);
            ApplyTier(_targetTier);
            yield return new WaitForSecondsRealtime(FlashHoldTime);

            // Fade the white out into the new screen.
            for (float t = 0f; t < FadeTime; t += Time.unscaledDeltaTime)
            {
                _overlayWhite.color = new Color(1f, 1f, 1f, 1f - Mathf.SmoothStep(0f, 1f, t / FadeTime));
                yield return null;
            }
            _overlayWhite.color = new Color(1f, 1f, 1f, 0f);
            _overlay.gameObject.SetActive(false);
        }

        _transitioning = false;
    }

    // A canvas drawn above everything else, for the transition and the frame bursts.
    // It doesn't block clicks or taps.
    private void EnsureOverlayCanvas()
    {
        if (_overlayCanvas != null) return;
        _overlayCanvas = new GameObject("Streak Effects", typeof(RectTransform));
        if (Application.isPlaying) _overlayCanvas.transform.SetParent(RuntimeObjects.Root, false);
        var canvas = _overlayCanvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;
    }

    // The transition covers the whole monitor screen, letter window and NPCs on it included.
    private void EnsureOverlay()
    {
        if (_overlay != null) return;
        EnsureOverlayCanvas();
        _overlay = PlaceholderShapes.AddEmpty(_overlayCanvas.transform, "Streak Transition", Vector2.zero);
        _overlay.SetAsFirstSibling(); // frame bursts go on top of it

        _overlayPixels = new GameObject("Pixelated Screen", typeof(RectTransform)).AddComponent<RawImage>();
        _overlayPixels.transform.SetParent(_overlay, false);
        Stretch(_overlayPixels.rectTransform);
        _overlayPixels.raycastTarget = false;

        _overlayWhite = new GameObject("White Flash", typeof(RectTransform)).AddComponent<Image>();
        _overlayWhite.transform.SetParent(_overlay, false);
        Stretch(_overlayWhite.rectTransform);
        _overlayWhite.raycastTarget = false;

        _overlay.gameObject.SetActive(false);
    }

    // The monitor screen's rectangle on the screen, from 0 to 1 (bottom left is 0, 0).
    private Rect MonitorScreenRect()
    {
        var corners = new Vector3[4];
        ((RectTransform)transform).GetWorldCorners(corners);
        Canvas canvas = GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
        float w = Mathf.Max(1, Screen.width), h = Mathf.Max(1, Screen.height);
        return Rect.MinMaxRect(a.x / w, a.y / h, b.x / w, b.y / h);
    }

    // Places a rect of the effects canvas exactly over the monitor screen.
    private void FitToMonitor(RectTransform rt)
    {
        Rect r = MonitorScreenRect();
        rt.anchorMin = r.min;
        rt.anchorMax = r.max;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;
    }

    #region Tier-up frame burst

    // White outlines of the monitor screen that grow and fade out, one per tier
    // (1 at tier 1, 2 at tier 2, ...). The last tier's are the biggest and rainbow colored.
    public void FrameBurst(int tier, bool isMaxTier)
    {
        if (!isActiveAndEnabled) return;
        StartCoroutine(FrameBurstRoutine(Mathf.Max(0, tier), isMaxTier));
    }

    private IEnumerator FrameBurstRoutine(int tier, bool isMaxTier)
    {
        EnsureOverlay();
        yield return null; // after the transition has taken its still, so the frames aren't in it
        int frames = tier + 1;
        float scale = isMaxTier
            ? MaxTierFrameScale
            : Mathf.Lerp(FirstTierFrameScale, FifthTierFrameScale, Mathf.Clamp01(tier / 4f));

        for (int i = 0; i < frames; i++)
        {
            Color color = isMaxTier ? Color.HSVToRGB(i / (float)frames, 0.6f, 1f) : Color.white;
            SpawnFrame(scale, color, isMaxTier ? FrameBurstDuration * 1.3f : FrameBurstDuration);
            yield return new WaitForSeconds(FrameBurstInterval);
        }
    }

    private void SpawnFrame(float scale, Color color, float duration)
    {
        RectTransform frame = PlaceholderShapes.AddEmpty(_overlayCanvas.transform, "Monitor Frame Burst", Vector2.zero);
        FitToMonitor(frame);
        frame.SetAsLastSibling();
        var group = frame.gameObject.AddComponent<CanvasGroup>();
        group.alpha = FrameStartAlpha;
        group.blocksRaycasts = false;
        group.interactable = false;

        Canvas mainCanvas = GetComponentInParent<Canvas>();
        float thickness = FrameThickness * (mainCanvas != null ? mainCanvas.rootCanvas.scaleFactor : 1f);
        AddEdge(frame, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1f), new Vector2(0, thickness), color); // top
        AddEdge(frame, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0f), new Vector2(0, thickness), color); // bottom
        AddEdge(frame, new Vector2(0, 0), new Vector2(0, 1), new Vector2(0f, 0.5f), new Vector2(thickness, 0), color); // left
        AddEdge(frame, new Vector2(1, 0), new Vector2(1, 1), new Vector2(1f, 0.5f), new Vector2(thickness, 0), color); // right

        frame.DOScale(scale, duration).SetEase(Ease.OutCubic);
        group.DOFade(0f, duration).SetEase(Ease.InQuad).OnComplete(() =>
        {
            if (frame == null) return;
            frame.DOKill();
            Destroy(frame.gameObject);
        });
    }

    private static void AddEdge(RectTransform frame, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 size, Color color)
    {
        var edge = new GameObject("Edge", typeof(RectTransform)).AddComponent<Image>();
        edge.transform.SetParent(frame, false);
        edge.raycastTarget = false;
        edge.color = color;
        RectTransform rt = edge.rectTransform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = size;
    }

    #endregion

    // Where the monitor screen is on the captured screen, in 0-1 texture coordinates.
    private Vector2 _cropMin, _cropSize;
    private Vector2 _cropPixels;

    private bool CaptureScreen()
    {
        int w = Screen.width, h = Screen.height;
        if (w <= 0 || h <= 0) return false;
        if (_capture == null || _capture.width != w || _capture.height != h)
        {
            if (_capture != null) { _capture.Release(); Destroy(_capture); }
            _capture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, name = "Streak Transition Capture" };
        }
        try
        {
            ScreenCapture.CaptureScreenshotIntoRenderTexture(_capture);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("Streak transition: couldn't capture the screen, flashing white only. " + e.Message);
            return false;
        }

        Rect monitor = MonitorScreenRect();
        _cropPixels = new Vector2(Mathf.Max(1f, monitor.width * w), Mathf.Max(1f, monitor.height * h));
        _cropMin = monitor.min;
        _cropSize = monitor.size;

        // On DirectX, Metal and Vulkan the capture comes out upside down.
        if (SystemInfo.graphicsUVStartsAtTop != FlipCapture)
        {
            _cropMin.y = 1f - _cropMin.y;
            _cropSize.y = -_cropSize.y;
        }
        _overlayPixels.uvRect = new Rect(0f, 0f, 1f, 1f);
        return true;
    }

    // Shows the monitor part of the still in blocks: amount 0 is sharp, 1 is MinPixelsAcross blocks wide.
    private void Pixelate(float amount)
    {
        float across = Mathf.Lerp(_cropPixels.x, Mathf.Max(2, MinPixelsAcross), amount);
        int w = Mathf.Max(1, Mathf.RoundToInt(across));
        int h = Mathf.Max(1, Mathf.RoundToInt(across * _cropPixels.y / _cropPixels.x));
        if (_pixelated == null || _pixelated.width != w || _pixelated.height != h)
        {
            if (_pixelated != null) RenderTexture.ReleaseTemporary(_pixelated);
            _pixelated = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            _pixelated.filterMode = FilterMode.Point;
        }
        Graphics.Blit(_capture, _pixelated, _cropSize, _cropMin);
        _overlayPixels.texture = _pixelated;
    }

    private void OnDisable()
    {
        // A transition cut short: don't leave the screen white.
        if (!_transitioning) return;
        StopAllCoroutines();
        _transitioning = false;
        if (_overlay != null) _overlay.gameObject.SetActive(false);
        if (_overlayCanvas != null)
        {
            // Frame bursts that were cut short.
            for (int i = _overlayCanvas.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = _overlayCanvas.transform.GetChild(i);
                if (child != _overlay) Destroy(child.gameObject);
            }
        }
        if (_targetTier >= 0 && _wallpaper != null) ApplyTier(_targetTier);
    }

    private void EnsureBuilt()
    {
        if (_ready) return;
        _ready = true;
        if (_wallpaper == null) BuildLayers();
        MakePictures();
        HideLayers();
    }

    private void HideLayers()
    {
        _wallpaper.gameObject.SetActive(false);
        _pigeons.gameObject.SetActive(false);
        _gradient.gameObject.SetActive(false);
        _matrixBack.gameObject.SetActive(false);
        _matrix.gameObject.SetActive(false);
        _fractal.gameObject.SetActive(false);
    }

    // The objects for every tier, without the pictures that only exist while playing.
    private void BuildLayers()
    {
        // Tiers 1-3: the desktop part of the existing background sprite, animated.
        _wallpaper = AddRaw("Animated Wallpaper");
        SetWallpaper();

        // Tier 3: dancing pigeons.
        _pigeons = PlaceholderShapes.AddEmpty(transform, "Dancing Pigeons", Vector2.zero);
        Stretch(_pigeons);
        for (int i = 0; i < 6; i++)
        {
            float x = Mathf.Lerp(-0.42f, 0.42f, i / 5f);
            RectTransform pigeon = PlaceholderShapes.BuildPigeon(_pigeons, "Dancing Pigeon", 60f, Vector2.zero);
            pigeon.anchorMin = pigeon.anchorMax = new Vector2(0.5f + x, 0.12f);
            _pigeonList.Add(pigeon);
        }

        // Tier 4: moving rainbow gradient.
        _gradient = AddRaw("Rainbow Gradient");

        // Tier 5: rainbow 1s and 0s.
        _matrixBack = PlaceholderShapes.AddImage(transform, "Matrix Back", PlaceholderShapes.Square, Color.black, Vector2.zero, Vector2.zero);
        Stretch(_matrixBack.rectTransform);
        _matrix = PlaceholderShapes.AddEmpty(transform, "Matrix", Vector2.zero);
        Stretch(_matrix);
        const int columns = 16;
        for (int i = 0; i < columns; i++)
        {
            var col = new GameObject("Column", typeof(RectTransform));
            col.transform.SetParent(_matrix, false);
            var crt = (RectTransform)col.transform;
            crt.anchorMin = crt.anchorMax = new Vector2((i + 0.5f) / columns, 1f);
            crt.pivot = new Vector2(0.5f, 0f);
            crt.sizeDelta = new Vector2(40f, 900f);
            var text = col.AddComponent<TextMeshProUGUI>();
            if (Font != null) text.font = Font;
            text.fontSize = 30;
            text.alignment = TextAlignmentOptions.Top;
            text.raycastTarget = false;
            text.enableWordWrapping = false;
            _matrixColumns.Add(text);
        }

        // Tier 6: Mandelbrot zoom.
        _fractal = AddRaw("Mandelbrot");
    }

    private void SetWallpaper()
    {
        Sprite sprite = _background != null ? _background.sprite : null;
        Rect r = default;
        bool hasRect = false;
        if (sprite != null)
        {
            try { r = sprite.textureRect; hasRect = true; }
            catch (System.Exception) { /* tightly packed sprite: no simple rect, skip the animated wallpaper */ }
        }
        if (hasRect)
        {
            Texture tex = sprite.texture;
            float w = r.width / 134f, h = r.height / 226f; // texels per sprite pixel
            _wallpaperUv = new Rect(
                (r.x + 5f * w) / tex.width,
                (r.y + (226f - 120f) * h) / tex.height,
                124f * w / tex.width,
                81f * h / tex.height);
            _wallpaper.texture = tex;
            _wallpaper.uvRect = _wallpaperUv;
        }
    }

    // The pictures and the falling 1s and 0s, made in code each time the game starts.
    private void MakePictures()
    {
        SetWallpaper();

        // The hue goes round the color wheel exactly once across the texture, both ways,
        // so the texture tiles into itself with no visible seam where it repeats.
        const int g = GradientSize;
        _gradientTexture = new Texture2D(g, g, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear,
            name = "Rainbow Gradient"
        };
        var gradientPixels = new Color[g * g];
        for (int y = 0; y < g; y++)
            for (int x = 0; x < g; x++)
                gradientPixels[y * g + x] = Color.HSVToRGB(((x + y) / (float)g) % 1f, 0.85f, 1f);
        _gradientTexture.SetPixels(gradientPixels);
        _gradientTexture.Apply();
        _gradient.texture = _gradientTexture;

        foreach (TextMeshProUGUI text in _matrixColumns)
        {
            char[] bits = RandomBits(MatrixRows);
            text.text = new string(bits);
            _matrixBits.Add(bits);
            _matrixFlipTimers.Add(NextFlipDelay());
            text.rectTransform.anchoredPosition = new Vector2(0, Random.Range(-900f, 0f));
            _matrixSpeeds.Add(Random.Range(120f, 320f));
        }

        _fractalTexture = new Texture2D(FractalWidth, FractalHeight, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "Mandelbrot"
        };
        _fractalPixels = new Color32[FractalWidth * FractalHeight];
        _fractal.texture = _fractalTexture;
    }

    private RawImage AddRaw(string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(transform, false);
        Stretch((RectTransform)go.transform);
        var raw = go.AddComponent<RawImage>();
        raw.raycastTarget = false;
        return raw;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    // 1s and 0s with a new line between each, so every bit sits at an even place.
    private static char[] RandomBits(int count)
    {
        var bits = new char[count * 2 - 1];
        for (int i = 0; i < bits.Length; i++)
            bits[i] = i % 2 == 0 ? (Random.value < 0.5f ? '0' : '1') : '\n';
        return bits;
    }

    // Random wait until the next flip, averaging MatrixFlipsPerSecond.
    private float NextFlipDelay()
    {
        return MatrixFlipsPerSecond > 0f ? Random.Range(0.3f, 1.7f) / MatrixFlipsPerSecond : 1f;
    }

    // True while the clicker screen is showing (not an upgrade screen, not the city phone).
    public static bool ClickerVisible
    {
        get
        {
            GameManager game = GameManager.instance;
            if (game != null && game.MainGameCanvas != null && !game.MainGameCanvas.activeInHierarchy) return false;
            if (ProtestRound.CoversClicker) return false;
            return CityManager.Instance == null || !CityManager.Instance.IsOpen;
        }
    }

    // The flashes and frame bursts are drawn on their own canvas above everything, so they're hidden
    // while an upgrade screen (or the city) is open: they belong to the laptop screen only.
    private void LateUpdate()
    {
        if (_overlayCanvas == null) return;
        bool show = ClickerVisible;
        if (_overlayCanvas.activeSelf != show) _overlayCanvas.SetActive(show);
    }

    private void Update()
    {
        if (Tier < 0 || _wallpaper == null) return;
        float t = Time.time;

        if (_wallpaper.gameObject.activeSelf)
        {
            // Slow zoom and pan, so the normal wallpaper looks alive.
            float zoom = 1f - 0.06f * (0.5f + 0.5f * Mathf.Sin(t * 0.8f));
            Vector2 size = _wallpaperUv.size * zoom;
            Vector2 pan = new Vector2(Mathf.Sin(t * 0.5f), Mathf.Cos(t * 0.37f)) * 0.5f;
            Vector2 slack = _wallpaperUv.size - size;
            _wallpaper.uvRect = new Rect(_wallpaperUv.position + slack * 0.5f + Vector2.Scale(slack * 0.5f, pan), size);

            // From tier 2: keep switching between rainbow colors.
            _wallpaper.color = Tier >= 1 ? Color.HSVToRGB((t * 0.25f) % 1f, 0.55f, 1f) : Color.white;
        }

        if (_pigeons.gameObject.activeSelf)
        {
            for (int i = 0; i < _pigeonList.Count; i++)
            {
                float phase = t * 6f + i * 0.9f;
                _pigeonList[i].anchoredPosition = new Vector2(Mathf.Sin(phase * 0.5f) * 12f, Mathf.Abs(Mathf.Sin(phase)) * 40f);
                _pigeonList[i].localRotation = Quaternion.Euler(0, 0, Mathf.Sin(phase) * 15f);
                _pigeonList[i].localScale = new Vector3(Mathf.Sin(phase * 0.25f) >= 0 ? 1f : -1f, 1f, 1f);
            }
        }

        if (_gradient.gameObject.activeSelf)
        {
            _gradient.uvRect = new Rect(t * 0.25f, t * 0.1f, 1f, 1f);
        }

        if (_matrix.gameObject.activeSelf)
        {
            for (int i = 0; i < _matrixColumns.Count; i++)
            {
                TextMeshProUGUI col = _matrixColumns[i];
                RectTransform crt = col.rectTransform;
                Vector2 pos = crt.anchoredPosition;
                pos.y -= _matrixSpeeds[i] * Time.deltaTime;
                if (pos.y < -crt.sizeDelta.y - ((RectTransform)transform).rect.height)
                {
                    pos.y = 0f;
                    _matrixBits[i] = RandomBits(MatrixRows);
                    col.text = new string(_matrixBits[i]);
                    col.ForceMeshUpdate();
                    _matrixSpeeds[i] = Random.Range(120f, 320f);
                }

                // Flip a random 1 or 0 now and then, so the columns look alive.
                if (MatrixFlipsPerSecond > 0f)
                {
                    bool flipped = false;
                    _matrixFlipTimers[i] -= Time.deltaTime;
                    while (_matrixFlipTimers[i] <= 0f)
                    {
                        _matrixFlipTimers[i] += NextFlipDelay();
                        char[] bits = _matrixBits[i];
                        int index = Random.Range(0, MatrixRows) * 2; // bits sit at even places, new lines between
                        bits[index] = bits[index] == '0' ? '1' : '0';
                        flipped = true;
                    }
                    if (flipped)
                    {
                        col.text = new string(_matrixBits[i]);
                        col.ForceMeshUpdate();
                    }
                }
                crt.anchoredPosition = pos;
                ColorMatrixColumn(col, t * 0.3f + i / (float)_matrixColumns.Count);
            }
        }

        if (_fractal.gameObject.activeSelf)
        {
            _fractalTime += Time.deltaTime;
            if (_fractalTime >= FractalLoopSeconds) _fractalTime -= FractalLoopSeconds;
            _fractalTimer += Time.deltaTime;
            if (_fractalTimer >= 1f / 20f) // redraw 20 times a second
            {
                _fractalTimer = 0f;
                DrawMandelbrot();
            }
        }
    }

    // Colors each 1 or 0 on its own: the hue shifts a little from one character to the next,
    // and the upper half of the column fades out towards the top, like a falling trail.
    private static void ColorMatrixColumn(TextMeshProUGUI col, float hueStart)
    {
        TMP_TextInfo info = col.textInfo;
        if (info == null || info.characterCount == 0) return;
        int rows = Mathf.Max(1, info.lineCount);

        for (int c = 0; c < info.characterCount; c++)
        {
            TMP_CharacterInfo ch = info.characterInfo[c];
            if (!ch.isVisible) continue;

            float row = rows > 1 ? ch.lineNumber / (float)(rows - 1) : 1f; // 0 = top, 1 = bottom (the head)
            float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(row * 2f));
            Color32 color = Color.HSVToRGB(Mathf.Repeat(hueStart + ch.lineNumber * 0.035f, 1f), 0.8f, 1f);
            color.a = (byte)(alpha * 255f);

            Color32[] colors = info.meshInfo[ch.materialReferenceIndex].colors32;
            int v = ch.vertexIndex;
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = color;
        }
        col.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
    }

    // Zooms from the whole Mandelbrot shape into the mini copy on its antenna, over and over.
    // Near the end of each loop the picture blends back into the start, so there's no jump,
    // and the work per frame stays about the same, which keeps it cheap on phones and in the browser.
    private void DrawMandelbrot()
    {
        float loop = Mathf.Repeat(_fractalTime / Mathf.Max(0.5f, FractalLoopSeconds), 1f);
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1f - FractalCrossfade, 1f, loop));
        float hueShift = Time.time * 0.15f;

        double width = FractalStartWidth * System.Math.Pow(FractalMiniScale, loop);
        double scale = width / FractalWidth;
        double shallowScale = scale / FractalMiniScale; // the same moment one loop earlier: what we blend into
        int maxIter = 150 + (int)(250 * loop);

        for (int py = 0; py < FractalHeight; py++)
        {
            double y = py - FractalFocus.y * FractalHeight;
            for (int px = 0; px < FractalWidth; px++)
            {
                double x = px - FractalFocus.x * FractalWidth;
                Color color = MandelbrotColor(FractalFocusC + x * scale, y * scale, maxIter, hueShift);
                if (blend > 0f)
                {
                    Color start = MandelbrotColor(FractalFocusC + x * shallowScale, y * shallowScale, 150, hueShift);
                    color = Color.Lerp(color, start, blend);
                }
                _fractalPixels[py * FractalWidth + px] = color;
            }
        }

        _fractalTexture.SetPixels32(_fractalPixels);
        _fractalTexture.Apply(false);
    }

    private static Color MandelbrotColor(double cr, double ci, int maxIter, float hueShift)
    {
        // Skip the big inside parts (main cardioid and the bulb to its left) without iterating.
        double xq = cr - 0.25, ci2 = ci * ci;
        double q = xq * xq + ci2;
        if (q * (q + xq) <= 0.25 * ci2 || (cr + 1.0) * (cr + 1.0) + ci2 <= 0.0625) return Color.black;

        double zr = 0, zi = 0, r2 = 0;
        int n = 0;
        while (n < maxIter)
        {
            double tmp = zr * zr - zi * zi + cr;
            zi = 2.0 * zr * zi + ci;
            zr = tmp;
            n++;
            r2 = zr * zr + zi * zi;
            if (r2 > 65536.0) break;
        }
        if (n >= maxIter) return Color.black;

        // Smooth escape count, so the color bands blend instead of stepping.
        double nu = n + 1 - System.Math.Log(System.Math.Log(r2) * 0.5) / System.Math.Log(2.0);
        return Color.HSVToRGB(Mathf.Repeat((float)(nu / FractalColorBand) + hueShift, 1f), 0.85f, 1f);
    }

    private void OnDestroy()
    {
        if (_gradientTexture != null) Destroy(_gradientTexture);
        if (_fractalTexture != null) Destroy(_fractalTexture);
        if (_pixelated != null) RenderTexture.ReleaseTemporary(_pixelated);
        if (_capture != null) { _capture.Release(); Destroy(_capture); }
        if (_overlayCanvas != null) Destroy(_overlayCanvas);
    }
}
