using UnityEngine;
using UnityEngine.UI;

// The placeholder trees and cars of the city (what the prefabs Art/Tree and Art/Car start as), and how each one
// is varied: trees get a slightly different green and size, cars their paint color.
public static class StreetArt
{
    #region Trees

    // A tree crown, centered on (0, 0). Seen from above, drawn over the people.
    public static ArtPiece BuildTree(Transform parent)
    {
        RectTransform root = ArtLibrary.Root(parent, ArtLibrary.Tree);
        ArtPiece art = root.gameObject.AddComponent<ArtPiece>();
        Color green = TreeGreen;
        const float r = 3.7f;
        RectTransform crown = ArtLibrary.Part(root, "Crown", PlaceholderShapes.Circle, green, new Vector2(r, r * 0.9f), Vector2.zero);
        RectTransform light = ArtLibrary.Part(crown, "Light", PlaceholderShapes.Circle, PlaceholderShapes.Shade(green, 1.25f),
            new Vector2(r * 0.55f, r * 0.45f), Vector2.zero);
        light.anchorMin = light.anchorMax = new Vector2(0.5f, 0.5f);
        light.anchoredPosition = new Vector2(-r * 0.12f, r * 0.15f) * ArtLibrary.UnitsPerMeter;
        art.Tinted = ArtPiece.Images(crown, light);
        return art;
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
