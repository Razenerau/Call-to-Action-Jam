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

    [Header("Floating text")]
    public GameObject floatingTextPrefab;
    public GameObject FloatingTextObject;

    [Header("Typing streak")]
    [Tooltip("Optional. Leave empty and a placeholder label is created above the letter display.")]
    public TextMeshProUGUI StreakText;
    public Color StreakColor = new Color(0.22f, 1f, 0f, 1f);
    public Color StreakLostColor = new Color(1f, 0.25f, 0.25f, 1f);
    [Tooltip("Correct-key sound pitch at streak 0 and at the max tier (100).")]
    public float MinCorrectPitch = 1f;
    public float MaxCorrectPitch = 2f;
    [Tooltip("Optional. Leave empty and the placeholder background effects are created on the laptop desktop.")]
    public StreakBackground StreakBackground;
    [Tooltip("The laptop wallpaper changing with each streak tier, the white flash between tiers and the frame bursts.")]
    public bool StreakBackgroundEffectsOn = true;
    public StreakBackground.Settings StreakBackgroundEffects = new StreakBackground.Settings();
    [Tooltip("The streak label's wave and its tier-up copies.")]
    public StreakTextFx.Settings StreakTextEffects = new StreakTextFx.Settings();
    private readonly TypingStreak _streak = new TypingStreak();
    private StreakTextFx _streakFx;

    [Header("Research (Typing Streak and Longer Streak)")]
    [Tooltip("Each Longer Streak level (I to IV) makes the streak timer last this much longer (0.05 = 5%).")]
    public float LongerStreakPerLevel = 0.05f;
    [Tooltip("Longer Streak V: when the timer bar is full, the streak freezes for this many seconds; any key mines data.")]
    public float StreakFreezeSeconds = 15f;
    [Tooltip("...and can freeze again only this many seconds after the last freeze ended.")]
    public float StreakFreezeCooldown = 60f;
    private float _freezeReadyAt;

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
    private const string DefaultTierUpSoundPath = "Assets/SFX/Streak - Tier 1-5.mp3";

    // Fills in the tier sound the first time, so it works without setting anything up.
    private const string DefaultTierDownSoundPath = "Assets/SFX/Timeout Streak.mp3";

    private void OnValidate()
    {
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
        // Enforce the Singleton pattern so there is only ever one GameManager
        if (Instance == null)
        {
            Instance = this;
        }
    }

    // The streak right now (saved with the game).
    public int StreakCount => _streak.Count;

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
        ApplyStreakSettings();
        bool wasFrozen = _streak.Frozen;
        if (_streak.Tick(Time.deltaTime)) OnTierDown();
        if (wasFrozen && !_streak.Frozen) _freezeReadyAt = Time.time + StreakFreezeCooldown;
        UpdateStreakTimerBar();
    }

    // Every key typed on the in-game keyboard, right or wrong (the developer panel listens for its code).
    public static event System.Action<string> KeyTyped;

    public void OnKeyClick(string Letter)
    {
        KeyTyped?.Invoke(Letter);
        ApplyStreakSettings();
        // While the streak is frozen (Longer Streak V) any key counts as the right one.
        if (Letter == TargetLetter || _streak.Frozen)
        {
            bool tierUp = _streak.RegisterCorrect();
            if (CanFreeze && !_streak.Frozen && _streak.Count > 0 && _streak.TimeFraction >= 0.999f && Time.time >= _freezeReadyAt)
                _streak.Freeze(StreakFreezeSeconds);
            BigDouble gained = OnCorrectClicked();
            StartCoroutine(CorrectLetter());
            SoundManager.PlaySound(SoundType.CORRECT, 1f, CorrectPitch());
            SpawnDataGainedText(gained, KeyFrame.transform);
            UpdateStreakUI(tierUp);
            if (tierUp) OnTierUp();
            if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
        }
        else
        {
            StartCoroutine(WrongLetter());
            SoundManager.PlaySound(SoundType.WRONG);
            if (_streak.RegisterWrong() > 0) OnStreakLost();
            if (StreakBackground != null) StreakBackground.SetTier(_streak.TierIndex);
        }

        ChooseLetter();
    }

    // Current typing streak multiplier (1 when there is no streak).
    public double StreakMultiplier => _streak.Multiplier;

    private void ChooseLetter()
    {
        int rand = Random.Range(0, Letters.Length);
        TargetLetter = Letters[rand];

        UpdateUI(rand);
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
    public BigDouble OnCorrectClicked()
    {
        BigDouble gained = GameManager.instance.IncreaseCount(_streak.Multiplier);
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
        if (StreakText == null) return;
        if (_streakTimerBar == null) BuildStreakTimerBar();
        bool show = _streak.Count > 0 && ShowStreakTimerBar;
        GameObject track2 = _streakTimerBar.transform.parent.gameObject;
        if (track2.activeSelf != show) track2.SetActive(show);
        if (!show) return;
        float fraction = Mathf.Clamp01(_streak.TimeFraction);
        _streakTimerBar.rectTransform.localScale = new Vector3(fraction, 1f, 1f);
        // Frozen (Longer Streak V): the bar glows in rainbow colors.
        _streakTimerBar.color = _streak.Frozen ? Color.HSVToRGB(Mathf.Repeat(Time.unscaledTime * 0.8f, 1f), 0.8f, 1f)
                              : fraction < 0.3f ? StreakLostColor : StreakColor;
    }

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
            made = true;
        }
        Transform background = ScreenLetter != null ? ScreenLetter.canvas.rootCanvas.transform.Find("Background") : null;
        if (StreakBackground == null && background != null && background.TryGetComponent(out Image image))
        {
            StreakBackground = StreakBackground.PlaceInScene(image, ScreenLetter.font);
            made = true;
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
        if (_streakFx != null) _streakFx.SetStreak(_streak.Count);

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
        if (_streakFx != null) _streakFx.SetStreak(0);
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
