using System;
using System.Collections.Generic;
using BreakInfinity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Captchas: while the player types in the clicker, every 20 to 80 seconds a small game pops up over the laptop
// screen (Snake or Flappy Bird). They're played with the in-game keyboard, the typing streak stands still while
// one is open, and winning gives a random bonus (a data multiplier for a while, or a share of the data).
// Losing all lives or closing it gives nothing, and takes nothing.
// The window, its texts, the close button and the bonus label are in the scene (AI Takeover > Place script-made
// objects in the scene puts it at the end of the game's Canvas, as "Captcha"), so they can be moved and
// restyled. The game pieces inside the board are made while it's played, with the colors set below.
public class CaptchaManager : MonoBehaviour
{
    public static CaptchaManager Instance { get; private set; }

    [Header("When")]
    public bool CaptchasOn = true;
    [Tooltip("Seconds of clicker time between two captchas (a random time between the two).")]
    public float MinSeconds = 20f, MaxSeconds = 80f;
    [Tooltip("The window moves up to sit just above the in-game keyboard (and shrinks to fit there).")]
    public bool FitAboveKeyboard = true;
    [Tooltip("The computer's keyboard plays too (W A S D, any key), not only the in-game keys.")]
    public bool ComputerKeyboardToo = true;

    [Header("Games")]
    public bool Snake = true;
    public bool FlappyBird = true;
    public int Lives = 3;
    [Tooltip("Fruit (Snake) or pipes (Flappy Bird) to win the first time; one more each time it's played, up to Max Goal.")]
    public int FirstGoal = 3;
    public int MaxGoal = 6;
    [Tooltip("This research turns on the harder versions: two snakes at once, and the bird with a gun. Their goal starts at First Goal again.")]
    public ResearchEffect HarderWith = ResearchEffect.TypingStreak;
    public int HarderAtLevel = 2;

    [Header("Snake")]
    [Tooltip("Cells across and down.")]
    public int SnakeCells = 13;
    [Tooltip("Seconds between two steps of the snake.")]
    public float SnakeStepSeconds = 0.22f;

    [Header("Flappy Bird (in board heights and widths)")]
    public float Gravity = 2.2f;
    public float FlapSpeed = 0.72f;
    public float PipeSpeed = 0.33f;
    public float PipeGap = 0.34f;
    public float PipeWidth = 0.13f;
    public float PipeSpacing = 0.6f;
    [Tooltip("Pipe spacing with the gun (farther apart, to have time to shoot).")]
    public float GunPipeSpacing = 0.85f;
    public float BulletSpeed = 1.3f;

    [Header("Bonuses")]
    [Tooltip("How long a multiplier bonus multiplies all data mined.")]
    public float MultiplierSeconds = 30f;
    public Rarity[] Rarities =
    {
        new Rarity { Name = "COMMON", Chance = 43f, Color = new Color(0.85f, 0.85f, 0.85f), Multiplier = 1.5f, PercentOfCurrent = new[] { 5f, 10f }, PercentOfTotal = new float[0] },
        new Rarity { Name = "RARE", Chance = 35f, Color = new Color(0.3f, 0.65f, 1f), Multiplier = 2f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 15f, 20f } },
        new Rarity { Name = "SPLENDID", Chance = 15f, Color = new Color(0.75f, 0.35f, 1f), Multiplier = 2.5f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 30f } },
        new Rarity { Name = "SPLENDIFEROUS", Chance = 5f, Color = new Color(1f, 0.6f, 0.1f), Multiplier = 3f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 50f } },
        new Rarity { Name = "QUIRKY", Chance = 2f, Color = new Color(1f, 0.2f, 0.75f), Multiplier = 5f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 100f } },
    };

    [Serializable]
    public class Rarity
    {
        public string Name;
        [Tooltip("Chance in percent (they don't have to add up to 100).")]
        public float Chance;
        public Color Color = Color.white;
        [Tooltip("Data multiplier bonus of this rarity (0: none).")]
        public float Multiplier;
        [Tooltip("Bonuses that give this percent of the data the player has now.")]
        public float[] PercentOfCurrent;
        [Tooltip("Bonuses that give this percent of the total data mined.")]
        public float[] PercentOfTotal;
    }

    [Header("Sounds")]
    public AudioClip FlapSound;
    public AudioClip EatSound;
    [Tooltip("Losing a life.")]
    public AudioClip DeathSound;
    public float SoundVolume = 1f;

#if UNITY_EDITOR
    private void OnValidate()
    {
        bool changed = SoundManager.FillClip(ref FlapSound, "Assets/SFX/Captchas/Flappy Bird Jump.mp3");
        changed |= SoundManager.FillClip(ref EatSound, "Assets/SFX/Captchas/Snake Eat.mp3");
        changed |= SoundManager.FillClip(ref DeathSound, "Assets/SFX/Typing/WRONG KEY.mp3");
        if (changed) SoundManager.MarkChanged(this);
    }
#endif

    private void Play(AudioClip clip, SoundType fallback, float pitch = 1f)
    {
        if (clip != null) SoundManager.PlayClip(clip, SoundVolume, pitch, "Captcha");
        else SoundManager.PlaySound(fallback, SoundVolume, pitch);
    }

    [Header("Look")]
    public Color BoardColor = new Color(0.02f, 0.02f, 0.02f, 1f);
    public Color EdgeColor = new Color(1f, 1f, 1f, 0.8f);
    public Color PlayerColor = Color.white;
    public Color FruitColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color PipeColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color BarrierColor = new Color(1f, 0.15f, 0.2f, 1f);

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private RectTransform _window;
    [SerializeField] private TextMeshProUGUI _title, _info, _bonusLabel;
    [SerializeField] private RectTransform _board;
    [SerializeField] private Button _close;
    [SerializeField] private TMP_FontAsset _font;

    private enum Game { None, Snake, Flappy }

    private Game _game;
    private bool _harder, _started, _ending;
    private int _lives, _goal;
    private float _nextAt = -1f, _endAt, _stepTimer;
    private int _snakePlays, _snakeHardPlays, _flappyPlays, _flappyHardPlays;
    private Vector2 _windowHome, _homeSize, _homePivot;
    private bool _homeSaved;

    public bool IsOpen => _game != Game.None;

    #region Making it

    public static CaptchaManager Create(Canvas gameCanvas)
    {
        CaptchaManager existing = FindObjectOfType<CaptchaManager>(true);
        if (existing != null) return existing;
        var go = new GameObject("Captcha (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var captcha = go.AddComponent<CaptchaManager>();
        captcha.MakeCanvas(gameCanvas, overlay: true);
        captcha.Build(gameCanvas);
        return captcha;
    }

    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<CaptchaManager>(true) != null) return false;
        var go = new GameObject("Captcha", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var captcha = go.AddComponent<CaptchaManager>();
        captcha.MakeCanvas(gameCanvas, overlay: false);
        captcha.Build(gameCanvas);
        return true;
    }

    private void MakeCanvas(Canvas gameCanvas, bool overlay)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        if (overlay)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            CanvasScaler gameScaler = gameCanvas != null ? gameCanvas.GetComponent<CanvasScaler>() : null;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = gameScaler != null ? gameScaler.referenceResolution : new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = gameScaler != null ? gameScaler.matchWidthOrHeight : 0.5f;
        }
        canvas.overrideSorting = true;
        canvas.sortingOrder = 1500;   // over the game, under the MENU
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private void Build(Canvas gameCanvas)
    {
        TextMeshProUGUI any = gameCanvas != null ? gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        _font = any != null ? any.font : null;
        var root = (RectTransform)transform;

        // The bonus that's running, under the data counter.
        _bonusLabel = MakeText(root, "Captcha Bonus", "", 30f, TextAlignmentOptions.Center);
        RectTransform b = _bonusLabel.rectTransform;
        b.anchorMin = b.anchorMax = new Vector2(0.5f, 1f);
        b.pivot = new Vector2(0.5f, 1f);
        b.anchoredPosition = new Vector2(0f, -250f);
        b.sizeDelta = new Vector2(700f, 50f);
        _bonusLabel.color = FruitColor;

        Image edge = PlaceholderShapes.AddImage(root, "Captcha Window", PlaceholderShapes.Square, EdgeColor, new Vector2(900f, 960f), new Vector2(0f, 330f));
        edge.raycastTarget = true;
        _window = edge.rectTransform;
        Image back = PlaceholderShapes.AddImage(_window, "Inside", PlaceholderShapes.Square, BoardColor, Vector2.zero, Vector2.zero);
        Stretch(back.rectTransform);
        back.rectTransform.offsetMin = new Vector2(6f, 6f);
        back.rectTransform.offsetMax = new Vector2(-6f, -6f);

        _title = MakeText(_window, "Title", "CAPTCHA", 34f, TextAlignmentOptions.Left);
        Corner(_title.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -22f), new Vector2(700f, 50f));
        _info = MakeText(_window, "Info", "", 24f, TextAlignmentOptions.Left);
        Corner(_info.rectTransform, new Vector2(0f, 1f), new Vector2(30f, -80f), new Vector2(840f, 70f));

        Image close = PlaceholderShapes.AddImage(_window, "Close", PlaceholderShapes.Square, new Color(0.7f, 0.15f, 0.15f, 1f), new Vector2(80f, 64f), Vector2.zero);
        close.raycastTarget = true;
        _close = close.gameObject.AddComponent<Button>();
        TextMeshProUGUI x = MakeText(close.rectTransform, "Text", "X", 32f, TextAlignmentOptions.Center);
        Stretch(x.rectTransform);
        Corner(close.rectTransform, new Vector2(1f, 1f), new Vector2(-20f, -18f), new Vector2(80f, 64f));

        _board = NewRect(_window, "Board");
        _board.anchorMin = Vector2.zero;
        _board.anchorMax = Vector2.one;
        _board.offsetMin = new Vector2(30f, 30f);
        _board.offsetMax = new Vector2(-30f, -165f);

        _window.gameObject.SetActive(false);
    }

    #endregion

    #region Opening and closing

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        // Each line stays one line (the text gets smaller instead).
        if (_info != null) _info.enableWordWrapping = false;
        if (_title != null) _title.enableWordWrapping = false;
        MakeBonusLabelReadable();
        if (_close != null) _close.onClick.AddListener(() => Finish(false));
        if (_window != null) _window.gameObject.SetActive(false);
        if (_bonusLabel != null) _bonusLabel.text = "";
    }

    private void OnDestroy()
    {
        if (Instance != this) return;
        Instance = null;
        KeyboardManager.KeyCatcher = null;
        KeyboardManager.StreakPaused = false;
    }

    private void Start()
    {
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        if (saved != null)
        {
            _snakePlays = saved.SnakePlays;
            _snakeHardPlays = saved.SnakeHardPlays;
            _flappyPlays = saved.FlappyPlays;
            _flappyHardPlays = saved.FlappyHardPlays;
        }
    }

    public void Capture(SaveData data)
    {
        data.SnakePlays = _snakePlays;
        data.SnakeHardPlays = _snakeHardPlays;
        data.FlappyPlays = _flappyPlays;
        data.FlappyHardPlays = _flappyHardPlays;
    }

    private static bool InClicker =>
        SceneTimer.timerIsRunning && StreakBackground.ClickerVisible && !ResearchCompleteWindow.Showing && Time.timeScale > 0f &&
        (DevPanel.Instance == null || !DevPanel.Instance.IsOpen);

    private void Update()
    {
        UpdateBonusLabel();
        if (!IsOpen)
        {
            if (!CaptchasOn || (!Snake && !FlappyBird) || !InClicker) return;
            if (_nextAt < 0f) _nextAt = Random.Range(Mathf.Min(MinSeconds, MaxSeconds), Mathf.Max(MinSeconds, MaxSeconds));
            _nextAt -= Time.deltaTime;   // only clicker time counts
            if (_nextAt > 0f || (KeyboardManager.Instance != null && KeyboardManager.Instance.IsHolding)) return;
            _nextAt = -1f;
            Open(Snake && (!FlappyBird || Random.value < 0.5f) ? Game.Snake : Game.Flappy);
            return;
        }

        // Out of the clicker (an upgrade screen, the city): the captcha waits, hidden.
        bool show = InClicker;
        if (_window.gameObject.activeSelf != show) _window.gameObject.SetActive(show);
        if (!show) return;

        if (ComputerKeyboardToo && !string.IsNullOrEmpty(Input.inputString))
            foreach (char c in Input.inputString)
                if (char.IsLetter(c) || c == ' ') OnKey(c == ' ' ? " " : c.ToString().ToUpperInvariant());

        if (_ending)
        {
            if (Time.unscaledTime >= _endAt) Close();
            return;
        }
        if (_game == Game.Snake) SnakeUpdate(Time.deltaTime);
        else FlappyUpdate(Time.deltaTime);
    }

    // Opens a captcha now (the developer panel can call it too).
    public void Open(int game) => Open(game == 1 ? Game.Flappy : Game.Snake);

    private void Open(Game game)
    {
        if (IsOpen || _window == null) return;
        _harder = ResearchTree.Level(HarderWith) >= HarderAtLevel;
        int plays;
        if (game == Game.Snake) plays = _harder ? _snakeHardPlays++ : _snakePlays++;
        else plays = _harder ? _flappyHardPlays++ : _flappyPlays++;
        _goal = Mathf.Clamp(FirstGoal + plays, 1, Mathf.Max(FirstGoal, MaxGoal));
        _lives = Mathf.Max(1, Lives);
        _game = game;
        _started = _ending = false;

        FitWindow();
        _window.gameObject.SetActive(true);
        ClearBoard();
        if (game == Game.Snake) SnakeStart(); else FlappyStart();
        UpdateInfo();
        KeyboardManager.KeyCatcher = OnKey;
        KeyboardManager.StreakPaused = true;
    }

    private void Close()
    {
        // A won multiplier starts now, once the win message is gone.
        if (_pendingMultiplier > 0f) Boosts.StartCaptchaMultiplier(_pendingMultiplier, MultiplierSeconds);
        _pendingMultiplier = 0f;
        _game = Game.None;
        _ending = false;
        ClearBoard();
        if (_window != null) _window.gameObject.SetActive(false);
        KeyboardManager.KeyCatcher = null;
        KeyboardManager.StreakPaused = false;
        SaveGame.SaveSoon();
    }

    // Won: a random bonus. Lost or closed: nothing.
    private void Finish(bool won)
    {
        if (!IsOpen || _ending) return;
        if (!won)
        {
            if (!_started && _lives == Mathf.Max(1, Lives)) { Close(); return; }   // closed before playing
            ShowEnd("No bonus this time.", Color.white, 1.5f);
            return;
        }
        GiveBonus(out string text, out Color color);
        SoundManager.PlaySound(SoundType.UPGRADE);
        ShowEnd(text, color, 3f);
    }

    private void ShowEnd(string text, Color color, float seconds)
    {
        _ending = true;
        _endAt = Time.unscaledTime + seconds;
        if (_info != null)
        {
            _info.text = text;
            _info.color = color;
        }
    }

    private bool OnKey(string letter)
    {
        if (!IsOpen) return false;
        if (_ending || !InClicker) return true;
        if (_game == Game.Snake) SnakeKey(letter);
        else FlappyKey();
        return true;
    }

    private void UpdateInfo()
    {
        if (_title != null) _title.text = _game == Game.Snake ? (_harder ? "CAPTCHA: TWO SNAKES" : "CAPTCHA: SNAKE") : (_harder ? "CAPTCHA: BIRD WITH A GUN" : "CAPTCHA: FLAPPY BIRD");
        if (_info == null || _ending) return;
        _info.color = Color.white;
        string lives = $"LIVES {_lives}";
        if (_game == Game.Snake)
        {
            int eaten = int.MaxValue;
            foreach (SnakeBoard s in _snakes) eaten = Mathf.Min(eaten, s.Eaten);
            _info.text = $"FRUIT {Mathf.Min(eaten, _goal)}/{_goal}{(_snakes.Count > 1 ? " EACH" : "")}   {lives}" + (_started ? "" : "\n<size=75%>W A S D to move</size>");
        }
        else
        {
            _info.text = $"PIPES {_passed}/{_goal}   {lives}" + (_started ? "" : _harder ? "\n<size=75%>Any key flaps and shoots. Shoot the red walls</size>" : "\n<size=75%>Any key flaps</size>");
        }
    }

    // Just above the in-game keyboard, as big as fits there.
    private void FitWindow()
    {
        if (!_homeSaved)
        {
            _homeSaved = true;
            _windowHome = _window.anchoredPosition;
            _homeSize = _window.sizeDelta;
            _homePivot = _window.pivot;
        }
        _window.pivot = _homePivot;
        _window.sizeDelta = _homeSize;
        _window.anchoredPosition = _windowHome;
        KeyboardManager keys = KeyboardManager.Instance;
        var parent = _window.parent as RectTransform;
        if (!FitAboveKeyboard || keys == null || keys.KeyList == null || parent == null) return;
        float top = float.MinValue;
        var corners = new Vector3[4];
        foreach (GameObject key in keys.KeyList)
        {
            if (key == null || !(key.transform is RectTransform rt)) continue;
            rt.GetWorldCorners(corners);
            foreach (Vector3 c in corners) top = Mathf.Max(top, parent.InverseTransformPoint(c).y);
        }
        if (top == float.MinValue) return;
        float bottom = top + 30f;
        float ceiling = parent.rect.yMax - 330f;   // under the data counter
        float height = Mathf.Min(_window.sizeDelta.y, ceiling - bottom);
        if (height < 500f) return;
        _window.anchorMin = _window.anchorMax = new Vector2(0.5f, 0.5f);
        _window.pivot = new Vector2(0.5f, 0f);
        _window.sizeDelta = new Vector2(_window.sizeDelta.x, height);
        _window.anchoredPosition = new Vector2(_windowHome.x, bottom - parent.rect.center.y);
    }

    private float _pendingMultiplier;
    private Image _bonusBack;

    private void UpdateBonusLabel()
    {
        if (_bonusLabel == null) return;
        float left = Boosts.CaptchaRemaining;
        string text = left > 0f ? $"DATA x{Boosts.Captcha:0.#}  {Mathf.CeilToInt(left)}s" : "";
        if (_bonusLabel.text != text) _bonusLabel.text = text;
        if (_bonusBack == null) return;
        bool on = text.Length > 0;
        if (_bonusBack.gameObject.activeSelf != on) _bonusBack.gameObject.SetActive(on);
        if (!on) return;
        RectTransform label = _bonusLabel.rectTransform;
        float width = Mathf.Min(label.sizeDelta.x, _bonusLabel.GetPreferredValues(text).x) + 24f;
        _bonusBack.rectTransform.sizeDelta = new Vector2(width, label.sizeDelta.y + 12f);
    }

    // A dark box behind the bonus label and a black outline on its letters, so it reads over anything.
    // The box follows the label: move the label (Captcha > Captcha Bonus) to move both.
    private void MakeBonusLabelReadable()
    {
        if (_bonusLabel == null) return;
        _bonusLabel.outlineWidth = 0.25f;
        _bonusLabel.outlineColor = new Color32(0, 0, 0, 255);
        RectTransform label = _bonusLabel.rectTransform;
        Transform existing = label.parent != null ? label.parent.Find(label.name + " Back") : null;
        _bonusBack = existing != null ? existing.GetComponent<Image>() : null;
        if (_bonusBack == null)
        {
            _bonusBack = PlaceholderShapes.AddImage(label.parent, label.name + " Back", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.75f), Vector2.zero, Vector2.zero);
            _bonusBack.raycastTarget = false;
            _bonusBack.transform.SetSiblingIndex(label.GetSiblingIndex());
        }
        RectTransform back = _bonusBack.rectTransform;
        back.anchorMin = label.anchorMin;
        back.anchorMax = label.anchorMax;
        back.pivot = label.pivot;
        back.anchoredPosition = label.anchoredPosition + new Vector2(0f, 6f * (label.pivot.y - 0.5f) * 2f);
        back.sizeDelta = label.sizeDelta + new Vector2(24f, 12f);
        _bonusBack.gameObject.SetActive(false);
    }

    #endregion

    #region Bonuses

    private void GiveBonus(out string text, out Color color)
    {
        text = "";
        color = Color.white;
        if (Rarities == null || Rarities.Length == 0) return;
        float all = 0f;
        foreach (Rarity r in Rarities) all += Mathf.Max(0f, r.Chance);
        float roll = Random.value * all;
        Rarity rarity = Rarities[Rarities.Length - 1];
        foreach (Rarity r in Rarities)
        {
            roll -= Mathf.Max(0f, r.Chance);
            if (roll <= 0f) { rarity = r; break; }
        }
        color = rarity.Color;

        // Every bonus of the rarity is as likely as the others.
        var options = new List<(int kind, float value)>();
        if (rarity.Multiplier > 0f) options.Add((0, rarity.Multiplier));
        if (rarity.PercentOfCurrent != null) foreach (float p in rarity.PercentOfCurrent) options.Add((1, p));
        if (rarity.PercentOfTotal != null) foreach (float p in rarity.PercentOfTotal) options.Add((2, p));
        if (options.Count == 0) return;
        var (kind, value) = options[Random.Range(0, options.Count)];

        GameManager game = GameManager.instance;
        if (kind == 0)
        {
            _pendingMultiplier = value;
            text = $"{rarity.Name}! All data x{value:0.#} for {MultiplierSeconds:0} s";
            return;
        }
        if (game == null) return;
        BigDouble basis = kind == 1 ? game.CurrentResourceCount : game.TotalResourceCount;
        BigDouble gift = basis * (value / 100.0);
        game.CurrentResourceCount += gift;
        game.TotalResourceCount += gift;
        game.RefreshResourceTexts();
        text = $"{rarity.Name}! +{value:0}% of {(kind == 1 ? "your" : "total")} data: +{Adding.FormatBytes(gift)}";
    }

    #endregion

    #region Snake

    private class SnakeBoard
    {
        public RectTransform Area;
        public readonly List<Vector2Int> Body = new List<Vector2Int>();
        public readonly List<Image> Pieces = new List<Image>();
        public Vector2Int Fruit;
        public Image FruitImage;
        public int Eaten;
        public float Cell;
    }

    private readonly List<SnakeBoard> _snakes = new List<SnakeBoard>();
    private Vector2Int _dir, _nextDir;

    private void SnakeStart()
    {
        _snakes.Clear();
        int boards = _harder ? 2 : 1;
        Rect r = _board.rect;
        float gap = 30f;
        int n = Mathf.Max(6, SnakeCells);
        float size = Mathf.Min((r.width - gap * (boards - 1)) / boards, r.height);
        float cell = Mathf.Floor(size / n);
        size = cell * n;
        float startX = -(size * boards + gap * (boards - 1)) / 2f;
        for (int i = 0; i < boards; i++)
        {
            var board = new SnakeBoard { Cell = cell };
            Image edge = PlaceholderShapes.AddImage(_board, "Snake Board " + (i + 1), PlaceholderShapes.Square, EdgeColor, new Vector2(size + 6f, size + 6f), Vector2.zero);
            edge.rectTransform.anchoredPosition = new Vector2(startX + i * (size + gap) + size / 2f, 0f);
            Image area = PlaceholderShapes.AddImage(edge.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, new Vector2(size, size), Vector2.zero);
            board.Area = area.rectTransform;
            board.FruitImage = Piece(board.Area, "Fruit", FruitColor, cell);
            _snakes.Add(board);
        }
        SnakeReset();
    }

    private void SnakeReset()
    {
        int n = Mathf.Max(6, SnakeCells);
        _dir = _nextDir = Vector2Int.right;
        _started = false;
        _stepTimer = 0f;
        foreach (SnakeBoard s in _snakes)
        {
            s.Body.Clear();
            for (int i = 0; i < 3; i++) s.Body.Add(new Vector2Int(n / 2 - i, n / 2));
            PlaceFruit(s);
            DrawSnake(s);
        }
    }

    private void SnakeKey(string letter)
    {
        Vector2Int want = letter switch
        {
            "W" => Vector2Int.up,
            "S" => Vector2Int.down,
            "A" => Vector2Int.left,
            "D" => Vector2Int.right,
            _ => Vector2Int.zero
        };
        if (want == Vector2Int.zero || want == -_dir) return;
        _nextDir = want;
        if (!_started)
        {
            _started = true;
            UpdateInfo();
        }
    }

    private void SnakeUpdate(float dt)
    {
        if (!_started) return;
        _stepTimer += dt;
        if (_stepTimer < SnakeStepSeconds) return;
        _stepTimer = 0f;
        _dir = _nextDir;
        int n = Mathf.Max(6, SnakeCells);
        foreach (SnakeBoard s in _snakes)
        {
            Vector2Int head = s.Body[0] + _dir;
            bool hit = head.x < 0 || head.y < 0 || head.x >= n || head.y >= n || s.Body.IndexOf(head) >= 0 && s.Body.IndexOf(head) < s.Body.Count - 1;
            if (hit)
            {
                LoseLife();
                return;
            }
        }
        foreach (SnakeBoard s in _snakes)
        {
            Vector2Int head = s.Body[0] + _dir;
            s.Body.Insert(0, head);
            if (head == s.Fruit && s.Eaten < _goal)
            {
                s.Eaten++;
                Play(EatSound, SoundType.CORRECT);
                if (s.Eaten < _goal) PlaceFruit(s);
                else s.FruitImage.gameObject.SetActive(false);
            }
            else s.Body.RemoveAt(s.Body.Count - 1);
            DrawSnake(s);
        }
        UpdateInfo();
        bool won = true;
        foreach (SnakeBoard s in _snakes) won &= s.Eaten >= _goal;
        if (won) Finish(true);
    }

    private void PlaceFruit(SnakeBoard s)
    {
        int n = Mathf.Max(6, SnakeCells);
        for (int tries = 0; tries < 200; tries++)
        {
            var at = new Vector2Int(Random.Range(0, n), Random.Range(0, n));
            if (s.Body.Contains(at)) continue;
            bool same = false;
            foreach (SnakeBoard other in _snakes) same |= other != s && other.Fruit == at;   // a different spot on each board
            if (same && tries < 150) continue;
            s.Fruit = at;
            break;
        }
        s.FruitImage.gameObject.SetActive(s.Eaten < _goal);
        s.FruitImage.rectTransform.anchoredPosition = CellPosition(s, s.Fruit);
    }

    private void DrawSnake(SnakeBoard s)
    {
        while (s.Pieces.Count < s.Body.Count) s.Pieces.Add(Piece(s.Area, "Snake", PlayerColor, s.Cell));
        for (int i = 0; i < s.Pieces.Count; i++)
        {
            bool on = i < s.Body.Count;
            s.Pieces[i].gameObject.SetActive(on);
            if (on) s.Pieces[i].rectTransform.anchoredPosition = CellPosition(s, s.Body[i]);
        }
    }

    private Vector2 CellPosition(SnakeBoard s, Vector2Int cell)
    {
        int n = Mathf.Max(6, SnakeCells);
        return new Vector2((cell.x + 0.5f - n / 2f) * s.Cell, (cell.y + 0.5f - n / 2f) * s.Cell);
    }

    private Image Piece(RectTransform parent, string name, Color color, float cell)
    {
        Image image = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, new Vector2(cell - 2f, cell - 2f), Vector2.zero);
        image.raycastTarget = false;
        return image;
    }

    #endregion

    #region Flappy Bird

    private class Pipe
    {
        public float X;          // left edge, in board widths
        public float GapY;       // gap center, in board heights (0 bottom, 1 top)
        public bool Passed, Blocked;
        public Image Top, Bottom, Barrier;
    }

    private RectTransform _sky;
    private Image _bird;
    private float _birdY, _birdVy, _pipeTimer;
    private int _passed, _spawned;
    private readonly List<Pipe> _pipes = new List<Pipe>();
    private readonly List<(Image image, Vector2 at)> _bullets = new List<(Image, Vector2)>();
    private const float BirdX = 0.25f, BirdSize = 0.06f;

    private void FlappyStart()
    {
        _passed = _spawned = 0;
        _pipes.Clear();
        _bullets.Clear();
        Rect r = _board.rect;
        Image edge = PlaceholderShapes.AddImage(_board, "Flappy Board", PlaceholderShapes.Square, EdgeColor, new Vector2(r.width + 6f, r.height + 6f), Vector2.zero);
        Image sky = PlaceholderShapes.AddImage(edge.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, r.size, Vector2.zero);
        _sky = sky.rectTransform;
        // A RectMask2D keeps pipes coming in from the right inside the board.
        _sky.gameObject.AddComponent<RectMask2D>();
        float h = r.height;
        _bird = PlaceholderShapes.AddImage(_sky, "Bird", PlaceholderShapes.Square, PlayerColor, new Vector2(BirdSize * h, BirdSize * h), Vector2.zero);
        _bird.raycastTarget = false;
        FlappyReset();
    }

    private void FlappyReset()
    {
        _started = false;
        _birdY = 0.5f;
        _birdVy = 0f;
        foreach (Pipe p in _pipes) { Destroy(p.Top.gameObject); Destroy(p.Bottom.gameObject); if (p.Barrier != null) Destroy(p.Barrier.gameObject); }
        _pipes.Clear();
        foreach (var (image, _) in _bullets) Destroy(image.gameObject);
        _bullets.Clear();
        _spawned = _passed;
        _pipeTimer = 0f;
        PlaceBird();
    }

    private void FlappyKey()
    {
        if (!_started)
        {
            _started = true;
            UpdateInfo();
        }
        _birdVy = FlapSpeed;
        Play(FlapSound, SoundType.CORRECT);
        if (_harder)
        {
            Rect r = _sky.rect;
            Image bullet = PlaceholderShapes.AddImage(_sky, "Bullet", PlaceholderShapes.Square, PlayerColor, new Vector2(r.height * 0.03f, r.height * 0.015f), Vector2.zero);
            bullet.raycastTarget = false;
            _bullets.Add((bullet, new Vector2(BirdX + BirdSize * r.height / r.width / 2f, _birdY)));
        }
    }

    private void FlappyUpdate(float dt)
    {
        if (!_started) return;
        Rect r = _sky.rect;
        float aspect = r.height / Mathf.Max(1f, r.width);   // board heights to board widths
        _birdVy -= Gravity * dt;
        _birdY += _birdVy * dt;
        PlaceBird();

        // New pipes, until enough are on the way.
        float spacing = _harder ? GunPipeSpacing : PipeSpacing;
        _pipeTimer -= dt;
        if (_spawned < _goal && _pipeTimer <= 0f)
        {
            _pipeTimer = spacing / Mathf.Max(0.01f, PipeSpeed);
            SpawnPipe();
        }

        float birdHalfW = BirdSize * aspect / 2f, birdHalf = BirdSize / 2f;
        for (int i = _pipes.Count - 1; i >= 0; i--)
        {
            Pipe p = _pipes[i];
            p.X -= PipeSpeed * dt;
            DrawPipe(p, r);
            // Hitting a pipe, or the red wall in its gap.
            bool overX = BirdX + birdHalfW > p.X && BirdX - birdHalfW < p.X + PipeWidth;
            bool inGap = _birdY - birdHalf > p.GapY - PipeGap / 2f && _birdY + birdHalf < p.GapY + PipeGap / 2f;
            float wallX = p.X + PipeWidth * 0.25f;
            bool atWall = BirdX + birdHalfW > wallX && BirdX - birdHalfW < wallX + PipeWidth * 0.5f;
            if (overX && (!inGap || p.Blocked && atWall))
            {
                LoseLife();
                return;
            }
            if (!p.Passed && p.X + PipeWidth < BirdX - birdHalfW)
            {
                p.Passed = true;
                _passed++;
                SoundManager.PlaySound(SoundType.CORRECT);
                UpdateInfo();
                if (_passed >= _goal)
                {
                    Finish(true);
                    return;
                }
            }
            if (p.X + PipeWidth < -0.05f)
            {
                Destroy(p.Top.gameObject);
                Destroy(p.Bottom.gameObject);
                if (p.Barrier != null) Destroy(p.Barrier.gameObject);
                _pipes.RemoveAt(i);
            }
        }

        // Bullets fly forward; one hit breaks a red wall.
        for (int i = _bullets.Count - 1; i >= 0; i--)
        {
            var (image, at) = _bullets[i];
            at.x += BulletSpeed * dt;
            bool gone = at.x > 1.05f;
            foreach (Pipe p in _pipes)
            {
                if (at.x < p.X || at.x > p.X + PipeWidth) continue;
                bool inGap = at.y > p.GapY - PipeGap / 2f && at.y < p.GapY + PipeGap / 2f;
                if (!inGap) { gone = true; break; }   // it hit the pipe
                if (p.Blocked && at.x >= p.X + PipeWidth * 0.25f)
                {
                    p.Blocked = false;
                    if (p.Barrier != null) p.Barrier.gameObject.SetActive(false);
                    SoundManager.PlaySound(SoundType.CORRECT, 1f, 1.5f);
                    gone = true;
                    break;
                }
            }
            if (gone)
            {
                Destroy(image.gameObject);
                _bullets.RemoveAt(i);
                continue;
            }
            _bullets[i] = (image, at);
            image.rectTransform.anchoredPosition = new Vector2((at.x - 0.5f) * r.width, (at.y - 0.5f) * r.height);
        }

        if (_birdY - birdHalf < 0f || _birdY + birdHalf > 1f) LoseLife();
    }

    private void SpawnPipe()
    {
        _spawned++;
        float margin = PipeGap / 2f + 0.08f;
        var p = new Pipe { X = 1.02f, GapY = Random.Range(margin, 1f - margin), Blocked = _harder };
        p.Top = PlaceholderShapes.AddImage(_sky, "Pipe Top", PlaceholderShapes.Square, PipeColor, Vector2.zero, Vector2.zero);
        p.Bottom = PlaceholderShapes.AddImage(_sky, "Pipe Bottom", PlaceholderShapes.Square, PipeColor, Vector2.zero, Vector2.zero);
        p.Top.raycastTarget = p.Bottom.raycastTarget = false;
        if (_harder)
        {
            p.Barrier = PlaceholderShapes.AddImage(_sky, "Red Wall", PlaceholderShapes.Square, BarrierColor, Vector2.zero, Vector2.zero);
            p.Barrier.raycastTarget = false;
        }
        _pipes.Add(p);
        _bird.transform.SetAsLastSibling();
        DrawPipe(p, _sky.rect);
    }

    private void DrawPipe(Pipe p, Rect r)
    {
        float w = PipeWidth * r.width;
        float cx = (p.X + PipeWidth / 2f - 0.5f) * r.width;
        float gapTop = p.GapY + PipeGap / 2f, gapBottom = p.GapY - PipeGap / 2f;
        p.Top.rectTransform.sizeDelta = new Vector2(w, (1f - gapTop) * r.height);
        p.Top.rectTransform.anchoredPosition = new Vector2(cx, ((1f + gapTop) / 2f - 0.5f) * r.height);
        p.Bottom.rectTransform.sizeDelta = new Vector2(w, gapBottom * r.height);
        p.Bottom.rectTransform.anchoredPosition = new Vector2(cx, (gapBottom / 2f - 0.5f) * r.height);
        if (p.Barrier != null)
        {
            p.Barrier.rectTransform.sizeDelta = new Vector2(w * 0.5f, PipeGap * r.height);
            p.Barrier.rectTransform.anchoredPosition = new Vector2(cx, (p.GapY - 0.5f) * r.height);
        }
    }

    private void PlaceBird()
    {
        if (_bird == null || _sky == null) return;
        Rect r = _sky.rect;
        _bird.rectTransform.anchoredPosition = new Vector2((BirdX - 0.5f) * r.width, (_birdY - 0.5f) * r.height);
    }

    #endregion

    private void LoseLife()
    {
        _lives--;
        Play(DeathSound, SoundType.WRONG);
        if (_lives <= 0)
        {
            UpdateInfo();
            Finish(false);
            return;
        }
        if (_game == Game.Snake) SnakeReset(); else FlappyReset();
        UpdateInfo();
    }

    private void ClearBoard()
    {
        _snakes.Clear();
        _pipes.Clear();
        _bullets.Clear();
        _bird = null;
        _sky = null;
        if (_board == null) return;
        for (int i = _board.childCount - 1; i >= 0; i--) Destroy(_board.GetChild(i).gameObject);
    }

    #region Building blocks

    private TextMeshProUGUI MakeText(RectTransform parent, string name, string value, float size, TextAlignmentOptions align)
    {
        RectTransform rt = NewRect(parent, name);
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = size;
        text.alignment = align;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static void Corner(RectTransform rt, Vector2 corner, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = rt.pivot = corner;
        rt.anchoredPosition = position;
        rt.sizeDelta = size;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    #endregion
}
