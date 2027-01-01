using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using BreakInfinity; // Used for smooth animations (tweens)

public class KeyboardManager : MonoBehaviour
{
    public static KeyboardManager Instance;
    public TextMeshProUGUI ScreenLetter;
    public string[] Letters;
    public List<GameObject> KeyList;
    public string TargetLetter;
    [SerializeField] private GameObject KeyFrame;
    private int _keyHintIndex = 0;

    public Image Frame;
    public Image Window;

    public Color correctColor;
    public Color wrongColor;
    public Color defaultColor;

    [Header("Hold keys")]
    [Tooltip("Share of keys that have to be held down instead of tapped (0.1 = 1 in 10).")]
    [Range(0f, 1f)] public float HoldKeyChance = 0.1f;
    [Tooltip("A held key has to be held this long (a random time between the two, in seconds).")]
    public float MinHoldSeconds = 1.5f, MaxHoldSeconds = 3f;
    [Tooltip("A held key gives this many times one key's data for every second it's held.")]
    public float HoldDataPerSecond = 3f;
    [Tooltip("No hold keys until this many keys were typed right (the first keys show where to tap).")]
    public int HoldKeysAfterKeys = 10;
    public Color HoldColor = new Color(1f, 0.82f, 0.15f, 1f);
    [Tooltip("The circle that fills up around the key to hold (made by AI Takeover > Place script-made objects in the scene).")]
    public Image HoldRing;
    [Tooltip("Ticks while a golden key is held, a little higher and louder each time. Golden keys in a row keep going up.")]
    public AudioClip HoldTickSound;
    public float HoldTickSeconds = 0.1f;
    public float HoldTickStartPitch = 0.6f, HoldTickPitchStep = 0.02f, HoldTickMaxPitch = 3f;
    public float HoldTickStartVolume = 0.3f, HoldTickVolumeStep = 0.02f;
    private float _tickPitch = -1f, _tickVolume, _tickTimer;

    [Header("Golden letter on the screen")]
    [Tooltip("A dark outline around the golden letter, so it stands out from the screen behind it (0: none).")]
    [Range(0f, 0.5f)] public float HoldOutlineWidth = 0.25f;
    public Color HoldOutlineColor = new Color(0.25f, 0.08f, 0f, 1f);
    [Tooltip("While the golden letter waits to be held it gently grows and shrinks, this much (0.08: 8%). 0: still.")]
    public float HoldIdlePulse = 0.08f;
    public float HoldIdlePulseSeconds = 0.45f;
    [Tooltip("While the key is held the letter fills up from the bottom with Hold Fill Color; the part not filled yet " +
             "turns Hold Empty Color.")]
    public Color HoldFillColor = new Color(1f, 0.97f, 0.45f, 1f);
    public Color HoldEmptyColor = new Color(0.42f, 0.3f, 0.05f, 1f);
    [Tooltip("With every tick of the hold sound the letter jumps this much bigger (0.15: 15%), in time with the " +
             "beeps. Hold Beat Degrees tips it one way then the other too (0: no tilt, only the size changes).")]
    public float HoldBeatScale = 0.15f;
    public float HoldBeatDegrees = 0f;
    [Tooltip("The letter's own animation (its Animator, which keeps scaling and tilting it) stops while a golden letter " +
             "shows, so the wobble and the waiting pulse can be seen; the golden letter rests at this scale and tilt " +
             "(degrees). Plain letters keep their animation.")]
    public bool StopLetterAnimationWhenGolden = true;
    public float HoldRestScale = 1.1f;
    public float HoldRestDegrees = 0f;
    private Animator _letterAnimator;
    private bool _animatorRead;
    private RectTransform _holdFillMask;
    private TextMeshProUGUI _holdFillText;
    private float _letterOutline = -1f;
    private Color _letterOutlineColor;
    private Vector3 _letterScale = Vector3.zero;
    private Quaternion _letterRotation;
    private int _beat;

    [Header("Double letters")]
    [Tooltip("The same letter again right after typing it correctly: this many times the data, plus as much again " +
             "for each more in a row (3x, 6x, 9x...).")]
    public float DoubleLetterMultiplier = 3f;
    public AudioClip DoubleLetterSound;
    public float DoubleLetterVolume = 1f;
    [Tooltip("Pitch of the first double letter, and how much higher each one more in a row is.")]
    public float DoubleLetterPitch = 1f, DoubleLetterPitchStep = 0.12f;
    [Tooltip("With the double letter sound, the letter bursts out in pixels: copies of its shape made of little " +
             "squares grow out from it and fade, one more for each more in a row (up to Double Letter Most Bursts).")]
    public bool DoubleLetterPixels = true;
    public Color DoubleLetterPixelColor = new Color(1f, 0.85f, 0.25f, 1f);
    [Tooltip("Size of one pixel compared to the letter's font size (0.1: a tenth), how many times bigger the shape " +
             "grows, and how long it takes.")]
    public float DoubleLetterPixelSize = 0.1f, DoubleLetterGrowth = 3f, DoubleLetterSeconds = 0.6f;
    public int DoubleLetterMostBursts = 3;
    private string _lastRight;
    private int _sameInRow;

    // A captcha (or anything else) can take the keys for itself: return true when it used the key.
    public static System.Func<string, bool> KeyCatcher;
    // While true the streak timer stands still (a captcha is open).
    public static bool StreakPaused;

    public bool IsHolding => _holding;
    private bool _holdKey, _holding, _keepHold;
    private float _holdNeed, _holdTime;
    private string _swallowClick;
    private int _rightKeys;
    private Color _letterColor = Color.white;

    [Header("Floating text")]
    public GameObject floatingTextPrefab;
    public GameObject FloatingTextObject;

    [Header("Typing streak")]
    [Tooltip("Optional. Leave empty and a placeholder label is created above the letter display.")]
    public TextMeshProUGUI StreakText;
    public Color StreakColor = new Color(0.22f, 1f, 0f, 1f);
    public Color StreakLostColor = new Color(1f, 0.25f, 0.25f, 1f);
    [Tooltip("Once the streak passes the best streak from before it started, the streak letters glow in a moving " +
             "rainbow (Streak Text Effects > Rainbow), only when that best was at least Rainbow Best At Least.")]
    public bool RainbowAfterBestStreak = true;
    public int RainbowBestAtLeast = 10;
    private int _bestBeforeStreak = int.MaxValue;   // the best streak when this streak started
    [Tooltip("Correct-key sound pitch at streak 0 and at the max tier (100).")]
    public float MinCorrectPitch = 1f;
    public float MaxCorrectPitch = 2f;
    [Tooltip("Optional. Leave empty and the placeholder background effects are created on the laptop desktop.")]
    public StreakBackground StreakBackground;
    [Tooltip("The laptop wallpaper changing with each streak tier, the white flash between tiers and the frame bursts.")]
    public bool StreakBackgroundEffectsOn = true;
    public StreakBackground.Settings StreakBackgroundEffects = new StreakBackground.Settings();
    [Tooltip("The streak label's wave, its tier-up copies and its rainbow after a new best streak.")]
    public StreakTextFx.Settings StreakTextEffects = new StreakTextFx.Settings();
    private readonly TypingStreak _streak = new TypingStreak();
    private StreakTextFx _streakFx;

    [Header("Research (Typing Streak and Longer Streak)")]
    [Tooltip("Each Longer Streak level (I to IV) makes the streak timer last this much longer (0.05 = 5%).")]
    public float LongerStreakPerLevel = 0.05f;
    [Tooltip("Longer Streak V: when the timer bar is full, the streak freezes for this many seconds; any key mines data.")]
    public float StreakFreezeSeconds = 15f;
    [Tooltip("...and can freeze again only this many seconds after the last freeze ended.")]
    public float StreakFreezeCooldown = 45f;
    private float _freezeReadyAt;
    // Settings that changed after the scene was saved are brought up to date once (see UpgradeSettings).
    [SerializeField, HideInInspector] private int _settingsVersion;

    // Version 1: the wait between ANY KEY bonuses went from 60 to 45 seconds. True when something changed.
    private bool UpgradeSettings()
    {
        if (_settingsVersion >= 2) return false;
        if (_settingsVersion < 1 && Mathf.Approximately(StreakFreezeCooldown, 60f)) StreakFreezeCooldown = 45f;
        // Golden keys only change size with each beep now, no side-to-side tilt.
        if (Mathf.Approximately(HoldBeatDegrees, 7f)) HoldBeatDegrees = 0f;
        _settingsVersion = 2;
        return true;
    }

    [Header("Streak timer")]
    [Tooltip("Seconds each correct key adds to the streak timer.")]
    public float StreakSecondsPerKey = 1f;
    [Tooltip("The most time the streak timer can hold. When it runs out, the streak drops to the previous tier.")]
    public float StreakMaxSeconds = 4f;
    [Tooltip("The thin bar under the streak that shows the time left.")]
    public bool ShowStreakTimerBar = true;
    [Tooltip("Played when the timer runs out and the streak drops a tier (SFX/Timeout Streak). Empty: the tier-up sound, slowed down.")]
    public AudioClip TierDownSound;
    [Tooltip("Also slow the timeout sound down while it plays.")]
    public bool SlowDownTierDownSound = false;
    public float TierDownVolume = 1f;
    [Tooltip("The fill of the Streak Timer bar in the scene. Empty: the bar is made when the game starts. " +
             "AI Takeover > Place script-made objects in the scene fills it in.")]
    [SerializeField] private Image _streakTimerBar;

    [Header("Streak timer around the letter display")]
    [Tooltip("The streak timer fills a square around the letter display: the top (left to right), the right side " +
             "(down), the bottom (right to left), then the left side (up). With Longer Streak V the ANY KEY bonus " +
             "starts when the square closes. Off: the thin bar under the streak text instead.")]
    public bool StreakTimerAroundDisplay = true;
    [Tooltip("The fills of the square's four sides, in order: Top, Right, Bottom, Left. Empty: the square is made " +
             "when the game starts. AI Takeover > Place script-made objects in the scene puts it in the scene " +
             "(Letter Display > Streak Square), where it can be moved, resized and recolored.")]
    [SerializeField] private Image[] _streakSquareSides = new Image[0];
    [Tooltip("When the square is made: how thick its sides are, and the gap to the display frame (display units).")]
    public float StreakSquareThickness = 2.2f, StreakSquareGap = 0.6f;
    public Color StreakSquareTrackColor = new Color(0f, 0f, 0f, 0.45f);

    [Header("ANY KEY bonus (Longer Streak V)")]
    [Tooltip("Shown on the letter display instead of the letter while any key mines data.")]
    public string AnyKeyText = "ANY KEY";
    [Tooltip("The last seconds of the bonus count down on the letter display (3, 2, 1), then the letters come back.")]
    public int AnyKeyCountdownSeconds = 3;
    [Tooltip("The text on the letter display during the bonus (Letter Display > Any Key Text). " +
             "Empty: made when the game starts.")]
    [SerializeField] private TextMeshProUGUI _anyKeyText;

    [Header("Computer keyboard")]
    [Tooltip("On a computer, the keyboard's letter keys type too (the on-screen keys still work). " +
             "On phones and tablets only the on-screen keyboard is used.")]
    public bool ComputerKeyboardToo = true;
    // True on a computer (the editor and desktop browsers), false on phones and tablets.
    public static bool ComputerKeysWork => !Application.isMobilePlatform;
    // A text field has the keyboard (the leaderboard username, the developer panel's boxes).
    public static bool TypingInField
    {
        get
        {
            if (MobileKeyboard.Typing) return true;   // the phone's own keyboard is typing in a field
            var events = UnityEngine.EventSystems.EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
        }
    }

    [Header("Streak tier sounds")]
    [Tooltip("Played when reaching tiers 1 to 5 (streak 10 to 75).")]
    public AudioClip TierUpSound;
    [Tooltip("Played when reaching the last tier (streak 100). Swap in its own sound here.")]
    public AudioClip MaxTierUpSound;
    public float TierUpVolume = 1f;
    [Tooltip("Pitch at tier 1 and at tier 5. Tiers in between are spaced evenly.")]
    public float FirstTierPitch = 0.75f;
    public float FifthTierPitch = 1.15f;
    [Tooltip("Pitch at the last tier. Set it to 1 once the last tier has its own sound.")]
    public float MaxTierPitch = 1.25f;

#if UNITY_EDITOR
    private const string DefaultTierUpSoundPath = "Assets/SFX/Streaks/Streak - Tier 3-5.mp3";

    // Fills in the tier sound the first time, so it works without setting anything up.
    private const string DefaultTierDownSoundPath = "Assets/SFX/Soundtrack/Timeout Streak.mp3";

    private void OnValidate()
    {
        if (UpgradeSettings()) SoundManager.MarkChanged(this);
        if (SoundManager.FillClip(ref HoldTickSound, "Assets/SFX/Typing/Hold Button Tick.mp3")) SoundManager.MarkChanged(this);
        if (SoundManager.FillClip(ref DoubleLetterSound, "Assets/SFX/Typing/Double Letter.mp3")) SoundManager.MarkChanged(this);
        if (SoundManager.FillClip(ref TierDownSound, DefaultTierDownSoundPath)) SoundManager.MarkChanged(this);
        if (TierUpSound != null && MaxTierUpSound != null) return;
        AudioClip clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(DefaultTierUpSoundPath);
        if (clip == null) return;
        if (TierUpSound == null) TierUpSound = clip;
        if (MaxTierUpSound == null) MaxTierUpSound = clip;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this == null || Application.isPlaying) return;
            UnityEditor.EditorUtility.SetDirty(this);
            if (gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        };
    }
#endif

    private void Awake()
    {
        UpgradeSettings();
        // Enforce the Singleton pattern so there is only ever one GameManager
        if (Instance == null)
        {
            Instance = this;
        }
    }

    // The streak right now (saved with the game).
    public int StreakCount => _streak.Count;
    // The tier it has reached: 0 to 5, or -1 before the first (the music follows it).
    public int StreakTier => _streak.TierIndex;

    // The timer settings and how many tiers the Typing Streak and Longer Streak research allow.
    private void ApplyStreakSettings()
    {
        // Without a research tree in the scene: all tiers, and the timer as set here.
        int longer = ResearchTree.Instance != null ? ResearchTree.Level(ResearchEffect.LongerStreak) : 0;
        float factor = 1f + LongerStreakPerLevel * Mathf.Min(longer, 4);
        _streak.SecondsPerKey = StreakSecondsPerKey * factor;
        _streak.MaxSeconds = StreakMaxSeconds * factor;
        _streak.MaxTiers = Mathf.Clamp(ResearchTree.Level(ResearchEffect.TypingStreak), 0, TypingStreak.TierStreaks.Length);
    }

    private bool CanFreeze => ResearchTree.Instance != null && ResearchTree.Level(ResearchEffect.LongerStreak) >= 5;

    private void Start()
    {
        if (ScreenLetter != null) _letterColor = ScreenLetter.color;
        ChooseLetter(14);
        EnsureStreakText();
        EnsureStreakBackground();
        // Carry on with the streak from the saved game.
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        if (saved != null && saved.StreakCount > 0)
        {
            ApplyStreakSettings();
            _streak.Restore(saved.StreakCount);
            if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
        }
        UpdateStreakUI(false);
    }

    private void Update()
    {
        // The timer stands still before the game starts and while the city view or an upgrade screen is open
        // (no keys to type there).
        if (!SceneTimer.timerIsRunning || !StreakBackground.ClickerVisible) return;
        ReadComputerKeys();
        UpdateHold();
        if (StreakPaused) return;
        ApplyStreakSettings();
        bool wasFrozen = _streak.Frozen;
        if (!_holding && _streak.Tick(Time.deltaTime)) OnTierDown();
        if (wasFrozen && !_streak.Frozen) _freezeReadyAt = Time.time + StreakFreezeCooldown;
        UpdateStreakTimerBar();
        UpdateAnyKey();
    }

    // On a computer: the letter keys work like the on-screen keys (a golden key is held down the same way).
    private void ReadComputerKeys()
    {
        if (!ComputerKeyboardToo || !ComputerKeysWork || Letters == null) return;
        if (TypingInField) return;   // typing in a text field (a username, the developer panel) isn't playing
        bool canType = KeyCatcher == null && Time.timeScale > 0f && !ResearchCompleteWindow.Showing;
        for (int i = 0; i < 26; i++)
        {
            KeyCode code = KeyCode.A + i;
            bool down = Input.GetKeyDown(code), up = Input.GetKeyUp(code);
            if (!down && !up) continue;
            string letter = ((char)('A' + i)).ToString();
            int index = System.Array.IndexOf(Letters, letter);
            if (index < 0) continue;   // no such key on the in-game keyboard
            if (down && canType)
            {
                PressOnScreenKey(index);
                OnKeyDown(letter);
                if (_swallowClick != letter) Type(letter);   // a golden key waits for the key to come up
            }
            if (up)
            {
                OnKeyUp(letter);
                if (_swallowClick == letter && canType) Type(letter);
            }
        }
    }

    // The on-screen key bounces when its computer key is pressed.
    private void PressOnScreenKey(int index)
    {
        if (KeyList == null || index >= KeyList.Count || KeyList[index] == null) return;
        Transform key = KeyList[index].transform;
        key.DOComplete();
        key.DOPunchScale(Vector3.one * -0.12f, 0.15f, 1, 0f);
    }

    // Every key typed on the in-game keyboard, right or wrong (the developer panel listens for its code).
    public static event System.Action<string> KeyTyped;

    public void OnKeyClick(string Letter)
    {
        KeyTyped?.Invoke(Letter);
        Type(Letter);
    }

    private void Type(string Letter)
    {
        if (KeyCatcher != null && KeyCatcher(Letter)) return;
        // The click that ends a hold (it was counted when the key was held long enough).
        if (_swallowClick != null && _swallowClick == Letter)
        {
            _swallowClick = null;
            return;
        }
        if (_holdKey && Letter == TargetLetter && !_streak.Frozen) return;   // it has to be held, not tapped
        ApplyStreakSettings();
        // While the streak is frozen (Longer Streak V) any key counts as the right one.
        if (Letter == TargetLetter || _streak.Frozen)
        {
            Correct(1.0);
        }
        else
        {
            _lastRight = null;
            _sameInRow = 0;
            StartCoroutine(WrongLetter());
            SoundManager.PlaySound(SoundType.WRONG);
            int lost = _streak.RegisterWrong();
            GameStats.StreakEnded(lost, "wrong");
            if (lost > 0) OnStreakLost();
            if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
        }

        ChooseLetter();
    }

    // 5 x 7 pixel letters, top row first ('#': a pixel).
    private static readonly Dictionary<char, string> PixelLetters = new Dictionary<char, string>
    {
        { 'A', ".###.#...##...#######...##...##...#" }, { 'B', "####.#...##...#####.#...##...#####." },
        { 'C', ".###.#...##....#....#....#...#.###." }, { 'D', "####.#...##...##...##...##...#####." },
        { 'E', "######....#....####.#....#....#####" }, { 'F', "######....#....####.#....#....#...." },
        { 'G', ".###.#...##....#.####...##...#.####" }, { 'H', "#...##...##...#######...##...##...#" },
        { 'I', ".###...#....#....#....#....#...###." }, { 'J', "..###...#....#....#....#.#..#..##.." },
        { 'K', "#...##..#.#.#..##...#.#..#..#.#...#" }, { 'L', "#....#....#....#....#....#....#####" },
        { 'M', "#...###.###.#.##.#.##...##...##...#" }, { 'N', "#...##...###..##.#.##..###...##...#" },
        { 'O', ".###.#...##...##...##...##...#.###." }, { 'P', "####.#...##...#####.#....#....#...." },
        { 'Q', ".###.#...##...##...##.#.##..#..##.#" }, { 'R', "####.#...##...#####.#.#..#..#.#...#" },
        { 'S', ".#####....#.....###.....#....#####." }, { 'T', "#####..#....#....#....#....#....#.." },
        { 'U', "#...##...##...##...##...##...#.###." }, { 'V', "#...##...##...##...##...#.#.#...#.." },
        { 'W', "#...##...##...##.#.##.#.##.#.#.#.#." }, { 'X', "#...##...#.#.#...#...#.#.#...##...#" },
        { 'Y', "#...##...#.#.#...#....#....#....#.." }, { 'Z', "#####....#...#...#...#...#....#####" },
    };

    // The letter's shape in pixels grows out from the screen letter and fades: `bursts` copies, one after another.
    private void LetterBurst(string letter, int bursts)
    {
        if (ScreenLetter == null || string.IsNullOrEmpty(letter)) return;
        if (!PixelLetters.TryGetValue(char.ToUpperInvariant(letter[0]), out string shape)) return;
        Transform parent = ScreenLetter.transform.parent != null ? ScreenLetter.transform.parent : ScreenLetter.transform;
        float pixel = Mathf.Max(2f, ScreenLetter.fontSize * DoubleLetterPixelSize);
        int count = Mathf.Clamp(bursts, 1, Mathf.Max(1, DoubleLetterMostBursts));
        for (int b = 0; b < count; b++)
        {
            float delay = b * 0.09f;
            var holder = new GameObject("Letter Burst", typeof(RectTransform)).GetComponent<RectTransform>();
            holder.SetParent(parent, false);
            holder.position = ScreenLetter.rectTransform.position;
            holder.SetAsLastSibling();
            float seconds = Mathf.Max(0.1f, DoubleLetterSeconds);
            for (int i = 0; i < shape.Length && i < 35; i++)
            {
                if (shape[i] != '#') continue;
                var at = new Vector2((i % 5 - 2f) * pixel, (3f - i / 5) * pixel);
                Image bit = PlaceholderShapes.AddImage(holder, "Pixel", PlaceholderShapes.Square, DoubleLetterPixelColor, Vector2.one * pixel * 0.85f, at);
                bit.raycastTarget = false;
                Vector2 to = at * Mathf.Max(1f, DoubleLetterGrowth) + Random.insideUnitCircle * pixel * 0.6f;
                bit.rectTransform.DOAnchorPos(to, seconds).SetDelay(delay).SetEase(Ease.OutCubic).SetLink(bit.gameObject);
                bit.rectTransform.DOScale(0.4f, seconds).SetDelay(delay).SetEase(Ease.InQuad).SetLink(bit.gameObject);
                bit.DOFade(0f, seconds * 0.6f).SetDelay(delay + seconds * 0.4f).SetLink(bit.gameObject);
            }
            Destroy(holder.gameObject, delay + seconds + 0.1f);
        }
    }

    // A right key: the streak goes up and `times` keys' worth of data is mined.
    private void Correct(double times, bool held = false)
    {
        _rightKeys++;
        double doubleLetter = 1.0;
        // The same letter as the one just typed right: 3x, then 6x, 9x... with a rising sound.
        if (TargetLetter == _lastRight)
        {
            _sameInRow++;
            doubleLetter = DoubleLetterMultiplier * _sameInRow;
            times *= doubleLetter;
            SoundManager.PlayClip(DoubleLetterSound, DoubleLetterVolume, DoubleLetterPitch + DoubleLetterPitchStep * (_sameInRow - 1), "Double Letter");
            if (DoubleLetterPixels) LetterBurst(TargetLetter, _sameInRow);
        }
        else _sameInRow = 0;
        _lastRight = TargetLetter;
        bool tierUp = _streak.RegisterCorrect();
        if (_streak.Count <= 1 || _bestBeforeStreak == int.MaxValue) _bestBeforeStreak = GameStats.BestStreak;   // a new streak
        // The statistics: the streak, how fast, and everything multiplying this key's data.
        GameStats.CorrectKey(_streak.Count, _streak.Multiplier * doubleLetter * Boosts.Data, held);
        if (CanFreeze && !_streak.Frozen && _streak.Count > 0 && _streak.TimeFraction >= 0.999f && Time.time >= _freezeReadyAt)
        {
            _streak.Freeze(StreakFreezeSeconds);
            GameStats.Event("any_key_bonus", "", _streak.Count);
        }
        BigDouble gained = OnCorrectClicked(times);
        StartCoroutine(CorrectLetter());
        SoundManager.PlaySound(SoundType.CORRECT, 1f, CorrectPitch());
        SpawnDataGainedText(gained, KeyFrame.transform);
        UpdateStreakUI(tierUp);
        if (tierUp) OnTierUp();
        if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
    }

    #region Hold keys

    // Called by the keys when they're pressed and let go.
    public void OnKeyDown(string letter)
    {
        _swallowClick = null;
        if (!_holdKey || letter != TargetLetter || _streak.Frozen || StreakPaused || !SceneTimer.timerIsRunning) return;
        if (ResearchCompleteWindow.Showing) return;
        _holding = true;
        if (!_keepHold) _holdTime = 0f;   // after a pause the hold carries on where it was
        _keepHold = false;
        _tickTimer = 0f;
        _swallowClick = letter;
        ShowHoldLetter();
    }

    public void OnKeyUp(string letter)
    {
        if (!_holding || letter != TargetLetter) return;
        _holding = false;
        // Let go because the game paused (research complete): the hold carries on when it's pressed again.
        if (Time.timeScale == 0f || ResearchCompleteWindow.Showing)
        {
            _keepHold = true;
            return;
        }
        // Let go too early: the hold starts over, the streak stays.
        _holdTime = 0f;
        UpdateHoldRing();
        ShowHoldLetter();
    }

    private void UpdateHold()
    {
        if (!_holding || Time.deltaTime <= 0f) return;
        _holdTime += Time.deltaTime;
        UpdateHoldRing();
        _tickTimer -= Time.deltaTime;
        if (_tickTimer <= 0f)
        {
            _tickTimer += Mathf.Max(0.02f, HoldTickSeconds);
            if (_tickPitch < 0f)
            {
                _tickPitch = HoldTickStartPitch;
                _tickVolume = HoldTickStartVolume;
            }
            SoundManager.PlayClip(HoldTickSound, Mathf.Min(1f, _tickVolume), _tickPitch, "Hold Tick");
            HoldBeat();   // the letter wobbles with every tick, so it's in time with the sound
            _tickPitch = Mathf.Min(HoldTickMaxPitch, _tickPitch + HoldTickPitchStep);
            _tickVolume = Mathf.Min(1f, _tickVolume + HoldTickVolumeStep);
        }
        if (_holdTime < _holdNeed) return;
        _holding = false;
        _holdKey = false;
        ShowHoldLetter();
        Correct(HoldDataPerSecond * _holdNeed, held: true);
        ChooseLetter();
    }

    // Decides if the new key has to be held, and shows the circle around it.
    private void PickHold(int index)
    {
        _holding = false;
        _holdTime = 0f;
        _keepHold = false;
        _holdKey = HoldKeyChance > 0f && _rightKeys >= HoldKeysAfterKeys && !_streak.Frozen && Random.value < HoldKeyChance;
        if (!_holdKey) _tickPitch = -1f;   // a plain key: the next golden key's ticks start low again
        _holdNeed = Random.Range(Mathf.Min(MinHoldSeconds, MaxHoldSeconds), Mathf.Max(MinHoldSeconds, MaxHoldSeconds));
        ShowHoldLetter();
        if (_holdKey) EnsureHoldRing();
        if (HoldRing == null) return;
        Transform ring = HoldRing.transform.parent != null ? HoldRing.transform.parent : HoldRing.transform;
        ring.gameObject.SetActive(_holdKey);
        if (!_holdKey || index < 0 || index >= KeyList.Count || KeyList[index] == null) return;
        var key = KeyList[index].transform as RectTransform;
        ring.position = key.position;
        if (ring is RectTransform r && key != null)
        {
            Vector3 k = key.lossyScale, p = r.parent != null ? r.parent.lossyScale : Vector3.one;
            float size = Mathf.Max(key.rect.width * k.x / Mathf.Max(0.0001f, p.x), key.rect.height * k.y / Mathf.Max(0.0001f, p.y));
            r.sizeDelta = Vector2.one * size * 1.35f;
        }
        ring.SetAsLastSibling();
        UpdateHoldRing();
    }

    // The golden letter: bright gold with a dark outline (and a gentle pulse) while it waits; while it's held, a
    // dark letter that fills up with light from the bottom, wobbling with each tick of the sound.
    private void ShowHoldLetter()
    {
        if (ScreenLetter == null) return;
        Transform t = ScreenLetter.transform;
        if (_letterScale == Vector3.zero)
        {
            _letterScale = t.localScale;
            _letterRotation = t.localRotation;
        }
        if (_letterOutline < 0f)
        {
            _letterOutline = ScreenLetter.outlineWidth;
            _letterOutlineColor = ScreenLetter.outlineColor;
        }
        DOTween.Kill(t);
        bool gold = _holdKey;
        if (!_animatorRead)
        {
            _animatorRead = true;
            _letterAnimator = ScreenLetter.GetComponent<Animator>();
        }
        bool still = gold && StopLetterAnimationWhenGolden && _letterAnimator != null;
        if (_letterAnimator != null) _letterAnimator.enabled = !still;
        t.localScale = RestScale;
        t.localRotation = RestRotation;
        _beat = 0;
        ScreenLetter.color = !gold ? _letterColor : _holding ? HoldEmptyColor : HoldColor;
        if (gold && HoldOutlineWidth > 0f)
        {
            ScreenLetter.outlineWidth = HoldOutlineWidth;
            ScreenLetter.outlineColor = HoldOutlineColor;
        }
        else if (!Mathf.Approximately(ScreenLetter.outlineWidth, _letterOutline))
        {
            ScreenLetter.outlineWidth = _letterOutline;
            ScreenLetter.outlineColor = _letterOutlineColor;
        }
        if (gold && !_holding && HoldIdlePulse > 0f)
            t.DOScale(RestScale * (1f + HoldIdlePulse), Mathf.Max(0.05f, HoldIdlePulseSeconds)).SetEase(Ease.InOutSine)
             .SetLoops(-1, LoopType.Yoyo).SetTarget(t);
        if (gold && _holding) EnsureHoldFill();
        if (_holdFillMask != null) _holdFillMask.gameObject.SetActive(gold && _holding);
        UpdateHoldFill();
    }

    // Where the letter rests: a fixed scale and tilt while a golden letter stops its animation, else as it was.
    private bool LetterStill => _holdKey && StopLetterAnimationWhenGolden && _letterAnimator != null;
    private Vector3 RestScale => LetterStill ? Vector3.one * HoldRestScale : _letterScale;
    private Quaternion RestRotation => LetterStill ? Quaternion.Euler(0f, 0f, HoldRestDegrees) : _letterRotation;

    // One tick of the hold sound: the letter jumps and tips, one way then the other.
    private void HoldBeat()
    {
        if (ScreenLetter == null || _letterScale == Vector3.zero) return;
        Transform t = ScreenLetter.transform;
        DOTween.Kill(t);
        t.localScale = RestScale;
        t.localRotation = RestRotation;
        float seconds = Mathf.Max(0.03f, HoldTickSeconds * 0.95f);
        _beat++;
        t.DOPunchScale(RestScale * HoldBeatScale, seconds, 1, 0f).SetTarget(t);
        if (!Mathf.Approximately(HoldBeatDegrees, 0f))
            t.DOPunchRotation(new Vector3(0f, 0f, (_beat % 2 == 0 ? 1f : -1f) * HoldBeatDegrees), seconds, 1, 0f).SetTarget(t);
    }

    // A copy of the letter in Hold Fill Color, behind a mask that grows from the bottom of the letter.
    private void EnsureHoldFill()
    {
        if (_holdFillMask != null || ScreenLetter == null) return;
        var mask = new GameObject("Hold Fill", typeof(RectTransform)).GetComponent<RectTransform>();
        mask.SetParent(ScreenLetter.transform, false);
        mask.anchorMin = Vector2.zero;
        mask.anchorMax = new Vector2(1f, 0f);
        mask.pivot = new Vector2(0.5f, 0f);
        mask.anchoredPosition = Vector2.zero;
        mask.sizeDelta = Vector2.zero;
        // A stencil mask: it follows the letter's tilt exactly (a RectMask2D clips to an upright box, so the fill
        // jumped while the letter was tilted).
        var shape = mask.gameObject.AddComponent<Image>();
        shape.raycastTarget = false;
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        var copy = new GameObject("Filled Letter", typeof(RectTransform)).GetComponent<RectTransform>();
        copy.SetParent(mask, false);
        copy.anchorMin = Vector2.zero;
        copy.anchorMax = new Vector2(1f, 0f);
        copy.pivot = new Vector2(0.5f, 0f);
        copy.anchoredPosition = Vector2.zero;
        _holdFillText = copy.gameObject.AddComponent<TextMeshProUGUI>();
        _holdFillText.font = ScreenLetter.font;
        _holdFillText.fontStyle = ScreenLetter.fontStyle;
        _holdFillText.alignment = ScreenLetter.alignment;
        _holdFillText.margin = ScreenLetter.margin;
        _holdFillText.characterSpacing = ScreenLetter.characterSpacing;
        _holdFillText.enableWordWrapping = false;
        _holdFillText.enableAutoSizing = false;
        _holdFillText.raycastTarget = false;
        _holdFillMask = mask;
    }

    // How full the letter is: the mask covers the letter's shape up to the share of the hold done.
    private void UpdateHoldFill()
    {
        if (_holdFillMask == null || ScreenLetter == null || !_holdFillMask.gameObject.activeSelf) return;
        Rect rect = ScreenLetter.rectTransform.rect;
        _holdFillText.rectTransform.sizeDelta = new Vector2(0f, rect.height);
        _holdFillText.text = ScreenLetter.text;
        _holdFillText.fontSize = ScreenLetter.fontSize;
        _holdFillText.color = HoldFillColor;
        if (HoldOutlineWidth > 0f)
        {
            _holdFillText.outlineWidth = HoldOutlineWidth;
            _holdFillText.outlineColor = HoldOutlineColor;
        }
        Bounds glyph = ScreenLetter.textBounds;
        float fill = _holdNeed > 0f ? Mathf.Clamp01(_holdTime / _holdNeed) : 0f;
        float bottom = glyph.size.y > 0f ? glyph.min.y - rect.yMin : 0f;
        float height = glyph.size.y > 0f ? glyph.size.y : rect.height;
        _holdFillMask.sizeDelta = new Vector2(0f, Mathf.Max(0f, bottom + fill * height));
    }

    private void UpdateHoldRing()
    {
        UpdateHoldFill();
        if (HoldRing == null) return;
        HoldRing.color = HoldColor;
        HoldRing.fillAmount = _holdNeed > 0f ? Mathf.Clamp01(_holdTime / _holdNeed) : 0f;
    }

    private void EnsureHoldRing()
    {
        if (HoldRing == null) HoldRing = MakeHoldRing();
    }

    // A faint circle with a bright one on top that fills up while the key is held.
    private Image MakeHoldRing()
    {
        Transform parent = KeyFrame != null ? KeyFrame.transform.parent : null;
        if (parent == null) return null;
        Image back = PlaceholderShapes.AddImage(parent, "Hold Ring", PlaceholderShapes.Ring, new Color(1f, 1f, 1f, 0.3f), new Vector2(160f, 160f), Vector2.zero);
        back.raycastTarget = false;
        var ignore = back.gameObject.AddComponent<LayoutElement>();
        ignore.ignoreLayout = true;
        Image fill = PlaceholderShapes.AddImage(back.rectTransform, "Fill", PlaceholderShapes.Ring, HoldColor, Vector2.zero, Vector2.zero);
        fill.raycastTarget = false;
        RectTransform f = fill.rectTransform;
        f.anchorMin = Vector2.zero;
        f.anchorMax = Vector2.one;
        f.offsetMin = f.offsetMax = Vector2.zero;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Radial360;
        fill.fillOrigin = (int)Image.Origin360.Top;
        fill.fillClockwise = true;
        fill.fillAmount = 0f;
        back.gameObject.SetActive(false);
        return fill;
    }

    #endregion

    // Current typing streak multiplier (1 when there is no streak).
    public double StreakMultiplier => _streak.Multiplier;

    private void ChooseLetter()
    {
        int rand = Random.Range(0, Letters.Length);
        TargetLetter = Letters[rand];

        UpdateUI(rand);
        PickHold(rand);
    }

    private void ChooseLetter(int letterNum)
    {
        TargetLetter = Letters[letterNum];
        ScreenLetter.text = TargetLetter;
    }

    private void UpdateUI(int index)
    {
        ScreenLetter.text = TargetLetter;

        if (_keyHintIndex < 10)
        {
            _keyHintIndex++;
        }
        else KeyFrame.gameObject.SetActive(false);

        KeyFrame.transform.position = KeyList[index].transform.position;
            
        
        
    }

    private IEnumerator CorrectLetter()
    {
        Frame.color = correctColor;
        yield return new WaitForSeconds(0.25f);
        Frame.color = defaultColor;
    }
    private IEnumerator WrongLetter()
    {
        Frame.color = wrongColor;
        yield return new WaitForSeconds(0.5f);
        Frame.color = defaultColor;
    }

    // Adds the data for one correct key (boosted by the typing streak) and returns how much was added.
    public BigDouble OnCorrectClicked(double times = 1.0)
    {
        BigDouble gained = GameManager.instance.IncreaseCount(_streak.Multiplier * times);
        GameObject resourceObject = Frame.gameObject;

        // DOTween animations: Scale up slightly on click, then shrink back to normal size
        resourceObject.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(ResourceScaleBack);
        //Window.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(ResourceScaleBack);
        return gained;
    }

    #region Typing streak UI

    // The correct-key sound rises in pitch with every key in the streak, topping out at the max tier.
    private float CorrectPitch()
    {
        int maxStreak = TypingStreak.TierStreaks[TypingStreak.TierStreaks.Length - 1];
        return Mathf.Lerp(MinCorrectPitch, MaxCorrectPitch, Mathf.Clamp01(_streak.Count / (float)maxStreak));
    }

    private void OnTierUp()
    {
        int tier = _streak.TierIndex;
        bool max = _streak.IsMaxed;

        // Tier sound, higher at every tier.
        AudioClip clip = max && MaxTierUpSound != null ? MaxTierUpSound : TierUpSound;
        float pitch = max ? MaxTierPitch : Mathf.Lerp(FirstTierPitch, FifthTierPitch, Mathf.Clamp01(tier / 4f));
        SoundManager.PlayClip(clip, TierUpVolume, pitch);

        if (_streakFx != null) _streakFx.Burst(tier, max);
        if (StreakBackground != null) StreakBackground.FrameBurst(tier, max);
    }

    // The timer ran out: one tier down, with a sound that slows down.
    private void OnTierDown()
    {
        if (TierDownSound != null && !SlowDownTierDownSound) SoundManager.PlayClip(TierDownSound, TierDownVolume);
        else SoundManager.PlayClipSlowingDown(TierDownSound != null ? TierDownSound : TierUpSound, TierDownVolume);
        if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
        GameStats.Event("streak_timeout", "", _streak.Count);
        if (_streak.Count == 0)
        {
            OnStreakLost();
            return;
        }
        UpdateStreakUI(false);
        if (StreakText != null)
        {
            StreakText.color = StreakLostColor;
            StreakText.DOColor(StreakColor, 0.6f);
            StreakText.transform.DOShakePosition(0.3f, 8f);
        }
    }

    // A thin bar under the streak text that empties as the streak timer runs down.
    private void UpdateStreakTimerBar()
    {
        bool show = _streak.Count > 0 && ShowStreakTimerBar;
        float fraction = Mathf.Clamp01(_streak.TimeFraction);
        // Frozen (Longer Streak V): the bar glows in rainbow colors.
        Color color = _streak.Frozen ? Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.8f, 1f), 0.8f, 1f)
                    : fraction < 0.3f ? StreakLostColor : StreakColor;

        if (StreakTimerAroundDisplay && _streakSquareSides.Length < 4) BuildStreakSquare();
        GameObject square = StreakSquareRoot();
        bool showSquare = show && StreakTimerAroundDisplay && square != null;
        if (square != null && square.activeSelf != showSquare) square.SetActive(showSquare);
        if (showSquare) FillStreakSquare(fraction, color);

        if (StreakText == null) return;
        if (_streakTimerBar == null)
        {
            if (StreakTimerAroundDisplay) return;
            BuildStreakTimerBar();
        }
        bool showBar = show && !showSquare;
        GameObject track2 = _streakTimerBar.transform.parent.gameObject;
        if (track2.activeSelf != showBar) track2.SetActive(showBar);
        if (!showBar) return;
        _streakTimerBar.rectTransform.localScale = new Vector3(fraction, 1f, 1f);
        _streakTimerBar.color = color;
    }

    #region Streak square and ANY KEY

    private GameObject StreakSquareRoot()
    {
        if (_streakSquareSides.Length < 4 || _streakSquareSides[0] == null) return null;
        Transform side = _streakSquareSides[0].transform.parent;
        return side != null && side.parent != null ? side.parent.gameObject : null;
    }

    // The sides fill one after another, each by its share of the whole way around.
    private void FillStreakSquare(float fraction, Color color)
    {
        float total = 0f;
        var lengths = new float[4];
        for (int i = 0; i < 4; i++)
        {
            Image side = _streakSquareSides[i];
            if (side == null) continue;
            Rect r = side.rectTransform.rect;
            lengths[i] = Mathf.Max(0.001f, i % 2 == 0 ? r.width : r.height);
            total += lengths[i];
        }
        float left = fraction * total;
        for (int i = 0; i < 4; i++)
        {
            Image side = _streakSquareSides[i];
            if (side == null) continue;
            side.fillAmount = Mathf.Clamp01(left / lengths[i]);
            side.color = color;
            left -= lengths[i];
        }
    }

    // The display's frame (or the display itself), where the square goes around.
    private RectTransform DisplayFrame(out RectTransform display)
    {
        display = ScreenLetter != null ? ScreenLetter.transform.parent as RectTransform : null;
        if (display == null) return null;
        return Frame != null && Frame.transform.parent == display ? Frame.rectTransform : display;
    }

    private void BuildStreakSquare()
    {
        RectTransform frame = DisplayFrame(out RectTransform display);
        if (frame == null) return;
        GameObject old = StreakSquareRoot();
        if (old != null) return;
        float t = StreakSquareThickness, gap = StreakSquareGap;

        var go = new GameObject("Streak Square", typeof(RectTransform));
        var root = (RectTransform)go.transform;
        root.SetParent(display, false);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0.5f);
        Vector2 size = frame == display ? display.rect.size : Vector2.Scale(frame.rect.size, frame.localScale);
        Vector3 center = frame == display ? (Vector3)display.rect.center
                       : frame.localPosition + (Vector3)Vector2.Scale(frame.rect.center, frame.localScale);
        root.localPosition = center;
        root.sizeDelta = size + Vector2.one * 2f * (t + gap);
        if (frame != display) root.SetSiblingIndex(frame.GetSiblingIndex() + 1);

        // Top (left to right), Right (down), Bottom (right to left), Left (up), going around without overlapping.
        _streakSquareSides = new[]
        {
            MakeSide(root, "Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -t), new Vector2(-t, 0f),
                     Image.FillMethod.Horizontal, (int)Image.OriginHorizontal.Left),
            MakeSide(root, "Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-t, 0f), Vector2.zero,
                     Image.FillMethod.Vertical, (int)Image.OriginVertical.Top),
            MakeSide(root, "Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(t, 0f), new Vector2(-t, t),
                     Image.FillMethod.Horizontal, (int)Image.OriginHorizontal.Right),
            MakeSide(root, "Left", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(t, -t),
                     Image.FillMethod.Vertical, (int)Image.OriginVertical.Bottom),
        };
        go.SetActive(false);
    }

    private Image MakeSide(RectTransform root, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin,
                           Vector2 offsetMax, Image.FillMethod method, int origin)
    {
        Image track = PlaceholderShapes.AddImage(root, name, PlaceholderShapes.Square, StreakSquareTrackColor, Vector2.zero, Vector2.zero);
        track.raycastTarget = false;
        RectTransform t = track.rectTransform;
        t.anchorMin = anchorMin;
        t.anchorMax = anchorMax;
        t.offsetMin = offsetMin;
        t.offsetMax = offsetMax;
        Image fill = PlaceholderShapes.AddImage(t, "Fill", PlaceholderShapes.Square, StreakColor, Vector2.zero, Vector2.zero);
        fill.raycastTarget = false;
        RectTransform f = fill.rectTransform;
        f.anchorMin = Vector2.zero;
        f.anchorMax = Vector2.one;
        f.offsetMin = f.offsetMax = Vector2.zero;
        fill.type = Image.Type.Filled;
        fill.fillMethod = method;
        fill.fillOrigin = origin;
        fill.fillAmount = 0f;
        return fill;
    }

    // While the streak is frozen the letter display says ANY KEY, then counts down 3, 2, 1 before the letters return.
    private void UpdateAnyKey()
    {
        bool frozen = _streak.Frozen;
        if (frozen && _anyKeyText == null) BuildAnyKeyText();
        if (_anyKeyText != null && _anyKeyText.gameObject.activeSelf != frozen) _anyKeyText.gameObject.SetActive(frozen);
        if (ScreenLetter != null && ScreenLetter.enabled == frozen) ScreenLetter.enabled = !frozen;
        if (!frozen || _anyKeyText == null) return;
        float left = _streak.FrozenLeft;
        string text = left <= AnyKeyCountdownSeconds ? Mathf.CeilToInt(left).ToString() : AnyKeyText;
        if (_anyKeyText.text == text) return;
        _anyKeyText.text = text;
        _anyKeyText.transform.DOComplete();
        _anyKeyText.transform.DOPunchScale(Vector3.one * 0.25f, 0.25f, 1, 0f);
    }

    private void BuildAnyKeyText()
    {
        RectTransform frame = DisplayFrame(out RectTransform display);
        if (frame == null) return;
        var go = new GameObject("Any Key Text", typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(display, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.localPosition = ScreenLetter.transform.localPosition;
        Vector2 size = frame == display ? display.rect.size : Vector2.Scale(frame.rect.size, frame.localScale);
        rt.sizeDelta = size * 0.85f;
        rt.SetSiblingIndex(ScreenLetter.transform.GetSiblingIndex() + 1);
        _anyKeyText = go.AddComponent<TextMeshProUGUI>();
        _anyKeyText.font = ScreenLetter.font;
        _anyKeyText.color = ScreenLetter.color;
        _anyKeyText.alignment = TextAlignmentOptions.Center;
        _anyKeyText.enableWordWrapping = false;
        _anyKeyText.enableAutoSizing = true;
        _anyKeyText.fontSizeMin = 4f;
        _anyKeyText.fontSizeMax = ScreenLetter.fontSize * Mathf.Abs(ScreenLetter.transform.localScale.y);
        _anyKeyText.raycastTarget = false;
        _anyKeyText.text = AnyKeyText;
        go.SetActive(false);
    }

    #endregion

    private void BuildStreakTimerBar()
    {
        RectTransform text = StreakText.rectTransform;
        Image track = PlaceholderShapes.AddImage(text.parent, "Streak Timer", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.45f), new Vector2(360f, 10f), Vector2.zero);
        RectTransform t = track.rectTransform;
        t.SetSiblingIndex(text.GetSiblingIndex() + 1);
        t.anchorMin = text.anchorMin;
        t.anchorMax = text.anchorMax;
        t.pivot = new Vector2(0.5f, 1f);
        t.localScale = new Vector3(Mathf.Sign(text.localScale.x) * Mathf.Abs(text.localScale.y), Mathf.Abs(text.localScale.y), 1f);
        t.anchoredPosition = text.anchoredPosition + new Vector2(0f, -text.rect.height * text.pivot.y * Mathf.Abs(text.localScale.y) - 4f);
        _streakTimerBar = PlaceholderShapes.AddImage(t, "Fill", PlaceholderShapes.Square, StreakColor, Vector2.zero, Vector2.zero);
        RectTransform f = _streakTimerBar.rectTransform;
        f.anchorMin = Vector2.zero;
        f.anchorMax = Vector2.one;
        f.pivot = new Vector2(0f, 0.5f);
        f.offsetMin = f.offsetMax = Vector2.zero;
    }

#if UNITY_EDITOR
    // In the editor, not playing: puts the streak's objects in the scene, if they aren't there yet.
    // True when something was made.
    public bool PlaceStreakObjectsInScene()
    {
        bool made = false;
        CreateStreakTextIfMissing();
        if (StreakText != null && _streakTimerBar == null)
        {
            BuildStreakTimerBar();
            _streakTimerBar.transform.parent.gameObject.SetActive(!StreakTimerAroundDisplay);
            made = true;
        }
        if (_streakSquareSides.Length < 4 || StreakSquareRoot() == null)
        {
            _streakSquareSides = new Image[0];
            BuildStreakSquare();
            made |= _streakSquareSides.Length == 4;
        }
        if (_anyKeyText == null && ScreenLetter != null)
        {
            BuildAnyKeyText();
            made |= _anyKeyText != null;
        }
        Transform background = ScreenLetter != null ? ScreenLetter.canvas.rootCanvas.transform.Find("Background") : null;
        if (StreakBackground == null && background != null && background.TryGetComponent(out Image image))
        {
            StreakBackground = StreakBackground.PlaceInScene(image, ScreenLetter.font);
            made = true;
        }
        if (HoldRing == null && KeyFrame != null)
        {
            HoldRing = MakeHoldRing();
            made |= HoldRing != null;
        }
        if (made) UnityEditor.EditorUtility.SetDirty(this);
        return made;
    }
#endif

    private void EnsureStreakBackground()
    {
        if (StreakBackground != null)
        {
            StreakBackground.Config = StreakBackgroundEffects;
            if (!StreakBackgroundEffectsOn) StreakBackground.gameObject.SetActive(false);
        }
        if (StreakBackground != null || ScreenLetter == null || !StreakBackgroundEffectsOn) return;

        Canvas canvas = ScreenLetter.canvas != null ? ScreenLetter.canvas.rootCanvas : null;
        Transform background = canvas != null ? canvas.transform.Find("Background") : null;
        Image backgroundImage = background != null ? background.GetComponent<Image>() : null;
        if (backgroundImage == null) return;

        StreakBackground = StreakBackground.Create(backgroundImage);
        StreakBackground.Config = StreakBackgroundEffects;
        StreakBackground.Font = ScreenLetter.font;
    }

    // Placeholder label made from a plain TextMeshPro text so no art is needed yet.
    // It sits on the desktop just above the letter window.
    private void EnsureStreakText()
    {
        CreateStreakTextIfMissing();
        if (StreakText == null) return;
        _streakFx = StreakText.GetComponent<StreakTextFx>();
        if (_streakFx == null) _streakFx = StreakText.gameObject.AddComponent<StreakTextFx>();
        _streakFx.Config = StreakTextEffects;
    }

    private void CreateStreakTextIfMissing()
    {
        if (StreakText != null || ScreenLetter == null) return;

        RectTransform window = ScreenLetter.transform.parent as RectTransform;
        if (window == null) return;

        GameObject go = new GameObject("Streak Text (placeholder)", typeof(RectTransform));
        go.transform.SetParent(window.parent, false);
        go.transform.SetSiblingIndex(window.GetSiblingIndex() + 1);

        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = window.anchorMin;
        rt.anchorMax = window.anchorMax;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = window.anchoredPosition
            + new Vector2(0f, window.rect.height * window.localScale.y * (1f - window.pivot.y) + 15f);
        rt.sizeDelta = new Vector2(640f, 70f);

        StreakText = go.AddComponent<TextMeshProUGUI>();
        StreakText.font = ScreenLetter.font;
        StreakText.fontSize = 44;
        StreakText.enableAutoSizing = true;
        StreakText.fontSizeMin = 18;
        StreakText.fontSizeMax = 44;
        StreakText.alignment = TextAlignmentOptions.Center;
        StreakText.raycastTarget = false;
    }

    private void UpdateStreakUI(bool tierUp)
    {
        if (StreakText == null) return;

        StreakText.DOKill(true);
        StreakText.transform.DOKill(true);
        StreakText.alpha = 1f;
        StreakText.color = StreakColor;
        if (_streakFx != null)
        {
            _streakFx.SetStreak(_streak.Count);
            _streakFx.Rainbow = RainbowAfterBestStreak && _streak.Count > _bestBeforeStreak && _bestBeforeStreak >= RainbowBestAtLeast;
        }

        if (_streak.Count == 0)
        {
            StreakText.text = "";
            return;
        }

        string text = $"Streak {_streak.Count}  x{_streak.Multiplier:0.00}";
        if (_streak.IsMaxed) text += " MAX";
        //else text += $"  (next at {_streak.NextTierStreak})";
        StreakText.text = text;

        if (tierUp)
        {
            StreakText.transform.DOPunchScale(Vector3.one * 0.3f, 0.3f);
        }
    }

    private void OnStreakLost()
    {
        if (StreakText == null) return;

        StreakText.DOKill(true);
        StreakText.transform.DOKill(true);
        if (_streakFx != null)
        {
            _streakFx.SetStreak(0);
            _streakFx.Rainbow = false;
        }
        StreakText.text = "Streak lost!";
        StreakText.color = StreakLostColor;
        StreakText.alpha = 1f;
        StreakText.transform.DOShakePosition(0.3f, 10f);
        StreakText.DOFade(0f, 0.6f).SetDelay(0.4f);
    }

    #endregion

    // Helper method to reset resource size after click animation
    private void ResourceScaleBack()
    {
        GameObject resourceObject = Frame.gameObject;
        resourceObject.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
        //Window.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
    }

    public void SpawnDataGainedText(BigDouble dataGained, Transform location)
    {
        if (floatingTextPrefab == null || location == null) return;

        // Instantiate the prefab at the target location's position and rotation
        GameObject spawnedObj = Instantiate(floatingTextPrefab, location.position, Quaternion.identity);

        spawnedObj.transform.SetParent(FloatingTextObject.transform);

        // Setup the floating text data
        FloatingText floatingText = spawnedObj.GetComponent<FloatingText>();
        if (floatingText != null)
        {
            floatingText.Setup(dataGained, Color.green, "+");
        }
    }
}
