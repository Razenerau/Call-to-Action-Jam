using UnityEngine;

// The player's pigeon in the city (prefab Art/Player Pigeon). Drawn at 100 units per meter, facing right,
// feet at (0, 0). While walking the game bobs the Body, pumps the Head back and forth and hops the feet,
// and flips the Body to face left. Any of them can be left empty.
public class PigeonArt : MonoBehaviour
{
    [Tooltip("Bobs while walking, and is flipped to face left.")]
    public RectTransform Body;
    public RectTransform Head;
    public RectTransform FootL;
    public RectTransform FootR;

    private bool _ready;
    private Vector2 _body, _head, _footL, _footR;

    private void Ready()
    {
        if (_ready) return;
        _ready = true;
        if (Body != null) _body = Body.anchoredPosition;
        if (Head != null) _head = Head.anchoredPosition;
        if (FootL != null) _footL = FootL.anchoredPosition;
        if (FootR != null) _footR = FootR.anchoredPosition;
    }

    // t runs while walking; faceLeft flips it.
    public void Pose(bool moving, float t, bool? faceLeft)
    {
        Ready();
        float u = ArtLibrary.UnitsPerMeter;
        if (Body != null)
        {
            if (faceLeft.HasValue)
            {
                Vector3 s = Body.localScale;
                s.x = Mathf.Abs(s.x) * (faceLeft.Value ? -1f : 1f);
                Body.localScale = s;
            }
            Body.anchoredPosition = _body + new Vector2(0f, moving ? Mathf.Abs(Mathf.Sin(t)) * 0.04f * u : 0f);
        }
        if (Head != null) Head.anchoredPosition = _head + new Vector2(moving ? Mathf.Sin(t) * 0.06f * u : 0f, 0f);
        float step = moving ? Mathf.Sin(t) * 0.05f * u : 0f;
        if (FootL != null) FootL.anchoredPosition = _footL + new Vector2(step, Mathf.Max(0f, step) * 0.6f);
        if (FootR != null) FootR.anchoredPosition = _footR + new Vector2(-step, Mathf.Max(0f, -step) * 0.6f);
    }

    #region Placeholder

    public static PigeonArt Build(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, "Player Pigeon");
        PigeonArt art = root.gameObject.AddComponent<PigeonArt>();
        Sprite square = PlaceholderShapes.Square, circle = PlaceholderShapes.Circle;
        var grey = new Color(0.6f, 0.63f, 0.7f);
        ArtLibrary.Part(root, "Shadow", circle, new Color(0f, 0f, 0f, 0.3f), new Vector2(0.7f, 0.2f), new Vector2(0f, 0.04f));
        RectTransform body = art.Body = ArtLibrary.Group(root, "Body", Vector2.zero);
        var feet = new Color(0.95f, 0.45f, 0.5f);
        art.FootL = ArtLibrary.Part(body, "Foot L", square, feet, new Vector2(0.05f, 0.14f), new Vector2(-0.07f, 0f), bottomPivot: true);
        art.FootR = ArtLibrary.Part(body, "Foot R", square, feet, new Vector2(0.05f, 0.14f), new Vector2(0.07f, 0f), bottomPivot: true);
        RectTransform tail = ArtLibrary.Part(body, "Tail", square, PlaceholderShapes.Shade(grey, 0.6f), new Vector2(0.32f, 0.12f), new Vector2(-0.34f, 0.33f));
        tail.localRotation = Quaternion.Euler(0f, 0f, 18f);
        ArtLibrary.Part(body, "Body", circle, grey, new Vector2(0.7f, 0.44f), new Vector2(-0.02f, 0.36f));
        ArtLibrary.Part(body, "Belly", circle, PlaceholderShapes.Shade(grey, 1.12f), new Vector2(0.4f, 0.22f), new Vector2(0.08f, 0.26f));
        ArtLibrary.Part(body, "Wing", circle, PlaceholderShapes.Shade(grey, 0.82f), new Vector2(0.42f, 0.26f), new Vector2(-0.08f, 0.4f));
        ArtLibrary.Part(body, "Wing Bar 1", square, new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.035f), new Vector2(-0.14f, 0.37f));
        ArtLibrary.Part(body, "Wing Bar 2", square, new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.035f), new Vector2(-0.12f, 0.43f));
        ArtLibrary.Part(body, "Neck", circle, new Color(0.38f, 0.58f, 0.52f), new Vector2(0.26f, 0.3f), new Vector2(0.2f, 0.5f));
        ArtLibrary.Part(body, "Neck Shine", circle, new Color(0.55f, 0.4f, 0.65f), new Vector2(0.14f, 0.14f), new Vector2(0.24f, 0.46f));
        RectTransform head = art.Head = ArtLibrary.Group(body, "Head", new Vector2(0.27f, 0.62f));
        ArtLibrary.Part(head, "Head", circle, PlaceholderShapes.Shade(grey, 0.95f), new Vector2(0.24f, 0.22f), new Vector2(0f, 0.05f));
        ArtLibrary.Part(head, "Beak", square, new Color(0.25f, 0.25f, 0.28f), new Vector2(0.11f, 0.04f), new Vector2(0.15f, 0.02f));
        ArtLibrary.Part(head, "Cere", circle, new Color(0.92f, 0.92f, 0.9f), new Vector2(0.05f, 0.04f), new Vector2(0.11f, 0.05f));
        ArtLibrary.Part(head, "Eye", circle, new Color(1f, 0.5f, 0.1f), new Vector2(0.065f, 0.065f), new Vector2(0.04f, 0.08f));
        ArtLibrary.Part(head, "Pupil", circle, Color.black, new Vector2(0.03f, 0.03f), new Vector2(0.045f, 0.08f));
        return art;
    }

    #endregion
}
