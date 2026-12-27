using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The footer buttons (Hack, City, Automate). While the screen a button opens is showing, the button reads
// "Return" and turns red, and pressing it again closes that screen. The buttons are drawn on their own
// canvas layer so they stay on top of the upgrade screens and the city phone and can always be pressed.
// GameManager and CityView add this to the buttons by themselves.
public class FooterButtonLook : MonoBehaviour
{
    public string ReturnText = "Return";
    public Color ReturnColor = new Color(0.85f, 0.13f, 0.13f, 1f);
    [Tooltip("Sorting order of the buttons' own canvas, above the rest of the screen (below the menu).")]
    public int SortingOrder = 500;
    [Tooltip("Room kept between the label and each side of the button (its dark frame is about 6).")]
    public float LabelMargin = 12f;
    [Tooltip("The label shrinks to fit, down to this size.")]
    public float SmallestLabel = 12f;

    private TextMeshProUGUI _label;
    private Image _background;
    private string _normalText;
    private Color _normalColor;
    private bool _ready, _returning;

    public bool Returning => _returning;

    public static FooterButtonLook On(Component button)
    {
        if (button == null) return null;
        var look = button.GetComponent<FooterButtonLook>();
        if (look == null) look = button.gameObject.AddComponent<FooterButtonLook>();
        look.Init();
        return look;
    }

    private void Init()
    {
        if (_ready) return;
        _ready = true;
        _label = GetComponentInChildren<TextMeshProUGUI>(true);
        var button = GetComponent<Button>();
        _background = button != null && button.targetGraphic is Image image ? image : GetComponent<Image>();
        if (_label != null)
        {
            _normalText = _label.text;
            // One line clear of the button's dark frame (about 6 at each side; "Automate" ran into it). It shrinks to
            // fit, down to Smallest Label.
            _label.enableWordWrapping = false;
            if (!_label.enableAutoSizing)
            {
                _label.fontSizeMax = _label.fontSize;
                _label.enableAutoSizing = true;
            }
            _label.fontSizeMin = Mathf.Min(_label.fontSizeMin > 0f ? _label.fontSizeMin : SmallestLabel, SmallestLabel);
            Vector4 m = _label.margin;
            _label.margin = new Vector4(Mathf.Max(m.x, LabelMargin), m.y, Mathf.Max(m.z, LabelMargin), m.w);
        }
        if (_background != null) _normalColor = _background.color;

        // Its own layer on top, so it isn't covered by the screens it opens.
        if (GetComponent<Canvas>() == null)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = SortingOrder;
            gameObject.AddComponent<GraphicRaycaster>();
        }
    }

    public void SetReturning(bool returning)
    {
        Init();
        if (returning == _returning) return;
        if (!returning)
        {
            // Pick up any change made to the label while it showed "Return".
            if (_label != null) _label.text = _normalText;
            if (_background != null) _background.color = _normalColor;
        }
        else
        {
            if (_label != null) _normalText = _label.text;
            if (_background != null) _normalColor = _background.color;
            if (_label != null) _label.text = ReturnText;
            if (_background != null) _background.color = ReturnColor;
        }
        _returning = returning;
    }
}
