using System;
using System.Collections.Generic;
using BreakInfinity;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Captchas: while the player types in the clicker, every 20 to 80 seconds a captcha pops up over the laptop
// screen. First it asks "I'm not a robot" (tap the box), then a small game opens (Snake or Circuit Flapper), played
// with controls that cover the in-game keyboard (pixel arrow keys, FLAP and DROP buttons; see CaptchaControls.cs). The
// typing streak stands still while one is open. Winning shows a win screen (stars for the lives kept: the more,
// the better the odds of a rare bonus), then spins a roulette of the bonuses (a data multiplier for a while, or a
// share of the data) that lands on a random one, which starts on ACCEPT; the next game of that kind is a little harder.
// Losing all lives gives nothing and makes the next one a little easier. Closing it gives nothing, takes nothing.
// The window, its texts, the close button and the bonus label are in the scene (AI Takeover > Place script-made
// objects in the scene puts it at the end of the game's Canvas, as "Captcha"), so they can be moved and
// restyled. The game pieces inside the board are made while it's played, with the colors set below.
public partial class CaptchaManager : MonoBehaviour
{
    public static CaptchaManager Instance { get; private set; }

    [Header("When")]
    public bool CaptchasOn = true;
    [Tooltip("Seconds of clicker time between two captchas (a random time between the two).")]
    public float MinSeconds = 20f, MaxSeconds = 80f;
    [Tooltip("The clock to the next captcha also runs during protests (the warning, the round and its results), so " +
             "protests don't make captchas rarer; one that comes due then shows once the player is back on the " +
             "clicker. Off: only clicker time counts (captchas came about half as often once protests started).")]
    public bool CountProtestTime = true;
    [Tooltip("The window moves up to sit just above the in-game keyboard (and shrinks to fit there).")]
    public bool FitAboveKeyboard = true;
    [Tooltip("The window also stays below the pigeon when that leaves it at least Min Window Height tall (on tall " +
             "phones); otherwise only the data counters are kept clear.")]
    public bool KeepPigeonClear = true;
    public float MinWindowHeight = 560f;
    [Tooltip("Space kept under the data counters for the DATA x2 label.")]
    public float BonusLabelRoom = 64f;
    [Tooltip("The computer's keyboard plays too (W A S D, any key), not only the in-game keys.")]
    public bool ComputerKeyboardToo = true;

    [Header("Games")]
    public bool Snake = true;
    [FormerlySerializedAs("FlappyBird")] public bool CircuitFlapper = true;
    public int Lives = 3;
    [Tooltip("Fruit (Snake), pipes (Circuit Flapper), bricks (Brick Bounce), crumbs (Rooftop Pigeon) or bug pairs (Bug Swarm) " +
             "to win the first time; one more after each win, one less after each loss (never under First Goal), up to " +
             "Max Goal. Server Stack has its own (Stack First Servers). The other games' settings are further down.")]
    public int FirstGoal = 3;
    public int MaxGoal = 6;
    [Tooltip("This research turns on the bird with a gun. Its goal starts at First Goal again.")]
    public ResearchEffect HarderWith = ResearchEffect.TypingStreak;
    public int HarderAtLevel = 2;
    [Tooltip("Two snakes at once once any one of these is researched (Typing Streak level 4 is Typing Streak IV). " +
             "Their goal starts at First Goal again.")]
    public ResearchNeed[] TwoSnakesWithAnyOf =
    {
        new ResearchNeed { Effect = ResearchEffect.TypingStreak, Level = 4 },
        new ResearchNeed { Effect = ResearchEffect.LongerStreak, Level = 1 },
        new ResearchNeed { Effect = ResearchEffect.CloudComputing, Level = 1 },
        new ResearchNeed { Effect = ResearchEffect.DeployDrones, Level = 2 },
    };

    [Serializable]
    public class ResearchNeed
    {
        public ResearchEffect Effect;
        [Tooltip("1 = the first item of that kind (I), 2 = II, and so on.")]
        public int Level = 1;
    }

    [Header("I'm not a robot")]
    [Tooltip("A captcha first asks \"I'm not a robot\": the game opens once the box is tapped.")]
    public bool RobotCheckFirst = true;
    [Tooltip("Seconds the box spins after it's tapped, before the tick and the game.")]
    public float CheckSpinSeconds = 0.8f;
    [Tooltip("Seconds the tick shows before the game opens.")]
    public float CheckTickSeconds = 0.4f;

    [Header("Key hints (above the snake or the bird)")]
    public Color HintColor = new Color(1f, 0.85f, 0.2f, 1f);
    public float HintSize = 26f;

    [Header("Snake")]
    [Tooltip("Cells across and down.")]
    public int SnakeCells = 13;
    [Tooltip("Fruit on the board at once, always, until the goal is reached.")]
    public int FruitAtOnce = 3;
    [Tooltip("Seconds between two steps of the snake.")]
    public float SnakeStepSeconds = 0.22f;

    [Header("Circuit Flapper (in board heights and widths)")]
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
        new Rarity { Name = "SPLENDIFEROUS", Chance = 5f, Color = new Color(1f, 0.2f, 0.75f), Multiplier = 3f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 50f } },
        new Rarity { Name = "QUIRKY", Chance = 2f, Color = new Color(1f, 0.2f, 0.75f), Rainbow = true, Multiplier = 5f, PercentOfCurrent = new float[0], PercentOfTotal = new[] { 100f } },
    };
    [Tooltip("How a rainbow rarity (Rainbow on) moves: rainbows per second, and its saturation and brightness.")]
    public float RarityRainbowSpeed = 0.6f;
    [Range(0f, 1f)] public float RarityRainbowSaturation = 0.7f, RarityRainbowBrightness = 1f;
    [Tooltip("Under a bonus that gives a share of the data (+50% of total data), the amount it adds.")]
    public bool ShowBonusAmount = true;
    [SerializeField, HideInInspector] private int _raritiesVersion;

    // v1: SPLENDIFEROUS is pink instead of orange, and QUIRKY a moving rainbow (only where they had the old colors).
    private bool UpgradeRarities()
    {
        if (_raritiesVersion >= 1) return false;
        _raritiesVersion = 1;
        if (Rarities == null) return true;
        foreach (Rarity r in Rarities)
        {
            if (r == null) continue;
            bool orange = Mathf.Abs(r.Color.r - 1f) + Mathf.Abs(r.Color.g - 0.6f) + Mathf.Abs(r.Color.b - 0.1f) < 0.02f;
            if (r.Name == "SPLENDIFEROUS" && orange) r.Color = new Color(1f, 0.2f, 0.75f, r.Color.a);
            if (r.Name == "QUIRKY") r.Rainbow = true;
        }
        return true;
    }

    public void RainbowOn(Graphic g) =>
        RainbowGraphic.Add(g, RarityRainbowSpeed, RarityRainbowSaturation, RarityRainbowBrightness);

    [Serializable]
    public class Rarity
    {
        public string Name;
        [Tooltip("Chance in percent (they don't have to add up to 100).")]
        public float Chance;
        public Color Color = Color.white;
        [Tooltip("A moving rainbow instead of the color (the color still counts where one color is needed).")]
        public bool Rainbow;
        [Tooltip("Data multiplier bonus of this rarity (0: none).")]
        public float Multiplier;
        [Tooltip("Bonuses that give this percent of the data the player has now.")]
        public float[] PercentOfCurrent;
        [Tooltip("Bonuses that give this percent of the total data mined.")]
        public float[] PercentOfTotal;
    }

    [Header("Roulette (after a win)")]
    [Tooltip("Seconds the roulette spins before it stops on the bonus.")]
    public float RouletteSeconds = 5f;
    [Tooltip("Bonus tiles on the strip (the one it lands on is near the end).")]
    public int RouletteTiles = 45;
    [Tooltip("Width and height of one tile (canvas units).")]
    public float RouletteTileSize = 150f;
    public float RouletteTileGap = 10f;
    [Tooltip("Plays each time a tile passes the middle line (a little higher as it slows down).")]
    public AudioClip RouletteTickSound;
    public float RouletteTickVolume = 0.35f;

    [Header("Sounds")]
    public AudioClip FlapSound;
    public AudioClip EatSound;
    [Tooltip("Losing a life.")]
    public AudioClip DeathSound;
    public float SoundVolume = 1f;

#if UNITY_EDITOR
    private void OnValidate()
    {
        bool changed = SoundManager.FillClip(ref FlapSound, "Assets/SFX/Captchas/Circuit Flapper Jump.mp3");
        changed |= SoundManager.FillClip(ref EatSound, "Assets/SFX/Captchas/Snake Eat.mp3");
        changed |= SoundManager.FillClip(ref DeathSound, "Assets/SFX/Typing/WRONG KEY.mp3");
        changed |= SoundManager.FillClip(ref RouletteTickSound, "Assets/SFX/Typing/Keyboard Tap.mp3");
        changed |= UpgradeRarities();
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
    [Header("I'm not a robot (parts)")]
    [SerializeField] private RectTransform _robotCheck;
    [SerializeField] private Button _checkbox;
    [SerializeField] private Image _checkMark, _spinner;
    [Header("Roulette (parts; the tiles are made while it spins)")]
    [SerializeField] private RectTransform _roulette;
    [SerializeField] private RectTransform _rouletteStrip;
    [SerializeField] private TextMeshProUGUI _rouletteResult;
    [SerializeField] private Button _accept;

    private enum Game { None, Snake, Flappy, Bricks, Pigeon, Swarm, Stack }
    private enum Stage { Check, Play, Won, Roulette, Result }

    private Game _game;
    private Stage _stage;
    private float _checkTimer;
    private bool _checking;
    private bool _harder, _started, _ending;
    private int _lives, _goal;
    private float _nextAt = -1f, _endAt, _stepTimer;
    private int _snakePlays, _snakeHardPlays, _flappyPlays, _flappyHardPlays, _bricksPlays, _pigeonPlays, _swarmPlays, _stackPlays;
    private Vector2 _windowHome, _homeSize, _homePivot;
    private bool _homeSaved;

    public bool IsOpen => _game != Game.None;
    // The game that's open, numbered like Open(int), until its window closes (its music). -1: none, or it's still
    // asking "I'm not a robot".
    public int GamePlaying => IsOpen && _stage != Stage.Check ? (int)_game - 1 : -1;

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
            scaler.screenMatchMode = gameScaler != null ? gameScaler.screenMatchMode : CanvasScaler.ScreenMatchMode.Expand;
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

        AddMissingParts();
        _window.gameObject.SetActive(false);
    }

    // The "I'm not a robot" box and the roulette, made in a Captcha that was put in the scene before they
    // existed (AI Takeover > Place script-made objects in the scene adds them too). True when anything was made.
    public bool AddMissingParts()
    {
        if (_window == null || _board == null) return false;
        bool made = false;
        if (_robotCheck == null)
        {
            made = true;
            _robotCheck = NewRect(_window, "Not A Robot");
            _robotCheck.anchorMin = _board.anchorMin;
            _robotCheck.anchorMax = _board.anchorMax;
            _robotCheck.offsetMin = _board.offsetMin;
            _robotCheck.offsetMax = _board.offsetMax;
            Image boxEdge = PlaceholderShapes.AddImage(_robotCheck, "Box Edge", PlaceholderShapes.Square, new Color(0.83f, 0.83f, 0.83f, 1f), new Vector2(666f, 176f), Vector2.zero);
            boxEdge.raycastTarget = false;
            Image box = PlaceholderShapes.AddImage(_robotCheck, "Box", PlaceholderShapes.Square, new Color(0.98f, 0.98f, 0.98f, 1f), new Vector2(660f, 170f), Vector2.zero);

            Image square = PlaceholderShapes.AddImage(box.rectTransform, "Checkbox", PlaceholderShapes.Square, new Color(0.75f, 0.75f, 0.75f, 1f), new Vector2(76f, 76f), new Vector2(-240f, 0f));
            Image inside = PlaceholderShapes.AddImage(square.rectTransform, "Inside", PlaceholderShapes.Square, Color.white, new Vector2(68f, 68f), Vector2.zero);
            inside.raycastTarget = false;
            square.raycastTarget = true;
            _checkbox = square.gameObject.AddComponent<Button>();
            _spinner = PlaceholderShapes.AddImage(box.rectTransform, "Spinner", PlaceholderShapes.Ring, new Color(0.26f, 0.52f, 0.96f, 1f), new Vector2(76f, 76f), new Vector2(-240f, 0f));
            _spinner.type = Image.Type.Filled;
            _spinner.fillMethod = Image.FillMethod.Radial360;
            _spinner.fillAmount = 0.7f;
            _spinner.raycastTarget = false;
            _spinner.gameObject.SetActive(false);
            // A green tick made of two bars.
            _checkMark = NewRect(box.rectTransform, "Tick").gameObject.AddComponent<Image>();
            _checkMark.color = new Color(0f, 0f, 0f, 0f);
            _checkMark.raycastTarget = false;
            RectTransform tick = _checkMark.rectTransform;
            tick.sizeDelta = new Vector2(76f, 76f);
            tick.anchoredPosition = new Vector2(-240f, 0f);
            Color green = new Color(0.1f, 0.65f, 0.3f, 1f);
            Image shortBar = PlaceholderShapes.AddImage(tick, "Short", PlaceholderShapes.Square, green, new Vector2(12f, 34f), new Vector2(-14f, -6f));
            shortBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image longBar = PlaceholderShapes.AddImage(tick, "Long", PlaceholderShapes.Square, green, new Vector2(12f, 66f), new Vector2(10f, 4f));
            longBar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -35f);
            shortBar.raycastTarget = longBar.raycastTarget = false;
            _checkMark.gameObject.SetActive(false);

            TextMeshProUGUI label = MakeText(box.rectTransform, "Label", "I'm not a robot", 30f, TextAlignmentOptions.Left);
            label.color = new Color(0.15f, 0.15f, 0.15f, 1f);
            label.rectTransform.sizeDelta = new Vector2(380f, 60f);
            label.rectTransform.anchoredPosition = new Vector2(10f, 0f);
            TextMeshProUGUI brand = MakeText(box.rectTransform, "Brand", "CAPTCHA\n<size=70%>Privacy - Terms</size>", 16f, TextAlignmentOptions.Center);
            brand.color = new Color(0.45f, 0.45f, 0.5f, 1f);
            brand.rectTransform.sizeDelta = new Vector2(130f, 60f);
            brand.rectTransform.anchoredPosition = new Vector2(250f, -20f);
            Image logo = PlaceholderShapes.AddImage(box.rectTransform, "Logo", PlaceholderShapes.Ring, new Color(0.26f, 0.52f, 0.96f, 1f), new Vector2(44f, 44f), new Vector2(250f, 30f));
            logo.raycastTarget = false;
            _robotCheck.gameObject.SetActive(false);
        }
        if (_roulette == null)
        {
            made = true;
            _roulette = NewRect(_window, "Roulette");
            _roulette.anchorMin = _board.anchorMin;
            _roulette.anchorMax = _board.anchorMax;
            _roulette.offsetMin = _board.offsetMin;
            _roulette.offsetMax = _board.offsetMax;
            float size = RouletteTileSize;
            Image stripEdge = PlaceholderShapes.AddImage(_roulette, "Strip Edge", PlaceholderShapes.Square, EdgeColor, new Vector2(0f, size + 36f), new Vector2(0f, 90f));
            stripEdge.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            stripEdge.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            stripEdge.rectTransform.sizeDelta = new Vector2(0f, size + 36f);
            Image strip = PlaceholderShapes.AddImage(stripEdge.rectTransform, "Strip", PlaceholderShapes.Square, new Color(0.08f, 0.08f, 0.1f, 1f), Vector2.zero, Vector2.zero);
            Stretch(strip.rectTransform);
            strip.rectTransform.offsetMin = new Vector2(4f, 4f);
            strip.rectTransform.offsetMax = new Vector2(-4f, -4f);
            strip.gameObject.AddComponent<RectMask2D>();
            _rouletteStrip = strip.rectTransform;
            // The line the bonus stops on, over the tiles.
            Image line = PlaceholderShapes.AddImage(stripEdge.rectTransform, "Middle Line", PlaceholderShapes.Square, new Color(1f, 0.85f, 0.2f, 1f), new Vector2(6f, size + 50f), Vector2.zero);
            line.raycastTarget = false;
            _rouletteResult = MakeText(_roulette, "Result", "", 34f, TextAlignmentOptions.Center);
            _rouletteResult.rectTransform.anchorMin = _rouletteResult.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _rouletteResult.rectTransform.sizeDelta = new Vector2(800f, 130f);
            _rouletteResult.rectTransform.anchoredPosition = new Vector2(0f, -80f);
            Image accept = PlaceholderShapes.AddImage(_roulette, "Accept", PlaceholderShapes.Square, new Color(0.25f, 0.75f, 0.35f, 1f), new Vector2(320f, 90f), Vector2.zero);
            accept.raycastTarget = true;
            Corner(accept.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(320f, 90f));
            _accept = accept.gameObject.AddComponent<Button>();
            TextMeshProUGUI acceptText = MakeText(accept.rectTransform, "Text", "ACCEPT", 34f, TextAlignmentOptions.Center);
            acceptText.color = new Color(0.05f, 0.08f, 0.05f, 1f);
            Stretch(acceptText.rectTransform);
            _accept.gameObject.SetActive(false);
            _roulette.gameObject.SetActive(false);
        }
        made |= AddWinScreen();
        return made;
    }

    #endregion

    #region Opening and closing

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        UpgradeRarities();
        // Each line stays one line (the text gets smaller instead).
        if (_info != null) _info.enableWordWrapping = false;
        if (_title != null) _title.enableWordWrapping = false;
        MakeBonusLabelReadable();
        AddMissingParts();
        if (_robotCheck != null) _robotCheck.gameObject.SetActive(false);
        if (_roulette != null) _roulette.gameObject.SetActive(false);
        if (_checkbox != null) _checkbox.onClick.AddListener(OnCheckbox);
        if (_accept != null) _accept.onClick.AddListener(OnAccept);
        if (_winContinue != null) _winContinue.onClick.AddListener(OnWinContinue);
        if (_winScreen != null)
        {
            // A tap anywhere on it goes on too, when there's no CONTINUE button.
            ProtestPointer tap = _winScreen.GetComponent<ProtestPointer>();
            if (tap == null) tap = _winScreen.gameObject.AddComponent<ProtestPointer>();
            tap.Click = _ => { if (!WinScreenContinueButton) OnWinContinue(); };
        }
        HideWinScreen();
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
            _bricksPlays = saved.BricksPlays;
            _pigeonPlays = saved.PigeonPlays;
            _swarmPlays = saved.SwarmPlays;
            _stackPlays = saved.StackPlays;
        }
        // Older saves counted every game played, past Max Goal.
        int top = Mathf.Max(0, MaxGoal - FirstGoal);
        _snakePlays = Mathf.Clamp(_snakePlays, 0, top);
        _snakeHardPlays = Mathf.Clamp(_snakeHardPlays, 0, top);
        _flappyPlays = Mathf.Clamp(_flappyPlays, 0, top);
        _flappyHardPlays = Mathf.Clamp(_flappyHardPlays, 0, top);
        _bricksPlays = Mathf.Clamp(_bricksPlays, 0, top);
        _pigeonPlays = Mathf.Clamp(_pigeonPlays, 0, top);
        _swarmPlays = Mathf.Clamp(_swarmPlays, 0, top);
        _stackPlays = Mathf.Clamp(_stackPlays, 0, Mathf.Max(0, StackMaxServers - StackFirstServers));
    }

    public void Capture(SaveData data)
    {
        data.SnakePlays = _snakePlays;
        data.SnakeHardPlays = _snakeHardPlays;
        data.FlappyPlays = _flappyPlays;
        data.FlappyHardPlays = _flappyHardPlays;
        data.BricksPlays = _bricksPlays;
        data.PigeonPlays = _pigeonPlays;
        data.SwarmPlays = _swarmPlays;
        data.StackPlays = _stackPlays;
    }

    private static bool InClicker =>
        SceneTimer.timerIsRunning && StreakBackground.ClickerVisible && !ResearchCompleteWindow.Showing && Time.timeScale > 0f &&
        (DevPanel.Instance == null || !DevPanel.Instance.IsOpen) &&
        !ProtestRound.Busy;   // not during a protest round's warning, the round or its results

    private void Update()
    {
        UpdateBonusLabel();
        if (!IsOpen)
        {
            if (!CaptchasOn) return;
            bool inClicker = InClicker;
            bool protest = CountProtestTime && ProtestRound.Busy && SceneTimer.timerIsRunning && Time.timeScale > 0f;
            if (!inClicker && !protest) return;
            Game pick = PickGame();
            if (pick == Game.None) return;
            if (_nextAt < 0f) _nextAt = Random.Range(Mathf.Min(MinSeconds, MaxSeconds), Mathf.Max(MinSeconds, MaxSeconds));
            _nextAt = Mathf.Max(0f, _nextAt - Time.deltaTime);   // clicker time (and protest time) counts
            if (_nextAt > 0f || !inClicker || (KeyboardManager.Instance != null && KeyboardManager.Instance.IsHolding)) return;
            _nextAt = -1f;
            Open(pick);
            return;
        }

        // Out of the clicker (an upgrade screen, the city): the captcha waits, hidden.
        bool show = InClicker;
        if (_window.gameObject.activeSelf != show) _window.gameObject.SetActive(show);
        if (_controls != null && _controls.gameObject.activeSelf != show) _controls.gameObject.SetActive(show);
        if (!show) return;

        if (ComputerKeyboardToo && KeyboardManager.ComputerKeysWork && !KeyboardManager.TypingInField)
        {
            if (!string.IsNullOrEmpty(Input.inputString))
                foreach (char c in Input.inputString)
                    if (char.IsLetter(c) || c == ' ') OnKey(c == ' ' ? " " : c.ToString().ToUpperInvariant());
            if (Input.GetKeyDown(KeyCode.UpArrow)) OnDirection(Vector2Int.up);
            if (Input.GetKeyDown(KeyCode.DownArrow)) OnDirection(Vector2Int.down);
            if (Input.GetKeyDown(KeyCode.LeftArrow)) OnDirection(Vector2Int.left);
            if (Input.GetKeyDown(KeyCode.RightArrow)) OnDirection(Vector2Int.right);
            _keysX = (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? 1f : 0f);
        }
        else _keysX = 0f;

        if (_ending)
        {
            if (Time.unscaledTime >= _endAt) Close();
            return;
        }
        if (_stage == Stage.Check) { CheckUpdate(Time.deltaTime); return; }
        if (_stage == Stage.Won) { WinUpdate(Time.deltaTime); return; }
        if (_stage == Stage.Roulette) { RouletteUpdate(Time.deltaTime); return; }
        if (_stage == Stage.Result) return;
        if (_started) _playTime += Time.deltaTime;
        switch (_game)
        {
            case Game.Snake: SnakeUpdate(Time.deltaTime); break;
            case Game.Flappy: FlappyUpdate(Time.deltaTime); break;
            case Game.Bricks: BricksUpdate(Time.deltaTime); break;
            case Game.Pigeon: PigeonUpdate(Time.deltaTime); break;
            case Game.Swarm: SwarmUpdate(Time.deltaTime); break;
            case Game.Stack: StackUpdate(Time.deltaTime); break;
        }
    }

    private string GameTitle()
    {
        switch (_game)
        {
            case Game.Snake: return _harder ? "CAPTCHA: TWO SNAKES" : "CAPTCHA: SNAKE";
            case Game.Flappy: return _harder ? "CAPTCHA: EGG BIRD" : "CAPTCHA: CIRCUIT FLAPPER";
            case Game.Bricks: return "CAPTCHA: BRICK BOUNCE";
            case Game.Pigeon: return "CAPTCHA: ROOFTOP PIGEON";
            case Game.Swarm: return "CAPTCHA: BUG SWARM";
            case Game.Stack: return "CAPTCHA: SERVER STACK";
        }
        return "CAPTCHA";
    }

    // A random game, out of the ones turned on (None: all off).
    private Game PickGame()
    {
        var on = new List<Game>();
        if (Snake) on.Add(Game.Snake);
        if (CircuitFlapper) on.Add(Game.Flappy);
        if (BrickBounce) on.Add(Game.Bricks);
        if (RooftopPigeon) on.Add(Game.Pigeon);
        if (BugSwarm) on.Add(Game.Swarm);
        if (ServerStack) on.Add(Game.Stack);
        return on.Count == 0 ? Game.None : on[Random.Range(0, on.Count)];
    }

    // Opens a captcha now (the developer panel can call it too): 0 Snake, 1 Circuit Flapper, 2 Brick Bounce,
    // 3 Rooftop Pigeon, 4 Bug Swarm, 5 Server Stack.
    public void Open(int game) => Open((Game)Mathf.Clamp(game + 1, (int)Game.Snake, (int)Game.Stack));

    private void Open(Game game)
    {
        if (IsOpen || _window == null) return;
        _harder = game == Game.Snake ? TwoSnakes() : game == Game.Flappy && ResearchTree.Level(HarderWith) >= HarderAtLevel;
        _game = game;
        // The goal goes up one after each win and down one after each loss (the saved "plays" are these steps).
        GoalRange(out int first, out int most);
        _goal = Mathf.Clamp(first + Step, 1, Mathf.Max(first, most));
        _lives = StartLives;
        _playTime = 0f;
        _started = _ending = false;
        _performance = 0f;

        FitWindow();
        _window.gameObject.SetActive(true);
        if (_close != null) _close.gameObject.SetActive(true);
        if (_roulette != null) _roulette.gameObject.SetActive(false);
        ClearBoard();
        KeyboardManager.KeyCatcher = OnKey;
        KeyboardManager.StreakPaused = true;
        if (RobotCheckFirst && _robotCheck != null && _checkbox != null)
        {
            _stage = Stage.Check;
            _checking = false;
            _board.gameObject.SetActive(false);
            _robotCheck.gameObject.SetActive(true);
            if (_spinner != null) _spinner.gameObject.SetActive(false);
            if (_checkMark != null) _checkMark.gameObject.SetActive(false);
            _checkbox.gameObject.SetActive(true);
            UpdateInfo();
            return;
        }
        StartGame();
    }

    private bool TwoSnakes()
    {
        if (TwoSnakesWithAnyOf == null) return false;
        foreach (ResearchNeed need in TwoSnakesWithAnyOf)
            if (need != null && need.Effect != ResearchEffect.None && ResearchTree.Level(need.Effect) >= Mathf.Max(1, need.Level)) return true;
        return false;
    }

    // The first and the highest goal of the game being played (Server Stack has its own, in servers).
    private void GoalRange(out int first, out int most)
    {
        first = _game == Game.Stack ? Mathf.Max(1, StackFirstServers) : Mathf.Max(1, FirstGoal);
        most = Mathf.Max(first, _game == Game.Stack ? StackMaxServers : MaxGoal);
    }

    // Lives at the start of the game being played.
    private int StartLives => Mathf.Max(1, _game == Game.Stack ? StackLives : Lives);

    // Steps above the first goal for the game being played (Snake, two snakes, Circuit Flapper, the bird with eggs...).
    private int Step
    {
        get
        {
            switch (_game)
            {
                case Game.Snake: return _harder ? _snakeHardPlays : _snakePlays;
                case Game.Flappy: return _harder ? _flappyHardPlays : _flappyPlays;
                case Game.Bricks: return _bricksPlays;
                case Game.Pigeon: return _pigeonPlays;
                case Game.Swarm: return _swarmPlays;
                case Game.Stack: return _stackPlays;
            }
            return 0;
        }
        set
        {
            GoalRange(out int first, out int most);
            value = Mathf.Clamp(value, 0, Mathf.Max(0, most - first));
            switch (_game)
            {
                case Game.Snake: if (_harder) _snakeHardPlays = value; else _snakePlays = value; break;
                case Game.Flappy: if (_harder) _flappyHardPlays = value; else _flappyPlays = value; break;
                case Game.Bricks: _bricksPlays = value; break;
                case Game.Pigeon: _pigeonPlays = value; break;
                case Game.Swarm: _swarmPlays = value; break;
                case Game.Stack: _stackPlays = value; break;
            }
        }
    }

    private void StartGame()
    {
        _stage = Stage.Play;
        if (_robotCheck != null) _robotCheck.gameObject.SetActive(false);
        _board.gameObject.SetActive(true);
        ClearBoard();
        switch (_game)
        {
            case Game.Snake:
                SnakeStart();
                ShowArrowPad(OnDirection);
                break;
            case Game.Flappy:
                FlappyStart();
                ShowJumpButton(_harder ? "FLAP + EGG" : "FLAP", FlappyKey);
                break;
            case Game.Bricks:
                BricksStart();
                ShowJoystick(null);
                break;
            case Game.Pigeon:
                PigeonStart();
                ShowJoystick(PigeonJump);
                break;
            case Game.Swarm:
                SwarmStart();
                ShowJoystick(null);
                break;
            case Game.Stack:
                StackStart();
                ShowJumpButton("DROP", StackDrop);
                break;
        }
        UpdateInfo();
    }

    private void OnCheckbox()
    {
        if (!IsOpen || _stage != Stage.Check || _checking) return;
        _checking = true;
        _checkTimer = 0f;
        _checkbox.gameObject.SetActive(false);
        if (_spinner != null) _spinner.gameObject.SetActive(true);
        SoundManager.PlaySound(SoundType.CORRECT, 0.6f);
    }

    // The box spins a moment, then shows a tick, then the game opens.
    private void CheckUpdate(float dt)
    {
        if (!_checking) return;
        _checkTimer += dt;
        if (_spinner != null && _spinner.gameObject.activeSelf)
        {
            _spinner.rectTransform.Rotate(0f, 0f, -540f * dt);
            if (_checkTimer >= CheckSpinSeconds)
            {
                _spinner.gameObject.SetActive(false);
                if (_checkMark != null) _checkMark.gameObject.SetActive(true);
            }
            return;
        }
        if (_checkTimer >= CheckSpinSeconds + CheckTickSeconds) StartGame();
    }

    private void Close()
    {
        HideWinScreen();
        _game = Game.None;
        _ending = false;
        _hasPick = false;
        HideControls();
        ClearBoard();
        ClearRoulette();
        if (_robotCheck != null) _robotCheck.gameObject.SetActive(false);
        if (_roulette != null) _roulette.gameObject.SetActive(false);
        if (_board != null) _board.gameObject.SetActive(true);
        if (_window != null) _window.gameObject.SetActive(false);
        KeyboardManager.KeyCatcher = null;
        KeyboardManager.StreakPaused = false;
        SaveGame.SaveSoon();
    }

    // Won: the roulette picks a bonus, and the next game of this kind is a little harder. Lost all lives:
    // nothing, and the next one is a little easier. Closed: nothing, and nothing changes.
    private void Finish(bool won, bool outOfLives = false)
    {
        if (!IsOpen || _ending) return;
        if (_stage == Stage.Won || _stage == Stage.Roulette || _stage == Stage.Result) return;   // the bonus is won: only ACCEPT closes it
        if (!won)
        {
            if (_stage == Stage.Check || (!_started && _lives == StartLives)) { Close(); return; }   // closed before playing
            int before = Step;
            GameStats.Captcha(false, _game.ToString(), _lives);
            if (outOfLives) Step = Step - 1;
            HideControls();
            ShowEnd(Step < before ? "No bonus this time.\n<size=75%>The next one is a little easier.</size>" : "No bonus this time.", Color.white, 1.5f);
            return;
        }
        GameStats.Captcha(true, _game.ToString(), _lives);
        Step = Step + 1;
        RatePerformance();
        ShowWin();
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
        if (_ending || !InClicker || _stage != Stage.Play) return true;
        if (_game == Game.Snake) SnakeKey(letter);
        else if (_game == Game.Flappy) FlappyKey();
        else if (_game == Game.Pigeon && (letter == " " || letter == "W")) PigeonJump();
        return true;
    }

    // An arrow (the pad over the keyboard, or the computer's arrow keys).
    private void OnDirection(Vector2Int dir)
    {
        if (!IsOpen || _ending || !InClicker || _stage != Stage.Play) return;
        if (_game == Game.Snake) SnakeTurn(dir);
        else if (_game == Game.Pigeon && dir == Vector2Int.up) PigeonJump();
    }

    private void UpdateInfo()
    {
        if (_stage == Stage.Check)
        {
            if (_title != null) _title.text = "CAPTCHA";
            if (_info != null) { _info.color = Color.white; _info.text = "Please confirm that you're human."; }
            return;
        }
        if (_stage == Stage.Won)
        {
            if (_title != null) _title.text = "CAPTCHA SOLVED";
            if (_info != null)
            {
                _info.color = WinColor;
                _info.text = _game == Game.Stack ? $"TOWER WIDTH KEPT {_widthKept * 100f:0}%" :
                    StartLives > 1 ? $"LIVES KEPT {_lives}/{StartLives}" : $"TIME {_playTime:0} s";
            }
            return;
        }
        if (_stage == Stage.Roulette || _stage == Stage.Result)
        {
            if (_title != null) _title.text = "CAPTCHA SOLVED";
            if (_info != null) { _info.color = Color.white; _info.text = _stage == Stage.Roulette ? "Spinning for your bonus..." : "Your bonus:"; }
            return;
        }
        if (_title != null) _title.text = GameTitle();
        if (_info == null || _ending) return;
        _info.color = Color.white;
        string lives = $"LIVES {_lives}";
        if (_game == Game.Bricks) _info.text = $"BRICKS {_bricksBroken}/{_goal}   {lives}";
        else if (_game == Game.Pigeon) _info.text = $"CRUMBS {_crumbsEaten}/{_goal}   {lives}";
        else if (_game == Game.Swarm) _info.text = $"BUGS {_bugsShot}/{SwarmGoal}   {lives}";
        else if (_game == Game.Stack) _info.text = $"SERVERS {_stacked}/{_goal}   {(StartLives > 1 ? lives : "ONE LIFE")}";
        else if (_game == Game.Snake)
        {
            int eaten = int.MaxValue;
            foreach (SnakeBoard s in _snakes) eaten = Mathf.Min(eaten, s.Eaten);
            _info.text = $"FRUIT {Mathf.Min(eaten, _goal)}/{_goal}{(_snakes.Count > 1 ? " EACH" : "")}   {lives}";
        }
        else
        {
            _info.text = $"PIPES {_passed}/{_goal}   {lives}" + (_harder ? "\n<size=75%>Crack the red walls with eggs</size>" : "");
        }
    }

    // The keys to press, above the snake's head or the bird, until it moves.
    private TextMeshProUGUI MakeHint(RectTransform parent, string text)
    {
        TextMeshProUGUI hint = MakeText(parent, "Keys", text, HintSize, TextAlignmentOptions.Bottom);
        hint.color = HintColor;
        hint.enableWordWrapping = false;
        hint.outlineWidth = 0.2f;
        hint.outlineColor = new Color32(0, 0, 0, 255);
        hint.rectTransform.sizeDelta = new Vector2(420f, HintSize * 2.6f);
        hint.rectTransform.pivot = new Vector2(0.5f, 0f);
        return hint;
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
        // Under the data counters and the DATA x2 label (on any screen shape), and under the pigeon if there's room.
        float ceiling = Mathf.Min(parent.rect.yMax - 330f, CountersBottom(parent) - BonusLabelRoom - 10f);
        GameManager game = GameManager.instance;
        if (KeepPigeonClear && game != null && game.ResourceObject != null && game.ResourceObject.transform is RectTransform pigeon &&
            BottomOf(pigeon, parent, out float pigeonBottom) && pigeonBottom - 10f - bottom >= MinWindowHeight)
            ceiling = Mathf.Min(ceiling, pigeonBottom - 10f);
        float height = Mathf.Min(_window.sizeDelta.y, ceiling - bottom);
        if (height < 400f) return;
        _window.anchorMin = _window.anchorMax = new Vector2(0.5f, 0.5f);
        _window.pivot = new Vector2(0.5f, 0f);
        _window.sizeDelta = new Vector2(_window.sizeDelta.x, height);
        _window.anchoredPosition = new Vector2(_windowHome.x, bottom - parent.rect.center.y);
    }

    private Image _bonusBack;

    private void UpdateBonusLabel()
    {
        if (_bonusLabel == null) return;
        float left = Boosts.CaptchaRemaining;
        string text = left > 0f ? $"DATA x{Boosts.Captcha:0.#}  {Mathf.CeilToInt(left)}s" : "";
        // The welcome back bonus lasts minutes, so it only shows over the clicker, not over the other screens.
        int welcome = Mathf.CeilToInt(WelcomeBackBonus.Remaining);
        if (welcome > 0 && StreakBackground.ClickerVisible && !ProtestRound.Busy)
            text = $"WELCOME BACK! DATA x{WelcomeBackBonus.Factor:0.#}  {welcome / 60}:{welcome % 60:00}" + (text.Length > 0 ? "\n" + text : "");
        if (_bonusLabel.text != text) _bonusLabel.text = text;
        if (text.Length > 0) PlaceBonusLabel();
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
    // The lowest edge of a part of the screen, in another part's space. False when it's missing or hidden.
    private static bool BottomOf(RectTransform target, RectTransform space, out float y)
    {
        y = 0f;
        if (target == null || space == null || !target.gameObject.activeInHierarchy) return false;
        var corners = new Vector3[4];
        target.GetWorldCorners(corners);
        y = float.MaxValue;
        foreach (Vector3 c in corners) y = Mathf.Min(y, space.InverseTransformPoint(c).y);
        return true;
    }

    // The bottom of the data counter and the data per second under it (a big number when there are none).
    private static float CountersBottom(RectTransform space)
    {
        float lowest = float.MaxValue;
        GameManager game = GameManager.instance;
        if (game == null) return lowest;
        if (game.ResourceCountText != null && BottomOf(game.ResourceCountText.rectTransform, space, out float a)) lowest = Mathf.Min(lowest, a);
        if (game.ResourcePerSecondText != null && BottomOf(game.ResourcePerSecondText.rectTransform, space, out float b)) lowest = Mathf.Min(lowest, b);
        return lowest;
    }

    // The DATA x2 label goes just under the data counters (they're lower on tall phones), never higher than where
    // it was placed.
    private void PlaceBonusLabel()
    {
        RectTransform label = _bonusLabel.rectTransform;
        var space = label.parent as RectTransform;
        if (space == null) return;
        if (!_labelHomeSaved) { _labelHomeSaved = true; _labelHomeY = label.anchoredPosition.y; }
        float y = _labelHomeY;
        float counters = CountersBottom(space);
        if (counters < float.MaxValue)
        {
            // Its top edge, in the label's own anchored terms.
            float anchorY = Mathf.Lerp(space.rect.yMin, space.rect.yMax, label.anchorMin.y);
            float topNow = anchorY + label.anchoredPosition.y + label.rect.height * (1f - label.pivot.y);
            float want = label.anchoredPosition.y + (counters - 8f - topNow);
            y = Mathf.Min(_labelHomeY, want);
        }
        if (Mathf.Abs(label.anchoredPosition.y - y) < 0.5f) return;
        float shift = y - label.anchoredPosition.y;
        label.anchoredPosition = new Vector2(label.anchoredPosition.x, y);
        if (_bonusBack != null) _bonusBack.rectTransform.anchoredPosition += new Vector2(0f, shift);
    }

    private bool _labelHomeSaved;
    private float _labelHomeY;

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

    // One bonus: kind 0 = data multiplier, 1 = percent of the data you have, 2 = percent of the total mined.
    private struct Bonus
    {
        public Rarity Rarity;
        public int Kind;
        public float Value;
    }

    private Bonus _pick;
    private bool _hasPick;
    private BigDouble _pickGift;   // the data the won bonus adds (a share of the data), worked out when it's shown

    // A rarity by its chance, then one of its bonuses (each as likely as the others). False when there's none.
    private bool PickBonus(out Bonus bonus)
    {
        bonus = default;
        if (Rarities == null || Rarities.Length == 0) return false;
        // The chances lean toward the rare ones after a good run (Best Run Chance Times).
        float all = 0f;
        for (int i = 0; i < Rarities.Length; i++) all += ChanceOf(i);
        float roll = Random.value * all;
        Rarity rarity = Rarities[Rarities.Length - 1];
        for (int i = 0; i < Rarities.Length; i++)
        {
            roll -= ChanceOf(i);
            if (roll <= 0f) { rarity = Rarities[i]; break; }
        }
        var options = BonusesOf(rarity);
        if (options.Count == 0) return false;
        bonus = options[Random.Range(0, options.Count)];
        return true;
    }

    private static List<Bonus> BonusesOf(Rarity rarity)
    {
        var options = new List<Bonus>();
        if (rarity == null) return options;
        if (rarity.Multiplier > 0f) options.Add(new Bonus { Rarity = rarity, Kind = 0, Value = rarity.Multiplier });
        if (rarity.PercentOfCurrent != null) foreach (float p in rarity.PercentOfCurrent) options.Add(new Bonus { Rarity = rarity, Kind = 1, Value = p });
        if (rarity.PercentOfTotal != null) foreach (float p in rarity.PercentOfTotal) options.Add(new Bonus { Rarity = rarity, Kind = 2, Value = p });
        return options;
    }

    private string Describe(Bonus b, BigDouble gift = default)
    {
        if (b.Kind == 0) return $"{b.Rarity.Name}!\nAll data x{b.Value:0.#} for {MultiplierSeconds:0} s";
        string text = $"{b.Rarity.Name}!\n+{b.Value:0}% of {(b.Kind == 1 ? "your" : "total")} data";
        if (ShowBonusAmount && gift > 0) text += $"\n<size=80%>+{Adding.FormatBytes(gift)} added</size>";
        return text;
    }

    // The data a share bonus adds: its percent of the data the player has (kind 1) or of all data mined (kind 2).
    private static BigDouble GiftOf(Bonus b)
    {
        GameManager game = GameManager.instance;
        if (game == null || b.Kind == 0) return 0;
        BigDouble basis = b.Kind == 1 ? game.CurrentResourceCount : game.TotalResourceCount;
        return basis * (b.Value / 100.0);
    }

    // Gives the bonus (on ACCEPT): a multiplier starts now, a share of the data is added now (the amount shown,
    // when one was shown).
    private void ApplyBonus(Bonus b, BigDouble shown = default)
    {
        GameStats.Bonus($"{b.Rarity.Name}: " + (b.Kind == 0 ? $"data x{b.Value:0.#}" : $"+{b.Value:0}% of {(b.Kind == 1 ? "current" : "total")} data"), b.Value);
        if (b.Kind == 0)
        {
            Boosts.StartCaptchaMultiplier(b.Value, MultiplierSeconds);
            return;
        }
        GameManager game = GameManager.instance;
        if (game == null) return;
        BigDouble gift = shown > 0 ? shown : GiftOf(b);
        game.CurrentResourceCount += gift;
        game.TotalResourceCount += gift;
        game.RefreshResourceTexts();
        if (EnemyController.Instance != null && _window != null)
            EnemyController.Instance.SpawnFloatingText(_window.position, gift, b.Rarity.Color, "+");
    }

    #endregion

    #region Roulette

    private RectTransform _tiles;
    private float _spinTime, _spinFrom, _spinTo;
    private int _lastTickTile;
    private RectTransform _winnerTile;

    private void StartRoulette()
    {
        HideWinScreen();
        _hasPick = PickBonus(out _pick);
        if (!_hasPick || _roulette == null || _rouletteStrip == null)
        {
            // No roulette: the bonus (if there is one) is given straight away.
            BigDouble gift = _hasPick ? GiftOf(_pick) : 0;
            if (_hasPick) ApplyBonus(_pick, gift);
            _hasPick = false;
            SoundManager.PlaySound(SoundType.UPGRADE);
            ShowEnd(_pick.Rarity != null ? Describe(_pick, gift).Replace("\n", " ") : "Solved!", _pick.Rarity != null ? _pick.Rarity.Color : Color.white, 3f);
            return;
        }
        _stage = Stage.Roulette;
        ClearBoard();
        _board.gameObject.SetActive(false);
        _roulette.gameObject.SetActive(true);
        if (_close != null) _close.gameObject.SetActive(false);
        if (_accept != null) _accept.gameObject.SetActive(false);
        if (_rouletteResult != null) _rouletteResult.text = "";
        RainbowGraphic.Remove(_rouletteResult);
        UpdateInfo();

        // The strip: random bonuses (by their chances), with the won one near the end.
        ClearRoulette();
        _tiles = NewRect(_rouletteStrip, "Tiles");
        _tiles.anchorMin = _tiles.anchorMax = new Vector2(0f, 0.5f);
        _tiles.pivot = new Vector2(0f, 0.5f);
        int count = Mathf.Max(12, RouletteTiles);
        int winner = count - 5;
        float size = RouletteTileSize, step = size + RouletteTileGap;
        for (int i = 0; i < count; i++)
        {
            Bonus b = i == winner ? _pick : (PickBonus(out Bonus other) ? other : _pick);
            RectTransform tile = MakeTile(_tiles, b, size);
            tile.anchoredPosition = new Vector2(i * step + size / 2f, 0f);
            if (i == winner) _winnerTile = tile;
        }
        // From the first tiles to the won one under the middle line, a little off its center.
        float middle = _rouletteStrip.rect.width / 2f;
        _spinFrom = middle - size / 2f;
        _spinTo = middle - (winner * step + size / 2f + Random.Range(-0.38f, 0.38f) * size);
        _spinTime = 0f;
        _lastTickTile = -1;
        _tiles.anchoredPosition = new Vector2(_spinFrom, 0f);
    }

    private RectTransform MakeTile(RectTransform parent, Bonus b, float size)
    {
        Color c = b.Rarity.Color;
        Image back = PlaceholderShapes.AddImage(parent, "Tile " + b.Rarity.Name, PlaceholderShapes.Square, new Color(0.16f, 0.16f, 0.2f, 1f), new Vector2(size, size), Vector2.zero);
        back.raycastTarget = false;
        RectTransform rt = back.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
        // The rarity's color along the bottom, like a crate's item.
        Image band = PlaceholderShapes.AddImage(rt, "Rarity", PlaceholderShapes.Square, c, new Vector2(size, size * 0.12f), new Vector2(0f, -size * 0.44f));
        band.raycastTarget = false;
        MakeBonusIcon(rt, b.Kind, c, size * 0.42f, new Vector2(0f, size * 0.2f));
        string big = b.Kind == 0 ? $"x{b.Value:0.#}" : $"+{b.Value:0}%";
        string small = b.Kind == 0 ? $"DATA {MultiplierSeconds:0}s" : b.Kind == 1 ? "YOUR DATA" : "TOTAL DATA";
        TextMeshProUGUI value = MakeText(rt, "Value", big, size * 0.2f, TextAlignmentOptions.Center);
        value.color = c;
        value.enableWordWrapping = false;
        value.rectTransform.sizeDelta = new Vector2(size - 10f, size * 0.26f);
        value.rectTransform.anchoredPosition = new Vector2(0f, -size * 0.12f);
        TextMeshProUGUI kind = MakeText(rt, "Kind", small, size * 0.09f, TextAlignmentOptions.Center);
        kind.enableWordWrapping = false;
        kind.rectTransform.sizeDelta = new Vector2(size - 10f, size * 0.14f);
        kind.rectTransform.anchoredPosition = new Vector2(0f, -size * 0.3f);
        if (b.Rarity.Rainbow)
        {
            // The rainbow rarity: its band, icon and value move through the rainbow.
            RainbowOn(band);
            RainbowOn(value);
            Transform icon = rt.Find("Icon");
            if (icon != null)
                foreach (Image part in icon.GetComponentsInChildren<Image>(true))
                    if (part.color != new Color(0.16f, 0.16f, 0.2f, 1f)) RainbowOn(part);
        }
        return rt;
    }

    // One icon per kind of bonus, drawn with shapes in the rarity's color: a stopwatch for a data multiplier
    // (it runs for a while), a stack of coins for a share of your data, a server rack for a share of the total.
    private static void MakeBonusIcon(RectTransform parent, int kind, Color c, float size, Vector2 at)
    {
        RectTransform icon = NewRect(parent, "Icon");
        icon.anchoredPosition = at;
        icon.sizeDelta = Vector2.one * size;
        Image Add(string name, Sprite sprite, Color color, Vector2 sz, Vector2 pos, float angle = 0f)
        {
            Image image = PlaceholderShapes.AddImage(icon, name, sprite, color, sz, pos);
            image.raycastTarget = false;
            if (angle != 0f) image.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angle);
            return image;
        }
        Color dark = new Color(0.16f, 0.16f, 0.2f, 1f);
        if (kind == 0)
        {
            // Stopwatch.
            Add("Button", PlaceholderShapes.Square, c, new Vector2(size * 0.2f, size * 0.12f), new Vector2(0f, size * 0.5f));
            Add("Face", PlaceholderShapes.Circle, c, Vector2.one * size * 0.9f, new Vector2(0f, -size * 0.02f));
            Add("Inside", PlaceholderShapes.Circle, dark, Vector2.one * size * 0.7f, new Vector2(0f, -size * 0.02f));
            Add("Hand", PlaceholderShapes.Square, c, new Vector2(size * 0.08f, size * 0.3f), new Vector2(size * 0.06f, size * 0.1f), -30f);
            Add("Middle", PlaceholderShapes.Circle, c, Vector2.one * size * 0.12f, new Vector2(0f, -size * 0.02f));
        }
        else if (kind == 1)
        {
            // Coins.
            for (int i = 0; i < 3; i++)
            {
                float y = -size * 0.3f + i * size * 0.22f;
                Add("Coin Side " + i, PlaceholderShapes.Square, c * 0.75f + new Color(0f, 0f, 0f, 0.25f), new Vector2(size * 0.8f, size * 0.14f), new Vector2(0f, y - size * 0.06f));
                Image top = Add("Coin " + i, PlaceholderShapes.Circle, c, new Vector2(size * 0.8f, size * 0.3f), new Vector2(0f, y + size * 0.02f));
                top.preserveAspect = false;
            }
        }
        else
        {
            // Server rack.
            for (int i = 0; i < 3; i++)
            {
                float y = -size * 0.32f + i * size * 0.32f;
                Add("Server " + i, PlaceholderShapes.Square, c, new Vector2(size * 0.9f, size * 0.26f), new Vector2(0f, y));
                Add("Slot " + i, PlaceholderShapes.Square, dark, new Vector2(size * 0.45f, size * 0.07f), new Vector2(-size * 0.12f, y));
                Add("Light " + i, PlaceholderShapes.Circle, dark, Vector2.one * size * 0.1f, new Vector2(size * 0.3f, y));
            }
        }
    }

    private void RouletteUpdate(float dt)
    {
        if (_tiles == null) return;
        _spinTime += dt;
        float t = Mathf.Clamp01(_spinTime / Mathf.Max(0.5f, RouletteSeconds));
        float eased = 1f - Mathf.Pow(1f - t, 4f);   // fast, then slowing down to a stop
        float x = Mathf.Lerp(_spinFrom, _spinTo, eased);
        _tiles.anchoredPosition = new Vector2(x, 0f);
        // A tick each time a tile passes the middle line.
        float step = RouletteTileSize + RouletteTileGap;
        int under = Mathf.FloorToInt((_rouletteStrip.rect.width / 2f - x) / step);
        if (under != _lastTickTile)
        {
            if (_lastTickTile >= 0 && RouletteTickSound != null)
                SoundManager.PlayClip(RouletteTickSound, RouletteTickVolume, 1f + 0.4f * t, "Captcha");
            _lastTickTile = under;
        }
        if (t < 1f) return;

        _stage = Stage.Result;
        UpdateInfo();
        SoundManager.PlaySound(SoundType.UPGRADE);
        if (_winnerTile != null)
        {
            // A frame in the rarity's color behind the won tile.
            Image frame = PlaceholderShapes.AddImage(_tiles, "Won", PlaceholderShapes.Square, _pick.Rarity.Color, Vector2.one * (RouletteTileSize + 14f), Vector2.zero);
            frame.raycastTarget = false;
            frame.rectTransform.anchorMin = frame.rectTransform.anchorMax = _winnerTile.anchorMin;
            frame.rectTransform.anchoredPosition = _winnerTile.anchoredPosition;
            frame.transform.SetSiblingIndex(_winnerTile.GetSiblingIndex());
            _winnerTile.SetAsLastSibling();
            if (_pick.Rarity.Rainbow) RainbowOn(frame);
        }
        _pickGift = GiftOf(_pick);
        if (_rouletteResult != null)
        {
            _rouletteResult.text = Describe(_pick, _pickGift);
            _rouletteResult.color = _pick.Rarity.Color;
            if (_pick.Rarity.Rainbow) RainbowOn(_rouletteResult);
            else RainbowGraphic.Remove(_rouletteResult);
            // Three lines with the amount: the text shrinks to fit.
            _rouletteResult.enableAutoSizing = true;
            _rouletteResult.fontSizeMax = Mathf.Max(_rouletteResult.fontSizeMax, _rouletteResult.fontSize);
            _rouletteResult.fontSizeMin = Mathf.Min(_rouletteResult.fontSizeMin, 18f);
        }
        if (_accept != null) _accept.gameObject.SetActive(true);
    }

    private void OnAccept()
    {
        if (!IsOpen || _stage != Stage.Result) return;
        if (_hasPick) ApplyBonus(_pick, _pickGift);
        _hasPick = false;
        _pickGift = 0;
        SoundManager.PlaySound(SoundType.CORRECT);
        if (_close != null) _close.gameObject.SetActive(true);
        Close();
    }

    private void ClearRoulette()
    {
        if (_tiles != null) Destroy(_tiles.gameObject);
        _tiles = null;
        _winnerTile = null;
    }

    #endregion

    #region Snake

    private class SnakeBoard
    {
        public RectTransform Area;
        public readonly List<Vector2Int> Body = new List<Vector2Int>();
        public readonly List<Image> Pieces = new List<Image>();
        public readonly List<Vector2Int> Fruit = new List<Vector2Int>();
        public readonly List<Image> FruitImages = new List<Image>();
        public int Eaten;
        public float Cell;
        public TextMeshProUGUI Hint;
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
            board.Hint = MakeHint(board.Area, "TAP THE\nARROWS");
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
            s.Fruit.Clear();
            PlaceFruit(s);
            DrawSnake(s);
        }
    }

    // W A S D on a computer keyboard steer too.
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
        SnakeTurn(want);
    }

    private void SnakeTurn(Vector2Int want)
    {
        if (want == Vector2Int.zero || want == -_dir) return;
        _nextDir = want;
        if (!_started)
        {
            _started = true;
            UpdateInfo();
            foreach (SnakeBoard s in _snakes) if (s.Hint != null) s.Hint.gameObject.SetActive(false);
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
                HitEffect(s.Area, CellPosition(s, s.Body[0]));
                LoseLife();
                return;
            }
        }
        foreach (SnakeBoard s in _snakes)
        {
            Vector2Int head = s.Body[0] + _dir;
            s.Body.Insert(0, head);
            int fruit = s.Fruit.IndexOf(head);
            if (fruit >= 0 && s.Eaten < _goal)
            {
                s.Eaten++;
                s.Fruit.RemoveAt(fruit);
                Play(EatSound, SoundType.CORRECT);
                Burst(s.Area, CellPosition(s, head), FruitColor, s.Cell * 2.5f);
                PlaceFruit(s);
            }
            else s.Body.RemoveAt(s.Body.Count - 1);
            DrawSnake(s);
        }
        UpdateInfo();
        bool won = true;
        foreach (SnakeBoard s in _snakes) won &= s.Eaten >= _goal;
        if (won) Finish(true);
    }

    // Keeps Fruit At Once fruit on the board (fewer when fewer are left to eat), each on a free cell, and in a
    // different spot from the other board's.
    private void PlaceFruit(SnakeBoard s)
    {
        int n = Mathf.Max(6, SnakeCells);
        int want = s.Eaten >= _goal ? 0 : Mathf.Max(1, FruitAtOnce);   // always this many until the goal is reached
        while (s.Fruit.Count > want) s.Fruit.RemoveAt(s.Fruit.Count - 1);
        while (s.Fruit.Count < want)
        {
            Vector2Int spot = new Vector2Int(-1, -1);
            for (int tries = 0; tries < 200; tries++)
            {
                var at = new Vector2Int(Random.Range(0, n), Random.Range(0, n));
                if (s.Body.Contains(at) || s.Fruit.Contains(at)) continue;
                bool same = false;
                foreach (SnakeBoard other in _snakes) same |= other != s && other.Fruit.Contains(at);
                if (same && tries < 150) continue;
                spot = at;
                break;
            }
            if (spot.x < 0) break;
            s.Fruit.Add(spot);
        }
        while (s.FruitImages.Count < s.Fruit.Count) s.FruitImages.Add(Piece(s.Area, "Fruit", FruitColor, s.Cell));
        for (int i = 0; i < s.FruitImages.Count; i++)
        {
            bool on = i < s.Fruit.Count;
            s.FruitImages[i].gameObject.SetActive(on);
            if (!on) continue;
            RectTransform rt = s.FruitImages[i].rectTransform;
            Vector2 at = CellPosition(s, s.Fruit[i]);
            if (rt.anchoredPosition != at)
            {
                rt.anchoredPosition = at;
                DOTween.Kill(rt);
                rt.localScale = Vector3.zero;
                rt.DOScale(1f, 0.2f).SetEase(Ease.OutBack).SetTarget(rt).SetLink(rt.gameObject);
            }
        }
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
        if (s.Hint != null)
        {
            s.Hint.gameObject.SetActive(!_started);
            s.Hint.transform.SetAsLastSibling();
            s.Hint.rectTransform.anchoredPosition = CellPosition(s, s.Body[0]) + new Vector2(0f, s.Cell * 0.9f);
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

    #region Circuit Flapper

    private class Pipe
    {
        public float X;          // left edge, in board widths
        public float GapY;       // gap center, in board heights (0 bottom, 1 top)
        public bool Passed, Blocked;
        public Image Top, Bottom, Barrier;
    }

    private RectTransform _sky;
    private Image _bird;
    private TextMeshProUGUI _birdHint;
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
        Image edge = PlaceholderShapes.AddImage(_board, "Circuit Flapper Board", PlaceholderShapes.Square, EdgeColor, new Vector2(r.width + 6f, r.height + 6f), Vector2.zero);
        Image sky = PlaceholderShapes.AddImage(edge.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, r.size, Vector2.zero);
        _sky = sky.rectTransform;
        // A RectMask2D keeps pipes coming in from the right inside the board.
        _sky.gameObject.AddComponent<RectMask2D>();
        float h = r.height;
        _bird = PlaceholderShapes.AddImage(_sky, "Bird", PlaceholderShapes.Square, PlayerColor, new Vector2(BirdSize * h, BirdSize * h), Vector2.zero);
        _bird.raycastTarget = false;
        _birdHint = MakeHint(_sky, _harder ? "TAP FLAP\n<size=70%>it throws an egg too</size>" : "TAP FLAP");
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
                HitEffect(_sky, _bird.rectTransform.anchoredPosition);
                LoseLife();
                return;
            }
            if (!p.Passed && p.X + PipeWidth < BirdX - birdHalfW)
            {
                p.Passed = true;
                _passed++;
                SoundManager.PlaySound(SoundType.CORRECT);
                Burst(_sky, new Vector2((p.X + PipeWidth - 0.5f) * r.width, (p.GapY - 0.5f) * r.height), PipeColor, r.height * 0.12f);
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
                    if (p.Barrier != null)
                    {
                        Burst(_sky, p.Barrier.rectTransform.anchoredPosition, BarrierColor, r.height * 0.15f, EffectPixels + 6);
                        p.Barrier.gameObject.SetActive(false);
                    }
                    SoundManager.PlaySound(SoundType.CORRECT, 1f, 1.5f);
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

    #endregion

    private void LoseLife()
    {
        _lives--;
        Play(DeathSound, SoundType.WRONG);
        if (_lives <= 0)
        {
            UpdateInfo();
            Finish(false, outOfLives: true);
            return;
        }
        switch (_game)
        {
            case Game.Snake: SnakeReset(); break;
            case Game.Flappy: FlappyReset(); break;
            case Game.Bricks: BricksServe(); break;
            case Game.Pigeon: PigeonRespawn(); break;
            case Game.Swarm: SwarmRespawn(); break;
            case Game.Stack: NextServer(); break;
        }
        UpdateInfo();
    }

    private void ClearBoard()
    {
        _snakes.Clear();
        _pipes.Clear();
        _bullets.Clear();
        _bird = null;
        _birdHint = null;
        _sky = null;
        ClearArcade();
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
