using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.UI;

// The pixel look: in the browser the whole game (every screen and window) is drawn with fewer, bigger pixels that
// the page scales up sharp, like a retro pixel game. Turned on and sized in GameManager > Pixel look. Taps still
// land where they look, since the browser and Unity both know the page is scaled. It only shows in a browser
// build: the editor's Game view stays sharp.
public static class PixelLook
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void PixelLook_Set(int on, float pixelSize, float refWidth, float refHeight, int mode, float match);
#endif

    private static bool _sentOn;
    private static float _sentSize = -1f;

    // on: the pixel look; pixelSize: how many of the layout's units (the 1080 x 1920 design) one pixel covers.
    public static void Apply(bool on, float pixelSize, CanvasScaler scaler, bool force = false)
    {
        if (!force && on == _sentOn && Mathf.Approximately(pixelSize, _sentSize)) return;
        _sentOn = on;
        _sentSize = pixelSize;
        Vector2 reference = scaler != null && scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize
            ? scaler.referenceResolution : new Vector2(1080f, 1920f);
        int mode = scaler == null ? 1 : scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Expand ? 1
                 : scaler.screenMatchMode == CanvasScaler.ScreenMatchMode.Shrink ? 2 : 0;
        float match = scaler != null ? scaler.matchWidthOrHeight : 0.5f;
#if UNITY_WEBGL && !UNITY_EDITOR
        PixelLook_Set(on ? 1 : 0, Mathf.Max(1f, pixelSize), reference.x, reference.y, mode, match);
#endif
    }
}
