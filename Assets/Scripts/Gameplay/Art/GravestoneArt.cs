using UnityEngine;
using UnityEngine.UI;

// The gravestone that falls where a human died (prefab Art/Gravestone). Drawn at 100 units per meter, its foot
// at (0, 0). The Stone falls from the sky, shakes and glows red before it explodes; the Shadow grows and fades
// in under it while it falls (to the see-through-ness it has in the prefab). After the explosion it's replaced
// by Art/Crater.
public class GravestoneArt : MonoBehaviour
{
    [Tooltip("Falls in, glows when it can be tapped, shakes and blows up.")]
    public RectTransform Stone;
    [Tooltip("Grows and fades in under the falling stone.")]
    public Image Shadow;

    #region Placeholders

    public static GravestoneArt Build(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, "Gravestone");
        GravestoneArt art = root.gameObject.AddComponent<GravestoneArt>();
        Sprite square = PlaceholderShapes.Square, circle = PlaceholderShapes.Circle;
        art.Shadow = ArtLibrary.Part(root, "Shadow", circle, new Color(0f, 0f, 0f, 0.35f), new Vector2(0.75f, 0.24f), new Vector2(0f, 0.04f)).GetComponent<Image>();
        ArtLibrary.Part(root, "Dirt", circle, new Color(0.38f, 0.27f, 0.17f), new Vector2(0.8f, 0.2f), new Vector2(0f, 0.02f));
        RectTransform stone = art.Stone = ArtLibrary.Group(root, "Stone", Vector2.zero);
        stone.pivot = new Vector2(0.5f, 0f);
        var grey = new Color(0.58f, 0.6f, 0.64f);
        ArtLibrary.Part(stone, "Top", circle, grey, new Vector2(0.56f, 0.56f), new Vector2(0f, 0.5f));
        ArtLibrary.Part(stone, "Slab", square, grey, new Vector2(0.56f, 0.5f), new Vector2(0f, 0f), bottomPivot: true);
        ArtLibrary.Part(stone, "Side", square, PlaceholderShapes.Shade(grey, 0.75f), new Vector2(0.08f, 0.5f), new Vector2(0.24f, 0f), bottomPivot: true);
        ArtLibrary.Part(stone, "Cross V", square, PlaceholderShapes.Shade(grey, 0.55f), new Vector2(0.06f, 0.3f), new Vector2(0f, 0.38f));
        ArtLibrary.Part(stone, "Cross H", square, PlaceholderShapes.Shade(grey, 0.55f), new Vector2(0.2f, 0.06f), new Vector2(0f, 0.44f));
        return art;
    }

    // What's left after the explosion: a scorched hole (prefab Art/Crater).
    public static ArtPiece BuildCrater(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, "Crater");
        ArtPiece art = root.gameObject.AddComponent<ArtPiece>();
        Sprite pixel = PlaceholderShapes.PixelCircle;
        ArtLibrary.Part(root, "Scorch", pixel, new Color(0.08f, 0.07f, 0.06f, 0.55f), new Vector2(1.6f, 0.7f), new Vector2(0f, 0.1f));
        ArtLibrary.Part(root, "Hole", pixel, new Color(0.2f, 0.15f, 0.1f, 0.85f), new Vector2(0.8f, 0.34f), new Vector2(0f, 0.1f));
        return art;
    }

    // The black patch a car explosion leaves on the street (prefab Art/Burnt Patch), centered on (0, 0).
    public static ArtPiece BuildBurntPatch(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, "Burnt Patch");
        ArtPiece art = root.gameObject.AddComponent<ArtPiece>();
        ArtLibrary.Part(root, "Burn", PlaceholderShapes.PixelCircle, new Color(0.06f, 0.05f, 0.05f, 0.6f), new Vector2(3.2f, 2.2f), Vector2.zero);
        ArtLibrary.Part(root, "Soot", PlaceholderShapes.PixelCircle, new Color(0.03f, 0.03f, 0.03f, 0.45f), new Vector2(1.8f, 1.2f), new Vector2(0.2f, 0.1f));
        return art;
    }

    #endregion
}
