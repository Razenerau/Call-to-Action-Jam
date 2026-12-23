using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Where the game finds the art of the things in the city: one prefab per thing in Assets/Resources/Art
// (Human, Protester, Player Pigeon, Car, Tree, Gravestone, Crater, the power-ups, the kill items, Explosion...).
// To use your own art, open the prefab and change the sprites of its images (or add your own images).
// If a prefab isn't there, the placeholder shapes are drawn in code instead, the same as the prefab.
// AI Takeover > Make art prefabs saves the placeholders as prefabs (only the ones that are missing).
//
// Street art is drawn at 100 units per meter (a human is about 170 units tall) and scaled to the street's zoom.
// Kill item art is in canvas units, the size it has on the clicker screen.
public static class ArtLibrary
{
    public const string Folder = "Art";                 // under a Resources folder
    public const string AssetFolder = "Assets/Resources/Art";
    public const float UnitsPerMeter = 100f;            // street art prefabs are drawn at this size

    public const string Human = "Human";
    public const string Protester = "Protester";
    public const string PlayerPigeon = "Player Pigeon";
    public const string Car = "Car";
    public const string Tree = "Tree";
    public const string Gravestone = "Gravestone";
    public const string Crater = "Crater";
    public const string BurntPatch = "Burnt Patch";
    public const string Explosion = "Explosion";
    public static readonly string[] PowerUps = { "Power-up Speed", "Power-up Tap To Kill", "Power-up Data x2", "Power-up Kill Data x3" };
    public static readonly string[] KillItems = { "Kill Item Pigeon", "Kill Item Trash Can", "Kill Item Manhole", "Kill Item Water", "Kill Item Vehicle" };

    private static readonly Dictionary<string, GameObject> Loaded = new Dictionary<string, GameObject>();

    // The prefab with this name, or null when there's none.
    public static GameObject Prefab(string name)
    {
        if (Loaded.TryGetValue(name, out GameObject prefab)) return prefab;
        prefab = Resources.Load<GameObject>(Folder + "/" + name);
        Loaded[name] = prefab;
        return prefab;
    }

    // A copy of the prefab under parent, or the placeholder made by `placeholder` when there's no prefab.
    // Either way it carries a T (added if the prefab doesn't have one).
    public static T Make<T>(string name, Transform parent, System.Func<Transform, T> placeholder) where T : Component
    {
        GameObject prefab = Prefab(name);
        if (prefab == null) return placeholder(parent);
        GameObject go = Object.Instantiate(prefab, parent, false);
        go.name = name;
        T art = go.GetComponent<T>();
        return art != null ? art : go.AddComponent<T>();
    }

    // Puts a piece of street art at the bottom middle (or the middle) of its parent, at the street's zoom.
    public static void Fit(Transform art, float streetUnitsPerMeter, bool centered = false)
    {
        var rt = art as RectTransform;
        if (rt == null) return;
        Vector2 anchor = centered ? new Vector2(0.5f, 0.5f) : new Vector2(0.5f, 0f);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.anchoredPosition = Vector2.zero;
        rt.localScale = Vector3.one * (streetUnitsPerMeter / UnitsPerMeter);
    }

    #region Building placeholders (at 100 units per meter)

    // An empty art root: its own (0, 0) is where it stands.
    public static RectTransform Root(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    // An image part, sized and placed in meters from its parent's bottom middle.
    public static RectTransform Part(Transform parent, string name, Sprite sprite, Color color, Vector2 sizeMeters, Vector2 posMeters,
        bool bottomPivot = false, bool topPivot = false)
    {
        Image img = PlaceholderShapes.AddImage(parent, name, sprite, color, sizeMeters * UnitsPerMeter, Vector2.zero);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        if (bottomPivot) rt.pivot = new Vector2(0.5f, 0f);
        if (topPivot) rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = posMeters * UnitsPerMeter;
        return rt;
    }

    // An empty group, placed in meters.
    public static RectTransform Group(Transform parent, string name, Vector2 posMeters)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.sizeDelta = Vector2.zero;
        rt.anchoredPosition = posMeters * UnitsPerMeter;
        return rt;
    }

    // A pixel-art picture as a sprite (point filtered, so the pixels stay sharp). Pixels of `clear` are see-through.
    public static Sprite PixelSprite(string name, uint[] pixels, int width, int height, uint clear)
    {
        var colors = new Color32[width * height];
        for (int i = 0; i < colors.Length; i++)
        {
            uint c = pixels[i];
            colors[i] = c == clear ? new Color32(0, 0, 0, 0) : new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        }
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = name
        };
        tex.SetPixels32(colors);
        tex.Apply(false);
        return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
    }

    #endregion
}
