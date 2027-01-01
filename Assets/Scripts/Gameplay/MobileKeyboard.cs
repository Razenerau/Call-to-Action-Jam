using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// The phone's own keyboard for the game's text fields (the leaderboard name, the developer panel's boxes, the city
// search) in a browser on a phone or tablet. Unity's TextMeshPro fields don't open it there by themselves, so when
// one is tapped the page's hidden text box (BrowserBridge.jslib) takes the keyboard and sends what's typed back
// here. Enter submits the field as it would on a computer; closing the keyboard or tapping elsewhere ends it.
// On a computer only the fields given to UsePageBox do this (for pasting), and nothing changes in the editor. It sets
// itself up when the game starts.
public class MobileKeyboard : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void MobileKeyboard_Open(string target, string text, int maxLength, int keys);
    [DllImport("__Internal")] private static extern void MobileKeyboard_Close();
    [DllImport("__Internal")] private static extern int MobileKeyboard_IsTouchDevice();
#endif

    // A phone or tablet in a browser (an iPad says it's a Mac, so the page is asked too).
    public static bool Needed
    {
        get
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return Application.isMobilePlatform || MobileKeyboard_IsTouchDevice() == 1;
#else
            return false;
#endif
        }
    }

    // A field is being typed in with the phone's keyboard (the game's own typing waits meanwhile).
    public static bool Typing => _instance != null && _instance._open != null;

    private static MobileKeyboard _instance;
    private TMP_InputField _open;
    private bool _wasReadOnly;
#if UNITY_WEBGL && !UNITY_EDITOR
    private bool _captureBefore;
#endif

    // Fields that use the page's text box on a computer too, in the browser: the game itself can't paste there.
    private static readonly System.Collections.Generic.List<TMP_InputField> _pageFields = new System.Collections.Generic.List<TMP_InputField>();
    public static void UsePageBox(TMP_InputField field)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        _pageFields.RemoveAll(f => f == null);
        _pageFields.Add(field);
        Make();
#endif
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void SetUp()
    {
        if (Needed) Make();
    }

    private static void Make()
    {
        if (_instance != null) return;
        var go = new GameObject("Mobile Keyboard");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<MobileKeyboard>();
    }

    private void LateUpdate()
    {
        EventSystem events = EventSystem.current;
        GameObject selected = events != null ? events.currentSelectedGameObject : null;
        TMP_InputField field = selected != null ? selected.GetComponent<TMP_InputField>() : null;
        // Tapped somewhere else: the keyboard goes.
        if (_open != null && field != _open) Finish(false, true);
        if (field == null || field == _open || !field.isActiveAndEnabled || !field.interactable) return;
        if (!JustPressed(out Vector2 at) || !Over(field, at)) return;
        if (!_pageFields.Contains(field) && !Needed) return;
        Open(field);
    }

    private static bool JustPressed(out Vector2 at)
    {
        at = Input.mousePosition;
        for (int i = 0; i < Input.touchCount; i++)
        {
            Touch t = Input.GetTouch(i);
            if (t.phase != TouchPhase.Began) continue;
            at = t.position;
            return true;
        }
        return Input.GetMouseButtonDown(0);
    }

    private static bool Over(TMP_InputField field, Vector2 at)
    {
        var rt = (RectTransform)field.transform;
        Canvas canvas = field.GetComponentInParent<Canvas>();
        Camera cam = canvas != null && canvas.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.rootCanvas.worldCamera : null;
        return RectTransformUtility.RectangleContainsScreenPoint(rt, at, cam);
    }

    private void Open(TMP_InputField field)
    {
        if (_open != null) Finish(false, true);
        _open = field;
        // The field shows what the phone's keyboard types; it doesn't take keys itself meanwhile.
        _wasReadOnly = field.readOnly;
        field.readOnly = true;
        // Which keyboard the phone shows: 0 letters, 1 numbers, 2 email.
        int keys = field.contentType == TMP_InputField.ContentType.IntegerNumber ||
                   field.contentType == TMP_InputField.ContentType.DecimalNumber ? 1
                 : field.contentType == TMP_InputField.ContentType.EmailAddress ? 2 : 0;
#if UNITY_WEBGL && !UNITY_EDITOR
        // The page's text box gets the keys, not the game.
        _captureBefore = WebGLInput.captureAllKeyboardInput;
        WebGLInput.captureAllKeyboardInput = false;
        MobileKeyboard_Open(gameObject.name, field.text ?? "", field.characterLimit, keys);
#endif
    }

    // From the page: the text so far, Enter, and the keyboard closed.
    public void OnMobileText(string text)
    {
        if (_open == null) return;
        _open.text = text;
        _open.caretPosition = _open.text.Length;
    }

    public void OnMobileSubmit(string text)
    {
        OnMobileText(text);
        Finish(true, false);
    }

    public void OnMobileDone(string text)
    {
        OnMobileText(text);
        Finish(false, false);
    }

    private void Finish(bool submit, bool closePage)
    {
        TMP_InputField field = _open;
        if (field == null) return;
        _open = null;
        field.readOnly = _wasReadOnly;
#if UNITY_WEBGL && !UNITY_EDITOR
        WebGLInput.captureAllKeyboardInput = _captureBefore;
        if (closePage) MobileKeyboard_Close();
#endif
        string text = field.text;
        if (submit) field.onSubmit.Invoke(text);
        field.onEndEdit.Invoke(text);
        if (field != null && field.isFocused) field.DeactivateInputField();
    }
}
