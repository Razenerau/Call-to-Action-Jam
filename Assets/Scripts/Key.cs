using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

// A key of the in-game keyboard. Tapping calls OnClick (from the Button); pressing and letting go are passed on
// too, for the keys that have to be held.
public class Key : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    public TextMeshProUGUI Letter;

    public void OnClick()
    {
        if (!SceneTimer.timerIsRunning) return;

        KeyboardManager.Instance.OnKeyClick(Letter.text);
        
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (SceneTimer.timerIsRunning && KeyboardManager.Instance != null && Letter != null) KeyboardManager.Instance.OnKeyDown(Letter.text);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (KeyboardManager.Instance != null && Letter != null) KeyboardManager.Instance.OnKeyUp(Letter.text);
    }
}
