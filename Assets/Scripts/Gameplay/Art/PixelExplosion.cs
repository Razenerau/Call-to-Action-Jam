using UnityEngine;
using UnityEngine.UI;

// An explosion drawn as pixel art, frame by frame: a flash, a fireball that burns from white to red and
// breaks up into smoke, a shock ring, sparks and bits of debris flying off. Every pixel is the same size as
// the street's pixels (or what the caller asks for), and it fades by dissolving pixel by pixel, never by going
// see-through. The settings are on the prefab Art/Explosion. To use your own animation instead, put its
// frames in Frames: they play in place of the drawn one, stretched over the explosion's area.
[RequireComponent(typeof(RectTransform))]
public class PixelExplosion : MonoBehaviour
{
    [Header("Your own art (optional)")]
    [Tooltip("Frames of your own explosion. When there are any, they play instead of the drawn pixel explosion.")]
    public Sprite[] Frames = new Sprite[0];
    public float FramesPerSecond = 16f;

    [Header("The drawn pixel explosion")]
    [Tooltip("How long it lasts.")]
    public float Seconds = 0.8f;
    [Tooltip("The fire from its hot middle out (white, yellow, orange, red...).")]
    public Color[] Fire =
    {
        new Color(1f, 1f, 0.92f), new Color(1f, 0.92f, 0.35f), new Color(1f, 0.6f, 0.12f), new Color(0.9f, 0.25f, 0.08f), new Color(0.55f, 0.12f, 0.06f)
    };
    public Color Smoke = new Color(0.28f, 0.26f, 0.25f);
    public Color Ring = new Color(1f, 0.95f, 0.75f);
    public Color SparkColor = new Color(1f, 0.9f, 0.45f);
    public int Sparks = 18;
    public int DebrisBits = 12;
    [Tooltip("Debris colors when the game doesn't say (a gravestone sends grey stone, a car dark metal).")]
    public Color[] DebrisColors = { new Color(0.45f, 0.45f, 0.48f), new Color(0.3f, 0.3f, 0.32f) };
    [Tooltip("How far out the area goes, as a share of the blast radius (room for the debris).")]
    public float Room = 1.5f;

    private struct Particle
    {
        public Vector2 Pos, Vel;
        public float Age, Life;
        public int Kind;     // 0 spark, 1 debris, 2 smoke
        public Color32 Color;
        public int Size;
    }

    private static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

    private RawImage _raw;
    private Image _image;
    private Texture2D _tex;
    private Color32[] _px;
    private int _n;
    private float _r;          // blast radius in pixels
    private float _age;
    private Particle[] _parts;
    private float[] _edge;     // the fireball's ragged edge, by angle
    private Color32[] _fire;
    private Color[] _debris;

    // An explosion at `position` in parent (anchored at `anchor` of the parent), `radius` canvas units across
    // its fireball, made of pixels `pixelSize` canvas units big. debris: the color of the bits it throws.
    public static PixelExplosion Spawn(Transform parent, Vector2 position, Vector2 anchor, float radius, float pixelSize, params Color[] debris)
    {
        PixelExplosion fx = ArtLibrary.Make(ArtLibrary.Explosion, parent, p =>
        {
            var go = new GameObject(ArtLibrary.Explosion, typeof(RectTransform));
            go.transform.SetParent(p, false);
            return go.AddComponent<PixelExplosion>();
        });
        var rt = (RectTransform)fx.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = position;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;
        rt.SetAsLastSibling();
        fx.Begin(radius, Mathf.Max(0.01f, pixelSize), debris);
        return fx;
    }

    private void Begin(float radius, float pixelSize, Color[] debris)
    {
        var rt = (RectTransform)transform;
        float extent = radius * Mathf.Max(1f, Room);
        _n = Mathf.Clamp(Mathf.CeilToInt(2f * extent / pixelSize), 8, 192);
        rt.sizeDelta = Vector2.one * _n * pixelSize;
        _r = radius / pixelSize;
        _debris = debris != null && debris.Length > 0 ? debris : DebrisColors;

        if (Frames != null && Frames.Length > 0)
        {
            _image = GetComponent<Image>();
            if (_image == null) _image = gameObject.AddComponent<Image>();
            _image.raycastTarget = false;
            _image.preserveAspect = true;
            _image.sprite = Frames[0];
            return;
        }

        _raw = GetComponent<RawImage>();
        if (_raw == null) _raw = gameObject.AddComponent<RawImage>();
        if (_raw == null) { Destroy(gameObject); return; }   // something else draws on this object
        _raw.raycastTarget = false;
        _tex = new Texture2D(_n, _n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Explosion" };
        _px = new Color32[_n * _n];
        _raw.texture = _tex;
        _fire = new Color32[Fire.Length];
        for (int i = 0; i < Fire.Length; i++) _fire[i] = Fire[i];

        _edge = new float[12];
        for (int i = 0; i < _edge.Length; i++) _edge[i] = Random.Range(-0.18f, 0.18f);

        int sparks = Mathf.Max(0, Sparks), bits = Mathf.Max(0, DebrisBits), smoke = 7;
        _parts = new Particle[sparks + bits + smoke];
        int k = 0;
        float s = Mathf.Max(0.1f, Seconds);
        for (int i = 0; i < sparks; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            _parts[k++] = new Particle { Pos = dir * _r * 0.2f, Vel = dir * _r * Random.Range(2.2f, 3.6f) / s, Life = s * Random.Range(0.3f, 0.6f), Kind = 0, Color = SparkColor, Size = 1 };
        }
        for (int i = 0; i < bits; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            Color c = _debris[Random.Range(0, _debris.Length)];
            _parts[k++] = new Particle
            {
                Pos = dir * _r * 0.25f, Vel = (dir * Random.Range(1.3f, 2.2f) + Vector2.up * 1.2f) * _r / s,
                Life = s * Random.Range(0.6f, 0.95f), Kind = 1, Color = c, Size = Random.value < 0.5f ? 2 : 1
            };
        }
        for (int i = 0; i < smoke; i++)
        {
            Vector2 at = Random.insideUnitCircle * _r * 0.55f;
            _parts[k++] = new Particle { Pos = at, Vel = (Vector2.up * 0.5f + at.normalized * 0.25f) * _r / s, Life = s * Random.Range(0.75f, 1f), Kind = 2, Color = Smoke, Size = 0 };
        }
        Draw();
    }

    private void Update()
    {
        _age += Time.deltaTime;
        if (_image != null)
        {
            int frame = Mathf.FloorToInt(_age * Mathf.Max(1f, FramesPerSecond));
            if (frame >= Frames.Length) { Destroy(gameObject); return; }
            _image.sprite = Frames[frame];
            return;
        }
        if (_raw == null) return;
        if (_age >= Seconds) { Destroy(gameObject); return; }
        float dt = Time.deltaTime;
        for (int i = 0; i < _parts.Length; i++)
        {
            ref Particle p = ref _parts[i];
            p.Age += dt;
            if (p.Kind == 1) p.Vel += Vector2.down * _r * 7f / Mathf.Max(0.1f, Seconds) * dt;   // debris falls back
            if (p.Kind == 0) p.Vel *= 1f - 2.5f * dt;                                               // sparks slow down
            p.Pos += p.Vel * dt;
        }
        Draw();
    }

    private void OnDestroy()
    {
        if (_tex != null) Destroy(_tex);
    }

    // One frame: smoke, ring, fireball, debris and sparks, from the back to the front.
    private void Draw()
    {
        System.Array.Clear(_px, 0, _px.Length);
        float u = Mathf.Clamp01(_age / Mathf.Max(0.1f, Seconds));
        float c = _n * 0.5f;

        // Smoke puffs grow and dissolve.
        foreach (Particle p in _parts)
        {
            if (p.Kind != 2 || p.Age > p.Life || u < 0.15f) continue;
            float t = p.Age / p.Life;
            float rad = _r * (0.18f + 0.3f * t);
            DrawBlob(c + p.Pos.x, c + p.Pos.y, rad, p.Color, 1f - t);
        }

        // The shock ring, early on.
        if (u < 0.35f)
        {
            float t = u / 0.35f, rr = _r * (0.4f + 0.9f * t);
            Color32 ring = Ring;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c - rr - 1)), x1 = Mathf.Min(_n - 1, Mathf.CeilToInt(c + rr + 1));
            for (int y = x0; y <= x1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c));
                    if (Mathf.Abs(d - rr) < 0.75f && Shows(x, y, 1f - t)) _px[y * _n + x] = ring;
                }
        }

        // The fireball: grows fast, then cools from the outside in and breaks up.
        float grow = Mathf.Clamp01(u / 0.2f);
        float size = _r * (1f - (1f - grow) * (1f - grow)) * (1f - Mathf.Max(0f, u - 0.45f) * 0.6f);
        float heat = Mathf.Clamp01(1.15f - u * 1.35f);
        if (size > 0.5f && heat > 0f)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(c - size * 1.25f)), x1 = Mathf.Min(_n - 1, Mathf.CeilToInt(c + size * 1.25f));
            for (int y = x0; y <= x1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - c, dy = y + 0.5f - c;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / size;
                    float a = (Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 1f) * _edge.Length;
                    int i0 = (int)a % _edge.Length, i1 = (i0 + 1) % _edge.Length;
                    float edge = 1f + Mathf.Lerp(_edge[i0], _edge[i1], a - Mathf.Floor(a)) + Mathf.Sin(u * 20f + a) * 0.05f;
                    if (d > edge) continue;
                    float v = d / edge * 0.8f + (1f - heat) * 0.9f;
                    int band = Mathf.Clamp(Mathf.FloorToInt(v * _fire.Length), 0, _fire.Length);
                    if (band >= _fire.Length) { if (Shows(x, y, heat)) _px[y * _n + x] = (Color32)Smoke; continue; }
                    if (heat < 0.6f && !Shows(x, y, heat / 0.6f + (1f - d) * 0.3f)) continue;
                    _px[y * _n + x] = _fire[band];
                }
        }

        // Debris and sparks on top.
        foreach (Particle p in _parts)
        {
            if (p.Kind == 2 || p.Age > p.Life) continue;
            float left = 1f - p.Age / p.Life;
            int x = Mathf.FloorToInt(c + p.Pos.x), y = Mathf.FloorToInt(c + p.Pos.y);
            for (int yy = 0; yy < Mathf.Max(1, p.Size); yy++)
                for (int xx = 0; xx < Mathf.Max(1, p.Size); xx++)
                    if (Shows(x + xx, y + yy, p.Kind == 0 ? left * 1.5f : left * 2f)) Set(x + xx, y + yy, p.Color);
            if (p.Kind == 0 && left > 0.5f)   // a short trail behind each spark
            {
                Vector2 back = -p.Vel.normalized;
                Set(Mathf.FloorToInt(c + p.Pos.x + back.x), Mathf.FloorToInt(c + p.Pos.y + back.y), _fire.Length > 2 ? _fire[2] : p.Color);
            }
        }

        _tex.SetPixels32(_px);
        _tex.Apply(false);
    }

    private void DrawBlob(float cx, float cy, float r, Color32 color, float amount)
    {
        int x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(_n - 1, Mathf.CeilToInt(cx + r));
        int y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r)), y1 = Mathf.Min(_n - 1, Mathf.CeilToInt(cy + r));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                if (dx * dx + dy * dy <= r * r && Shows(x, y, amount)) _px[y * _n + x] = color;
            }
    }

    // Ordered dithering: at `amount` 1 every pixel shows, at 0.5 every other one, at 0 none.
    private static bool Shows(int x, int y, float amount) => amount > 0f && (Bayer[(x & 3) + (y & 3) * 4] + 0.5f) / 16f < amount;

    private void Set(int x, int y, Color32 color)
    {
        if (x < 0 || y < 0 || x >= _n || y >= _n) return;
        _px[y * _n + x] = color;
    }
}
