using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// The captchas' on-screen controls, the screen shown after a win, and the little effects (pixel bursts, shakes).
// The controls cover the in-game keyboard while a game is played: pixel arrow keys (Snake), a big FLAP button
// (Flappy Bird). They're made while a game is played, with the colors and sizes set here in the Inspector.
public partial class CaptchaManager
{
    [Header("On-screen controls (over the in-game keyboard while a game is played)")]
    public Color ControlsBack = new Color(0.02f, 0.02f, 0.03f, 0.97f);
    [Tooltip("The keys' frame and arrows.")]
    public Color ControlColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color ControlInside = new Color(0.05f, 0.09f, 0.05f, 1f);
    [Tooltip("A key's inside while it's pressed.")]
    public Color ControlPressed = new Color(0.22f, 1f, 0.08f, 0.45f);
    [Tooltip("Largest size of one arrow key (canvas units). They shrink to fit over the keyboard.")]
    public float ArrowKeySize = 190f;
    public float ArrowKeyGap = 18f;
    [Tooltip("Block Drop: the up key shows a turning arrow instead of an up arrow (it turns the piece).")]
    public bool BlockDropRotateIcon = true;
    [Tooltip("Size of the turning arrow on Block Drop's up key, as a share of the key.")]
    [Range(0.2f, 0.9f)] public float RotateIconShare = 0.6f;
    [Tooltip("The FLAP button's share of the keyboard's width and height.")]
    public Vector2 JumpButtonShare = new Vector2(0.9f, 0.8f);

    [Tooltip("Largest size of the joystick (canvas units). It shrinks to fit over the keyboard.")]
    public float JoystickSize = 320f;
    [Tooltip("Stick moves smaller than this share of its reach count as no move.")]
    [Range(0f, 0.5f)] public float JoystickDeadZone = 0.15f;
    [Tooltip("The JUMP button's share of the keyboard's width (beside the joystick).")]
    [Range(0.2f, 0.6f)] public float JumpButtonWidth = 0.4f;

    [Header("Win screen (before the roulette)")]
    [Tooltip("On: the win screen stays until the player presses CONTINUE. Off: it closes by itself after Win Screen " +
             "Seconds (a tap anywhere closes it sooner).")]
    public bool WinScreenContinueButton = true;
    public Color ContinueButtonColor = new Color(0.25f, 0.75f, 0.35f, 1f);
    public Color ContinueTextColor = new Color(0.05f, 0.08f, 0.05f, 1f);
    [Tooltip("Size of the CONTINUE button when the win screen is made (then it's the one in the scene: Captcha " +
             "Window > Win Screen > Continue).")]
    public Vector2 ContinueButtonSize = new Vector2(360f, 100f);
    [Tooltip("A star for a life not kept. A star kept keeps its color from the scene.")]
    public Color WinStarOffColor = new Color(0.3f, 0.3f, 0.32f, 1f);

    [Header("Win screen (parts in the scene: Captcha Window > Win Screen)")]
    [SerializeField] private RectTransform _winScreen;
    [SerializeField] private TextMeshProUGUI _winTitle, _winHuman, _winOdds, _winTap;
    [SerializeField] private Image[] _winStars;
    [SerializeField] private Button _winContinue;
    [Tooltip("Seconds it shows before the roulette starts by itself (a tap starts it sooner), with no CONTINUE button.")]
    public float WinScreenSeconds = 2.2f;
    public Color WinColor = new Color(0.22f, 1f, 0.08f, 1f);
    [Tooltip("The better the run (lives kept), the rarer the bonus: with a perfect run each rarity's chance (in the " +
             "order of Rarities) is multiplied by this; with one life left the chances are the ones above. Runs in " +
             "between are in between.")]
    public float[] BestRunChanceTimes = { 0.55f, 1.25f, 2f, 3f, 4f };

    [Header("Effects")]
    [Tooltip("Pixel bits in a burst (fruit eaten, an egg cracking, a life lost, the win screen).")]
    public int EffectPixels = 10;
    public Color EggColor = new Color(1f, 0.96f, 0.86f, 1f);
    public Color YolkColor = new Color(1f, 0.78f, 0.12f, 1f);
    public Color HitColor = new Color(1f, 0.15f, 0.2f, 1f);

    private RectTransform _controls;
    private Vector2 _stick;    // the joystick, -1..1 on each side
    private float _keysX;      // the computer's left and right keys (-1, 0, 1)

    // Left and right from the joystick and the computer's keys together.
    private float StickX => Mathf.Clamp(_stick.x + _keysX, -1f, 1f);
    private float _performance;   // 0: won with one life left, 1: no life lost
    private int _stars;
    private float _winLeft;
    private float _playTime;   // seconds played this game (one-life games rate the run by it)

    private static readonly string[] ArrowArt =
    {
        ".....##.....",
        "....####....",
        "...######...",
        "..########..",
        ".##########.",
        "############",
        "....####....",
        "....####....",
        "....####....",
        "....####....",
        "....####....",
        "............",
    };

    // A clockwise turning arrow (Block Drop's up key turns the piece).
    private static readonly string[] RotateArt =
    {
        ".....####.....",
        "...#######....",
        "..#######.....",
        ".#######......",
        ".###.#........",
        ".##...........",
        "###...........",
        "###........###",
        ".##........##.",
        ".###......###.",
        ".####....####.",
        "..##########..",
        "...########...",
        "......##......",
    };

    private static readonly string[] EggArt =
    {
        "...####...",
        "..######..",
        ".########.",
        ".########.",
        "##########",
        "##########",
        "#########x",
        ".#######x.",
        "..#####x..",
        "....xx....",
    };

    private static readonly string[] StarArt =
    {
        ".......##.......",
        ".......##.......",
        "......####......",
        "......####......",
        "################",
        ".##############.",
        "..############..",
        "...##########...",
        "....########....",
        "...##########...",
        "...####..####...",
        "..####....####..",
        "..###......###..",
        ".##..........##.",
    };

    #region Controls over the keyboard

    // The in-game keyboard's rectangle, in the captcha's own space (its parent's). False when there's none.
    private bool KeyboardRect(RectTransform space, out Rect rect)
    {
        rect = default;
        KeyboardManager keys = KeyboardManager.Instance;
        if (keys == null || keys.KeyList == null || space == null) return false;
        float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
        var corners = new Vector3[4];
        foreach (GameObject key in keys.KeyList)
        {
            if (key == null || !key.activeInHierarchy || !(key.transform is RectTransform rt)) continue;
            rt.GetWorldCorners(corners);
            foreach (Vector3 c in corners)
            {
                Vector2 p = space.InverseTransformPoint(c);
                xMin = Mathf.Min(xMin, p.x); yMin = Mathf.Min(yMin, p.y);
                xMax = Mathf.Max(xMax, p.x); yMax = Mathf.Max(yMax, p.y);
            }
        }
        if (xMin == float.MaxValue) return false;
        rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        return rect.width > 50f && rect.height > 50f;
    }

    // A dark panel over the in-game keyboard (so its keys can't be pressed), for the game's own controls.
    private RectTransform MakeControls()
    {
        HideControls();
        var space = (_window != null ? _window.parent : transform) as RectTransform;
        if (space == null) return null;
        Rect r;
        if (!KeyboardRect(space, out r))
        {
            Rect all = space.rect;
            r = new Rect(all.xMin, all.yMin, all.width, all.height * 0.3f);
        }
        r.xMin -= 8f; r.yMin -= 8f; r.xMax += 8f; r.yMax += 8f;
        Image back = PlaceholderShapes.AddImage(space, "Captcha Controls", PlaceholderShapes.Square, ControlsBack, r.size, r.center - space.rect.center);
        back.raycastTarget = true;   // the keyboard under it doesn't get the taps
        back.rectTransform.anchorMin = back.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        _controls = back.rectTransform;
        _controls.SetAsLastSibling();
        return _controls;
    }

    private void HideControls()
    {
        _stick = Vector2.zero;
        if (_controls != null) Destroy(_controls.gameObject);
        _controls = null;
    }

    // A pixel-style key: a frame, a dark inside that lights up while pressed, and what's on it.
    private RectTransform MakePadKey(RectTransform parent, string name, Vector2 size, Vector2 at, Action down, Action up = null)
    {
        Image frame = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, ControlColor, size, at);
        frame.raycastTarget = true;
        float edge = Mathf.Max(6f, Mathf.Round(Mathf.Min(size.x, size.y) * 0.06f));
        Image inside = PlaceholderShapes.AddImage(frame.rectTransform, "Inside", PlaceholderShapes.Square, ControlInside, size - Vector2.one * edge * 2f, Vector2.zero);
        inside.raycastTarget = false;
        ProtestPointer pointer = frame.gameObject.AddComponent<ProtestPointer>();
        pointer.Down = _ =>
        {
            inside.color = ControlPressed;
            down?.Invoke();
        };
        pointer.Up = _ =>
        {
            inside.color = ControlInside;
            up?.Invoke();
        };
        return frame.rectTransform;
    }

    // Four pixel arrow keys (up above down, left and right beside it), over the keyboard.
    private void ShowArrowPad(Action<Vector2Int> pressed, bool upTurns = false)
    {
        RectTransform panel = MakeControls();
        if (panel == null) return;
        Rect r = panel.rect;
        float gap = ArrowKeyGap;
        float s = Mathf.Min(ArrowKeySize, (r.height - gap * 3f) / 2f, (r.width - gap * 4f) / 3f);
        var keys = new (Vector2Int dir, Vector2 at)[]
        {
            (Vector2Int.up, new Vector2(0f, (s + gap) / 2f)),
            (Vector2Int.down, new Vector2(0f, -(s + gap) / 2f)),
            (Vector2Int.left, new Vector2(-(s + gap), -(s + gap) / 2f)),
            (Vector2Int.right, new Vector2(s + gap, -(s + gap) / 2f)),
        };
        Sprite arrow = PlaceholderShapes.PixelArt("Captcha Arrow", ArrowArt);
        foreach (var (dir, at) in keys)
        {
            Vector2Int d = dir;
            RectTransform key = MakePadKey(panel, "Arrow " + d, Vector2.one * s, at, () => pressed(d));
            if (upTurns && d == Vector2Int.up)
            {
                Image turn = PlaceholderShapes.AddImage(key, "Rotate", PlaceholderShapes.PixelArt("Captcha Rotate", RotateArt),
                    ControlColor, Vector2.one * s * RotateIconShare, Vector2.zero);
                turn.raycastTarget = false;
                continue;
            }
            Image a = PlaceholderShapes.AddImage(key, "Arrow", arrow, ControlColor, Vector2.one * s * 0.5f, Vector2.zero);
            a.raycastTarget = false;
            a.rectTransform.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg - 90f);
        }
    }

    // One big button over the keyboard (FLAP).
    private void ShowJumpButton(string label, Action down, Action up = null)
    {
        RectTransform panel = MakeControls();
        if (panel == null) return;
        Rect r = panel.rect;
        Vector2 size = new Vector2(r.width * Mathf.Clamp01(JumpButtonShare.x), r.height * Mathf.Clamp01(JumpButtonShare.y));
        RectTransform key = MakePadKey(panel, "Jump Button", size, Vector2.zero, down, up);
        TextMeshProUGUI text = MakeText(key, "Label", label, Mathf.Min(90f, size.y * 0.4f), TextAlignmentOptions.Center);
        text.color = ControlColor;
        text.fontStyle = FontStyles.Bold;
        text.enableWordWrapping = false;
        text.rectTransform.sizeDelta = size * 0.9f;
    }

    // A pixel joystick over the keyboard; with a jump action, a JUMP button beside it on the right.
    private void ShowJoystick(Action jump)
    {
        RectTransform panel = MakeControls();
        if (panel == null) return;
        Rect r = panel.rect;
        float gap = ArrowKeyGap;
        float stickWidth = jump != null ? r.width * (1f - JumpButtonWidth) - gap : r.width;
        float stickX = jump != null ? -r.width / 2f + stickWidth / 2f : 0f;

        // The whole left part takes the drag, so a thumb that slides off the ring still steers.
        Image area = PlaceholderShapes.AddImage(panel, "Joystick", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.001f),
            new Vector2(stickWidth, r.height), new Vector2(stickX, 0f));
        area.raycastTarget = true;
        float size = Mathf.Min(JoystickSize, r.height - gap * 2f, stickWidth - gap * 2f);
        Image ring = PlaceholderShapes.AddImage(area.rectTransform, "Ring", PlaceholderShapes.PixelRing(24, 2), ControlColor, Vector2.one * size, Vector2.zero);
        ring.raycastTarget = false;
        Image inside = PlaceholderShapes.AddImage(ring.rectTransform, "Inside", PlaceholderShapes.PixelDisc(24), ControlInside, Vector2.one * size * 0.84f, Vector2.zero);
        inside.raycastTarget = false;
        // Little arrows left and right on the ring.
        Sprite arrow = PlaceholderShapes.PixelArt("Captcha Arrow", ArrowArt);
        for (int side = -1; side <= 1; side += 2)
        {
            Image a = PlaceholderShapes.AddImage(ring.rectTransform, side < 0 ? "Left" : "Right", arrow, ControlColor, Vector2.one * size * 0.14f, new Vector2(side * size * 0.33f, 0f));
            a.raycastTarget = false;
            a.rectTransform.localEulerAngles = new Vector3(0f, 0f, side < 0 ? 90f : -90f);
        }
        Image knob = PlaceholderShapes.AddImage(ring.rectTransform, "Knob", PlaceholderShapes.PixelDisc(12), ControlColor, Vector2.one * size * 0.4f, Vector2.zero);
        knob.raycastTarget = false;
        float reach = size * 0.32f;

        void Move(PointerEventData e)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(ring.rectTransform, e.position, e.pressEventCamera, out Vector2 local)) return;
            Vector2 at = Vector2.ClampMagnitude(local, reach);
            knob.rectTransform.anchoredPosition = at;
            Vector2 v = at / Mathf.Max(1f, reach);
            _stick = new Vector2(Mathf.Abs(v.x) < JoystickDeadZone ? 0f : v.x, Mathf.Abs(v.y) < JoystickDeadZone ? 0f : v.y);
        }
        void Release(PointerEventData _)
        {
            _stick = Vector2.zero;
            knob.rectTransform.anchoredPosition = Vector2.zero;
            inside.color = ControlInside;
        }
        ProtestPointer pointer = area.gameObject.AddComponent<ProtestPointer>();
        pointer.Down = e => { inside.color = Color.Lerp(ControlInside, ControlPressed, 0.5f); Move(e); };
        pointer.Drag = Move;
        pointer.Up = Release;
        pointer.EndDrag = Release;

        if (jump == null) return;
        Vector2 jumpSize = new Vector2(r.width * JumpButtonWidth - gap, Mathf.Min(r.height - gap * 2f, size));
        RectTransform key = MakePadKey(panel, "Jump Button", jumpSize, new Vector2(r.width / 2f - jumpSize.x / 2f - gap / 2f, 0f), jump);
        TextMeshProUGUI text = MakeText(key, "Label", "JUMP", Mathf.Min(80f, jumpSize.y * 0.35f), TextAlignmentOptions.Center);
        text.color = ControlColor;
        text.fontStyle = FontStyles.Bold;
        text.enableWordWrapping = false;
        text.rectTransform.sizeDelta = jumpSize * 0.9f;
    }

    #endregion

    #region Win screen

    // How well the game went: the lives kept. It sets the bonus odds and the stars on the win screen.
    // One-life games (Block Drop) go by time instead: within Par Seconds a goal step is perfect, twice that is the base.
    private void RatePerformance()
    {
        int lives = StartLives;
        if (lives > 1) _performance = Mathf.Clamp01((_lives - 1f) / (lives - 1f));
        else
        {
            float par = Mathf.Max(1f, BlocksParSecondsPerLine * Mathf.Max(1, _goal));
            _performance = Mathf.Clamp01((2f * par - _playTime) / par);
        }
        _stars = 1 + Mathf.RoundToInt(_performance * 2f);
    }

    // A rarity's chance after the run (see Best Run Chance Times).
    private float ChanceOf(int index)
    {
        Rarity r = Rarities[index];
        float times = BestRunChanceTimes != null && index < BestRunChanceTimes.Length ? Mathf.Max(0f, BestRunChanceTimes[index]) : 1f;
        return Mathf.Max(0f, r.Chance) * Mathf.Lerp(1f, times, _performance);
    }

    // Percent chance of a bonus rarer than the first rarity (common), after the run.
    private float RareOrBetter()
    {
        if (Rarities == null || Rarities.Length < 2) return 0f;
        float all = 0f, rare = 0f;
        for (int i = 0; i < Rarities.Length; i++)
        {
            float c = ChanceOf(i);
            all += c;
            if (i > 0) rare += c;
        }
        return all > 0f ? rare / all * 100f : 0f;
    }

    // The win screen (Captcha Window > Win Screen in the scene): CAPTCHA SOLVED!, the stars for the lives kept, the
    // odds, and CONTINUE. Only the stars lit and the odds change with each captcha; where, how big and what color
    // everything is stays as set in the scene.
    private void ShowWin()
    {
        _stage = Stage.Won;
        HideControls();
        ClearBoard();
        _board.gameObject.SetActive(true);
        if (_close != null) _close.gameObject.SetActive(false);
        _winLeft = Mathf.Max(0.3f, WinScreenSeconds);
        UpdateInfo();
        if (_winScreen == null) AddMissingParts();
        if (_winScreen == null) { StartRoulette(); return; }
        SaveWinLooks();

        _winScreen.gameObject.SetActive(true);
        _winScreen.SetAsLastSibling();
        if (_winTitle != null)
        {
            RectTransform title = _winTitle.rectTransform;
            DOTween.Kill(title);
            title.localScale = _winTitleScale * 0.3f;
            title.DOScale(_winTitleScale, 0.35f).SetEase(Ease.OutBack).SetTarget(title).SetLink(title.gameObject);
        }

        // Stars for the lives kept, popping in one after the other.
        if (_winStars != null)
            for (int i = 0; i < _winStars.Length; i++)
            {
                Image s = _winStars[i];
                if (s == null) continue;
                bool on = i < _stars;
                Color lit = i < _winStarColors.Length ? _winStarColors[i] : s.color;
                s.color = on ? lit : WinStarOffColor;
                RectTransform rt = s.rectTransform;
                Vector3 scale = i < _winStarScales.Length ? _winStarScales[i] : Vector3.one;
                DOTween.Kill(rt);
                rt.localScale = Vector3.zero;
                rt.DOScale(scale, 0.3f).SetDelay(0.25f + i * 0.18f).SetEase(Ease.OutBack).SetTarget(rt).SetLink(rt.gameObject);
                var parent = rt.parent as RectTransform;
                if (on && parent != null)
                    DOVirtual.DelayedCall(0.3f + i * 0.18f, () => { if (s != null) Burst(parent, rt.anchoredPosition, lit, Mathf.Max(60f, rt.rect.width)); })
                        .SetLink(s.gameObject);
            }

        if (_winOdds != null)
        {
            string odds = _stars >= 3 ? "Perfect! Much better odds of a rare bonus." :
                          _stars == 2 ? "Better odds of a rare bonus." :
                          StartLives > 1 ? "Keep more lives next time for rarer bonuses." : "Be quicker next time for rarer bonuses.";
            _winOdds.text = $"{odds}\n<size=80%>Rare or better: {RareOrBetter():0}%</size>";
        }

        if (_winContinue != null)
        {
            _winContinue.gameObject.SetActive(WinScreenContinueButton);
            if (WinScreenContinueButton)
            {
                var rt = (RectTransform)_winContinue.transform;
                DOTween.Kill(rt);
                rt.localScale = Vector3.zero;
                rt.DOScale(_winContinueScale, 0.3f).SetDelay(0.6f).SetEase(Ease.OutBack).SetTarget(rt).SetLink(rt.gameObject);
            }
        }
        if (_winTap != null)
        {
            _winTap.gameObject.SetActive(!WinScreenContinueButton);
            DOTween.Kill(_winTap);
            _winTap.alpha = 1f;
            if (!WinScreenContinueButton) _winTap.DOFade(0.3f, 0.5f).SetLoops(-1, LoopType.Yoyo).SetTarget(_winTap).SetLink(_winTap.gameObject);
        }
        if (_winScreen.TryGetComponent(out Image back)) back.raycastTarget = true;   // the board under it doesn't get the taps

        float h = _winScreen.rect.height > 1f ? _winScreen.rect.height : 600f;
        for (int i = 0; i < 3; i++) Burst(_winScreen, new Vector2(Random.Range(-300f, 300f), h * Random.Range(0.1f, 0.35f)), WinColor, 90f);
        SoundManager.PlaySound(SoundType.UPGRADE);
    }

    // The scene's own sizes and star colors, kept the first time the screen shows (the pop-in animations start from them).
    private bool _winLooksSaved;
    private Vector3 _winTitleScale = Vector3.one, _winContinueScale = Vector3.one;
    private Color[] _winStarColors = new Color[0];
    private Vector3[] _winStarScales = new Vector3[0];

    private void SaveWinLooks()
    {
        if (_winLooksSaved) return;
        _winLooksSaved = true;
        if (_winTitle != null) _winTitleScale = _winTitle.rectTransform.localScale;
        if (_winContinue != null) _winContinueScale = _winContinue.transform.localScale;
        int count = _winStars != null ? _winStars.Length : 0;
        _winStarColors = new Color[count];
        _winStarScales = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            _winStarColors[i] = _winStars[i] != null ? _winStars[i].color : Color.white;
            _winStarScales[i] = _winStars[i] != null ? _winStars[i].rectTransform.localScale : Vector3.one;
        }
    }

    private void HideWinScreen()
    {
        if (_winScreen != null) _winScreen.gameObject.SetActive(false);
    }

    private void OnWinContinue()
    {
        if (_stage == Stage.Won) StartRoulette();
    }

    // Makes the win screen in the scene (Captcha Window > Win Screen), hidden, where it isn't yet. Running it again
    // leaves one that's there alone. True when it made it.
    private bool AddWinScreen()
    {
        if (_winScreen != null || _window == null || _board == null) return false;
        Image back = PlaceholderShapes.AddImage(_window, "Win Screen", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.001f), Vector2.zero, Vector2.zero);
        back.raycastTarget = true;
        _winScreen = back.rectTransform;
        _winScreen.anchorMin = _board.anchorMin;
        _winScreen.anchorMax = _board.anchorMax;
        _winScreen.offsetMin = _board.offsetMin;
        _winScreen.offsetMax = _board.offsetMax;
        _winScreen.SetSiblingIndex(_board.GetSiblingIndex() + 1);

        TextMeshProUGUI Line(string name, string text, float size, float heightShare, Vector2 box)
        {
            TextMeshProUGUI t = MakeText(_winScreen, name, text, size, TextAlignmentOptions.Center);
            RectTransform rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, heightShare);
            rt.sizeDelta = box;
            rt.anchoredPosition = Vector2.zero;
            return t;
        }
        _winTitle = Line("Solved", "CAPTCHA SOLVED!", 72f, 0.78f, new Vector2(800f, 100f));
        _winTitle.color = WinColor;
        _winTitle.fontStyle = FontStyles.Bold;
        _winTitle.enableWordWrapping = false;
        _winHuman = Line("Human", "You're human. Probably.", 30f, 0.67f, new Vector2(800f, 50f));

        RectTransform stars = NewRect(_winScreen, "Stars");
        stars.anchorMin = stars.anchorMax = new Vector2(0.5f, 0.5f);
        stars.sizeDelta = new Vector2(420f, 130f);
        Sprite star = PlaceholderShapes.PixelArt("Captcha Star", StarArt);
        _winStars = new Image[3];
        for (int i = 0; i < 3; i++)
        {
            _winStars[i] = PlaceholderShapes.AddImage(stars, "Star " + (i + 1), star, new Color(1f, 0.85f, 0.2f, 1f), Vector2.one * 110f, new Vector2((i - 1) * 140f, 0f));
            _winStars[i].raycastTarget = false;
        }

        _winOdds = Line("Odds", "Better odds of a rare bonus.\n<size=80%>Rare or better: 50%</size>", 28f, 0.31f, new Vector2(820f, 100f));
        _winOdds.color = new Color(0.85f, 0.85f, 0.9f, 1f);
        _winTap = Line("Tap", "TAP TO SPIN FOR YOUR BONUS", 24f, 0.12f, new Vector2(800f, 40f));
        _winTap.color = WinColor;
        _winTap.gameObject.SetActive(false);

        Image button = PlaceholderShapes.AddImage(_winScreen, "Continue", PlaceholderShapes.RoundedSquare, ContinueButtonColor, ContinueButtonSize, Vector2.zero);
        if (button.sprite != null && button.sprite.border != Vector4.zero) button.type = Image.Type.Sliced;
        button.raycastTarget = true;
        RectTransform b = button.rectTransform;
        b.anchorMin = b.anchorMax = new Vector2(0.5f, 0f);
        b.pivot = new Vector2(0.5f, 0f);
        b.anchoredPosition = new Vector2(0f, 12f);
        _winContinue = button.gameObject.AddComponent<Button>();
        TextMeshProUGUI label = MakeText(b, "Text", "CONTINUE", 40f, TextAlignmentOptions.Center);
        label.color = ContinueTextColor;
        label.fontStyle = FontStyles.Bold;
        label.fontSizeMin = 18f;
        Stretch(label.rectTransform);
        _winScreen.gameObject.SetActive(false);
        return true;
    }

    private void WinUpdate(float dt)
    {
        if (WinScreenContinueButton) return;   // waits for CONTINUE
        _winLeft -= dt;
        if (_winLeft <= 0f) StartRoulette();
    }

    #endregion

    #region Effects

    // Square pixel bits bursting out of a point and fading.
    private void Burst(RectTransform parent, Vector2 at, Color color, float spread, int count = -1)
    {
        if (parent == null) return;
        if (count < 0) count = EffectPixels;
        for (int i = 0; i < count; i++)
        {
            float size = Mathf.Max(4f, spread * Random.Range(0.07f, 0.12f));
            Image bit = PlaceholderShapes.AddImage(parent, "Pixel", PlaceholderShapes.Square,
                PlaceholderShapes.Shade(color, Random.Range(0.8f, 1.15f)), Vector2.one * Mathf.Round(size), at);
            bit.raycastTarget = false;
            Vector2 to = at + Random.insideUnitCircle.normalized * spread * Random.Range(0.4f, 0.9f);
            float time = Random.Range(0.3f, 0.55f);
            bit.rectTransform.DOAnchorPos(to, time).SetEase(Ease.OutQuad).SetLink(bit.gameObject);
            bit.DOFade(0f, time * 0.6f).SetDelay(time * 0.4f).SetLink(bit.gameObject).OnComplete(() => Destroy(bit.gameObject));
        }
    }

    // A life lost: the board shakes and flashes red.
    private void HitEffect(RectTransform area, Vector2 at)
    {
        if (area == null) return;
        Burst(area, at, HitColor, 70f, EffectPixels + 4);
        Image flash = PlaceholderShapes.AddImage(area, "Hit Flash", PlaceholderShapes.Square, new Color(HitColor.r, HitColor.g, HitColor.b, 0.35f), Vector2.zero, Vector2.zero);
        Stretch(flash.rectTransform);
        flash.raycastTarget = false;
        flash.DOFade(0f, 0.35f).SetLink(flash.gameObject).OnComplete(() => Destroy(flash.gameObject));
        if (_board != null)
        {
            DOTween.Complete(_board);
            _board.DOShakeAnchorPos(0.3f, 14f, 30).SetTarget(_board);
        }
    }

    #endregion
}
