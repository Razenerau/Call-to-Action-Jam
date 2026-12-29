using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A moving rainbow on a picture or a text: a picture cycles through the hues, a text gets a rainbow across its
// letters that moves along. Used for the QUIRKY captcha rarity (the roulette tile, its frame and the result text).
// It keeps the alpha it was given, and a text gets its own colors back when this is turned off.
[DisallowMultipleComponent]
public class RainbowGraphic : MonoBehaviour
{
    [Tooltip("Rainbows per second.")]
    public float Speed = 0.6f;
    [Tooltip("How much of the rainbow one letter of a text covers (0.08: 12 letters for a whole rainbow).")]
    public float LetterSpread = 0.08f;
    [Range(0f, 1f)] public float Saturation = 0.7f, Brightness = 1f;

    private Graphic _graphic;
    private TMP_Text _text;
    private float _alpha = 1f;

    public static RainbowGraphic Add(Graphic graphic, float speed, float saturation, float brightness)
    {
        if (graphic == null) return null;
        RainbowGraphic r = graphic.GetComponent<RainbowGraphic>();
        if (r == null) r = graphic.gameObject.AddComponent<RainbowGraphic>();
        r.Speed = speed;
        r.Saturation = saturation;
        r.Brightness = brightness;
        r.enabled = true;
        return r;
    }

    // Turns the rainbow off on a graphic that may have one (the roulette's result text, used again and again).
    public static void Remove(Graphic graphic)
    {
        if (graphic != null && graphic.TryGetComponent(out RainbowGraphic r)) r.enabled = false;
    }

    private void OnEnable()
    {
        _graphic = GetComponent<Graphic>();
        _text = _graphic as TMP_Text;
        if (_graphic != null) _alpha = _graphic.color.a;
    }

    private void OnDisable()
    {
        if (_text != null) _text.ForceMeshUpdate();   // its own color again
    }

    public Color At(float hue)
    {
        Color c = Color.HSVToRGB(Mathf.Repeat(hue, 1f), Saturation, Brightness);
        c.a = _alpha;
        return c;
    }

    private void LateUpdate()
    {
        if (_graphic == null) return;
        float shift = Time.unscaledTime * Speed;
        if (_text == null)
        {
            _graphic.color = At(shift);
            return;
        }
        _text.ForceMeshUpdate();
        TMP_TextInfo info = _text.textInfo;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo ch = info.characterInfo[i];
            if (!ch.isVisible) continue;
            Color32[] colors = info.meshInfo[ch.materialReferenceIndex].colors32;
            Color32 left = At(shift - i * LetterSpread), right = At(shift - (i + 0.7f) * LetterSpread);
            byte a = colors[ch.vertexIndex].a;
            left.a = right.a = a;
            colors[ch.vertexIndex] = left;
            colors[ch.vertexIndex + 1] = left;
            colors[ch.vertexIndex + 2] = right;
            colors[ch.vertexIndex + 3] = right;
        }
        _text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
    }
}
