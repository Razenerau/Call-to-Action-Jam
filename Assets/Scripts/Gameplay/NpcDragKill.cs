using BreakInfinity;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

// Lets the player pick up an NPC and drop it on a highlighted kill spot (see "NPC: Drag and drop to kill"
// in the planner doc). A plain tap no longer kills. While held, every KillZone lights up; dropping the NPC
// inside one plays that zone's kill animation. Dropped on regular ground, the NPC is put back unharmed.
// While it is held or dying, the NPC stops stealing data.
// EnemyController adds this component to every NPC at startup, so nothing needs wiring in the scene.
[DisallowMultipleComponent]
public class NpcDragKill : MonoBehaviour,
    IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler
{
    [Tooltip("Only used when the scene has no kill zones: how far (canvas units) the NPC must be carried before letting go kills it.")]
    public float KillDragDistance = 80f;

    [Tooltip("Scale while the NPC is held, so it reads as 'picked up'.")]
    public float HeldScale = 1.2f;

    // Which kill zones this NPC can be dropped on: 0 for the clicker screen, 1 for the city view.
    public int ZoneGroup;
    // The city district this human comes from, or -1.
    public int District = -1;
    // Set by the city view: what happens once a kill animation is done. When empty, EnemyController handles it.
    public System.Action<NpcDragKill> Killed;
    // Set by the city view: the death sound and blood (position, with blood). When empty, EnemyController plays them.
    public System.Action<NpcDragKill, Vector3, bool> DeathEffects;

    // Data this NPC has stolen since it appeared. Refunded (with a bonus) when it is killed.
    public BigDouble Stolen { get; private set; }
    public bool IsHeld { get; private set; }
    // True while a kill zone is playing its kill animation on this NPC.
    public bool IsDying { get; private set; }

    // Middle of the NPC's rect in world space (its pivot may not be in the middle).
    public Vector3 WorldCenter
    {
        get
        {
            Init();
            return _rect.TransformPoint(_rect.rect.center);
        }
    }

    // Used by kill animations to fade the NPC out.
    public CanvasGroup Group
    {
        get
        {
            if (_group == null)
            {
                _group = GetComponent<CanvasGroup>();
                if (_group == null) _group = gameObject.AddComponent<CanvasGroup>();
            }
            return _group;
        }
    }

    private RectTransform _rect;
    private Animator _animator;
    private Canvas _canvas;
    private Vector3 _pickupLocalPosition;
    private Vector3 _pickupScale;
    private Quaternion _pickupRotation;
    private CanvasGroup _group;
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
        IsDying = false;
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
        if (_group != null)
        {
            _group.DOKill();
            _group.alpha = 1f;
        }
        if (_hasPickup)
        {
            transform.localPosition = _pickupLocalPosition;
            transform.localScale = _pickupScale;
            transform.localRotation = _pickupRotation;
            transform.SetSiblingIndex(_pickupSiblingIndex);
            _hasPickup = false;
        }
        IsHeld = false;
        IsDying = false;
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
        if (!SceneTimer.timerIsRunning || IsHeld || IsDying) return;
        Init();

        // Tap to kill power-up (city only): one tap and they're gone.
        if (Killed != null && Boosts.IsActive(BoostType.TapToKill))
        {
            IsDying = true;
            DeathEffects?.Invoke(this, WorldCenter, true);
            transform.DOKill();
            transform.DOPunchRotation(new Vector3(0f, 0f, 25f), 0.2f);
            transform.DOScale(0f, 0.22f).SetEase(Ease.InBack).OnComplete(() => Killed?.Invoke(this));
            return;
        }

        IsHeld = true;
        _hasPickup = true;
        _pressScreenPosition = eventData.position;
        _pickupLocalPosition = transform.localPosition;
        _pickupScale = transform.localScale;
        _pickupRotation = transform.localRotation;
        _pickupSiblingIndex = transform.GetSiblingIndex();

        // The wiggle animation would fight the drag, so pause it while held.
        if (_animator != null) _animator.enabled = false;

        transform.SetAsLastSibling();
        transform.DOKill();
        transform.DOScale(_pickupScale * HeldScale, 0.08f);
        KillZone.SetAllHighlighted(true, ZoneGroup);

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
            _pickupLocalPosition = transform.localPosition;
        }
        KillZone.UpdateHover(WorldCenter, ZoneGroup);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!IsHeld) return;
        KillZone.SetAllHighlighted(false, ZoneGroup);

        // Dropped on a kill spot: the zone animates the kill, then EnemyController refunds the stolen data.
        KillZone zone = KillZone.FindDropTarget(WorldCenter, ZoneGroup);
        if (zone != null)
        {
            IsHeld = false;
            IsDying = true;
            transform.DOKill();
            zone.Kill(this);
            return;
        }

        // Fallback for scenes without kill zones: carrying it far enough kills it.
        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        float distance = Vector2.Distance(_pressScreenPosition, eventData.position) / Mathf.Max(scale, 0.0001f);
        if (KillZone.CountInGroup(ZoneGroup) == 0 && distance >= KillDragDistance)
        {
            if (Killed != null)
            {
                IsHeld = false;
                IsDying = true;
                DeathEffects?.Invoke(this, WorldCenter, true);
                Killed(this);
                return;
            }
            if (EnemyController.Instance != null)
            {
                EnemyController.Instance.OnEnemyKilled(gameObject);
                return;
            }
        }

        // Dropped on regular ground: put the NPC back where it was, unharmed.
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
