using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// AI Takeover > Make art prefabs: saves the placeholder art of the city as prefabs in Assets/Resources/Art
// (Human, Protester, Player Pigeon, Car, Tree, Gravestone, Crater, Burnt Patch, the four power-ups, the kill
// items and the Explosion), with their pictures in Assets/Sprites/Placeholders and Assets/Sprites/Art.
// The game uses these prefabs from then on: open one and change its sprites to use your own art.
// Only makes the prefabs that are missing, so it never undoes your changes. To get one back the way it
// was, delete it and use the menu again.
public static class ArtPrefabMaker
{
    private const string SpriteFolder = "Assets/Sprites/Art";

    [MenuItem("AI Takeover/Make art prefabs", true)]
    private static bool CanMake() => !Application.isPlaying;

    [MenuItem("AI Takeover/Make art prefabs")]
    public static void Make()
    {
        Directory.CreateDirectory(ArtLibrary.AssetFolder);
        TMP_FontAsset font = FindFont();
        _saved.Clear();
        var made = new List<string>();

        Save(made, ArtLibrary.Human, p => HumanArt.Build(p, false, font));
        Save(made, ArtLibrary.Protester, p => HumanArt.Build(p, true, font));
        Save(made, ArtLibrary.PlayerPigeon, PigeonArt.Build);
        Save(made, ArtLibrary.Car, StreetArt.BuildCar);
        Save(made, ArtLibrary.Tree, StreetArt.BuildTree);
        Save(made, ArtLibrary.Gravestone, GravestoneArt.Build);
        Save(made, ArtLibrary.Crater, GravestoneArt.BuildCrater);
        Save(made, ArtLibrary.BurntPatch, GravestoneArt.BuildBurntPatch);
        for (int i = 0; i < ArtLibrary.PowerUps.Length; i++)
        {
            var type = (BoostType)i;
            Save(made, ArtLibrary.PowerUps[i], p => PowerUpArt.Build(p, type, font));
        }
        for (int i = 0; i < ArtLibrary.KillItems.Length; i++)
        {
            var type = (KillZoneType)i;
            Save(made, ArtLibrary.KillItems[i], p => KillItemArt.Build(p, type));
        }
        Save(made, ArtLibrary.Explosion, p =>
        {
            var go = new GameObject(ArtLibrary.Explosion, typeof(RectTransform));
            go.transform.SetParent(p, false);
            return go.AddComponent<PixelExplosion>();
        });

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log(made.Count == 0
            ? $"All the art prefabs are in {ArtLibrary.AssetFolder} already."
            : $"Made {made.Count} art prefabs in {ArtLibrary.AssetFolder}: {string.Join(", ", made)}. Open one and change its sprites to use your own art.");
    }

    private static void Save<T>(List<string> made, string name, System.Func<Transform, T> build) where T : Component
    {
        string path = $"{ArtLibrary.AssetFolder}/{name}.prefab";
        if (File.Exists(path)) return;
        var holder = new GameObject("Art Holder", typeof(RectTransform));
        try
        {
            T art = build(holder.transform);
            GameObject go = art.gameObject;
            go.name = name;
            go.transform.SetParent(null, false);
            UseSpriteFiles(go, name);
            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            made.Add(name);
        }
        finally
        {
            Object.DestroyImmediate(holder);
        }
    }

    private static readonly Dictionary<Sprite, Sprite> _saved = new Dictionary<Sprite, Sprite>();

    // The placeholder pictures only exist in memory, so a prefab can't keep them: they're saved as files first.
    private static void UseSpriteFiles(GameObject root, string prefabName)
    {
        var shapes = new Dictionary<Sprite, string>
        {
            { PlaceholderShapes.Square, "Square" },
            { PlaceholderShapes.Circle, "Circle" },
            { PlaceholderShapes.Ring, "Ring" },
            { PlaceholderShapes.Triangle, "Triangle" },
            { PlaceholderShapes.RoundedSquare, "Rounded Square" },
            { PlaceholderShapes.PixelCircle, "Pixel Circle" },
        };
        foreach (Image image in root.GetComponentsInChildren<Image>(true))
        {
            Sprite sprite = image.sprite;
            if (sprite == null || AssetDatabase.Contains(sprite)) continue;
            if (!_saved.TryGetValue(sprite, out Sprite file) || file == null)
            {
                file = shapes.TryGetValue(sprite, out string shapeName)
                    ? SceneObjectsPlacer.ShapeFile(shapeName, sprite)
                    : SceneObjectsPlacer.ShapeFile($"{prefabName} {image.name}", sprite, SpriteFolder);
                _saved[sprite] = file;
            }
            if (file != null) image.sprite = file;
        }
    }

    private static TMP_FontAsset FindFont()
    {
        foreach (string guid in AssetDatabase.FindAssets("PressStart2P t:TMP_FontAsset"))
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (font != null) return font;
        }
        return TMP_Settings.defaultFontAsset;
    }
}
