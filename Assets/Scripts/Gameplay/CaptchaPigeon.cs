using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Rooftop Pigeon: a side-scrolling captcha. The pigeon walks with the joystick and hops with the JUMP button (one
// more flap in the air), from rooftop to rooftop, eating the breadcrumbs (3, then 4, 5, 6). Falling between roofs or
// bumping into a patrol bot costs a life; landing on a bot from above knocks it out. 3 lives.
// The rooftops are made at random each time; sizes and speeds are in tiles (the board is View Tiles tall).
public partial class CaptchaManager
{
    [Header("Rooftop Pigeon (in tiles; the board is View Tiles tall)")]
    public bool RooftopPigeon = true;
    public float PigeonViewTiles = 8f;
    [Tooltip("Tiles per second with the stick pushed all the way.")]
    public float PigeonRunSpeed = 3.6f;
    public float PigeonJumpSpeed = 9.5f;
    public float PigeonGravity = 24f;
    [Tooltip("Extra flaps in the air (0: one jump only).")]
    public int PigeonAirFlaps = 1;
    [Tooltip("Chance of a patrol bot on each rooftop after the first two.")]
    [Range(0f, 1f)] public float PatrolBotChance = 0.5f;
    public float PatrolBotSpeed = 1.2f;
    public Color RoofColor = new Color(0.1f, 0.13f, 0.1f, 1f);
    public Color RoofEdgeColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color CrumbColor = new Color(1f, 0.78f, 0.12f, 1f);
    public Color PatrolBotColor = new Color(1f, 0.15f, 0.2f, 1f);

    private static readonly string[] PigeonArt =
    {
        "......###...",
        ".....#####..",
        ".....##.##xx",
        ".....#####x.",
        "..xx######..",
        ".xxxx######.",
        "xxxxxx#####.",
        ".xxxxx####..",
        "..xxxxx##...",
        "....x..x....",
        "...xx.xx....",
    };

    private static readonly string[] PatrolBotArt =
    {
        "....##....",
        "....##....",
        "..######..",
        ".##x##x##.",
        "##########",
        "##########",
        ".x.x..x.x.",
    };

    private class PatrolBot
    {
        public float X, Y, MinX, MaxX, Dir = 1f;
        public Image Image;
    }

    private class Crumb
    {
        public Vector2 At;
        public Image Image;
    }

    private RectTransform _world;
    private Image _pigeon;
    private readonly List<Rect> _solids = new List<Rect>();
    private readonly List<PatrolBot> _patrolBots = new List<PatrolBot>();
    private readonly List<Crumb> _crumbs = new List<Crumb>();
    private Vector2 _pigeonAt, _pigeonVelocity, _checkpoint;
    private bool _grounded;
    private float _coyote, _pigeonSafe, _levelWidth, _walkTime;
    private int _flapsLeft, _crumbsEaten;
    private float _tile;

    private const float PigeonW = 0.8f, PigeonH = 0.75f, BotW = 0.8f, BotH = 0.6f;

    private void PigeonStart()
    {
        _crumbsEaten = 0;
        RectTransform arena = MakeArena("Rooftop Board");
        Rect r = arena.rect;
        _tile = r.height / Mathf.Max(3f, PigeonViewTiles);
        _world = NewRect(arena, "Rooftops");
        _world.anchorMin = _world.anchorMax = _world.pivot = Vector2.zero;
        _world.sizeDelta = Vector2.zero;
        _solids.Clear();
        _patrolBots.Clear();
        _crumbs.Clear();

        // The rooftops: a start roof, one roof (and its crumb) per crumb to eat, an end roof.
        float x = 0f;
        float height = 2f;
        AddRoof(x, 6f, height);
        _checkpoint = new Vector2(1.5f, height);
        x += 6f;
        for (int i = 0; i < _goal; i++)
        {
            float gap = Random.Range(1.2f, 2.4f);
            float before = height;
            height = Mathf.Clamp(height + Random.Range(-1, 2), 1f, 3f);
            float width = Random.Range(4, 7);
            float roofX = x + gap;
            AddRoof(roofX, width, height);
            int kind = Random.Range(0, 3);
            if (kind == 0)
                AddCrumb(new Vector2(x + gap / 2f, Mathf.Max(before, height) + 1.4f));   // over the gap: eaten mid-jump
            else if (kind == 1 && width >= 5f)
            {
                // A ledge over the roof, the crumb on it.
                var ledge = new Rect(roofX + width / 2f - 1f, height + 2f, 2f, 0.35f);
                AddSolid(ledge, ledge: true);
                AddCrumb(new Vector2(ledge.center.x, ledge.yMax + 0.5f));
            }
            else AddCrumb(new Vector2(roofX + width * 0.6f, height + 0.5f));
            if (i >= 1 && width >= 4f && Random.value < PatrolBotChance) AddPatrolBot(roofX, width, height);
            x = roofX + width;
        }
        float lastGap = Random.Range(1.2f, 2f);
        AddRoof(x + lastGap, 5f, height);
        _levelWidth = x + lastGap + 5f;

        Sprite pigeonArt = PlaceholderShapes.PixelArt("Captcha Pigeon", PigeonArt);
        _pigeon = PlaceholderShapes.AddImage(_world, "Pigeon", pigeonArt, PlayerColor, new Vector2(PigeonW * 1.15f, PigeonH * 1.15f) * _tile, Vector2.zero);
        _pigeon.raycastTarget = false;
        _pigeon.rectTransform.pivot = new Vector2(0.5f, 0f);
        ArenaHint("STICK TO WALK\n<size=70%>JUMP TO HOP (TAP IT AGAIN TO FLAP)</size>", new Vector2(0f, r.height * 0.15f));
        PigeonRespawn();
        _pigeonSafe = 0f;
    }

    private void AddRoof(float x, float width, float height)
    {
        AddSolid(new Rect(x, -1f, width, height + 1f), ledge: false);
    }

    private void AddSolid(Rect box, bool ledge)
    {
        _solids.Add(box);
        Image body = PlaceholderShapes.AddImage(_world, ledge ? "Ledge" : "Roof", PlaceholderShapes.Square, ledge ? RoofEdgeColor : RoofColor,
            box.size * _tile, box.center * _tile);
        body.raycastTarget = false;
        if (ledge) return;
        Image edge = PlaceholderShapes.AddImage(body.rectTransform, "Edge", PlaceholderShapes.Square, RoofEdgeColor,
            new Vector2(box.width * _tile, Mathf.Max(4f, _tile * 0.12f)), new Vector2(0f, box.height * _tile / 2f - Mathf.Max(4f, _tile * 0.12f) / 2f));
        edge.raycastTarget = false;
        // A few lit windows.
        for (float wx = box.xMin + 0.6f; wx < box.xMax - 0.4f; wx += 1.1f)
            for (float wy = 0.4f; wy < box.yMax - 0.5f; wy += 1f)
            {
                if (Random.value < 0.45f) continue;
                Image window = PlaceholderShapes.AddImage(body.rectTransform, "Window", PlaceholderShapes.Square, new Color(RoofEdgeColor.r, RoofEdgeColor.g, RoofEdgeColor.b, 0.18f),
                    Vector2.one * _tile * 0.3f, (new Vector2(wx, wy) - box.center) * _tile);
                window.raycastTarget = false;
            }
    }

    private void AddCrumb(Vector2 at)
    {
        Image img = PlaceholderShapes.AddImage(_world, "Crumb", PlaceholderShapes.Square, CrumbColor, Vector2.one * _tile * 0.3f, at * _tile);
        img.raycastTarget = false;
        img.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
        img.rectTransform.DOAnchorPosY(at.y * _tile + _tile * 0.12f, 0.5f).SetLoops(-1, LoopType.Yoyo).SetEase(Ease.InOutSine).SetLink(img.gameObject);
        _crumbs.Add(new Crumb { At = at, Image = img });
    }

    private void AddPatrolBot(float roofX, float width, float height)
    {
        var bot = new PatrolBot { MinX = roofX + BotW / 2f + 0.1f, MaxX = roofX + width - BotW / 2f - 0.1f, Y = height };
        bot.X = Random.Range(bot.MinX, bot.MaxX);
        bot.Dir = Random.value < 0.5f ? -1f : 1f;
        bot.Image = PlaceholderShapes.AddImage(_world, "Patrol Bot", PlaceholderShapes.PixelArt("Captcha Patrol Bot", PatrolBotArt), PatrolBotColor,
            new Vector2(BotW, BotH) * _tile, Vector2.zero);
        bot.Image.raycastTarget = false;
        bot.Image.rectTransform.pivot = new Vector2(0.5f, 0f);
        _patrolBots.Add(bot);
    }

    // Back on the last roof landed on, a moment safe from the bots.
    private void PigeonRespawn()
    {
        _pigeonAt = _checkpoint;
        _pigeonVelocity = Vector2.zero;
        _grounded = true;
        _flapsLeft = Mathf.Max(0, PigeonAirFlaps);
        _pigeonSafe = 1f;
        DrawPigeon();
        if (_pigeon != null)
        {
            DOTween.Kill(_pigeon);
            _pigeon.color = PlayerColor;
            _pigeon.DOFade(0.3f, 0.125f).SetLoops(8, LoopType.Yoyo).SetLink(_pigeon.gameObject);
        }
    }

    private void PigeonJump()
    {
        if (!IsOpen || _ending || !InClicker || _stage != Stage.Play || _game != Game.Pigeon || _pigeon == null) return;
        if (!_started)
        {
            _started = true;
            if (_arenaHint != null) _arenaHint.gameObject.SetActive(false);
            UpdateInfo();
        }
        if (_grounded || _coyote > 0f)
        {
            _pigeonVelocity.y = PigeonJumpSpeed;
            _grounded = false;
            _coyote = 0f;
            Play(FlapSound, SoundType.CORRECT);
        }
        else if (_flapsLeft > 0)
        {
            _flapsLeft--;
            _pigeonVelocity.y = PigeonJumpSpeed * 0.85f;
            Play(FlapSound, SoundType.CORRECT, 1.25f);
            Burst(_world, (_pigeonAt + new Vector2(0f, 0.3f)) * _tile, new Color(0.75f, 0.75f, 0.8f, 1f), _tile * 0.8f, Mathf.Max(3, EffectPixels / 2));
        }
        else return;
        DOTween.Complete(_pigeon.rectTransform);
        _pigeon.rectTransform.DOPunchScale(new Vector3(-0.15f, 0.25f, 0f), 0.2f, 6).SetTarget(_pigeon.rectTransform).SetLink(_pigeon.gameObject);
    }

    private void PigeonUpdate(float dt)
    {
        if (_world == null) return;
        if (!_started && Mathf.Abs(StickX) > 0.01f)
        {
            _started = true;
            if (_arenaHint != null) _arenaHint.gameObject.SetActive(false);
            UpdateInfo();
        }
        if (!_started) return;
        dt = Mathf.Min(dt, 0.05f);
        _pigeonSafe -= dt;

        // Walking: left and right, blocked by walls.
        _pigeonVelocity.x = StickX * PigeonRunSpeed;
        _pigeonAt.x = Mathf.Clamp(_pigeonAt.x + _pigeonVelocity.x * dt, PigeonW / 2f, _levelWidth - PigeonW / 2f);
        foreach (Rect s in _solids)
        {
            Rect me = PigeonBox();
            if (!me.Overlaps(s)) continue;
            if (me.yMin >= s.yMax - 0.12f) continue;   // just on top of it (stepping up a crack)
            _pigeonAt.x = _pigeonAt.x < s.center.x ? s.xMin - PigeonW / 2f - 0.001f : s.xMax + PigeonW / 2f + 0.001f;
        }

        // Falling and landing.
        _pigeonVelocity.y = Mathf.Max(_pigeonVelocity.y - PigeonGravity * dt, -PigeonJumpSpeed * 1.4f);
        float lastY = _pigeonAt.y;
        _pigeonAt.y += _pigeonVelocity.y * dt;
        bool wasGrounded = _grounded;
        _grounded = false;
        foreach (Rect s in _solids)
        {
            Rect me = PigeonBox();
            if (!me.Overlaps(s)) continue;
            if (_pigeonVelocity.y <= 0f && lastY >= s.yMax - 0.05f)
            {
                _pigeonAt.y = s.yMax;
                _pigeonVelocity.y = 0f;
                _grounded = true;
                _flapsLeft = Mathf.Max(0, PigeonAirFlaps);
                if (s.yMin < 0f) _checkpoint = new Vector2(Mathf.Clamp(_pigeonAt.x, s.xMin + 0.5f, s.xMax - 0.5f), s.yMax);   // a roof
            }
            else if (_pigeonVelocity.y > 0f)
            {
                _pigeonAt.y = s.yMin - PigeonH;   // bumped its head
                _pigeonVelocity.y = 0f;
            }
        }
        if (wasGrounded && !_grounded) _coyote = 0.1f;
        else _coyote -= dt;

        // The crumbs.
        Rect body = PigeonBox();
        for (int i = _crumbs.Count - 1; i >= 0; i--)
        {
            Crumb c = _crumbs[i];
            if (!body.Overlaps(new Rect(c.At.x - 0.3f, c.At.y - 0.3f, 0.6f, 0.6f))) continue;
            Burst(_world, c.At * _tile, CrumbColor, _tile * 0.9f, EffectPixels);
            Destroy(c.Image.gameObject);
            _crumbs.RemoveAt(i);
            _crumbsEaten++;
            Play(EatSound, SoundType.CORRECT);
            UpdateInfo();
            if (_crumbsEaten >= _goal)
            {
                DrawPigeon();
                Finish(true);
                return;
            }
        }

        // The patrol bots walk their roof; from above the pigeon knocks them out, from the side it loses a life.
        for (int i = _patrolBots.Count - 1; i >= 0; i--)
        {
            PatrolBot b = _patrolBots[i];
            b.X += b.Dir * PatrolBotSpeed * dt;
            if (b.X < b.MinX || b.X > b.MaxX) { b.Dir = -b.Dir; b.X = Mathf.Clamp(b.X, b.MinX, b.MaxX); }
            b.Image.rectTransform.anchoredPosition = new Vector2(b.X, b.Y) * _tile;
            b.Image.rectTransform.localScale = new Vector3(b.Dir, 1f, 1f);
            var box = new Rect(b.X - BotW / 2f, b.Y, BotW, BotH);
            if (!body.Overlaps(box)) continue;
            if (_pigeonVelocity.y < 0f && body.yMin > b.Y + BotH * 0.45f)
            {
                Burst(_world, box.center * _tile, PatrolBotColor, _tile, EffectPixels + 4);
                Destroy(b.Image.gameObject);
                _patrolBots.RemoveAt(i);
                _pigeonVelocity.y = PigeonJumpSpeed * 0.7f;
                _flapsLeft = Mathf.Max(0, PigeonAirFlaps);
                SoundManager.PlaySound(SoundType.CORRECT, 1f, 1.5f);
                continue;
            }
            if (_pigeonSafe > 0f) continue;
            PigeonHit();
            return;
        }

        if (_pigeonAt.y < -1.5f)
        {
            PigeonHit();
            return;
        }
        DrawPigeon();
    }

    private Rect PigeonBox() => new Rect(_pigeonAt.x - PigeonW / 2f, _pigeonAt.y, PigeonW, PigeonH);

    private void PigeonHit()
    {
        Vector2 at = new Vector2(_pigeonAt.x, Mathf.Max(0.3f, _pigeonAt.y)) * _tile + _world.anchoredPosition - _arena.rect.size / 2f;
        HitEffect(_arena, at);
        LoseLife();
    }

    // The pigeon (facing where it walks, bobbing as it goes) and the view following it.
    private void DrawPigeon()
    {
        if (_world == null || _pigeon == null || _arena == null) return;
        Rect r = _arena.rect;
        float viewWidth = r.width / Mathf.Max(1f, _tile);
        float camera = Mathf.Clamp(_pigeonAt.x - viewWidth * 0.35f, 0f, Mathf.Max(0f, _levelWidth - viewWidth));
        _world.anchoredPosition = new Vector2(-camera * _tile, 0f);
        float bob = 0f;
        if (_grounded && Mathf.Abs(_pigeonVelocity.x) > 0.1f)
        {
            _walkTime += Time.deltaTime * 12f;
            bob = Mathf.Abs(Mathf.Sin(_walkTime)) * _tile * 0.08f;
        }
        _pigeon.rectTransform.anchoredPosition = _pigeonAt * _tile + new Vector2(0f, bob);
        if (Mathf.Abs(_pigeonVelocity.x) > 0.1f)
        {
            Vector3 scale = _pigeon.rectTransform.localScale;
            scale.x = Mathf.Abs(scale.x) * Mathf.Sign(_pigeonVelocity.x);
            _pigeon.rectTransform.localScale = scale;
        }
    }

    private void ClearPigeon()
    {
        _world = null;
        _pigeon = null;
        _solids.Clear();
        _patrolBots.Clear();
        _crumbs.Clear();
    }
}
