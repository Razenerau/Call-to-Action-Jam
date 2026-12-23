using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Start screen where the player picks the city to take over: 10 popular cities, 3 fictional ones,
// or "Other" to type any city name. Placeholder UI: the one in the scene under City UI is used, or it's
// built in code when it isn't there. Its message screen also shows while a city loads.
public class CityPicker : MonoBehaviour
{
    public event Action<CityChoice> Chosen;

    private TMP_FontAsset _font;
    [Header("Objects in the scene (filled in by AI Takeover > Place script-made objects in the scene)")]
    [SerializeField] private TextMeshProUGUI _title;
    [SerializeField] private TextMeshProUGUI _status;
    [SerializeField] private RectTransform _choices;
    [SerializeField] private RectTransform _otherRow;
    [SerializeField] private TMP_InputField _input;
    [SerializeField] private System.Collections.Generic.List<Button> _cityButtons = new System.Collections.Generic.List<Button>(); // in the order of AllCities
    [SerializeField] private Button _otherButton, _goButton;

    // Makes the objects without hooking them up (also used to put them in the scene).
    public static CityPicker Build(Transform parent, TMP_FontAsset font)
    {
        var go = new GameObject("City Picker", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var picker = go.AddComponent<CityPicker>();
        picker._font = font;
        picker.BuildObjects();
        return picker;
    }

    private static System.Collections.Generic.List<CityChoice> AllCities()
    {
        var all = new System.Collections.Generic.List<CityChoice>(CityPresets.Popular);
        all.AddRange(CityPresets.Fictional);
        return all;
    }

    // Hooks up the buttons and shows the choices. Call once, when the game starts.
    public void Connect()
    {
        System.Collections.Generic.List<CityChoice> all = AllCities();
        for (int i = 0; i < _cityButtons.Count && i < all.Count; i++)
        {
            CityChoice choice = all[i];
            if (_cityButtons[i] != null) _cityButtons[i].onClick.AddListener(() => Pick(choice));
        }
        if (_otherButton != null) _otherButton.onClick.AddListener(ShowOther);
        if (_goButton != null) _goButton.onClick.AddListener(SubmitTyped);
        if (_input != null) _input.onSubmit.AddListener(_ => SubmitTyped());
        _otherRow.gameObject.SetActive(false);
        ShowChoices("Choose a city to take over");
    }

    private void BuildObjects()
    {
        var root = (RectTransform)transform;
        Stretch(root);
        var dim = gameObject.AddComponent<Image>();
        dim.color = new Color(0.03f, 0.03f, 0.06f, 0.96f);
        dim.raycastTarget = true; // blocks the game until a city is picked

        _title = NewText(root, "Title", 54, TextAlignmentOptions.Center);
        Place(_title.rectTransform, new Vector2(0f, 760f), new Vector2(1000f, 120f));

        _choices = NewRect(root, "Choices");
        Place(_choices, Vector2.zero, new Vector2(1000f, 1300f));

        System.Collections.Generic.List<CityChoice> all = AllCities();
        const float w = 470f, h = 100f, gap = 16f;
        for (int i = 0; i < all.Count; i++)
        {
            CityChoice choice = all[i];
            int col = i % 2, row = i / 2;
            Color color = choice.Fictional ? new Color(0.45f, 0.3f, 0.6f) : new Color(0.2f, 0.4f, 0.65f);
            Vector2 pos = new Vector2((col - 0.5f) * (w + gap), 560f - row * (h + gap));
            _cityButtons.Add(AddButton(_choices, choice.Label, pos, new Vector2(w, h), color));
        }

        int otherRow = (all.Count + 1) / 2;
        float otherY = 560f - otherRow * (h + gap);
        _otherButton = AddButton(_choices, "Other: type a city", new Vector2(0f, otherY), new Vector2(w * 2 + gap, h), new Color(0.25f, 0.5f, 0.3f));

        _otherRow = NewRect(_choices, "Other Row");
        Place(_otherRow, new Vector2(0f, otherY - h - gap), new Vector2(w * 2 + gap, h));
        _input = AddInput(_otherRow, new Vector2(-130f, 0f), new Vector2(w * 2 + gap - 280f, h));
        _goButton = AddButton(_otherRow, "Go", new Vector2((w * 2 + gap) / 2f - 120f, 0f), new Vector2(240f, h), new Color(0.25f, 0.5f, 0.3f));
        _otherRow.gameObject.SetActive(false);

        _status = NewText(root, "Status", 40, TextAlignmentOptions.Center);
        Place(_status.rectTransform, new Vector2(0f, 0f), new Vector2(950f, 400f));

        TextMeshProUGUI credit = NewText(root, "Credit", 24, TextAlignmentOptions.Center);
        credit.text = "Real city maps \u00a9 OpenStreetMap contributors";
        credit.color = new Color(1f, 1f, 1f, 0.6f);
        Place(credit.rectTransform, new Vector2(0f, -900f), new Vector2(1000f, 50f));
    }

    public void ShowChoices(string title)
    {
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        _title.text = title;
        _choices.gameObject.SetActive(true);
        _status.text = "";
    }

    public void ShowStatus(string message, string title = null)
    {
        if (title != null) _title.text = title;
        transform.SetAsLastSibling();
        gameObject.SetActive(true);
        _choices.gameObject.SetActive(false);
        _status.text = message;
    }

    public void Hide() => gameObject.SetActive(false);

    private void Pick(CityChoice choice) => Chosen?.Invoke(choice);

    private void ShowOther()
    {
        _otherRow.gameObject.SetActive(true);
        _input.Select();
        _input.ActivateInputField();
    }

    private void SubmitTyped()
    {
        string text = _input.text != null ? _input.text.Trim() : "";
        if (text.Length < 2) return;
        Pick(CityPresets.Typed(text));
    }

    #region UI helpers

    private Button AddButton(Transform parent, string label, Vector2 pos, Vector2 size, Color color)
    {
        Image image = PlaceholderShapes.AddImage(parent, label, PlaceholderShapes.Square, color, size, pos);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        TextMeshProUGUI text = NewText(image.transform, "Text", 34, TextAlignmentOptions.Center);
        text.text = label;
        Stretch(text.rectTransform);
        text.rectTransform.offsetMin = new Vector2(12f, 6f);
        text.rectTransform.offsetMax = new Vector2(-12f, -6f);
        return button;
    }

    private TMP_InputField AddInput(Transform parent, Vector2 pos, Vector2 size)
    {
        Image background = PlaceholderShapes.AddImage(parent, "City Name", PlaceholderShapes.Square, Color.white, size, pos);
        background.raycastTarget = true;
        GameObject go = background.gameObject;
        go.SetActive(false); // set everything up before the input field wakes up

        RectTransform area = NewRect(go.transform, "Text Area");
        Stretch(area);
        area.offsetMin = new Vector2(20f, 10f);
        area.offsetMax = new Vector2(-20f, -10f);
        area.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = NewText(area, "Placeholder", 32, TextAlignmentOptions.Left);
        placeholder.enableAutoSizing = false;
        placeholder.text = "Type a city...";
        placeholder.color = new Color(0f, 0f, 0f, 0.4f);
        Stretch(placeholder.rectTransform);

        TextMeshProUGUI text = NewText(area, "Text", 32, TextAlignmentOptions.Left);
        text.enableAutoSizing = false;
        text.color = Color.black;
        Stretch(text.rectTransform);

        var input = go.AddComponent<TMP_InputField>();
        input.targetGraphic = background;
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        if (_font != null) input.fontAsset = _font;
        input.pointSize = 32;
        input.characterLimit = 60;
        input.lineType = TMP_InputField.LineType.SingleLine;
        go.SetActive(true);
        return input;
    }

    private TextMeshProUGUI NewText(Transform parent, string name, float size, TextAlignmentOptions alignment)
    {
        RectTransform rt = NewRect(parent, name);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 14f;
        text.fontSizeMax = size;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.color = Color.white;
        return text;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    #endregion
}
