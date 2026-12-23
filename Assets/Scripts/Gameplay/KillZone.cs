using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// Ways to kill (see "NPC: Ways to kill" in the planner doc).
public enum KillZoneType
{
    Pigeon,   // main way: pigeons are AI drones and do a kill animation
    TrashCan,
    Manhole,
    Water,    // lake, river, fountain...
    Vehicle   // train or car
}

[System.Serializable]
public struct KillZoneSpawn
{
    public KillZoneType Type;
    public Vector2 Position;

    public KillZoneSpawn(KillZoneType type, Vector2 position)
    {
        Type = type;
        Position = position;
    }
}

// A highlighted spot where a carried NPC can be dropped to kill it.
// While the player holds an NPC every zone lights up; dropping the NPC inside a zone's radius
// plays that zone's kill animation, then EnemyController refunds the stolen data.
// All visuals are placeholder shapes built in code (PlaceholderShapes) until the designer's art is in.
[RequireComponent(typeof(RectTransform))]
public class KillZone : MonoBehaviour
{
    public static readonly List<KillZone> All = new List<KillZone>();

    public KillZoneType Type = KillZoneType.Pigeon;

    [Tooltip("0 for the clicker screen, 1 for the city view. NPCs only see zones of their own group.")]
    public int Group;

    [Tooltip("Drop an NPC within this distance (canvas units) of the zone to kill it here.")]
    public float Radius = 130f;

    public Color HighlightColor = new Color(1f, 0.92f, 0.2f, 0.55f);
    public Color HoverColor = new Color(1f, 0.35f, 0.25f, 0.9f);

    public bool IsBusy { get; private set; }

    private RectTransform _visual;   // moved around by kill animations
    private RectTransform _body;     // idle animation lives here
    private RectTransform _lid;      // trash can only
    private CanvasGroup _visualGroup;
    private Image _highlight;
    private Canvas _canvas;
    private bool _built;
    private bool _highlighted;
    private bool _hovered;
    private Tween _pulse;

    public static KillZone Create(Transform parent, KillZoneType type, Vector2 position)
    {
        RectTransform rt = PlaceholderShapes.AddEmpty(parent, type + " Kill Zone", position);
        KillZone zone = rt.gameObject.AddComponent<KillZone>();
        zone.Type = type;
        zone.Build();
        return zone;
    }

    private void OnEnable()
    {
        if (!All.Contains(this)) All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        LowerContainer();
    }

    // While a kill animates, the zone's container is drawn above the NPCs. Several kills can overlap, so the
    // container keeps its first place and goes back there once the last of them is done (or stopped).
    private static readonly System.Collections.Generic.Dictionary<Transform, (int index, int count)> Raised =
        new System.Collections.Generic.Dictionary<Transform, (int, int)>();
    private Transform _raisedContainer;

    private void RaiseContainer()
    {
        Transform container = transform.parent;
        if (container == null || _raisedContainer != null) return;
        _raisedContainer = container;
        if (Raised.TryGetValue(container, out var r)) Raised[container] = (r.index, r.count + 1);
        else
        {
            Raised[container] = (container.GetSiblingIndex(), 1);
            container.SetAsLastSibling();
        }
    }

    private void LowerContainer()
    {
        Transform container = _raisedContainer;
        _raisedContainer = null;
        if (container == null || !Raised.TryGetValue(container, out var r)) return;
        if (r.count > 1) { Raised[container] = (r.index, r.count - 1); return; }
        Raised.Remove(container);
        container.SetSiblingIndex(r.index);
    }

    private void Start()
    {
        Build();
    }

    private void OnDestroy()
    {
        _pulse?.Kill();
        if (_visual != null) _visual.DOKill();
        if (_body != null) _body.DOKill();
    }

    #region Highlight

    public static void SetAllHighlighted(bool on, int group = 0)
    {
        foreach (KillZone zone in All) if (zone.Group == group) zone.SetHighlighted(on);
    }

    public static int CountInGroup(int group)
    {
        int n = 0;
        foreach (KillZone zone in All) if (zone.Group == group) n++;
        return n;
    }

    // Marks the zone the NPC would land in if dropped now.
    public static void UpdateHover(Vector3 worldPosition, int group = 0)
    {
        KillZone target = FindDropTarget(worldPosition, group);
        foreach (KillZone zone in All) if (zone.Group == group) zone.SetHovered(zone == target);
    }

    public static KillZone FindDropTarget(Vector3 worldPosition, int group = 0)
    {
        KillZone best = null;
        float bestDistance = float.MaxValue;
        foreach (KillZone zone in All)
        {
            if (zone == null || !zone.isActiveAndEnabled || zone.IsBusy || zone.Group != group) continue;
            float distance = zone.CanvasDistance(worldPosition);
            if (distance <= zone.Radius && distance < bestDistance)
            {
                best = zone;
                bestDistance = distance;
            }
        }
        return best;
    }

    private float CanvasDistance(Vector3 worldPosition)
    {
        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        return Vector2.Distance(transform.position, worldPosition) / Mathf.Max(scale, 0.0001f);
    }

    private void SetHighlighted(bool on)
    {
        Build();
        _highlighted = on && !IsBusy;
        if (!_highlighted) _hovered = false;
        _highlight.enabled = _highlighted;

        _pulse?.Kill();
        _highlight.transform.localScale = Vector3.one;
        if (_highlighted)
        {
            _pulse = _highlight.transform.DOScale(1.08f, 0.4f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine);
        }
        _highlight.color = _hovered ? HoverColor : HighlightColor;
    }

    private void SetHovered(bool on)
    {
        if (_highlight == null) return;
        _hovered = on && _highlighted;
        _highlight.color = _hovered ? HoverColor : HighlightColor;
    }

    #endregion

    #region Placeholder visuals

    private void Build()
    {
        if (_built) return;
        _built = true;
        _canvas = GetComponentInParent<Canvas>();

        _highlight = PlaceholderShapes.AddImage(transform, "Highlight", PlaceholderShapes.Ring, HighlightColor,
            Vector2.one * Radius * 2f, Vector2.zero);
        _highlight.enabled = false;

        _visual = PlaceholderShapes.AddEmpty(transform, "Visual", Vector2.zero);
        _visualGroup = _visual.gameObject.AddComponent<CanvasGroup>();
        _visualGroup.blocksRaycasts = false;
        _visualGroup.interactable = false;
        _body = PlaceholderShapes.AddEmpty(_visual, "Body", Vector2.zero);

        switch (Type)
        {
            case KillZoneType.Pigeon:
                PlaceholderShapes.BuildPigeon(_body, "Pigeon", 70f, Vector2.zero);
                _body.DOAnchorPosY(5f, 0.45f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine);
                break;

            case KillZoneType.TrashCan:
                var can = new Color(0.45f, 0.55f, 0.65f);
                PlaceholderShapes.AddImage(_body, "Can", PlaceholderShapes.Square, can, new Vector2(70, 90), new Vector2(0, -5));
                for (int i = -1; i <= 1; i++)
                {
                    PlaceholderShapes.AddImage(_body, "Stripe", PlaceholderShapes.Square, PlaceholderShapes.Shade(can, 0.75f),
                        new Vector2(6, 70), new Vector2(i * 18, -5));
                }
                _lid = PlaceholderShapes.AddEmpty(_body, "Lid Hinge", new Vector2(-42, 45));
                PlaceholderShapes.AddImage(_lid, "Lid", PlaceholderShapes.Square, PlaceholderShapes.Shade(can, 0.85f),
                    new Vector2(84, 14), new Vector2(42, 0));
                break;

            case KillZoneType.Manhole:
                PlaceholderShapes.AddImage(_body, "Rim", PlaceholderShapes.Circle, new Color(0.35f, 0.35f, 0.38f), new Vector2(104, 104), Vector2.zero);
                PlaceholderShapes.AddImage(_body, "Hole", PlaceholderShapes.Circle, new Color(0.08f, 0.08f, 0.1f), new Vector2(88, 88), Vector2.zero);
                break;

            case KillZoneType.Water:
                PlaceholderShapes.AddImage(_body, "Water", PlaceholderShapes.Circle, new Color(0.2f, 0.5f, 0.9f, 0.95f), new Vector2(160, 110), Vector2.zero);
                PlaceholderShapes.AddImage(_body, "Shine", PlaceholderShapes.Circle, new Color(0.6f, 0.85f, 1f, 0.8f), new Vector2(50, 14), new Vector2(-30, 25));
                break;

            case KillZoneType.Vehicle:
                PlaceholderShapes.AddImage(_body, "Road", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.22f), new Vector2(260, 70), Vector2.zero);
                for (int i = -2; i <= 2; i++)
                {
                    PlaceholderShapes.AddImage(_body, "Line", PlaceholderShapes.Square, Color.white, new Vector2(24, 5), new Vector2(i * 50, 0));
                }
                break;
        }
    }

    #endregion

    #region Kill animations

    public void Kill(NpcDragKill npc)
    {
        Build();
        IsBusy = true;
        SetHighlighted(false);
        StartCoroutine(KillRoutine(npc));
    }

    private IEnumerator KillRoutine(NpcDragKill npc)
    {
        // Draw the zone above the NPCs while it animates.
        RaiseContainer();

        switch (Type)
        {
            case KillZoneType.Pigeon:
                int variant = Random.Range(0, 3);
                if (variant == 0) yield return PigeonBang(npc);
                else if (variant == 1) yield return PigeonCarry(npc);
                else yield return PigeonDetonate(npc);
                break;
            case KillZoneType.TrashCan: yield return TrashCan(npc); break;
            case KillZoneType.Manhole: yield return Manhole(npc); break;
            case KillZoneType.Water: yield return Water(npc); break;
            case KillZoneType.Vehicle: yield return Vehicle(npc); break;
        }

        LowerContainer();

        if (npc != null)
        {
            // The death sound and blood already played at the moment of death.
            if (npc.Killed != null) npc.Killed(npc);
            else if (EnemyController.Instance != null) EnemyController.Instance.OnEnemyKilled(npc.gameObject, effectsPlayed: true);
        }

        IsBusy = false;
    }

    // Death sound (and blood for kills that leave any), right at the moment of death.
    private static void Die(NpcDragKill npc, Vector3 worldPosition, bool blood)
    {
        if (npc != null && npc.DeathEffects != null) npc.DeathEffects(npc, worldPosition, blood);
        else if (EnemyController.Instance != null) EnemyController.Instance.PlayDeathEffects(worldPosition, blood);
    }

    private Vector3 NpcLocal(NpcDragKill npc) => transform.InverseTransformPoint(npc.WorldCenter);

    private void MoveNpcTo(NpcDragKill npc, Vector3 zoneLocal, float duration)
    {
        Vector3 offset = npc.transform.position - npc.WorldCenter;
        npc.transform.DOMove(transform.TransformPoint(zoneLocal) + offset, duration);
    }

    private void FacePigeon(float towardsX)
    {
        Vector3 s = _visual.localScale;
        s.x = towardsX < _visual.localPosition.x ? -1f : 1f;
        _visual.localScale = s;
    }

    private IEnumerator ResetVisual()
    {
        _visual.DOKill();
        _visual.localScale = Vector3.one;
        _visual.localRotation = Quaternion.identity;
        _visual.anchoredPosition = Vector2.zero;
        _visualGroup.alpha = 0f;
        yield return _visualGroup.DOFade(1f, 0.25f).WaitForCompletion();
    }

    // Placeholder for "pigeon's head turns into a gun: bang".
    private IEnumerator PigeonBang(NpcDragKill npc)
    {
        Vector3 npcLocal = NpcLocal(npc);
        Vector3 side = npcLocal + (npcLocal.x >= 0 ? Vector3.left : Vector3.right) * 75f;
        FacePigeon(npcLocal.x);
        yield return _visual.DOLocalJump(side, 40f, 2, 0.35f).WaitForCompletion();

        Image gun = PlaceholderShapes.AddImage(_visual, "Gun", PlaceholderShapes.Square, new Color(0.15f, 0.15f, 0.15f),
            new Vector2(36, 12), new Vector2(48, 28));
        gun.rectTransform.localScale = Vector3.zero;
        yield return gun.rectTransform.DOScale(1f, 0.12f).WaitForCompletion();

        Image flash = PlaceholderShapes.AddImage(transform, "Bang", PlaceholderShapes.Circle, new Color(1f, 0.95f, 0.6f), new Vector2(90, 90), npcLocal);
        flash.rectTransform.localScale = Vector3.one * 0.2f;
        flash.rectTransform.DOScale(1.5f, 0.25f);
        flash.DOFade(0f, 0.3f);
        Die(npc, npc.WorldCenter, true);
        _visual.DOPunchPosition(new Vector3(-12f * _visual.localScale.x, 0, 0), 0.2f);
        npc.transform.DORotate(new Vector3(0, 0, 90), 0.25f);
        npc.Group.DOFade(0f, 0.45f);
        yield return new WaitForSeconds(0.5f);

        Destroy(gun.gameObject);
        Destroy(flash.gameObject);
        yield return _visual.DOLocalJump(Vector3.zero, 40f, 2, 0.35f).WaitForCompletion();
        _visual.localScale = Vector3.one;
    }

    // Placeholder for "pigeon jumps on the person's head, its wings go helicopter mode and they fly away".
    private IEnumerator PigeonCarry(NpcDragKill npc)
    {
        Vector3 npcLocal = NpcLocal(npc);
        FacePigeon(npcLocal.x);
        yield return _visual.DOLocalJump(npcLocal + Vector3.up * 70f, 50f, 1, 0.35f).WaitForCompletion();

        Image rotor = PlaceholderShapes.AddImage(_visual, "Rotor", PlaceholderShapes.Square, new Color(0.3f, 0.3f, 0.35f),
            new Vector2(110, 10), new Vector2(0, 45));
        rotor.rectTransform.DORotate(new Vector3(0, 0, 360), 0.15f, RotateMode.FastBeyond360).SetLoops(-1, LoopType.Restart).SetEase(Ease.Linear);
        yield return new WaitForSeconds(0.25f);

        Die(npc, npc.WorldCenter, false);
        _visual.DOLocalMoveY(_visual.localPosition.y + 700f, 0.8f).SetEase(Ease.InQuad);
        npc.transform.DOMoveY(npc.transform.position.y + 700f * (_canvas != null ? _canvas.scaleFactor : 1f), 0.8f).SetEase(Ease.InQuad);
        npc.Group.DOFade(0f, 0.8f);
        yield return _visualGroup.DOFade(0f, 0.8f).WaitForCompletion();

        rotor.rectTransform.DOKill();
        Destroy(rotor.gameObject);
        yield return ResetVisual();
    }

    // Placeholder for "pigeon detonates".
    private IEnumerator PigeonDetonate(NpcDragKill npc)
    {
        Vector3 npcLocal = NpcLocal(npc);
        Vector3 side = npcLocal + (npcLocal.x >= 0 ? Vector3.left : Vector3.right) * 60f;
        FacePigeon(npcLocal.x);
        yield return _visual.DOLocalJump(side, 40f, 2, 0.35f).WaitForCompletion();

        Image glow = PlaceholderShapes.AddImage(_visual, "Glow", PlaceholderShapes.Circle, new Color(1f, 0.2f, 0.1f, 0f), new Vector2(90, 90), Vector2.zero);
        yield return glow.DOFade(0.8f, 0.12f).SetLoops(6, LoopType.Yoyo).WaitForCompletion();

        Vector3 middle = (side + npcLocal) * 0.5f;
        Image boom = PlaceholderShapes.AddImage(transform, "Boom", PlaceholderShapes.Circle, new Color(1f, 0.55f, 0.1f), new Vector2(80, 80), middle);
        boom.rectTransform.DOScale(3f, 0.35f);
        boom.DOFade(0f, 0.4f);
        Die(npc, transform.TransformPoint(middle), true);
        _visualGroup.alpha = 0f;
        npc.Group.alpha = 0f;
        yield return new WaitForSeconds(0.4f);

        Destroy(glow.gameObject);
        Destroy(boom.gameObject);
        yield return ResetVisual();
    }

    private IEnumerator TrashCan(NpcDragKill npc)
    {
        if (_lid != null) yield return _lid.DOLocalRotate(new Vector3(0, 0, 70), 0.15f).WaitForCompletion();
        MoveNpcTo(npc, new Vector3(0, 90, 0), 0.2f);
        yield return new WaitForSeconds(0.2f);
        MoveNpcTo(npc, new Vector3(0, 10, 0), 0.25f);
        npc.transform.DOScale(npc.transform.localScale * 0.2f, 0.25f);
        npc.Group.DOFade(0f, 0.25f);
        yield return new WaitForSeconds(0.25f);
        Die(npc, npc.WorldCenter, false);
        if (_lid != null) yield return _lid.DOLocalRotate(Vector3.zero, 0.1f).WaitForCompletion();
        yield return _body.DOShakeAnchorPos(0.3f, 8f).WaitForCompletion();
        _body.anchoredPosition = Vector2.zero;
    }

    private IEnumerator Manhole(NpcDragKill npc)
    {
        MoveNpcTo(npc, Vector3.zero, 0.15f);
        yield return new WaitForSeconds(0.15f);
        Die(npc, npc.WorldCenter, false);
        npc.transform.DORotate(new Vector3(0, 0, 360), 0.4f, RotateMode.FastBeyond360);
        npc.transform.DOScale(Vector3.zero, 0.4f).SetEase(Ease.InBack);
        yield return new WaitForSeconds(0.45f);
    }

    private IEnumerator Water(NpcDragKill npc)
    {
        MoveNpcTo(npc, Vector3.zero, 0.15f);
        yield return new WaitForSeconds(0.15f);
        Die(npc, npc.WorldCenter, false);
        MoveNpcTo(npc, new Vector3(0, -25, 0), 0.6f);
        npc.Group.DOFade(0f, 0.6f);
        for (int i = 0; i < 4; i++)
        {
            Image bubble = PlaceholderShapes.AddImage(transform, "Bubble", PlaceholderShapes.Ring, new Color(0.8f, 0.95f, 1f),
                new Vector2(16, 16), new Vector2(Random.Range(-30f, 30f), 0));
            bubble.rectTransform.DOAnchorPosY(70f, 0.5f);
            bubble.DOFade(0f, 0.5f).OnComplete(() => Destroy(bubble.gameObject));
            yield return new WaitForSeconds(0.12f);
        }
        yield return new WaitForSeconds(0.2f);
    }

    private IEnumerator Vehicle(NpcDragKill npc)
    {
        MoveNpcTo(npc, Vector3.zero, 0.15f);
        RectTransform car = PlaceholderShapes.AddEmpty(transform, "Car", new Vector2(-320, 10));
        PlaceholderShapes.AddImage(car, "Car Body", PlaceholderShapes.Square, new Color(0.85f, 0.2f, 0.2f), new Vector2(110, 45), Vector2.zero);
        PlaceholderShapes.AddImage(car, "Wheel", PlaceholderShapes.Circle, Color.black, new Vector2(24, 24), new Vector2(-30, -22));
        PlaceholderShapes.AddImage(car, "Wheel", PlaceholderShapes.Circle, Color.black, new Vector2(24, 24), new Vector2(30, -22));
        car.DOAnchorPosX(320f, 0.6f).SetEase(Ease.Linear);
        yield return new WaitForSeconds(0.28f);

        float scale = _canvas != null ? _canvas.scaleFactor : 1f;
        Die(npc, npc.WorldCenter, true);
        npc.transform.DOMove(npc.transform.position + new Vector3(250f, 180f, 0) * scale, 0.4f);
        npc.transform.DORotate(new Vector3(0, 0, -720), 0.4f, RotateMode.FastBeyond360);
        npc.Group.DOFade(0f, 0.4f);
        yield return new WaitForSeconds(0.4f);
        Destroy(car.gameObject);
    }

    #endregion
}
