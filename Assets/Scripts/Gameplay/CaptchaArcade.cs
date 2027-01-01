using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Two captchas played with the joystick over the keyboard:
// Brick Bounce: bounce a ball off a paddle to break the bricks (3 lives; 3 bricks, then 4, 5, 6).
// Bug Swarm: a cursor at the bottom shoots up by itself at a swarm of bugs; some bugs dive and drop sparks (3 lives).
// Everything is drawn in code (pixel art below); sizes and speeds are in board widths and heights, set here.
public partial class CaptchaManager
{
    [Header("Brick Bounce (in board widths and heights)")]
    public bool BrickBounce = true;
    public float PaddleWidth = 0.24f;
    [Tooltip("Board widths per second with the stick pushed all the way.")]
    public float PaddleSpeed = 1.5f;
    [Tooltip("Board heights per second.")]
    public float BallSpeed = 0.7f;
    public float BallSize = 0.035f;
    [Tooltip("Seconds the ball waits on the paddle after a life is lost (moving the stick sends it sooner).")]
    public float ServeSeconds = 1.2f;
    [Tooltip("Most bricks in one row (more bricks make a second row).")]
    public int BricksPerRow = 4;
    public Color BallColor = Color.white;
    public Color BrickColor = new Color(0.22f, 1f, 0.08f, 1f);

    [Header("Bug Swarm (in board widths and heights)")]
    public bool BugSwarm = true;
    [Tooltip("Bugs to shoot down for each step of the goal (goal 3 with 2 here: 6 bugs).")]
    public int BugsPerGoal = 2;
    [Tooltip("Board widths per second with the stick pushed all the way.")]
    public float CursorSpeed = 1.3f;
    [Tooltip("Seconds between two shots (the cursor shoots by itself).")]
    public float ShotSeconds = 0.35f;
    public float ShotSpeed = 1.6f;
    [Tooltip("Seconds between two bugs diving at the cursor.")]
    public float DiveSeconds = 2.6f;
    public float DiveSpeed = 0.55f;
    [Tooltip("Seconds between two sparks dropped by the swarm.")]
    public float SparkSeconds = 1.5f;
    public float SparkSpeed = 0.5f;
    [Tooltip("Seconds the cursor can't be hit after losing a life.")]
    public float SafeSeconds = 1.2f;
    public Color BugColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color SparkColor = new Color(1f, 0.15f, 0.2f, 1f);

    private static readonly string[] BugArt =
    {
        "..#......#..",
        "...#....#...",
        "..########..",
        ".##.####.##.",
        "############",
        "#.########.#",
        "#.#......#.#",
        "...##..##...",
    };

    private static readonly string[] CursorArt =
    {
        "#.........",
        "##........",
        "#x#.......",
        "#xx#......",
        "#xxx#.....",
        "#xxxx#....",
        "#xxxxx#...",
        "#xxxxxx#..",
        "#xxxxxxx#.",
        "#xxxx#####",
        "#xx#x#....",
        "##..#x#...",
        "#...#x#...",
        ".....#x#..",
        ".....###..",
    };

    private RectTransform _arena;      // the board's inside (masked), for the joystick games and Server Stack
    private TextMeshProUGUI _arenaHint;

    // The board with an edge, like the other games, its inside masked (things coming in stay inside).
    private RectTransform MakeArena(string name)
    {
        Rect r = _board.rect;
        Image edge = PlaceholderShapes.AddImage(_board, name, PlaceholderShapes.Square, EdgeColor, new Vector2(r.width + 6f, r.height + 6f), Vector2.zero);
        Image inside = PlaceholderShapes.AddImage(edge.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, r.size, Vector2.zero);
        inside.gameObject.AddComponent<RectMask2D>();
        _arena = inside.rectTransform;
        return _arena;
    }

    private void ArenaHint(string text, Vector2 at)
    {
        _arenaHint = MakeHint(_arena, text);
        _arenaHint.rectTransform.anchoredPosition = at;
        _arenaHint.transform.SetAsLastSibling();
    }

    // The first move starts the game (until then nothing moves, and closing costs nothing).
    private bool StartedByStick()
    {
        if (_started) return true;
        if (Mathf.Abs(StickX) < 0.01f) return false;
        _started = true;
        if (_arenaHint != null) _arenaHint.gameObject.SetActive(false);
        UpdateInfo();
        return true;
    }

    private static Vector2 ToArena(Rect r, Vector2 normalized) =>
        new Vector2((normalized.x - 0.5f) * r.width, (normalized.y - 0.5f) * r.height);

    private void ClearArcade()
    {
        _arena = null;
        _arenaHint = null;
        _paddle = _ball = _cursor = null;
        _bricks.Clear();
        _bugs.Clear();
        _shots.Clear();
        _sparks.Clear();
        ClearPigeon();
        ClearStack();
    }

    #region Brick Bounce

    private class Brick
    {
        public Rect Box;     // in board widths and heights
        public Image Image;
    }

    private Image _paddle, _ball;
    private readonly List<Brick> _bricks = new List<Brick>();
    private float _paddleX;              // paddle center (board widths)
    private Vector2 _ballAt, _ballVelocity;
    private bool _serving;
    private float _serveLeft;
    private int _bricksBroken;

    private const float PaddleY = 0.08f, PaddleHeight = 0.025f;

    private void BricksStart()
    {
        _bricksBroken = 0;
        RectTransform arena = MakeArena("Brick Board");
        Rect r = arena.rect;
        _bricks.Clear();
        int perRow = Mathf.Max(1, BricksPerRow);
        int rows = Mathf.CeilToInt(_goal / (float)perRow);
        int left = _goal;
        for (int row = 0; row < rows; row++)
        {
            int inRow = Mathf.Min(left, Mathf.CeilToInt(left / (float)(rows - row)));
            left -= inRow;
            float slot = 0.86f / perRow;
            float width = slot * 0.8f, height = 0.055f;
            float startX = 0.5f - slot * inRow / 2f;
            for (int i = 0; i < inRow; i++)
            {
                var box = new Rect(startX + slot * i + (slot - width) / 2f, 0.78f - row * 0.1f, width, height);
                Image img = PlaceholderShapes.AddImage(arena, "Brick", PlaceholderShapes.Square, PlaceholderShapes.Shade(BrickColor, 1f - row * 0.15f),
                    new Vector2(box.width * r.width, box.height * r.height), ToArena(r, box.center));
                img.raycastTarget = false;
                Image shine = PlaceholderShapes.AddImage(img.rectTransform, "Shine", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.35f),
                    new Vector2(box.width * r.width - 8f, 4f), new Vector2(0f, box.height * r.height / 2f - 4f));
                shine.raycastTarget = false;
                _bricks.Add(new Brick { Box = box, Image = img });
            }
        }
        _paddleX = 0.5f;
        _paddle = PlaceholderShapes.AddImage(arena, "Paddle", PlaceholderShapes.Square, PlayerColor,
            new Vector2(PaddleWidth * r.width, PaddleHeight * r.height), ToArena(r, new Vector2(_paddleX, PaddleY)));
        _paddle.raycastTarget = false;
        float ball = BallSize * r.height;
        _ball = PlaceholderShapes.AddImage(arena, "Ball", PlaceholderShapes.PixelDisc(8), BallColor, new Vector2(ball, ball), Vector2.zero);
        _ball.raycastTarget = false;
        ArenaHint("MOVE THE STICK", ToArena(r, new Vector2(0.5f, 0.35f)));
        BricksServe();
    }

    // The ball sits on the paddle a moment, then goes up.
    private void BricksServe()
    {
        _serving = true;
        _serveLeft = Mathf.Max(0.1f, ServeSeconds);
        _ballAt = new Vector2(_paddleX, PaddleY + PaddleHeight / 2f + BallSize / 2f + 0.005f);
        DrawBricks();
    }

    private void BricksUpdate(float dt)
    {
        if (_arena == null || !StartedByStick()) return;
        Rect r = _arena.rect;
        float aspect = r.height / Mathf.Max(1f, r.width);   // board heights to board widths

        float half = PaddleWidth / 2f;
        _paddleX = Mathf.Clamp(_paddleX + StickX * PaddleSpeed * dt, half, 1f - half);

        float ballH = BallSize, ballW = BallSize * aspect;
        if (_serving)
        {
            _ballAt = new Vector2(_paddleX, PaddleY + PaddleHeight / 2f + ballH / 2f + 0.005f);
            _serveLeft -= dt;
            if (_serveLeft <= 0f || (Mathf.Abs(StickX) > 0.01f && _serveLeft < ServeSeconds - 0.3f))
            {
                _serving = false;
                float angle = Random.Range(-35f, 35f) * Mathf.Deg2Rad;
                _ballVelocity = new Vector2(Mathf.Sin(angle) * aspect, Mathf.Cos(angle)) * BallSpeed;
            }
            DrawBricks();
            return;
        }

        // Moved in a few small steps, so a fast ball doesn't skip through a brick.
        int steps = Mathf.Max(1, Mathf.CeilToInt(_ballVelocity.magnitude * dt / (ballH * 0.4f)));
        for (int step = 0; step < steps; step++)
        {
            _ballAt += _ballVelocity * (dt / steps);
            if (_ballAt.x - ballW / 2f < 0f) { _ballAt.x = ballW / 2f; _ballVelocity.x = Mathf.Abs(_ballVelocity.x); Thud(); }
            if (_ballAt.x + ballW / 2f > 1f) { _ballAt.x = 1f - ballW / 2f; _ballVelocity.x = -Mathf.Abs(_ballVelocity.x); Thud(); }
            if (_ballAt.y + ballH / 2f > 1f) { _ballAt.y = 1f - ballH / 2f; _ballVelocity.y = -Mathf.Abs(_ballVelocity.y); Thud(); }

            // The paddle: where it lands sets the angle (the middle sends it straight up, the ends to the side).
            float paddleTop = PaddleY + PaddleHeight / 2f;
            if (_ballVelocity.y < 0f && _ballAt.y - ballH / 2f <= paddleTop && _ballAt.y > PaddleY - PaddleHeight &&
                Mathf.Abs(_ballAt.x - _paddleX) <= half + ballW / 2f)
            {
                float hit = Mathf.Clamp((_ballAt.x - _paddleX) / (half + ballW / 2f), -1f, 1f);
                float angle = hit * 60f * Mathf.Deg2Rad;
                _ballVelocity = new Vector2(Mathf.Sin(angle) * aspect, Mathf.Cos(angle)) * BallSpeed;
                _ballAt.y = paddleTop + ballH / 2f;
                DOTween.Complete(_paddle.rectTransform);
                _paddle.rectTransform.DOPunchScale(new Vector3(0.08f, 0.3f, 0f), 0.15f, 6).SetTarget(_paddle.rectTransform).SetLink(_paddle.gameObject);
                Play(FlapSound, SoundType.CORRECT, 1.2f);
            }

            // A brick: it breaks, and the ball bounces off the side it hit.
            var ballBox = new Rect(_ballAt.x - ballW / 2f, _ballAt.y - ballH / 2f, ballW, ballH);
            for (int i = _bricks.Count - 1; i >= 0; i--)
            {
                Brick b = _bricks[i];
                if (!b.Box.Overlaps(ballBox)) continue;
                float overlapX = Mathf.Min(ballBox.xMax, b.Box.xMax) - Mathf.Max(ballBox.xMin, b.Box.xMin);
                float overlapY = Mathf.Min(ballBox.yMax, b.Box.yMax) - Mathf.Max(ballBox.yMin, b.Box.yMin);
                if (overlapX / aspect < overlapY) _ballVelocity.x = _ballAt.x < b.Box.center.x ? -Mathf.Abs(_ballVelocity.x) : Mathf.Abs(_ballVelocity.x);
                else _ballVelocity.y = _ballAt.y < b.Box.center.y ? -Mathf.Abs(_ballVelocity.y) : Mathf.Abs(_ballVelocity.y);
                Burst(_arena, ToArena(r, b.Box.center), b.Image.color, r.height * 0.12f, EffectPixels + 4);
                Destroy(b.Image.gameObject);
                _bricks.RemoveAt(i);
                _bricksBroken++;
                Play(EatSound, SoundType.CORRECT);
                UpdateInfo();
                if (_bricksBroken >= _goal)
                {
                    DrawBricks();
                    Finish(true);
                    return;
                }
                break;
            }

            if (_ballAt.y + ballH / 2f < 0f)
            {
                HitEffect(_arena, ToArena(r, new Vector2(_ballAt.x, 0.03f)));
                LoseLife();
                return;
            }
        }
        DrawBricks();
    }

    private void Thud() => SoundManager.PlaySound(SoundType.CORRECT, 0.35f, 0.8f);

    private void DrawBricks()
    {
        if (_arena == null) return;
        Rect r = _arena.rect;
        if (_paddle != null) _paddle.rectTransform.anchoredPosition = ToArena(r, new Vector2(_paddleX, PaddleY));
        if (_ball != null) _ball.rectTransform.anchoredPosition = ToArena(r, _ballAt);
    }

    #endregion

    #region Bug Swarm

    private class Bug
    {
        public Vector2 Home;      // its place in the swarm (board widths and heights, before the sway)
        public Vector2 At;
        public bool Diving, Returning;
        public float DiveTime;
        public Vector2 DiveFrom, DiveTo;
        public Image Image;
    }

    private Image _cursor;
    private readonly List<Bug> _bugs = new List<Bug>();
    private readonly List<(Image image, Vector2 at)> _shots = new List<(Image, Vector2)>();
    private readonly List<(Image image, Vector2 at)> _sparks = new List<(Image, Vector2)>();
    private float _cursorX, _shotTimer, _diveTimer, _sparkTimer, _swayTime, _safeLeft;
    private int _bugsShot;

    private const float CursorY = 0.08f, CursorSize = 0.075f, BugSize = 0.06f;

    private int SwarmGoal => Mathf.Max(1, _goal * Mathf.Max(1, BugsPerGoal));

    private void SwarmStart()
    {
        _bugsShot = 0;
        RectTransform arena = MakeArena("Swarm Board");
        Rect r = arena.rect;
        _bugs.Clear();
        Sprite bugArt = PlaceholderShapes.PixelArt("Captcha Bug", BugArt);
        int count = SwarmGoal;
        int perRow = Mathf.Min(6, count);
        for (int i = 0; i < count; i++)
        {
            int row = i / perRow, col = i % perRow;
            int inRow = Mathf.Min(perRow, count - row * perRow);
            float slot = 0.8f / perRow;
            var home = new Vector2(0.5f + (col - (inRow - 1) / 2f) * slot, 0.86f - row * 0.09f);
            Image img = PlaceholderShapes.AddImage(arena, "Bug", bugArt, PlaceholderShapes.Shade(BugColor, 1f - row * 0.12f),
                new Vector2(BugSize * 1.5f * r.height, BugSize * r.height), ToArena(r, home));
            img.raycastTarget = false;
            // The bugs flap their legs a little.
            img.rectTransform.DOScaleY(0.85f, 0.25f).SetLoops(-1, LoopType.Yoyo).SetDelay(Random.value * 0.25f).SetLink(img.gameObject);
            _bugs.Add(new Bug { Home = home, At = home, Image = img });
        }
        _cursorX = 0.5f;
        _cursor = PlaceholderShapes.AddImage(arena, "Cursor", PlaceholderShapes.PixelArt("Captcha Cursor", CursorArt), PlayerColor,
            new Vector2(CursorSize * r.height * 10f / 15f, CursorSize * r.height), ToArena(r, new Vector2(_cursorX, CursorY)));
        _cursor.raycastTarget = false;
        ArenaHint("MOVE THE STICK\n<size=70%>it shoots by itself</size>", ToArena(r, new Vector2(0.5f, 0.3f)));
        SwarmRespawn(blink: false);
    }

    // After a lost life: the sparks go, diving bugs go home, and the cursor can't be hit for a moment.
    private void SwarmRespawn() => SwarmRespawn(blink: true);

    private void SwarmRespawn(bool blink)
    {
        foreach (var (image, _) in _sparks) if (image != null) Destroy(image.gameObject);
        _sparks.Clear();
        foreach (Bug b in _bugs) { b.Diving = false; b.Returning = true; b.DiveFrom = b.At; b.DiveTime = 0f; }
        _shotTimer = 0.2f;
        _diveTimer = Mathf.Max(0.5f, DiveSeconds);
        _sparkTimer = Mathf.Max(0.3f, SparkSeconds);
        _safeLeft = blink ? Mathf.Max(0f, SafeSeconds) : 0f;
        if (_cursor != null)
        {
            DOTween.Kill(_cursor);
            _cursor.color = PlayerColor;
            // It blinks while it can't be hit (an even count of fades, so it ends fully shown).
            int fades = Mathf.Max(2, Mathf.RoundToInt(_safeLeft / 0.12f));
            if (fades % 2 == 1) fades++;
            if (_safeLeft > 0f) _cursor.DOFade(0.25f, 0.12f).SetLoops(fades, LoopType.Yoyo).SetLink(_cursor.gameObject);
        }
    }

    private void SwarmUpdate(float dt)
    {
        if (_arena == null || !StartedByStick()) return;
        Rect r = _arena.rect;
        float aspect = r.height / Mathf.Max(1f, r.width);
        float cursorHalfW = CursorSize * 10f / 15f * aspect / 2f;
        _cursorX = Mathf.Clamp(_cursorX + StickX * CursorSpeed * dt, cursorHalfW, 1f - cursorHalfW);
        _cursor.rectTransform.anchoredPosition = ToArena(r, new Vector2(_cursorX, CursorY));
        _safeLeft -= dt;

        // The swarm sways from side to side; a bug now and then dives at the cursor, then flies back home.
        _swayTime += dt;
        float sway = Mathf.Sin(_swayTime * 1.2f) * 0.06f;
        _diveTimer -= dt;
        if (_diveTimer <= 0f)
        {
            _diveTimer = Mathf.Max(0.5f, DiveSeconds) * Random.Range(0.8f, 1.2f);
            var idle = _bugs.FindAll(b => !b.Diving && !b.Returning);
            if (idle.Count > 0)
            {
                Bug b = idle[Random.Range(0, idle.Count)];
                b.Diving = true;
                b.DiveTime = 0f;
                b.DiveFrom = b.At;
                b.DiveTo = new Vector2(Mathf.Clamp(_cursorX + Random.Range(-0.15f, 0.15f), 0.05f, 0.95f), -0.1f);
                b.Image.rectTransform.DOPunchRotation(new Vector3(0f, 0f, 25f), 0.3f).SetLink(b.Image.gameObject);
            }
        }
        float bugHalfW = BugSize * 1.5f * aspect / 2f, bugHalf = BugSize / 2f;
        foreach (Bug b in _bugs)
        {
            Vector2 home = b.Home + new Vector2(sway, 0f);
            if (b.Diving)
            {
                float length = Vector2.Distance(b.DiveFrom, b.DiveTo);
                b.DiveTime += dt * DiveSpeed / Mathf.Max(0.05f, length);
                float t = Mathf.Clamp01(b.DiveTime);
                // A curve: out to the side first, then down at the cursor.
                Vector2 bend = new Vector2(b.DiveFrom.x < 0.5f ? -0.2f : 0.2f, 0.1f);
                Vector2 a = Vector2.Lerp(b.DiveFrom, b.DiveFrom + bend, t), c = Vector2.Lerp(b.DiveFrom + bend, b.DiveTo, t);
                b.At = Vector2.Lerp(a, c, t);
                if (t >= 1f)
                {
                    // Gone off the bottom: it comes back in from the top.
                    b.Diving = false;
                    b.Returning = true;
                    b.DiveTime = 0f;
                    b.DiveFrom = new Vector2(b.At.x, 1.1f);
                }
            }
            else if (b.Returning)
            {
                b.DiveTime += dt * 1.5f;
                b.At = Vector2.Lerp(b.DiveFrom, home, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(b.DiveTime)));
                if (b.DiveTime >= 1f) b.Returning = false;
            }
            else b.At = home;
            b.Image.rectTransform.anchoredPosition = ToArena(r, b.At);

            // A diving bug that reaches the cursor.
            if (b.Diving && _safeLeft <= 0f && Mathf.Abs(b.At.x - _cursorX) < bugHalfW + cursorHalfW * 0.7f &&
                Mathf.Abs(b.At.y - CursorY) < bugHalf + CursorSize * 0.35f)
            {
                CursorHit(r);
                return;
            }
        }

        // The cursor shoots by itself.
        _shotTimer -= dt;
        if (_shotTimer <= 0f)
        {
            _shotTimer = Mathf.Max(0.08f, ShotSeconds);
            Vector2 at = new Vector2(_cursorX - cursorHalfW * 0.6f, CursorY + CursorSize / 2f);
            Image shot = PlaceholderShapes.AddImage(_arena, "Shot", PlaceholderShapes.Square, PlayerColor, new Vector2(6f, r.height * 0.03f), ToArena(r, at));
            shot.raycastTarget = false;
            _shots.Add((shot, at));
        }
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            var (image, at) = _shots[i];
            at.y += ShotSpeed * dt;
            bool gone = at.y > 1.05f;
            for (int k = _bugs.Count - 1; k >= 0 && !gone; k--)
            {
                Bug b = _bugs[k];
                if (Mathf.Abs(at.x - b.At.x) > bugHalfW || Mathf.Abs(at.y - b.At.y) > bugHalf + 0.015f) continue;
                gone = true;
                Burst(_arena, ToArena(r, b.At), b.Image.color, r.height * 0.1f, EffectPixels + 2);
                Destroy(b.Image.gameObject);
                _bugs.RemoveAt(k);
                _bugsShot++;
                Play(EatSound, SoundType.CORRECT);
                UpdateInfo();
                if (_bugsShot >= SwarmGoal)
                {
                    Destroy(image.gameObject);
                    _shots.RemoveAt(i);
                    Finish(true);
                    return;
                }
            }
            if (gone)
            {
                Destroy(image.gameObject);
                _shots.RemoveAt(i);
                continue;
            }
            _shots[i] = (image, at);
            image.rectTransform.anchoredPosition = ToArena(r, at);
        }

        // The swarm drops sparks.
        _sparkTimer -= dt;
        if (_sparkTimer <= 0f && _bugs.Count > 0)
        {
            _sparkTimer = Mathf.Max(0.3f, SparkSeconds) * Random.Range(0.7f, 1.3f);
            Bug from = _bugs[Random.Range(0, _bugs.Count)];
            Image spark = PlaceholderShapes.AddImage(_arena, "Spark", PlaceholderShapes.Square, SparkColor, new Vector2(10f, r.height * 0.025f), ToArena(r, from.At));
            spark.raycastTarget = false;
            spark.DOFade(0.5f, 0.1f).SetLoops(-1, LoopType.Yoyo).SetLink(spark.gameObject);
            _sparks.Add((spark, from.At));
        }
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var (image, at) = _sparks[i];
            at.y -= SparkSpeed * dt;
            if (at.y < -0.05f)
            {
                Destroy(image.gameObject);
                _sparks.RemoveAt(i);
                continue;
            }
            _sparks[i] = (image, at);
            image.rectTransform.anchoredPosition = ToArena(r, at);
            if (_safeLeft <= 0f && Mathf.Abs(at.x - _cursorX) < cursorHalfW * 0.8f && Mathf.Abs(at.y - CursorY) < CursorSize * 0.45f)
            {
                CursorHit(r);
                return;
            }
        }
    }

    private void CursorHit(Rect r)
    {
        HitEffect(_arena, ToArena(r, new Vector2(_cursorX, CursorY)));
        LoseLife();
    }

    #endregion
}
