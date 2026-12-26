using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// AI Takeover > Fit all screens to any browser size: makes every scene of the build fit a browser page of any
// size, wide or tall, without cutting anything off. For each scene in Build Settings (Title, Intro, Main, End),
// every top-level Screen Space canvas gets its Canvas Scaler set to:
//   UI Scale Mode: Scale With Screen Size, Reference Resolution: 1080 x 1920, Screen Match Mode: Expand
// (Expand shrinks the 1080 x 1920 layout until both its width and its height fit, so nothing is cropped; a
// page wider or taller than 9:16 just shows more around it). Then the scenes are saved. In Player Settings
// (WebGL, Resolution and Presentation) the default page size becomes 540 x 960, portrait like the game, and the
// WebGL Template becomes FitWindow, a page where the game fills the browser window (or a site's frame) at any size.
// Safe to run again: it only changes what isn't set that way yet.
public static class BrowserScreenFit
{
    public static readonly Vector2 Reference = new Vector2(1080f, 1920f);
    public const int WebWidth = 540, WebHeight = 960;
    public const string WebTemplate = "PROJECT:FitWindow";

    [MenuItem("AI Takeover/Fit all screens to any browser size")]
    public static void FitAll()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string startScene = SceneManager.GetActiveScene().path;
        var report = new StringBuilder();
        foreach (EditorBuildSettingsScene entry in EditorBuildSettings.scenes)
        {
            if (entry == null || string.IsNullOrEmpty(entry.path)) continue;
            Scene scene = EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Single);
            var changed = new List<string>();
            foreach (CanvasScaler scaler in Object.FindObjectsOfType<CanvasScaler>(true))
            {
                Canvas canvas = scaler.GetComponent<Canvas>();
                if (canvas == null || canvas.renderMode == RenderMode.WorldSpace) continue;
                if (canvas.transform.parent != null && canvas.transform.parent.GetComponentInParent<Canvas>(true) != null) continue;   // nested: follows its parent
                if (Fit(scaler)) changed.Add(scaler.gameObject.name);
            }
            if (changed.Count > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                report.AppendLine($"{entry.path}: {string.Join(", ", changed)}");
            }
            else report.AppendLine($"{entry.path}: already fits");
        }
        if (PlayerSettings.defaultWebScreenWidth != WebWidth || PlayerSettings.defaultWebScreenHeight != WebHeight)
        {
            report.AppendLine($"WebGL page size: {PlayerSettings.defaultWebScreenWidth} x {PlayerSettings.defaultWebScreenHeight} -> {WebWidth} x {WebHeight}");
            PlayerSettings.defaultWebScreenWidth = WebWidth;
            PlayerSettings.defaultWebScreenHeight = WebHeight;
            AssetDatabase.SaveAssets();
        }
        // The web page: the game fills the browser window, or a site's frame, at any size (Assets/WebGLTemplates/FitWindow).
        if (PlayerSettings.WebGL.template != WebTemplate)
        {
            report.AppendLine($"WebGL Template: {PlayerSettings.WebGL.template} -> {WebTemplate}");
            PlayerSettings.WebGL.template = WebTemplate;
            AssetDatabase.SaveAssets();
        }
        if (!string.IsNullOrEmpty(startScene)) EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
        Debug.Log("Screens fitted to any browser size:\n" + report);
    }

    // AI Takeover > Remove the time limit line from the Intro: the game has no time limit any more, so the line
    // "You have 1:00 minute" comes out of the Intro scene's text (the rest of the text stays as it is).
    [MenuItem("AI Takeover/Remove the time limit line from the Intro")]
    public static void RemoveTimeLimitLine()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string startScene = SceneManager.GetActiveScene().path;
        var line = new System.Text.RegularExpressions.Regex(@"\s*You\s+have\s+1:00\s+minutes?\s*");
        int changed = 0;
        foreach (EditorBuildSettingsScene entry in EditorBuildSettings.scenes)
        {
            if (entry == null || !entry.path.EndsWith("Intro.unity")) continue;
            Scene scene = EditorSceneManager.OpenScene(entry.path, OpenSceneMode.Single);
            foreach (TMPro.TMP_Text text in Object.FindObjectsOfType<TMPro.TMP_Text>(true))
            {
                if (text.text == null || !line.IsMatch(text.text)) continue;
                Undo.RecordObject(text, "Remove time limit line");
                text.text = line.Replace(text.text, "\n").TrimEnd() + "\n";
                EditorUtility.SetDirty(text);
                changed++;
            }
            if (changed > 0)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
            }
        }
        if (!string.IsNullOrEmpty(startScene)) EditorSceneManager.OpenScene(startScene, OpenSceneMode.Single);
        Debug.Log(changed > 0 ? "Removed \"You have 1:00 minute\" from the Intro." : "The Intro has no \"You have 1:00 minute\" line.");
    }

    // True when anything changed.
    public static bool Fit(CanvasScaler scaler)
    {
        if (scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize && scaler.referenceResolution == Reference &&
            scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand) return false;
        Undo.RecordObject(scaler, "Fit screen");
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = Reference;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        EditorUtility.SetDirty(scaler);
        return true;
    }
}
