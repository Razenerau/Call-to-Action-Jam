using UnityEngine;
using UnityEngine.UI;

// The placeholder trees and cars of the city (what the prefabs Art/Tree and Art/Car start as), and how each one
// is varied: trees get a slightly different green and size, cars their paint color.
public static class StreetArt
{
    #region Trees

    // A tree crown, centered on (0, 0). Seen from above, drawn over the people. Pixel art at the city's scale
    // (StreetPainter.PixelsPerMeter): a light patch on the top left and a darker rim, in shades of grey that the
    // crown's green multiplies.
    public static ArtPiece BuildTree(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, ArtLibrary.Tree);
        ArtPiece art = root.gameObject.AddComponent<ArtPiece>();
        const float r = 3.7f;
        Sprite sprite = TreeCrownSprite(Mathf.RoundToInt(r * StreetPainter.PixelsPerMeter), Mathf.RoundToInt(r * 0.9f * StreetPainter.PixelsPerMeter));
        // The sprite's middle grey is CrownGrey, so the crown shows TreeGreen there.
        Color green = TreeGreen / CrownGrey;
        green.a = 1f;
        RectTransform crown = ArtLibrary.Part(root, "Crown", sprite, green, new Vector2(r, r * 0.9f), Vector2.zero);
        art.Tinted = ArtPiece.Images(crown);
        return art;
    }

    private const float CrownGrey = 0.8f;

    private static Sprite _crown;

    private static Sprite TreeCrownSprite(int w, int h)
    {
        if (_crown != null) return _crown;
        uint Grey(float v) { uint c = (uint)Mathf.RoundToInt(Mathf.Clamp01(v) * 255f); return (c << 16) | (c << 8) | c; }
        const uint clear = 0xFF00FF;
        uint mid = Grey(CrownGrey), lightC = Grey(1f), dark = Grey(CrownGrey * 0.78f);
        var px = new uint[w * h];
        float cx = w * 0.5f, cy = h * 0.5f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (x + 0.5f - cx) / cx, dy = (y + 0.5f - cy) / cy;
                // A slightly bumpy outline, like leaves.
                float angle = Mathf.Atan2(dy, dx);
                float edge = 1f - 0.07f * (0.5f + 0.5f * Mathf.Sin(angle * 7f));
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                uint c = clear;
                if (d <= edge)
                {
                    c = d > edge - 0.16f ? dark : mid;
                    // The light patch, up and to the left.
                    float lx = dx + 0.24f, ly = dy - 0.3f;
                    if (lx * lx + ly * ly < 0.11f) c = lightC;
                    // A few darker clumps.
                    else if (((x * 7 + y * 13) % 17 == 0) && d < edge - 0.2f) c = dark;
                }
                px[y * w + x] = c;
            }
        _crown = ArtLibrary.PixelSprite("Tree Crown", px, w, h, clear);
        return _crown;
    }

    private static Color TreeGreen => Color.HSVToRGB(0.31f, 0.55f, 0.56f);

    // Each tree's own green (as a tint on TreeGreen) and size (1 = the prefab's size).
    public static Color TreeTint(int seed)
    {
        Color want = Color.HSVToRGB(0.27f + ((seed >> 3) & 7) * 0.012f, 0.55f, 0.42f + ((seed >> 6) & 3) * 0.04f);
        Color baseColor = TreeGreen;
        return new Color(want.r / baseColor.r, want.g / baseColor.g, want.b / baseColor.b, 1f);
    }

    public static float TreeSize(int seed) => (3.2f + (seed & 7) * 0.15f) / 3.7f;

    #endregion

    #region Cars

    // Seen from above, facing right (its headlights on the right), centered on (0, 0). The game turns it to
    // face the way it's parked. Paint is tinted with the car's color, Details (wheels, windows, lights) aren't.
    public static ArtPiece BuildCar(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, ArtLibrary.Car);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        ArtPiece art = root.gameObject.AddComponent<ArtPiece>();
        CarSprites(out Sprite paint, out Sprite details);
        Vector2 size = new Vector2(paint.rect.width, paint.rect.height) / StreetPainter.PixelsPerMeter;
        RectTransform p = ArtLibrary.Part(root, "Paint", paint, Color.white, size, Vector2.zero);
        RectTransform d = ArtLibrary.Part(root, "Details", details, Color.white, size, Vector2.zero);
        p.anchorMin = p.anchorMax = d.anchorMin = d.anchorMax = new Vector2(0.5f, 0.5f);
        art.Tinted = ArtPiece.Images(p);
        return art;
    }

    // The car's color as a tint on its white paint.
    public static Color CarTint(StreetDecor d)
    {
        uint c = StreetPainter.CarColor(d);
        float k = 1f / StreetPainter.CarPaintShade;
        return new Color(((c >> 16) & 255) / 255f * k, ((c >> 8) & 255) / 255f * k, (c & 255) / 255f * k, 1f);
    }

    // Degrees to turn the car (drawn facing right) so it faces the way it's parked.
    public static float CarAngle(StreetDecor d)
    {
        var (x, y) = StreetPainter.CarForward(d);
        return x > 0 ? 0f : x < 0 ? 180f : y > 0 ? 90f : -90f;
    }

    private static Sprite _carPaint, _carDetails;

    private static void CarSprites(out Sprite paint, out Sprite details)
    {
        if (_carPaint == null)
        {
            StreetPainter.PaintCarLayers(out uint[] p, out uint[] d, out int w, out int h);
            _carPaint = ArtLibrary.PixelSprite("Car Paint", p, w, h, StreetPainter.Clear);
            _carDetails = ArtLibrary.PixelSprite("Car Details", d, w, h, StreetPainter.Clear);
        }
        paint = _carPaint;
        details = _carDetails;
    }

    #endregion
}
