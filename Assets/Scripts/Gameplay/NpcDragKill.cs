using BreakInfinity;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;

// Lets the player pick up an NPC and drop it on a highlighted kill spot (see "NPC: Drag and drop to kill"
// in the planner doc). A plain tap no longer kills. While held, every KillZone lights up; dropping the NPC
// inside one plays that zone's kill animation. Dropped on regular ground, the NPC falls to the ground right
// where it was let go, unharmed. While held it hangs from the Drag Cursor sprite by its head and swings like
// a rag doll: the body sways behind the pointer and the arms and legs flail (see Limbs).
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
    // Set by the city view: where an NPC let go of at this spot (its feet, in its parent's space) lands.
    // When empty it simply drops a little lower on the screen.
    public System.Func<NpcDragKill, Vector3, Vector3> Dropped;
    // Set by the city view: called first when an NPC is let go of off any kill spot (its feet, in its parent's
    // space). Returning true means the ground there kills it (water) and the city view takes it from here.
    public System.Func<NpcDragKill, Vector3, bool> DroppedOnDeadlyGround;
    // Set by the city view (Takeover III): others picked up together with this one. They hang next to it,
    // follow the pointer and share its fate: killed with it, or dropped with it.
    public System.Func<NpcDragKill, System.Collections.Generic.List<NpcDragKill>> PickUpWith;
    [Tooltip("Takeover III: how close the others hang to the one you hold, compared to how far apart they stood.")]
    public float CarrySpacing = 0.6f;

    [Header("Rag doll")]
    [Tooltip("Arms and legs (pivot at the shoulder or hip) that dangle and flail while the NPC is held.")]
    public RectTransform[] Limbs;
    [Tooltip("Wobbles a little on its neck while held.")]
    public RectTransform Head;
    [Tooltip("How far the body swings behind the pointer: degrees per (canvas units per second).")]
    public float SwingPerSpeed = 0.06f;
    [Tooltip("Springiness of the swing. Lower is floppier.")]
    public float SwingStiffness = 55f;
    public float SwingDamping = 4.5f;
    [Tooltip("Size of the Drag Cursor drawn holding the NPC, in canvas units.")]
    public float CursorSize = 80f;
    [Tooltip("Where the cursor is drawn (on top of everything). Empty: next to the NPC.")]
    public RectTransform CursorLayer;

    // Data this NPC has stolen since it appeared. Refunded (with a bonus) when it is killed.
    public BigDouble Stolen { get; private set; }
    public bool IsHeld { get; private set; }
    // True while a kill zone is playing its kill animation on this NPC.
    public bool IsDying { get; private set; }
    // True for the moment it falls back to the ground after being let go.
    public bool IsLanding { get; private set; }
    // Held, dying or landing: something else is moving it.
    public bool IsBusy => IsHeld || IsDying || IsLanding;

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
    private Vector2 _pressScreenPosition;
    private int _pickupSiblingIndex;
    private bool _initialized;
    private bool _hasPickup;

    // The rag doll: the NPC hangs from the pointer (_cursorLocal) by its head, _hangOffset away from its pivot.
    private Vector3 _cursorLocal, _lastCursor, _hangOffset;
    private Vector2 _velocity;
    private float _angle, _angularVelocity, _heldTime;
    private float[] _limbAngle, _limbVelocity;
    private Quaternion[] _limbRest;
    private Quaternion _headRest;
    private RectTransform _cursor;
    private readonly System.Collections.Generic.List<NpcDragKill> _carried = new System.Collections.Generic.List<NpcDragKill>();
    private NpcDragKill _carrier;
    private Vector3 _carryOffset;

    // The arrow that holds the NPC: the Drag Cursor sprite from the Sprites folder (set on EnemyController).
    // Its tip is at this point of the picture.
    private static readonly Vector2 CursorTip = new Vector2(0.212f, 0.958f);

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
        IsLanding = false;
    }

    // Starts a death that isn't a drop on a kill spot (an explosion, for example).
    public void BeginDeath()
    {
        Init();
        if (IsHeld && _carrier == null) KillZone.SetAllHighlighted(false, ZoneGroup);
        DropCarried();
        _carrier = null;
        IsHeld = false;
        IsLanding = false;
        IsDying = true;
        HideCursor();
        ResetPose(0f);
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
        IsLanding = false;
        Stolen = 0;
        _carrier = null;
        _carried.Clear();
        HideCursor();
        ResetPose(0f);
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

        Vector3 head = StartHold();
        _pressScreenPosition = eventData.position;
        KillZone.SetAllHighlighted(true, ZoneGroup);
        _cursorLocal = TryGetLocalPoint(eventData, out Vector3 local) ? local : head;
        _lastCursor = _cursorLocal;
        ShowCursor();
        ApplyHang();

        // Takeover III: the ones standing close by come along.
        _carried.Clear();
        if (PickUpWith != null)
        {
            System.Collections.Generic.List<NpcDragKill> others = PickUpWith(this);
            if (others != null)
                foreach (NpcDragKill other in others)
                {
                    if (other == null || other == this || other.IsBusy || other.transform.parent != transform.parent) continue;
                    Vector3 otherHead = other.StartHold();
                    other._carrier = this;
                    other._carryOffset = (otherHead - head) * CarrySpacing;
                    other._cursorLocal = other._lastCursor = _cursorLocal + other._carryOffset;
                    other.ApplyHang();
                    _carried.Add(other);
                }
        }
        transform.SetAsLastSibling();
    }

    // Lifts the NPC off the ground (picked up, or carried along with another). Returns its head (parent space).
    private Vector3 StartHold()
    {
        Init();
        // Caught again while still falling: keep the size it had on the ground.
        bool wasLanding = IsLanding;
        IsLanding = false;
        IsHeld = true;
        _hasPickup = true;
        _carrier = null;
        _pickupLocalPosition = transform.localPosition;
        if (!wasLanding)
        {
            _pickupScale = transform.localScale;
            _pickupRotation = transform.localRotation;
        }
        _pickupSiblingIndex = transform.GetSiblingIndex();

        // The wiggle animation would fight the drag, so pause it while held.
        if (_animator != null) _animator.enabled = false;

        transform.SetAsLastSibling();
        transform.DOKill();
        transform.localRotation = Quaternion.identity;

        // Picked up by the head: the body hangs below the pointer (and looks a bit bigger, lifted up).
        Vector3 head = transform.parent.InverseTransformPoint(_rect.TransformPoint(new Vector3(_rect.rect.center.x, _rect.rect.yMax - _rect.rect.height * 0.06f, 0f)));
        _hangOffset = (transform.localPosition - head) * HeldScale;
        transform.localScale = _pickupScale * HeldScale;
        _velocity = Vector2.zero;
        _angle = 0f;
        _angularVelocity = 0f;
        _heldTime = 0f;
        PrepareLimbs();
        return head;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (!IsHeld || _carrier != null) return;
        if (TryGetLocalPoint(eventData, out Vector3 local)) _cursorLocal = local;
        ApplyHang();
        KillZone.UpdateHover(WorldCenter, ZoneGroup);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!IsHeld || _carrier != null) return;
        KillZone.SetAllHighlighted(false, ZoneGroup);
        HideCursor();

        // Dropped on a kill spot: the zone animates the kill, then EnemyController refunds the stolen data.
        KillZone zone = KillZone.FindDropTarget(WorldCenter, ZoneGroup);
        if (zone != null)
        {
            IsHeld = false;
            IsDying = true;
            transform.DOKill();
            ResetPose(0f);
            transform.localRotation = Quaternion.identity;
            zone.Kill(this);
            KillCarried();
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
                ResetPose(0f);
                DeathEffects?.Invoke(this, WorldCenter, true);
                Killed(this);
                KillCarried();
                return;
            }
            if (EnemyController.Instance != null)
            {
                KillCarried();
                EnemyController.Instance.OnEnemyKilled(gameObject);
                return;
            }
        }

        // Dropped somewhere that kills by itself, like water.
        DropCarried();
        if (DroppedOnDeadlyGround != null)
        {
            transform.SetSiblingIndex(_pickupSiblingIndex);
            if (DroppedOnDeadlyGround(this, transform.localPosition)) return;
        }
        Land();
    }

    // Dropped on regular ground: it falls to the ground right where it was let go, unharmed.
    private void Land()
    {
        IsHeld = false;
        IsLanding = true;
        _hasPickup = false;
        _carrier = null;
        transform.DOKill();
        transform.SetSiblingIndex(Mathf.Min(_pickupSiblingIndex, transform.parent.childCount - 1));
        Vector3 feet = transform.localPosition;
        Vector3 ground = Dropped != null ? Dropped(this, feet) : feet + Vector3.down * (_rect.rect.height * 0.3f * _pickupScale.y);
        _pickupLocalPosition = ground;
        ResetPose(0.25f);
        transform.DOLocalRotate(Vector3.zero, 0.2f);
        transform.DOScale(_pickupScale, 0.25f);
        transform.DOLocalMove(ground, 0.4f).SetEase(Ease.OutBounce).OnComplete(() =>
        {
            IsLanding = false;
            if (_animator != null) _animator.enabled = true;
        });
    }

    // Takeover III: the ones carried along are let go too, each where it hangs (water still drowns them).
    private void DropCarried()
    {
        foreach (NpcDragKill other in _carried)
        {
            if (other == null || other._carrier != this || !other.IsHeld) continue;
            other._carrier = null;
            if (other.DroppedOnDeadlyGround != null)
            {
                other.transform.SetSiblingIndex(Mathf.Min(other._pickupSiblingIndex, other.transform.parent.childCount - 1));
                if (other.DroppedOnDeadlyGround(other, other.transform.localPosition)) continue;
            }
            other.Land();
        }
        _carried.Clear();
    }

    // Takeover III: the ones carried along die with the one dropped on a kill spot.
    private void KillCarried()
    {
        foreach (NpcDragKill other in _carried)
        {
            if (other == null || other._carrier != this || !other.IsHeld) continue;
            other._carrier = null;
            other.IsHeld = false;
            other.IsDying = true;
            other.ResetPose(0f);
            other.transform.DOKill();
            if (other.Killed != null)
            {
                NpcDragKill dying = other;
                dying.DeathEffects?.Invoke(dying, dying.WorldCenter, true);
                dying.transform.DOPunchRotation(new Vector3(0f, 0f, 25f), 0.2f);
                dying.transform.DOScale(0f, 0.22f).SetEase(Ease.InBack).OnComplete(() => dying.Killed?.Invoke(dying));
            }
            else if (EnemyController.Instance != null) EnemyController.Instance.OnEnemyKilled(other.gameObject);
        }
        _carried.Clear();
    }

    private void Update()
    {
        if (!IsHeld) return;
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
        if (_carrier != null)
        {
            // Carried along (Takeover III): hangs next to the one being held.
            if (!_carrier.IsHeld || _carrier.IsDying) { _carrier = null; Land(); return; }
            _cursorLocal = _carrier._cursorLocal + _carryOffset;
        }
        _heldTime += dt;

        // How fast the pointer moves (smoothed), and the body swinging behind it on a spring.
        Vector2 v = (_cursorLocal - _lastCursor) / dt;
        _lastCursor = _cursorLocal;
        _velocity = Vector2.Lerp(_velocity, v, 1f - Mathf.Exp(-dt * 12f));
        float target = Mathf.Clamp(-_velocity.x * SwingPerSpeed, -80f, 80f) + Mathf.Sin(_heldTime * 3.1f) * 5f;
        _angularVelocity += ((target - _angle) * SwingStiffness - _angularVelocity * SwingDamping) * dt;
        _angle = Mathf.Clamp(_angle + _angularVelocity * dt, -110f, 110f);
        ApplyHang();

        // Arms and legs keep pointing roughly down, lag behind the swing and flail when shaken.
        float shake = Mathf.Clamp01(_velocity.magnitude / 900f);
        if (Limbs != null && _limbAngle != null)
            for (int i = 0; i < Limbs.Length; i++)
            {
                if (Limbs[i] == null) continue;
                float side = (i % 2 == 0) ? 1f : -1f;
                float limbTarget = -_angle * 0.85f - _angularVelocity * 0.08f
                                   + Mathf.Sin(_heldTime * (13f + i * 2f) + i) * (8f + 30f * shake)
                                   + side * 10f;
                _limbVelocity[i] += ((limbTarget - _limbAngle[i]) * 90f - _limbVelocity[i] * 6f) * dt;
                _limbAngle[i] = Mathf.Clamp(_limbAngle[i] + _limbVelocity[i] * dt, -150f, 150f);
                Limbs[i].localRotation = _limbRest[i] * Quaternion.Euler(0f, 0f, _limbAngle[i]);
            }
        if (Head != null)
            Head.localRotation = _headRest * Quaternion.Euler(0f, 0f, -_angle * 0.35f + Mathf.Sin(_heldTime * 7f) * (6f + 14f * shake));

        if (_cursor != null)
        {
            _cursor.position = transform.parent.TransformPoint(_cursorLocal);
            _cursor.SetAsLastSibling();
        }
    }

    // The NPC hangs from the pointer, turned by the swing.
    private void ApplyHang()
    {
        Quaternion turn = Quaternion.Euler(0f, 0f, _angle);
        transform.localRotation = turn;
        transform.localPosition = _cursorLocal + turn * _hangOffset;
    }

    private void PrepareLimbs()
    {
        // The rest pose is read once, the first time the NPC is picked up.
        int n = Limbs != null ? Limbs.Length : 0;
        bool first = _limbAngle == null || _limbAngle.Length != n;
        if (first)
        {
            _limbAngle = new float[n];
            _limbVelocity = new float[n];
            _limbRest = new Quaternion[n];
            for (int i = 0; i < n; i++) _limbRest[i] = Limbs[i] != null ? Limbs[i].localRotation : Quaternion.identity;
            if (Head != null) _headRest = Head.localRotation;
        }
        for (int i = 0; i < n; i++)
        {
            _limbAngle[i] = 0f;
            _limbVelocity[i] = 0f;
            if (Limbs[i] != null) Limbs[i].DOKill();
        }
        if (Head != null) Head.DOKill();
    }

    // Arms, legs and head back to how they were before the pick-up.
    private void ResetPose(float time)
    {
        if (_limbRest != null && Limbs != null)
            for (int i = 0; i < Limbs.Length && i < _limbRest.Length; i++)
            {
                if (Limbs[i] == null) continue;
                Limbs[i].DOKill();
                if (time > 0f) Limbs[i].DOLocalRotateQuaternion(_limbRest[i], time).SetEase(Ease.OutBack);
                else Limbs[i].localRotation = _limbRest[i];
            }
        if (Head != null && _limbRest != null)
        {
            Head.DOKill();
            if (time > 0f) Head.DOLocalRotateQuaternion(_headRest, time);
            else Head.localRotation = _headRest;
        }
    }

    private void ShowCursor()
    {
        HideCursor();
        Sprite sprite = EnemyController.Instance != null ? EnemyController.Instance.DragCursorSprite : null;
        Transform parent = CursorLayer != null ? CursorLayer : transform.parent;
        if (parent == null) return;
        var go = new GameObject("Drag Cursor", typeof(RectTransform));
        _cursor = (RectTransform)go.transform;
        _cursor.SetParent(parent, false);
        _cursor.anchorMin = _cursor.anchorMax = new Vector2(0.5f, 0.5f);
        _cursor.sizeDelta = new Vector2(CursorSize, CursorSize);
        _cursor.localScale = Vector3.one * 1.25f;
        var image = go.AddComponent<UnityEngine.UI.Image>();
        image.raycastTarget = false;
        if (sprite != null)
        {
            image.sprite = sprite;
            image.preserveAspect = true;
            _cursor.pivot = CursorTip;
        }
        else
        {
            // No sprite set: a plain white dot marks the grab.
            image.sprite = PlaceholderShapes.Circle;
            _cursor.sizeDelta = new Vector2(CursorSize, CursorSize) * 0.35f;
            _cursor.pivot = new Vector2(0.5f, 0.5f);
        }
        _cursor.position = transform.parent.TransformPoint(_cursorLocal);
        _cursor.DOScale(1f, 0.12f).SetEase(Ease.OutBack);
    }

    private void HideCursor()
    {
        if (_cursor == null) return;
        _cursor.DOKill();
        Destroy(_cursor.gameObject);
        _cursor = null;
    }

    private void OnDisable()
    {
        HideCursor();
    }

    private void OnDestroy()
    {
        HideCursor();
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
