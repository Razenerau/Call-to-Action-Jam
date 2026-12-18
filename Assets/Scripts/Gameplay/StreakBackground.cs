using System.Collections;
using System.Collections.Generic;
using System.Text;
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
//   tier 6 (100 keys) - rainbow Mandelbrot set, always zooming in
// Every change of screen (losing the streak too) pixelates the whole screen, flashes white
// and fades into the next screen. Turn UseTransition off to switch straight away.
public class StreakBackground : MonoBehaviour
{
    // Where the desktop sits inside the Background sprite (IMG_3285, 134 x 226 px), as fractions.
    public static readonly Vector2 DesktopMin = new Vector2(5f / 134f, 1f - 120f / 226f);
    public static readonly Vector2 DesktopMax = new Vector2(129f / 134f, 1f - 39f / 226f);

    [Tooltip("Font for the falling 1s and 0s. Leave empty to use TextMeshPro's default font.")]
    public TMP_FontAsset Font;

    [Header("Transition between streak screens")]
    [Tooltip("Pixelate the whole screen, flash white, then fade into the next streak screen.")]
    public bool UseTransition = true;
    [Tooltip("Seconds for the screen to go from sharp to fully pixelated.")]
    public float PixelateTime = 0.35f;
    [Tooltip("Size of the biggest pixels, in screen pixels.")]
    public float MaxPixelSize = 64f;
    [Tooltip("Seconds the screen stays fully white.")]
    public float FlashHoldTime = 0.06f;
    [Tooltip("Seconds for the white to fade out into the next screen.")]
    public float FadeTime = 0.45f;
    [Tooltip("Tick this if the frozen screen shows upside down during the transition.")]
    public bool FlipCapture;

    // The streak screen that is showing now.
    public int Tier { get; private set; } = -1;

    private int _targetTier = -1;
    private bool _transitioning;
    private Canvas _overlayCanvas;
    private RawImage _overlayPixels;
    private Image _overlayWhite;
    private RenderTexture _capture;
    private RenderTexture _pixelated;

    private Image _background;
    private RawImage _wallpaper;      // copy of the desktop part of the background sprite
    private RawImage _gradient;
    private Image _matrixBack;
    private RawImage _fractal;
    private RectTransform _pigeons;
    private RectTransform _matrix;
    private readonly List<RectTransform> _pigeonList = new List<RectTransform>();
    private readonly List<TextMeshProUGUI> _matrixColumns = new List<TextMeshProUGUI>();
    private readonly List<float> _matrixSpeeds = new List<float>();

    private Rect _wallpaperUv;
    private Texture2D _gradientTexture;
    private Texture2D _fractalTexture;
    private Color32[] _fractalPixels;
    private float _fractalTime;
    private float _fractalTimer;

    private const int GradientSize = 256;
    private const int FractalWidth = 120;
    private const int FractalHeight = 80;
    private const double FractalCenterX = -0.743643887037151;
    private const double FractalCenterY = 0.131825904205330;

    // Creates the layer as the first child of the Background image so the window, keys and NPCs stay on top.
    public static StreakBackground Create(Image background)
    {
        var go = new GameObject("Streak Background (placeholder)", typeof(RectTransform));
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
        _fractal.gameObject.SetActive(tier >= 5);
        if (tier >= 5) _fractalTime = 0f;
    }

    // Pixelates a still of the whole screen, flashes white, switches the streak screen behind the white,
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

            _overlayCanvas.gameObject.SetActive(true);
            _overlayPixels.gameObject.SetActive(captured);
            _overlayWhite.color = new Color(1f, 1f, 1f, 0f);

            // Sharp to blocky, with the white creeping in towards the end.
            for (float t = 0f; t < PixelateTime; t += Time.unscaledDeltaTime)
            {
                float k = t / PixelateTime;
                if (captured) Pixelate(Mathf.Lerp(1f, MaxPixelSize, k * k));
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
            _overlayCanvas.gameObject.SetActive(false);
        }

        _transitioning = false;
    }

    // A separate overlay canvas drawn above everything. It doesn't block clicks or taps.
    private void EnsureOverlay()
    {
        if (_overlayCanvas != null) return;
        var go = new GameObject("Streak Transition (placeholder)", typeof(RectTransform));
        _overlayCanvas = go.AddComponent<Canvas>();
        _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        _overlayCanvas.sortingOrder = 1000;

        _overlayPixels = new GameObject("Pixelated Screen", typeof(RectTransform)).AddComponent<RawImage>();
        _overlayPixels.transform.SetParent(go.transform, false);
        Stretch(_overlayPixels.rectTransform);
        _overlayPixels.raycastTarget = false;

        _overlayWhite = new GameObject("White Flash", typeof(RectTransform)).AddComponent<Image>();
        _overlayWhite.transform.SetParent(go.transform, false);
        Stretch(_overlayWhite.rectTransform);
        _overlayWhite.raycastTarget = false;

        go.SetActive(false);
    }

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

        // On DirectX, Metal and Vulkan the capture comes out upside down.
        bool flip = SystemInfo.graphicsUVStartsAtTop != FlipCapture;
        _overlayPixels.uvRect = flip ? new Rect(0f, 1f, 1f, -1f) : new Rect(0f, 0f, 1f, 1f);
        return true;
    }

    // Shrinks the still to blocks of the given size and shows it with hard pixel edges.
    private void Pixelate(float pixelSize)
    {
        int w = Mathf.Max(1, Mathf.RoundToInt(_capture.width / pixelSize));
        int h = Mathf.Max(1, Mathf.RoundToInt(_capture.height / pixelSize));
        if (_pixelated == null || _pixelated.width != w || _pixelated.height != h)
        {
            if (_pixelated != null) RenderTexture.ReleaseTemporary(_pixelated);
            _pixelated = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            _pixelated.filterMode = FilterMode.Point;
        }
        Graphics.Blit(_capture, _pixelated);
        _overlayPixels.texture = _pixelated;
    }

    private void OnDisable()
    {
        // A transition cut short: don't leave the screen white.
        if (!_transitioning) return;
        StopAllCoroutines();
        _transitioning = false;
        if (_overlayCanvas != null) _overlayCanvas.gameObject.SetActive(false);
        if (_targetTier >= 0 && _wallpaper != null) ApplyTier(_targetTier);
    }

    private void EnsureBuilt()
    {
        if (_wallpaper != null) return;
        var rt = (RectTransform)transform;

        // Tiers 1-3: the desktop part of the existing background sprite, animated.
        _wallpaper = AddRaw("Animated Wallpaper");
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
        _gradient = AddRaw("Rainbow Gradient");
        _gradient.texture = _gradientTexture;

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
            text.text = RandomBits(22);
            crt.anchoredPosition = new Vector2(0, Random.Range(-900f, 0f));
            _matrixColumns.Add(text);
            _matrixSpeeds.Add(Random.Range(120f, 320f));
        }

        // Tier 6: Mandelbrot zoom.
        _fractalTexture = new Texture2D(FractalWidth, FractalHeight, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            name = "Mandelbrot"
        };
        _fractalPixels = new Color32[FractalWidth * FractalHeight];
        _fractal = AddRaw("Mandelbrot");
        _fractal.texture = _fractalTexture;

        _wallpaper.gameObject.SetActive(false);
        _pigeons.gameObject.SetActive(false);
        _gradient.gameObject.SetActive(false);
        _matrixBack.gameObject.SetActive(false);
        _matrix.gameObject.SetActive(false);
        _fractal.gameObject.SetActive(false);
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

    private static string RandomBits(int count)
    {
        var sb = new StringBuilder(count * 2);
        for (int i = 0; i < count; i++)
        {
            sb.Append(Random.value < 0.5f ? '0' : '1');
            if (i < count - 1) sb.Append('\n');
        }
        return sb.ToString();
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
                    col.text = RandomBits(22);
                    _matrixSpeeds[i] = Random.Range(120f, 320f);
                }
                crt.anchoredPosition = pos;
                col.color = Color.HSVToRGB((t * 0.3f + i / (float)_matrixColumns.Count) % 1f, 0.8f, 1f);
            }
        }

        if (_fractal.gameObject.activeSelf)
        {
            _fractalTime += Time.deltaTime;
            _fractalTimer += Time.deltaTime;
            if (_fractalTimer >= 1f / 20f) // redraw 20 times a second
            {
                _fractalTimer = 0f;
                DrawMandelbrot();
            }
        }
    }

    private void DrawMandelbrot()
    {
        // Zoom in exponentially; start over before doubles run out of precision.
        double zoom = System.Math.Exp(_fractalTime * 0.45);
        if (zoom > 1e11)
        {
            _fractalTime = 0f;
            zoom = 1.0;
        }

        double scale = 3.0 / (FractalWidth * zoom);
        int maxIter = 60 + (int)(25 * System.Math.Log10(zoom));
        float hueShift = Time.time * 0.15f;

        for (int py = 0; py < FractalHeight; py++)
        {
            double ci = FractalCenterY + (py - FractalHeight * 0.5) * scale;
            for (int px = 0; px < FractalWidth; px++)
            {
                double cr = FractalCenterX + (px - FractalWidth * 0.5) * scale;
                double zr = 0, zi = 0;
                int n = 0;
                while (n < maxIter && zr * zr + zi * zi < 4.0)
                {
                    double tmp = zr * zr - zi * zi + cr;
                    zi = 2.0 * zr * zi + ci;
                    zr = tmp;
                    n++;
                }

                Color32 c;
                if (n >= maxIter)
                {
                    c = new Color32(0, 0, 0, 255);
                }
                else
                {
                    Color rgb = Color.HSVToRGB((n / 40f + hueShift) % 1f, 0.85f, 1f);
                    c = rgb;
                }
                _fractalPixels[py * FractalWidth + px] = c;
            }
        }

        _fractalTexture.SetPixels32(_fractalPixels);
        _fractalTexture.Apply(false);
    }

    private void OnDestroy()
    {
        if (_gradientTexture != null) Destroy(_gradientTexture);
        if (_fractalTexture != null) Destroy(_fractalTexture);
        if (_pixelated != null) RenderTexture.ReleaseTemporary(_pixelated);
        if (_capture != null) { _capture.Release(); Destroy(_capture); }
        if (_overlayCanvas != null) Destroy(_overlayCanvas.gameObject);
    }
}
