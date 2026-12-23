using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The art of a human walking around the city (prefab Art/Human) or protesting (Art/Protester).
// Drawn at 100 units per meter, feet at (0, 0). The game moves the parts named here: the legs step, the arms
// swing, the head and limbs dangle while the human is carried, and the sign bobs. Any of them can be left empty.
// Every human gets random clothes, skin and hair colors: the images in Clothes, Skin and Hair are multiplied by
// them, so draw those parts white (or grey for darker shades). Take an image out of the lists to keep its colors.
public class HumanArt : MonoBehaviour
{
    [Header("Moved by the game")]
    public RectTransform LegL;
    public RectTransform LegR;
    public RectTransform ArmL;
    public RectTransform ArmR;
    [Tooltip("Turns while the human is carried.")]
    public RectTransform Head;
    [Tooltip("Protesters: bobs up and down.")]
    public RectTransform Sign;
    [Tooltip("Protesters: gets a random slogan.")]
    public TextMeshProUGUI Slogan;
    [Tooltip("Protesters: the red ring at their feet that blinks.")]
    public Image Alarm;

    [Header("Colored for each human")]
    public Image[] Clothes = new Image[0];
    public Image[] Skin = new Image[0];
    public Image[] Hair = new Image[0];

    private bool _ready;
    private Vector2 _legL, _legR, _sign;

    private void Ready()
    {
        if (_ready) return;
        _ready = true;
        if (LegL != null) _legL = LegL.anchoredPosition;
        if (LegR != null) _legR = LegR.anchoredPosition;
        if (Sign != null) _sign = Sign.anchoredPosition;
    }

    public void SetLook(Color clothes, Color skin, Color hair)
    {
        Ready();
        Multiply(Clothes, clothes);
        Multiply(Skin, skin);
        Multiply(Hair, hair);
    }

    private static void Multiply(Image[] images, Color c)
    {
        if (images == null) return;
        foreach (Image image in images)
            if (image != null) image.color *= new Color(c.r, c.g, c.b, 1f);
    }

    // stepMeters > 0 lifts the left foot, < 0 the right one. Arms swing by armDegrees.
    public void Walk(float stepMeters, float armDegrees)
    {
        Ready();
        float u = ArtLibrary.UnitsPerMeter;
        if (LegL != null) LegL.anchoredPosition = _legL + new Vector2(0f, Mathf.Max(0f, stepMeters) * u);
        if (LegR != null) LegR.anchoredPosition = _legR + new Vector2(0f, Mathf.Max(0f, -stepMeters) * u);
        if (ArmL != null) ArmL.localRotation = Quaternion.Euler(0f, 0f, armDegrees);
        if (ArmR != null) ArmR.localRotation = Quaternion.Euler(0f, 0f, -armDegrees);
    }

    public void LiftSign(float meters)
    {
        Ready();
        if (Sign != null) Sign.anchoredPosition = _sign + new Vector2(0f, meters * ArtLibrary.UnitsPerMeter);
    }

    #region Placeholder

    // Where the legs join the body (meters above the feet).
    public const float HipHeight = 0.54f;

    // The placeholder human made of shapes (what the prefabs start as).
    public static HumanArt Build(Transform parent, bool protester, TMP_FontAsset font)
    {
        RectTransform root = ArtLibrary.Root(parent, protester ? "Protester" : "Human");
        HumanArt art = root.gameObject.AddComponent<HumanArt>();
        Sprite square = PlaceholderShapes.Square, circle = PlaceholderShapes.Circle;
        var clothes = new System.Collections.Generic.List<Image>();

        if (protester)
        {
            art.Alarm = ArtLibrary.Part(root, "Alarm", circle, new Color(1f, 0.15f, 0.1f, 0.45f), new Vector2(1.3f, 0.5f), new Vector2(0f, 0.05f)).GetComponent<Image>();
        }
        ArtLibrary.Part(root, "Shadow", circle, new Color(0f, 0f, 0f, 0.28f), new Vector2(0.65f, 0.25f), new Vector2(0f, 0.05f));
        // Trousers are a darker shade of the clothes, sleeves a little darker.
        var trousers = new Color(0.45f, 0.45f, 0.45f);
        art.LegL = ArtLibrary.Part(root, "Leg L", square, trousers, new Vector2(0.16f, 0.52f), new Vector2(-0.12f, HipHeight), topPivot: true);
        art.LegR = ArtLibrary.Part(root, "Leg R", square, trousers, new Vector2(0.16f, 0.52f), new Vector2(0.12f, HipHeight), topPivot: true);
        RectTransform body = ArtLibrary.Part(root, "Body", square, Color.white, new Vector2(0.52f, 0.62f), new Vector2(0f, 0.5f), bottomPivot: true);
        clothes.Add(art.LegL.GetComponent<Image>());
        clothes.Add(art.LegR.GetComponent<Image>());
        clothes.Add(body.GetComponent<Image>());
        if (!protester)
        {
            var sleeves = new Color(0.85f, 0.85f, 0.85f);
            art.ArmL = ArtLibrary.Part(root, "Arm L", square, sleeves, new Vector2(0.11f, 0.48f), new Vector2(-0.31f, 1.08f), topPivot: true);
            art.ArmR = ArtLibrary.Part(root, "Arm R", square, sleeves, new Vector2(0.11f, 0.48f), new Vector2(0.31f, 1.08f), topPivot: true);
            clothes.Add(art.ArmL.GetComponent<Image>());
            clothes.Add(art.ArmR.GetComponent<Image>());
        }
        art.Head = ArtLibrary.Group(root, "Head Group", new Vector2(0f, 1.12f));
        Image head = ArtLibrary.Part(art.Head, "Head", circle, Color.white, new Vector2(0.44f, 0.44f), new Vector2(0f, 0.22f)).GetComponent<Image>();
        Image hair = ArtLibrary.Part(art.Head, "Hair", circle, Color.white, new Vector2(0.46f, 0.24f), new Vector2(0f, 0.38f)).GetComponent<Image>();
        art.Skin = new[] { head };
        art.Hair = new[] { hair };

        if (protester)
        {
            // Both arms up, holding a sign on a stick.
            art.Sign = ArtLibrary.Group(root, "Sign", Vector2.zero);
            clothes.Add(ArtLibrary.Part(art.Sign, "Arm L", square, Color.white, new Vector2(0.1f, 0.42f), new Vector2(-0.2f, 0.95f), bottomPivot: true).GetComponent<Image>());
            clothes.Add(ArtLibrary.Part(art.Sign, "Arm R", square, Color.white, new Vector2(0.1f, 0.42f), new Vector2(0.2f, 0.95f), bottomPivot: true).GetComponent<Image>());
            ArtLibrary.Part(art.Sign, "Stick", square, new Color(0.55f, 0.38f, 0.2f), new Vector2(0.06f, 0.75f), new Vector2(0f, 1.25f), bottomPivot: true);
            ArtLibrary.Part(art.Sign, "Board Edge", square, new Color(0.2f, 0.2f, 0.22f), new Vector2(1.06f, 0.5f), new Vector2(0f, 1.95f));
            RectTransform board = ArtLibrary.Part(art.Sign, "Board", square, new Color(0.98f, 0.97f, 0.92f), new Vector2(1f, 0.44f), new Vector2(0f, 1.95f));
            var go = new GameObject("Slogan", typeof(RectTransform));
            go.transform.SetParent(board, false);
            var tr = (RectTransform)go.transform;
            tr.anchorMin = Vector2.zero;
            tr.anchorMax = Vector2.one;
            tr.offsetMin = tr.offsetMax = Vector2.zero;
            var text = go.AddComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.text = "NO AI!";
            text.color = new Color(0.85f, 0.1f, 0.1f);
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 4f;
            text.fontSizeMax = 0.3f * ArtLibrary.UnitsPerMeter;
            text.raycastTarget = false;
            art.Slogan = text;
        }
        art.Clothes = clothes.ToArray();
        return art;
    }

    #endregion
}
