using System;
using UnityEngine;
using UnityEngine.EventSystems;

// A click on this object itself (pressed and let go on it), not on anything inside it. For dim backgrounds
// that close a window: clicks on the window's own parts don't count.
public class BackdropClick : MonoBehaviour, IPointerClickHandler
{
    public Action Clicked;

    public void OnPointerClick(PointerEventData e)
    {
        if (e.pointerPressRaycast.gameObject == gameObject && e.pointerCurrentRaycast.gameObject == gameObject) Clicked?.Invoke();
    }
}
