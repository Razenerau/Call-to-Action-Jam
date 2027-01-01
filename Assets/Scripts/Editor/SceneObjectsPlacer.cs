using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// AI Takeover > Place script-made objects in the scene: puts the fixed objects that the scripts would otherwise
// make when the game starts (the city's phone, map and popups, the City button, the streak effects, the MENU
// button and its menu at the end of the Canvas) in the open
// scene, so they can be changed in the Inspector before pressing Play. Only adds what isn't there yet, and
// never changes objects that are. To get one group back the way it was: delete it in the Hierarchy, then use
// the menu again. It doesn't save the scene.
public static class SceneObjectsPlacer
{
    private const string ShapeFolder = "Assets/Sprites/Placeholders";

    [MenuItem("AI Takeover/Place script-made objects in the scene", true)]
    private static bool CanPlace() => !Application.isPlaying;

    [MenuItem("AI Takeover/Place script-made objects in the scene")]
    public static void Place()
    {
        var keyboard = Object.FindObjectOfType<KeyboardManager>();
        CityManager city = FindCity();
        if (keyboard == null && EditorSceneManager.GetActiveScene().name == "Title")
        {
            if (Object.FindObjectOfType<TitleSaveCode>(true) != null || TitleSaveCode.Create() == null)
            {
                Debug.Log("Everything is in the scene already.");
                return;
            }
            UseShapeFiles();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("The I HAVE A CODE button is in the scene. Save it to keep it.");
            return;
        }
        if (keyboard == null || city == null)
        {
            Debug.LogWarning("Open the Main scene first: it needs a KeyboardManager and a CityManager.");
            return;
        }

        bool made = keyboard.PlaceStreakObjectsInScene();
        if (city.SceneRunner == null)
        {
            var runner = new GameObject("City Runner").AddComponent<CityRunner>();
            runner.City = city;
            runner.transform.SetSiblingIndex(city.transform.GetSiblingIndex() + 1);
            city.SceneRunner = runner;
            made = true;
        }
        made |= CityView.PlaceInScene(city, keyboard);
        var game = Object.FindObjectOfType<GameManager>();
        if (game != null && game.ShowMenuButton && game.MainGameCanvas != null)
        {
            Canvas canvas = game.MainGameCanvas.GetComponentInParent<Canvas>(true);
            if (canvas != null) made |= GameMenu.PlaceInScene(canvas.rootCanvas);
            GameMenu menu = Object.FindObjectOfType<GameMenu>(true);
            if (menu != null && menu.AddEffectsSlider())
            {
                EditorUtility.SetDirty(menu);
                made = true;
            }
            if (menu != null && menu.AddLeaderboard())
            {
                EditorUtility.SetDirty(menu);
                made = true;
            }
            if (menu != null && menu.AddSaveCode())
            {
                EditorUtility.SetDirty(menu);
                made = true;
            }
            if (canvas != null) made |= SaveCodeWindow.PlaceInScene(canvas.rootCanvas);
        }
        if (game != null)
        {
            made |= OnlineGame.PlaceInScene();
        }
        if (game != null && game.MainGameCanvas != null)
        {
            Canvas canvas = game.MainGameCanvas.GetComponentInParent<Canvas>(true);
            if (canvas != null) made |= DevPanel.PlaceInScene(canvas.rootCanvas);
            if (canvas != null) made |= CaptchaManager.PlaceInScene(canvas.rootCanvas);
            if (canvas != null) made |= ProtestRound.PlaceInScene(canvas.rootCanvas);
            ProtestRound round = Object.FindObjectOfType<ProtestRound>(true);
            if (round != null && round.AddMissingParts())
            {
                EditorUtility.SetDirty(round);
                foreach (Graphic g in round.GetComponentsInChildren<Graphic>(true)) EditorUtility.SetDirty(g);
                made = true;
            }
            CaptchaManager captcha = Object.FindObjectOfType<CaptchaManager>(true);
            if (captcha != null && captcha.AddMissingParts())
            {
                EditorUtility.SetDirty(captcha);
                made = true;
            }
            if (canvas != null && Object.FindObjectOfType<ResearchTree>(true) != null) made |= ResearchCompleteWindow.PlaceInScene(canvas.rootCanvas);
            if (canvas != null && Object.FindObjectOfType<ResearchTree>(true) != null) made |= GamePrestige.PlaceInScene(canvas.rootCanvas);
        }
        if (!made)
        {
            Debug.Log("Everything is in the scene already.");
            return;
        }

        UseShapeFiles();
        EditorUtility.SetDirty(city);
        EditorSceneManager.MarkSceneDirty(city.gameObject.scene);
        Debug.Log("The script-made objects are in the scene. Save it to keep them.");
    }

    // The CityManager the game uses: the one on its own object, not one next to EnemyController.
    private static CityManager FindCity()
    {
        CityManager found = null;
        foreach (CityManager city in Object.FindObjectsOfType<CityManager>(true))
            if (found == null || city.GetComponent<EnemyController>() == null) found = city;
        return found;
    }

    // The placeholder shapes only exist in memory, so the scene can't keep them. Saves them as pictures
    // and points the new objects at those.
    private static void UseShapeFiles()
    {
        var files = new Dictionary<Sprite, Sprite>
        {
            { PlaceholderShapes.Square, ShapeFile("Square", PlaceholderShapes.Square) },
            { PlaceholderShapes.Circle, ShapeFile("Circle", PlaceholderShapes.Circle) },
            { PlaceholderShapes.Ring, ShapeFile("Ring", PlaceholderShapes.Ring) },
            { PlaceholderShapes.Triangle, ShapeFile("Triangle", PlaceholderShapes.Triangle) },
            { PlaceholderShapes.RoundedSquare, ShapeFile("Rounded Square", PlaceholderShapes.RoundedSquare) },
        };
        foreach (Image image in Object.FindObjectsOfType<Image>(true))
            if (image.sprite != null && files.TryGetValue(image.sprite, out Sprite file) && file != null)
            {
                image.sprite = file;
                EditorUtility.SetDirty(image);
            }
    }

    // Saves an in-memory sprite as a picture in `folder` (once) and returns the saved one. Pixel art stays sharp.
    public static Sprite ShapeFile(string name, Sprite shape, string folder = ShapeFolder)
    {
        string path = $"{folder}/{name}.png";
        bool pixel = shape.texture.filterMode == FilterMode.Point;
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(path, shape.texture.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = shape.pixelsPerUnit;
            importer.spriteBorder = shape.border;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = pixel ? FilterMode.Point : FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
