using System;
using UnityEngine;
using UnityEngine.UI;

// Simple shapes drawn in code so the game can show placeholder art (squares, circles, rings,
// triangles) without any image files. The designer's art replaces these later.
public static class PlaceholderShapes
{
    private const int Size = 64;

    private static Sprite _square;
    private static Sprite _circle;
    private static Sprite _ring;
    private static Sprite _triangle;
    private static Sprite _rounded;

    // A square with round corners that stretches without bending them (Image.Type.Sliced).
    // Image.pixelsPerUnitMultiplier sets the corner size: corners are RoundedCorner / multiplier units.
    public const float RoundedCorner = 24f;
    public static Sprite RoundedSquare => _rounded ??= Make((x, y) =>
    {
        float r = RoundedCorner / Size;
        float dx = Mathf.Max(r - x, 0f, x - (1f - r)), dy = Mathf.Max(r - y, 0f, y - (1f - r));
        return Edge(r - Mathf.Sqrt(dx * dx + dy * dy));
    }, RoundedCorner);

    public static Sprite Square => _square ??= Make((x, y) => 1f);

    public static Sprite Circle => _circle ??= Make((x, y) =>
        Edge(0.5f - Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f))));

    public static Sprite Ring => _ring ??= Make((x, y) =>
    {
        float d = Vector2.Distance(new Vector2(x, y), new Vector2(0.5f, 0.5f));
        return Mathf.Min(Edge(0.5f - d), Edge(d - 0.40f));
    });

    // Points to the right.
    public static Sprite Triangle => _triangle ??= Make((x, y) =>
        Edge(Mathf.Min(x, 0.5f * (1f - x) - Mathf.Abs(y - 0.5f))));

    // A blocky pixel-art circle (16 pixels across, no soft edge, sharp when stretched), for craters and scorch marks.
    private static Sprite _pixelCircle;
    public static Sprite PixelCircle
    {
        get
        {
            if (_pixelCircle != null) return _pixelCircle;
            const int n = 16;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Pixel Circle" };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x + 0.5f - n * 0.5f, dy = y + 0.5f - n * 0.5f;
                    pixels[y * n + x] = new Color32(255, 255, 255, (byte)(dx * dx + dy * dy <= n * n * 0.25f ? 255 : 0));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            _pixelCircle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return _pixelCircle;
        }
    }

    // Blocky pixel-art discs and rings of any size (n pixels across, white, sharp when stretched), made once each.
    // A ring is `thickness` pixels wide.
    private static readonly System.Collections.Generic.Dictionary<string, Sprite> _pixelShapes =
        new System.Collections.Generic.Dictionary<string, Sprite>();

    public static Sprite PixelDisc(int n) => PixelShape($"Pixel Disc {n}", n, 0);
    public static Sprite PixelRing(int n, int thickness) => PixelShape($"Pixel Ring {n}-{thickness}", n, thickness);

    private static Sprite PixelShape(string name, int n, int thickness)
    {
        if (_pixelShapes.TryGetValue(name, out Sprite made) && made != null) return made;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };
        var pixels = new Color32[n * n];
        float outer = n * 0.5f, inner = thickness > 0 ? outer - thickness : -1f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - outer, dy = y + 0.5f - outer, d = Mathf.Sqrt(dx * dx + dy * dy);
                bool on = d <= outer && d > inner;
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(on ? 255 : 0));
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        made = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        made.name = name;
        _pixelShapes[name] = made;
        return made;
    }

    // Pixel art from rows of characters (top row first): '.' is clear, 'x' is gray, anything else white. Tint it with
    // the Image's color. Made once per name, sharp when stretched.
    public static Sprite PixelArt(string name, string[] rows)
    {
        if (_pixelShapes.TryGetValue(name, out Sprite made) && made != null) return made;
        int h = rows.Length, w = 0;
        foreach (string r in rows) w = Mathf.Max(w, r.Length);
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = name };
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = x < rows[y].Length ? rows[y][x] : '.';
                byte v = (byte)(c == 'x' ? 150 : 255);
                pixels[(h - 1 - y) * w + x] = c == '.' ? new Color32(0, 0, 0, 0) : new Color32(v, v, v, 255);
            }
        tex.SetPixels32(pixels);
        tex.Apply();
        made = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        made.name = name;
        _pixelShapes[name] = made;
        return made;
    }

    // Soft edge, roughly one texel wide.
    private static float Edge(float signedDistance) => Mathf.Clamp01(signedDistance * Size + 0.5f);

    private static Sprite Make(Func<float, float, float> alpha, float border = 0f)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            name = "Placeholder Shape"
        };
        var pixels = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                float a = alpha((x + 0.5f) / Size, (y + 0.5f) / Size);
                pixels[y * Size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one * border);
    }

    // Adds a UI Image child with the given shape. Placeholder images never block clicks.
    public static Image AddImage(Transform parent, string name, Sprite sprite, Color color, Vector2 size, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
        var image = go.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, c.a);

    public static RectTransform AddEmpty(Transform parent, string name, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = position;
        return rt;
    }

    // A pigeon made of circles and a triangle, facing right. Size is the body diameter.
    public static RectTransform BuildPigeon(Transform parent, string name, float size, Vector2 position)
    {
        RectTransform root = AddEmpty(parent, name, position);
        var grey = new Color(0.55f, 0.58f, 0.62f);
        AddImage(root, "Tail", Triangle, Shade(grey, 0.85f), new Vector2(size * 0.5f, size * 0.45f), new Vector2(-size * 0.55f, -size * 0.05f))
            .rectTransform.localRotation = Quaternion.Euler(0, 0, 180);
        AddImage(root, "Body", Circle, grey, new Vector2(size, size * 0.8f), Vector2.zero);
        AddImage(root, "Wing", Circle, Shade(grey, 0.8f), new Vector2(size * 0.55f, size * 0.35f), new Vector2(-size * 0.08f, -size * 0.02f));
        AddImage(root, "Head", Circle, new Color(0.4f, 0.45f, 0.5f), new Vector2(size * 0.5f, size * 0.5f), new Vector2(size * 0.35f, size * 0.38f));
        AddImage(root, "Neck", Circle, new Color(0.35f, 0.6f, 0.45f), new Vector2(size * 0.32f, size * 0.22f), new Vector2(size * 0.3f, size * 0.15f));
        AddImage(root, "Eye", Circle, new Color(1f, 0.75f, 0.1f), new Vector2(size * 0.16f, size * 0.16f), new Vector2(size * 0.42f, size * 0.45f));
        AddImage(root, "Pupil", Circle, Color.black, new Vector2(size * 0.07f, size * 0.07f), new Vector2(size * 0.43f, size * 0.45f));
        AddImage(root, "Beak", Triangle, new Color(0.95f, 0.6f, 0.2f), new Vector2(size * 0.22f, size * 0.14f), new Vector2(size * 0.66f, size * 0.36f));
        AddImage(root, "Leg L", Square, new Color(0.85f, 0.4f, 0.35f), new Vector2(size * 0.05f, size * 0.2f), new Vector2(-size * 0.08f, -size * 0.45f));
        AddImage(root, "Leg R", Square, new Color(0.85f, 0.4f, 0.35f), new Vector2(size * 0.05f, size * 0.2f), new Vector2(size * 0.08f, -size * 0.45f));
        return root;
    }
}
