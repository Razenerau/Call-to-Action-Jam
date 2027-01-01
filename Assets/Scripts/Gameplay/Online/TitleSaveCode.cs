using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The "I HAVE A CODE" button at the bottom of the title screen: brings back progress with a save code or an email.
// OnlineSave makes it when the title screen opens (not when the online save is off). To restyle it, put it in the
// Title scene: open that scene, then AI Takeover > Place script-made objects in the scene.
public class TitleSaveCode : MonoBehaviour
{
    public static TitleSaveCode Create()
    {
        TitleSaveCode existing = FindObjectOfType<TitleSaveCode>(true);
        if (existing != null) return existing;
        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas == null) return null;
        TextMeshProUGUI like = canvas.GetComponentInChildren<TextMeshProUGUI>(true);
        Image image = PlaceholderShapes.AddImage(canvas.rootCanvas.transform, "I Have A Code", PlaceholderShapes.Square,
                                                 new Color(0.12f, 0.12f, 0.16f, 0.92f), new Vector2(420f, 84f), Vector2.zero);
        image.raycastTarget = true;
        RectTransform rt = image.rectTransform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = new Vector2(0f, 40f);
        image.gameObject.AddComponent<Button>().targetGraphic = image;

        var go = new GameObject("Text", typeof(RectTransform));
        go.transform.SetParent(rt, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = text.rectTransform.offsetMax = Vector2.zero;
        if (like != null) text.font = like.font;
        text.text = "I HAVE A CODE";
        text.fontSize = 40f;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return image.gameObject.AddComponent<TitleSaveCode>();
    }

    private void Start()
    {
        // In the scene, but the online save is off in this build.
        if (!OnlineSave.Available) { gameObject.SetActive(false); return; }
        if (TryGetComponent(out Button button)) button.onClick.AddListener(SaveCodeWindow.OpenRestore);
    }
}
