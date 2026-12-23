using TMPro;
using UnityEngine;

// A power-up a killed human drops (prefabs Art/Power-up Speed, Tap To Kill, Data x2 and Kill Data x3).
// Drawn at 100 units per meter, standing at (0, 0). The game bobs the Float part up and down and pulses
// the Glow; either can be left empty.
public class PowerUpArt : MonoBehaviour
{
    [Tooltip("Bobs up and down.")]
    public RectTransform Float;
    [Tooltip("Grows and shrinks.")]
    public RectTransform Glow;

    public static PowerUpArt Build(Transform parent, BoostType type, TMP_FontAsset font)
    {
        RectTransform root = ArtLibrary.Root(parent, ArtLibrary.PowerUps[(int)type]);
        PowerUpArt art = root.gameObject.AddComponent<PowerUpArt>();
        Color c = Boosts.Colors[(int)type];
        ArtLibrary.Part(root, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.3f), new Vector2(0.6f, 0.2f), new Vector2(0f, 0.08f));
        RectTransform floaty = art.Float = ArtLibrary.Group(root, "Float", Vector2.zero);
        art.Glow = ArtLibrary.Part(floaty, "Glow", PlaceholderShapes.Circle, new Color(c.r, c.g, c.b, 0.35f), new Vector2(0.95f, 0.95f), new Vector2(0f, 0.6f));
        ArtLibrary.Part(floaty, "Coin", PlaceholderShapes.Circle, c, new Vector2(0.62f, 0.62f), new Vector2(0f, 0.6f));
        ArtLibrary.Part(floaty, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(0.62f, 0.62f), new Vector2(0f, 0.6f));
        RectTransform tr = ArtLibrary.Group(floaty, "Icon", new Vector2(0f, 0.6f));
        tr.sizeDelta = new Vector2(0.55f, 0.4f) * ArtLibrary.UnitsPerMeter;
        var text = tr.gameObject.AddComponent<TextMeshProUGUI>();
        if (font != null) text.font = font;
        text.text = Boosts.Icons[(int)type];
        text.color = new Color(0.1f, 0.1f, 0.12f);
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 4f;
        text.fontSizeMax = 0.3f * ArtLibrary.UnitsPerMeter;
        text.raycastTarget = false;
        return art;
    }
}
