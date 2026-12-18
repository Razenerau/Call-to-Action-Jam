using BreakInfinity;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

// Lets the player pick up an NPC and drop it to kill it (see "Change NPC System" in the planner doc).
// A plain tap no longer kills: the NPC has to be dragged at least KillDragDistance before release.
// While it is held, the NPC stops stealing data.
// EnemyController adds this component to every NPC at startup, so nothing needs wiring in the scene.
[DisallowMultipleComponent]
public class NpcDragKill : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler
{
    [Tooltip("How far (in canvas units) the NPC must be carried before letting go kills it.")]
    public float KillDragDistance = 80f;

    [Tooltip("Scale while the NPC is held, so it reads as 'picked up'.")]
    public float HeldScale = 1.2f;

    // Data this NPC has stolen since it appeared. Refunded (with a bonus) when it is killed.
    public BigDouble Stolen { get; private set; }
    public bool IsHeld { get; private set; }

    private RectTransform _rect;
    private Animator _animator;
    private Canvas _canvas;
    private Vector3 _pickupLocalPosition;
    private Vector3 _pickupScale;
    private Vector3 _grabOffset;
    private Vector2 _pressScreenPosition;
    private int _pickupSiblingIndex;
    private bool _initialized;
    private bool _hasPickup;

    public void Init()
    {
        if (_initialized) return;
        _initialized = true;
        _rect = (RectTransform)transform;
        _animator = GetComponent<Animator>();
        _canvas = GetComponentInParent<Canvas>(true);
        _pickupScale = transform.localScale;
    }

    private void Awake() => Init();

    // Called by EnemyController when this NPC (re)appears.
    public void ResetForSpawn()
    {
        Init();
        Stolen = 0;
        IsHeld = false;
    }

    public void AddStolen(BigDouble amount)
    {
        Stolen += amount;
    }

    // Puts the NPC back where it was picked up, so the pooled object respawns in its own spot.
    public void ResetForPool()
    {
        Init();
        transform.DOKill();
        if (_hasPickup)
        {
            transform.localPosition = _pickupLocalPosition;
            transform.localScale = _pickupScale;
            transform.SetSiblingIndex(_pickupSiblingIndex);
            _hasPickup = false;
        }
        IsHeld = false;
        Stolen = 0;
        if (_animator != null) _animator.enabled = true;
    }

    public void OnInitializePotentialDrag(PointerEventData eventData)
    {
        // Follow the pointer straight away instead of waiting for the drag threshold.
        eventData.useDragThreshold = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!SceneTimer.timerIsRunning || IsHeld) return;
        Init();

        IsHeld = true;
        _hasPickup = true;
        _pressScreenPosition = eventData.position;
        _pickupLocalPosition = transform.localPosition;
        _pickupScale = transform.localScale;
        _pickupSiblingIndex = transform.GetSiblingIndex();

        // The wiggle animation would fight the drag, so pause it while held.
        if (_animator != null) _animator.enabled = false;

        transform.SetAsLastSibling();
        transform.DOKill();
        transform.DOScale(_pickupScale * HeldScale, 0.08f);

        if (TryGetLocalPoint(eventData, out Vector3 local))
        {
            _grabOffset = transform.localPosition - local;
        }
        else
        {
            _grabOffset = Vector3.zero;
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!IsHeld) return;
        if (TryGetLocalPoint(eventData, out Vector3 local))
        {
            transform.localPosition = local + _grabOffset;
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!IsHeld) return;

        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        float distance = Vector2.Distance(_pressScreenPosition, eventData.position) / Mathf.Max(scale, 0.0001f);

        if (distance >= KillDragDistance && EnemyController.Instance != null)
        {
            // Dropped: EnemyController refunds the stolen data and calls ResetForPool.
            EnemyController.Instance.OnEnemyKilled(gameObject);
            return;
        }

        // Not carried far enough: put the NPC back down where it was.
        IsHeld = false;
        _hasPickup = false;
        transform.DOKill();
        transform.SetSiblingIndex(_pickupSiblingIndex);
        transform.DOLocalMove(_pickupLocalPosition, 0.12f);
        transform.DOScale(_pickupScale, 0.12f).OnComplete(() =>
        {
            if (_animator != null) _animator.enabled = true;
        });
    }

    private bool TryGetLocalPoint(PointerEventData eventData, out Vector3 local)
    {
        local = Vector3.zero;
        RectTransform parent = transform.parent as RectTransform;
        if (parent == null) return false;

        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                parent, eventData.position, eventData.pressEventCamera, out Vector2 point))
        {
            local = new Vector3(point.x, point.y, transform.localPosition.z);
            return true;
        }
        return false;
    }
}
