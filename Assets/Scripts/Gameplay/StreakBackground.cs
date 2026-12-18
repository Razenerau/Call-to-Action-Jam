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
//   tier 6 (100 keys) - rainbow Mandelbrot set, zooming in forever (a seamless loop)
// Every change of screen (losing the streak too) pixelates the monitor screen, flashes it white
// and fades into the next screen. Turn UseTransition off to switch straight away.
public class StreakBackground : MonoBehaviour
{
    // Where the desktop sits inside the Background sprite (IMG_3285, 134 x 226 px), as fractions.
    public static readonly Vector2 DesktopMin = new Vector2(5f / 134f, 1f - 120f / 226f);
    public static readonly Vector2 DesktopMax = new Vector2(129f / 134f, 1f - 39f / 226f);

    [Tooltip("Font for the falling 1s and 0s. Leave empty to use TextMeshPro's default font.")]
    public TMP_FontAsset Font;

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

    // The streak screen that is showing now.
    public int Tier { get; private set; } = -1;

    private int _targetTier = -1;
    private bool _transitioning;
    private RectTransform _overlay;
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
    private const int MatrixRows = 22;
    private const int FractalWidth = 120;
    private const int FractalHeight = 80;
    private const double FractalCenterX = 0.0;  // c = i
    private const double FractalCenterY = 1.0;
    private const double FractalRepeatZoom = 5.656854249492381;          // |4 + 4i|
    private const double FractalRepeatTurn = System.Math.PI / 4.0;        // 45 degrees
    private const double FractalLoopStart = 3.0;                          // loop once 5.66^3 = 181x deep
    private const double FractalLoopsPerSecond = 0.26;
    private const double FractalColorBand = 6.0;
    private const int FractalMaxIterations = 250;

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
        if (tier == 4) foreach (TextMeshProUGUI col in _matrixColumns) col.ForceMeshUpdate();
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

            _overlay.SetAsLastSibling();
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

    // The effect lives inside the monitor screen, on top of the streak screens but under the
    // letter window, keys and NPCs, so the game stays readable while it plays.
    private void EnsureOverlay()
    {
        if (_overlay != null) return;
        _overlay = PlaceholderShapes.AddEmpty(transform, "Streak Transition", Vector2.zero);
        Stretch(_overlay);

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

        // Find the monitor screen's rectangle on the screen.
        var corners = new Vector3[4];
        ((RectTransform)transform).GetWorldCorners(corners);
        Canvas canvas = GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
        Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
        _cropPixels = new Vector2(Mathf.Max(1f, b.x - a.x), Mathf.Max(1f, b.y - a.y));
        _cropMin = new Vector2(a.x / w, a.y / h);
        _cropSize = new Vector2(_cropPixels.x / w, _cropPixels.y / h);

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
            text.text = RandomBits(MatrixRows);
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
                    col.text = RandomBits(MatrixRows);
                    col.ForceMeshUpdate();
                    _matrixSpeeds[i] = Random.Range(120f, 320f);
                }
                crt.anchoredPosition = pos;
                ColorMatrixColumn(col, t * 0.3f + i / (float)_matrixColumns.Count);
            }
        }

        if (_fractal.gameObject.activeSelf)
        {
            _fractalTime += Time.deltaTime;
            // Once looping, keep the clock small so it never loses precision.
            if (_fractalTime * FractalLoopsPerSecond > FractalLoopStart + 1.0)
                _fractalTime -= (float)(1.0 / FractalLoopsPerSecond);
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

    // Zooms towards c = i, a point where the Mandelbrot set repeats itself: zooming in 5.66x and
    // turning 45 degrees gives (almost exactly) the same picture again. So after a short zoom in from
    // the whole set, the picture loops forever with no seam and the work per frame stays the same,
    // which keeps it cheap on phones and in the browser.
    private void DrawMandelbrot()
    {
        double s = _fractalTime * FractalLoopsPerSecond;          // how many "repeats" deep we are

        double zoom = System.Math.Pow(FractalRepeatZoom, s);
        double angle = -FractalRepeatTurn * s;
        double cos = System.Math.Cos(angle), sin = System.Math.Sin(angle);
        double scale = 3.0 / (FractalWidth * zoom);
        // Each repeat takes 2 more steps to escape, so shift the colors back to match.
        float hueShift = (float)(-2.0 * s / FractalColorBand) + Time.time * 0.15f;

        for (int py = 0; py < FractalHeight; py++)
        {
            double y = (py - FractalHeight * 0.5) * scale;
            for (int px = 0; px < FractalWidth; px++)
            {
                double x = (px - FractalWidth * 0.5) * scale;
                double cr = FractalCenterX + x * cos - y * sin;
                double ci = FractalCenterY + x * sin + y * cos;
                double zr = 0, zi = 0, r2 = 0;
                int n = 0;
                while (n < FractalMaxIterations)
                {
                    double tmp = zr * zr - zi * zi + cr;
                    zi = 2.0 * zr * zi + ci;
                    zr = tmp;
                    n++;
                    r2 = zr * zr + zi * zi;
                    if (r2 > 65536.0) break;
                }

                Color32 c;
                if (n >= FractalMaxIterations)
                {
                    c = new Color32(0, 0, 0, 255);
                }
                else
                {
                    // Smooth escape count, so the color bands blend instead of stepping.
                    double nu = n + 1 - System.Math.Log(System.Math.Log(r2) * 0.5) / System.Math.Log(2.0);
                    c = Color.HSVToRGB(Mathf.Repeat((float)(nu / FractalColorBand) + hueShift, 1f), 0.85f, 1f);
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
    }
}
