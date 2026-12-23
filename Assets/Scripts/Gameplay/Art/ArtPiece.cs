using UnityEngine;
using UnityEngine.UI;

// A piece of art that the game can tint: trees get a slightly different green each, cars their paint color.
// The images in Tinted are multiplied by that color, so draw them white (or light grey) where the color should
// show. Take an image out of Tinted to keep its own colors.
public class ArtPiece : MonoBehaviour
{
    public Image[] Tinted = new Image[0];

    private Color[] _base;

    public void Tint(Color color)
    {
        if (Tinted == null) return;
        if (_base == null || _base.Length != Tinted.Length)
        {
            _base = new Color[Tinted.Length];
            for (int i = 0; i < Tinted.Length; i++) _base[i] = Tinted[i] != null ? Tinted[i].color : Color.white;
        }
        for (int i = 0; i < Tinted.Length; i++)
            if (Tinted[i] != null) Tinted[i].color = _base[i] * new Color(color.r, color.g, color.b, 1f);
    }

    public static Image[] Images(params RectTransform[] parts)
    {
        var images = new Image[parts.Length];
        for (int i = 0; i < parts.Length; i++) images[i] = parts[i] != null ? parts[i].GetComponent<Image>() : null;
        return images;
    }
}
