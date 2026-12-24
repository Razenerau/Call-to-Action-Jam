using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// On-screen joystick for the city view controller (see "NPC: City view controller" in the planner doc).
// Value is the stick direction: length 0 in the middle up to 1 at the edge.
public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public RectTransform Knob;
    [Tooltip("How far the knob can move from the middle, in canvas units.")]
    public float Range = 90f;

    public Vector2 Value { get; private set; }

    // Pixel art like the city: about this many canvas units per pixel.
    public const float PixelSize = 9f;

    public static VirtualJoystick Create(Transform parent, Vector2 position, float size)
    {
        int n = Mathf.Max(8, Mathf.RoundToInt(size / PixelSize));
        Image baseImage = PlaceholderShapes.AddImage(parent, "Joystick", PlaceholderShapes.PixelDisc(n),
            new Color(1f, 1f, 1f, 0.15f), Vector2.one * size, position);
        baseImage.raycastTarget = true;
        PlaceholderShapes.AddImage(baseImage.transform, "Ring", PlaceholderShapes.PixelRing(n, 2), new Color(1f, 1f, 1f, 0.35f), Vector2.one * size, Vector2.zero)
            .raycastTarget = false;

        var stick = baseImage.gameObject.AddComponent<VirtualJoystick>();
        int k = Mathf.Max(4, Mathf.RoundToInt(n * 0.42f));
        Image knob = PlaceholderShapes.AddImage(baseImage.transform, "Knob", PlaceholderShapes.PixelDisc(k),
            new Color(0.85f, 0.85f, 0.9f, 0.95f), Vector2.one * size * k / n, Vector2.zero);
        knob.raycastTarget = false;
        stick.Knob = knob.rectTransform;
        stick.Range = size * 0.32f;
        return stick;
    }

    public void OnPointerDown(PointerEventData eventData) => Move(eventData);
    public void OnDrag(PointerEventData eventData) => Move(eventData);

    public void OnPointerUp(PointerEventData eventData) => Release();

    private void OnDisable() => Release();

    private void Move(PointerEventData eventData)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, eventData.position,
                eventData.pressEventCamera, out Vector2 local)) return;
        Vector2 offset = Vector2.ClampMagnitude(local, Range);
        if (Knob != null) Knob.anchoredPosition = offset;
        Value = offset / Mathf.Max(1f, Range);
    }

    private void Release()
    {
        Value = Vector2.zero;
        if (Knob != null) Knob.anchoredPosition = Vector2.zero;
    }
}
