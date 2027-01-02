using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Circuit Flapper: fly through the gaps in the circuits. Circuit Crusher is its harder version (see Harder With):
// each flap also throws an egg, and a red wall blocks each gap. Once that's won at Max Goal, the goal starts over and
// each red wall takes 1 to 5 eggs (the number on it). After a few plays, some circuits come in at 45 degrees.
// The settings are in CaptchaManager.cs.
public partial class CaptchaManager
{
    private class Circuit
    {
        public float X;          // left edge at the height of the gap's center, in board widths
        public float Width;      // from left to right, in board widths
        public float GapY;       // gap center, in board heights (0 bottom, 1 top)
        public int Tilt;         // 0 upright, 1 leans right (45 degrees), -1 leans left
        public int WallLives;    // eggs the red wall in the gap still takes (0: no wall)
        public bool Passed;
        public Graphic Top, Bottom, Wall;
        public TextMeshProUGUI WallNumber;
    }

    private RectTransform _sky;
    private Image _bird;
    private TextMeshProUGUI _birdHint;
    private float _birdY, _birdVy, _circuitTimer;
    private int _passed, _spawned;
    private readonly List<Circuit> _circuits = new List<Circuit>();
    private readonly List<(int tilt, int lives)> _circuitPlan = new List<(int, int)>();   // this play's circuits, in order
    private readonly List<(Image image, Vector2 at)> _bullets = new List<(Image, Vector2)>();
    private const float BirdX = 0.25f, BirdSize = 0.06f;

    // Board heights to board widths.
    private float SkyAspect => _sky.rect.height / Mathf.Max(1f, _sky.rect.width);
    private float CircuitSpeedNow => Mathf.Max(0.01f, _harder && _wallLives ? WallLivesSpeed : CircuitSpeed);

    private void FlappyStart()
    {
        _passed = _spawned = 0;
        _circuits.Clear();
        _bullets.Clear();
        PlanCircuits();
        Rect r = _board.rect;
        Image edge = PlaceholderShapes.AddImage(_board, "Circuit Flapper Board", PlaceholderShapes.Square, EdgeColor, new Vector2(r.width + 6f, r.height + 6f), Vector2.zero);
        Image sky = PlaceholderShapes.AddImage(edge.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, r.size, Vector2.zero);
        _sky = sky.rectTransform;
        // A RectMask2D keeps circuits coming in from the right inside the board.
        _sky.gameObject.AddComponent<RectMask2D>();
        float h = r.height;
        _bird = PlaceholderShapes.AddImage(_sky, "Bird", PlaceholderShapes.Square, PlayerColor, new Vector2(BirdSize * h, BirdSize * h), Vector2.zero);
        _bird.raycastTarget = false;
        _birdHint = MakeHint(_sky, _harder ? "TAP FLAP\n<size=70%>it throws an egg too</size>" : "TAP FLAP");
        FlappyReset();
    }

    // Which circuits of this play are angled and how many lives their walls have. Picked once, so after a lost life
    // the same circuit comes back, and there are never more than Max Angled in a play.
    private void PlanCircuits()
    {
        _circuitPlan.Clear();
        int angled = 0;
        for (int i = 0; i < _goal; i++)
        {
            int tilt = 0;
            if (_flappyGames >= AngledAfterPlays && angled < MaxAngled && Random.value < AngledChance)
            {
                tilt = Random.value < 0.5f ? 1 : -1;
                angled++;
            }
            _circuitPlan.Add((tilt, !_harder ? 0 : _wallLives ? RandomWallLives() : 1));
        }
    }

    private int RandomWallLives()
    {
        float total = 0f;
        if (WallLivesChances != null) foreach (float chance in WallLivesChances) total += Mathf.Max(0f, chance);
        if (total <= 0f) return 1;
        float at = Random.value * total;
        int last = 1;
        for (int i = 0; i < WallLivesChances.Length; i++)
        {
            float chance = Mathf.Max(0f, WallLivesChances[i]);
            if (chance <= 0f) continue;
            last = i + 1;
            if (at < chance) break;
            at -= chance;
        }
        return last;
    }

    private void FlappyReset()
    {
        _started = false;
        _birdY = 0.5f;
        _birdVy = 0f;
        foreach (Circuit c in _circuits) DestroyCircuit(c);
        _circuits.Clear();
        foreach (var (image, _) in _bullets) Destroy(image.gameObject);
        _bullets.Clear();
        _spawned = _passed;
        _circuitTimer = 0f;
        PlaceBird();
    }

    private void FlappyKey()
    {
        if (!_started)
        {
            _started = true;
            UpdateInfo();
        }
        if (_birdHint != null) _birdHint.gameObject.SetActive(false);
        _birdVy = FlapSpeed;
        Play(FlapSound, SoundType.CORRECT);
        if (_harder)
        {
            // An egg, thrown forward (it spins as it flies).
            Rect r = _sky.rect;
            Image egg = PlaceholderShapes.AddImage(_sky, "Egg", PlaceholderShapes.PixelArt("Captcha Egg", EggArt), EggColor,
                new Vector2(r.height * 0.032f, r.height * 0.04f), Vector2.zero);
            egg.raycastTarget = false;
            egg.rectTransform.DOLocalRotate(new Vector3(0f, 0f, -360f), 0.5f, RotateMode.FastBeyond360).SetLoops(-1).SetLink(egg.gameObject);
            _bullets.Add((egg, new Vector2(BirdX + BirdSize * r.height / r.width / 2f, _birdY)));
        }
        if (_bird != null)
        {
            DOTween.Kill(_bird.rectTransform);
            _bird.rectTransform.localScale = Vector3.one;
            _bird.rectTransform.DOPunchScale(new Vector3(0.25f, -0.2f, 0f), 0.2f, 6).SetTarget(_bird.rectTransform).SetLink(_bird.gameObject);
        }
    }

    private void FlappyUpdate(float dt)
    {
        if (!_started) return;
        Rect r = _sky.rect;
        float aspect = SkyAspect, speed = CircuitSpeedNow;
        _birdVy -= Gravity * dt;
        _birdY += _birdVy * dt;
        PlaceBird();

        // New circuits, until enough are on the way.
        _circuitTimer -= dt;
        if (_spawned < _goal && _circuitTimer <= 0f)
        {
            _circuitTimer = (_harder ? CrusherSpacing : CircuitSpacing) / speed;
            SpawnCircuit();
        }

        float birdHalfW = BirdSize * aspect / 2f, birdHalf = BirdSize / 2f;
        for (int i = _circuits.Count - 1; i >= 0; i--)
        {
            Circuit c = _circuits[i];
            c.X -= speed * dt;
            DrawCircuit(c, r);
            // Hitting a circuit, or the red wall in its gap.
            float gapBottom = c.GapY - CircuitGap / 2f, gapTop = c.GapY + CircuitGap / 2f;
            if (BirdTouches(c, -1f, gapBottom, 0f, 1f) || BirdTouches(c, gapTop, 2f, 0f, 1f) ||
                c.WallLives > 0 && BirdTouches(c, gapBottom, gapTop, 0.25f, 0.75f))
            {
                HitEffect(_sky, _bird.rectTransform.anchoredPosition);
                LoseLife();
                return;
            }
            // Passed once the whole gap is behind the bird.
            if (!c.Passed && c.X + c.Width + Mathf.Abs(Shift(c, gapTop)) < BirdX - birdHalfW)
            {
                c.Passed = true;
                _passed++;
                SoundManager.PlaySound(SoundType.CORRECT);
                Burst(_sky, new Vector2((c.X + c.Width - 0.5f) * r.width, (c.GapY - 0.5f) * r.height), CircuitColor, r.height * 0.12f);
                UpdateInfo();
                if (_passed >= _goal)
                {
                    Finish(true);
                    return;
                }
            }
            if (c.X + c.Width + Mathf.Max(Shift(c, 0f), Shift(c, 1f)) < -0.05f)
            {
                DestroyCircuit(c);
                _circuits.RemoveAt(i);
            }
        }

        // Eggs fly forward; each one that hits a red wall takes one of its lives.
        for (int i = _bullets.Count - 1; i >= 0; i--)
        {
            var (image, at) = _bullets[i];
            at.x += BulletSpeed * dt;
            bool gone = at.x > 1.05f;
            foreach (Circuit c in _circuits)
            {
                float x = at.x - Shift(c, at.y);
                if (x < c.X || x > c.X + c.Width) continue;
                bool inGap = at.y > c.GapY - CircuitGap / 2f && at.y < c.GapY + CircuitGap / 2f;
                if (!inGap) { gone = true; break; }   // it hit the circuit
                if (c.WallLives > 0 && x >= c.X + c.Width * 0.25f)
                {
                    HitWall(c, new Vector2((at.x - 0.5f) * r.width, (at.y - 0.5f) * r.height), r);
                    gone = true;
                    break;
                }
            }
            if (gone)
            {
                // The egg cracks: yolk and shell.
                if (at.x <= 1.05f)
                {
                    Vector2 spot = new Vector2((at.x - 0.5f) * r.width, (at.y - 0.5f) * r.height);
                    Burst(_sky, spot, YolkColor, r.height * 0.07f);
                    Burst(_sky, spot, EggColor, r.height * 0.05f, Mathf.Max(3, EffectPixels / 2));
                }
                Destroy(image.gameObject);
                _bullets.RemoveAt(i);
                continue;
            }
            _bullets[i] = (image, at);
            image.rectTransform.anchoredPosition = new Vector2((at.x - 0.5f) * r.width, (at.y - 0.5f) * r.height);
        }

        if (_birdY - birdHalf < 0f || _birdY + birdHalf > 1f)
        {
            HitEffect(_sky, _bird.rectTransform.anchoredPosition);
            LoseLife();
        }
    }

    // How far to the side a circuit is at a height, next to its gap's center (in board widths; 45 degrees on screen).
    private float Shift(Circuit c, float y) => c.Tilt * (y - c.GapY) * SkyAspect;

    // The bird's square against the part of a circuit between two heights and two shares of its width.
    private bool BirdTouches(Circuit c, float bottom, float top, float from, float to)
    {
        float low = Mathf.Max(bottom, _birdY - BirdSize / 2f), high = Mathf.Min(top, _birdY + BirdSize / 2f);
        if (low >= high) return false;
        float a = Shift(c, low), b = Shift(c, high), half = BirdSize * SkyAspect / 2f;
        return BirdX + half > c.X + c.Width * from + Mathf.Min(a, b) && BirdX - half < c.X + c.Width * to + Mathf.Max(a, b);
    }

    private void HitWall(Circuit c, Vector2 spot, Rect r)
    {
        c.WallLives--;
        if (c.WallLives > 0)
        {
            Burst(_sky, spot, BarrierColor, r.height * 0.08f);
            SoundManager.PlaySound(SoundType.CORRECT, 0.8f, 1.1f);
            if (c.WallNumber == null) return;
            RectTransform number = c.WallNumber.rectTransform;
            c.WallNumber.text = c.WallLives.ToString();
            DOTween.Kill(number);
            number.localScale = Vector3.one;
            number.DOPunchScale(new Vector3(0.5f, 0.5f, 0f), 0.2f, 6).SetTarget(number).SetLink(number.gameObject);
            return;
        }
        if (c.Wall != null)
        {
            Burst(_sky, c.Wall.rectTransform.anchoredPosition, BarrierColor, r.height * 0.15f, EffectPixels + 6);
            c.Wall.gameObject.SetActive(false);
        }
        SoundManager.PlaySound(SoundType.CORRECT, 1f, 1.5f);
    }

    private void SpawnCircuit()
    {
        var (tilt, lives) = _spawned < _circuitPlan.Count ? _circuitPlan[_spawned] : (0, _harder ? 1 : 0);
        _spawned++;
        float margin = CircuitGap / 2f + 0.08f;
        // An angled one is wider from left to right, so it looks as thick as the others.
        var c = new Circuit { GapY = Random.Range(margin, 1f - margin), Tilt = tilt, WallLives = lives, Width = CircuitWidth * (tilt == 0 ? 1f : 1.414f) };
        // It starts outside the board, and as far from the one before as upright ones are, at every height.
        c.X = 1.02f - Mathf.Min(Shift(c, 0f), Shift(c, 1f));
        if (_circuits.Count > 0)
        {
            Circuit before = _circuits[_circuits.Count - 1];
            float closer = Mathf.Max(Shift(before, 0f) - Shift(c, 0f), Shift(before, 1f) - Shift(c, 1f), 0f);
            float space = (_harder ? CrusherSpacing : CircuitSpacing) + Mathf.Max(0, lives - 1) * SpacePerWallLife;
            c.X = Mathf.Max(c.X, before.X + before.Width - CircuitWidth + space + closer);
        }
        c.Top = AddBar("Circuit Top", CircuitColor, tilt);
        c.Bottom = AddBar("Circuit Bottom", CircuitColor, tilt);
        if (lives > 0) c.Wall = AddBar("Red Wall", BarrierColor, tilt);
        if (c.Wall != null && _wallLives)
        {
            c.WallNumber = MakeText(c.Wall.rectTransform, "Lives", lives.ToString(), 44f, TextAlignmentOptions.Center);
            c.WallNumber.enableWordWrapping = false;
            c.WallNumber.rectTransform.sizeDelta = new Vector2(CircuitWidth * 0.5f * _sky.rect.width, 60f);
        }
        _circuits.Add(c);
        _bird.transform.SetAsLastSibling();
        DrawCircuit(c, _sky.rect);
    }

    private Graphic AddBar(string name, Color color, int tilt)
    {
        Graphic bar;
        if (tilt == 0) bar = PlaceholderShapes.AddImage(_sky, name, PlaceholderShapes.Square, color, Vector2.zero, Vector2.zero);
        else
        {
            bar = NewRect(_sky, name).gameObject.AddComponent<SlantedBar>();
            bar.color = color;
        }
        bar.raycastTarget = false;
        return bar;
    }

    private void DrawCircuit(Circuit c, Rect r)
    {
        float gapTop = c.GapY + CircuitGap / 2f, gapBottom = c.GapY - CircuitGap / 2f;
        DrawBar(c.Top, c, gapTop, 1f, c.Width, r);
        DrawBar(c.Bottom, c, 0f, gapBottom, c.Width, r);
        if (c.Wall != null) DrawBar(c.Wall, c, gapBottom, gapTop, c.Width * 0.5f, r);
    }

    // A part of a circuit between two heights, in the middle of its width.
    private void DrawBar(Graphic bar, Circuit c, float bottom, float top, float width, Rect r)
    {
        float lean = c.Tilt * (top - bottom) * r.height;
        float x = c.X + c.Width / 2f + Shift(c, (bottom + top) / 2f);
        bar.rectTransform.sizeDelta = new Vector2(width * r.width + Mathf.Abs(lean), (top - bottom) * r.height);
        bar.rectTransform.anchoredPosition = new Vector2((x - 0.5f) * r.width, ((bottom + top) / 2f - 0.5f) * r.height);
        if (bar is SlantedBar slanted) slanted.Lean = lean;
    }

    private void DestroyCircuit(Circuit c)
    {
        Destroy(c.Top.gameObject);
        Destroy(c.Bottom.gameObject);
        if (c.Wall != null) Destroy(c.Wall.gameObject);
    }

    private void PlaceBird()
    {
        if (_bird == null || _sky == null) return;
        Rect r = _sky.rect;
        _bird.rectTransform.anchoredPosition = new Vector2((BirdX - 0.5f) * r.width, (_birdY - 0.5f) * r.height);
        if (_birdHint != null)
        {
            _birdHint.gameObject.SetActive(!_started);
            _birdHint.transform.SetAsLastSibling();
            // Over the bird, kept inside the board on the left.
            float half = _birdHint.rectTransform.sizeDelta.x / 2f;
            float x = Mathf.Max(-r.width / 2f + half * 0.5f, _bird.rectTransform.anchoredPosition.x);
            _birdHint.rectTransform.anchoredPosition = new Vector2(x, _bird.rectTransform.anchoredPosition.y + BirdSize * r.height * 0.8f);
        }
    }
}
