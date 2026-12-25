using UnityEngine;
using UnityEngine.EventSystems;

// Tells the city view where the big map was tapped (a tap, not a drag), for placing pigeons.
// The city view adds it to the big map's viewport when the game starts.
public class MapTap : MonoBehaviour, IPointerClickHandler
{
    public System.Action<PointerEventData> Tapped;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (!eventData.dragging) Tapped?.Invoke(eventData);
    }
}
