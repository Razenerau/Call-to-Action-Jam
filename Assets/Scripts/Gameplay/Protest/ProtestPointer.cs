using UnityEngine;
using UnityEngine.EventSystems;

// Passes taps and drags on a part of the protest round (the board, the pigeon card) to ProtestRound.
// The round adds it when the game starts, so nothing needs to be set here.
public class ProtestPointer : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public System.Action<PointerEventData> Down, Up, Click, BeginDrag, Drag, EndDrag;

    public void OnPointerDown(PointerEventData eventData) => Down?.Invoke(eventData);
    public void OnPointerUp(PointerEventData eventData) => Up?.Invoke(eventData);
    public void OnPointerClick(PointerEventData eventData) => Click?.Invoke(eventData);
    public void OnBeginDrag(PointerEventData eventData) => BeginDrag?.Invoke(eventData);
    public void OnDrag(PointerEventData eventData) => Drag?.Invoke(eventData);
    public void OnEndDrag(PointerEventData eventData) => EndDrag?.Invoke(eventData);
}
