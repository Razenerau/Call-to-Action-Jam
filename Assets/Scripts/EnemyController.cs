using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EnemyController : MonoBehaviour
{
    public List<GameObject> EnemyList;
    public Transform ActiveEnemies;
    public Transform InactiveEnemies;
    public Transform Blood;
    public static EnemyController Instance;
    public BigDouble ReductionRate;
    public BigDouble EachEnemyRate;
    public GameObject BloodSplashPrefab;
    public int SpawnRate = 6;
    public List<Sprite> EnemySprites;
    public List<string> EnemyTexts;

    //floating text
    public GameObject FloatingTextPreFab;
    public GameObject FloatingTextParent;

    [Header("Killing NPCs")]
    [Tooltip("Killing an NPC gives back the data it stole times this. Special events can raise it.")]
    public float KillRefundMultiplier = 1.1f;
    [Tooltip("Off by default: NPCs are killed by drag and drop. Rare events can turn tap-to-kill on.")]
    [SerializeField] private bool _clickToKillEnabled = false;
    public Color RefundTextColor = new Color(0.22f, 1f, 0f, 1f);

    [Header("Protests (humans stealing data in the city)")]
    [Tooltip("On: a protest every few minutes (the two numbers below), so the player visits the city about once " +
             "every 3 to 5 minutes. Off: the old random rolls every Spawn Interval seconds, with Spawn Rate.")]
    public bool UseProtestClock = true;
    [Tooltip("Seconds from one protest to the next, picked at random between the two.")]
    public float MinSecondsBetweenProtests = 180f;
    public float MaxSecondsBetweenProtests = 300f;
    [Tooltip("The clock to the next protest only runs while fewer protests are going on than the city allows " +
             "(1 at first, more as areas unlock: CityManager's Areas Per Extra Protest).")]
    public bool WaitForProtestToEnd = true;
    [Tooltip("At most this share of the player's data can be stolen per second by everyone protesting together.")]
    [Range(0f, 1f)] public float ProtestMaxStolenSharePerSecond = 0.25f;
    [Tooltip("The same cap during the uprising at the end, when every human left protests at once.")]
    [Range(0f, 1f)] public float UprisingMaxStolenSharePerSecond = 0.02f;
    [Tooltip("Old rolls only: seconds between protest rolls. Each roll starts a protest with a chance that follows SpawnRate.")]
    public float SpawnInterval = 1f;
    [Tooltip("Each protester steals this share of the player's data per second.")]
    public float StealPerSecond = 0.02f;
    [Tooltip("After the \"Welcome back\" window is closed (or after loading a save, when there's no window), protesters don't steal for this many seconds...")]
    public float WelcomeBackGraceSeconds = 20f;
    [Tooltip("...and then their stealing builds up from nothing to full strength over this many seconds.")]
    public float WelcomeBackRampSeconds = 10f;
    [Tooltip("No new protest starts while this many humans or more are protesting.")]
    public int MaxProtesters = 5;
    [Tooltip("Every kill also gives this many seconds of passive data (times the kill data boost).")]
    public float KillRewardSeconds = 3f;

    [System.Serializable]
    public class DroneLevelProtests
    {
        public string Name;
        [Tooltip("Humans per protest, picked at random between the two.")]
        public int MinPeople = 1, MaxPeople = 1;
        [Tooltip("How far apart (meters) the humans of one protest stand. Small: a tight group; big: scattered.")]
        public float Spread = 12f;
        [Tooltip("Minutes from one protest to the next, picked at random between the two.")]
        public float MinMinutes = 2f, MaxMinutes = 4f;
        [Tooltip("At most this many protests at once.")]
        public int MaxAtOnce = 2;
    }

    [Header("Protests with the research tree (by Deploy Drones level)")]
    [Tooltip("With the research tree in the scene these replace the protest clock, sizes and limits above. " +
             "The first entry is for Deploy Drones II (or Deploy Drones I plus CityManager's Protests Start After Bytes), then III, IV and V.")]
    public DroneLevelProtests[] ProtestsByDronesLevel =
    {
        new DroneLevelProtests { Name = "Deploy Drones II", MinPeople = 1, MaxPeople = 1, Spread = 12f, MinMinutes = 2f, MaxMinutes = 4f, MaxAtOnce = 2 },
        new DroneLevelProtests { Name = "Deploy Drones III", MinPeople = 1, MaxPeople = 3, Spread = 12f, MinMinutes = 1.5f, MaxMinutes = 3f, MaxAtOnce = 2 },
        new DroneLevelProtests { Name = "Deploy Drones IV", MinPeople = 1, MaxPeople = 4, Spread = 8f, MinMinutes = 1f, MaxMinutes = 3f, MaxAtOnce = 3 },
        new DroneLevelProtests { Name = "Deploy Drones V", MinPeople = 1, MaxPeople = 6, Spread = 8f, MinMinutes = 0.75f, MaxMinutes = 2f, MaxAtOnce = 4 },
    };
    [Tooltip("The first protest: this many humans...")]
    public int FirstProtestPeople = 2;
    [Tooltip("...this far (meters) from the first pigeon placed, picked at random between the two.")]
    public float FirstProtestNearest = 10f, FirstProtestFarthest = 25f;

    // The protest settings for the Deploy Drones level done now, or null without a research tree.
    public DroneLevelProtests CurrentDroneProtests
    {
        get
        {
            if (ResearchTree.Instance == null || ProtestsByDronesLevel == null || ProtestsByDronesLevel.Length == 0) return null;
            int level = ResearchTree.Level(ResearchEffect.DeployDrones);
            return ProtestsByDronesLevel[Mathf.Clamp(level - 2, 0, ProtestsByDronesLevel.Length - 1)];
        }
    }

    [Header("Dragging")]
    [Tooltip("The arrow that holds an NPC while you drag it (Sprites/Drag Cursor). Filled in by itself in the editor.")]
    public Sprite DragCursor;

    public static event System.Action ProtestStarted;
    // Data taken by protesters in one tick (for the counter shake and the falling numbers).
    public static event System.Action<BigDouble> DataStolen;

    private float _spawnTimer;
    private float _nextProtest = -1f;

    public Sprite DragCursorSprite
    {
        get
        {
#if UNITY_EDITOR
            if (DragCursor == null) DragCursor = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(DragCursorPath);
#endif
            return DragCursor;
        }
    }

    private const string DragCursorPath = "Assets/Sprites/Drag Cursor.png";

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Picks the sprite up by itself, so it's saved with the scene the next time the scene is saved.
        if (DragCursor == null) DragCursor = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>(DragCursorPath);
    }
#endif

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        ReductionRate = 0;
        Boosts.Clear();
        SetupNpcs();

        // The city: humans live there, and that's where protests happen.
        CityManager.Ensure(gameObject);
    }

    private void Start()
    {
        // NPCs and kill spots now only exist in the city view, so the clicker screen is left clear.
        foreach (KillZone zone in FindObjectsOfType<KillZone>())
        {
            if (zone.Group == 0) zone.gameObject.SetActive(false);
        }
    }

    // Adds drag-and-drop killing to every NPC and turns off the old tap-to-kill button.
    private void SetupNpcs()
    {
        List<Transform> npcs = new List<Transform>();
        foreach (GameObject enemy in EnemyList) if (enemy != null) npcs.Add(enemy.transform);
        foreach (Transform child in ActiveEnemies) if (!npcs.Contains(child)) npcs.Add(child);
        foreach (Transform child in InactiveEnemies) if (!npcs.Contains(child)) npcs.Add(child);

        foreach (Transform npc in npcs)
        {
            NpcDragKill drag = npc.GetComponent<NpcDragKill>();
            if (drag == null) drag = npc.gameObject.AddComponent<NpcDragKill>();
            drag.Init();
            drag.ResetForSpawn();
            // The clicker screen has no NPCs any more: they protest in the city instead.
            npc.SetParent(InactiveEnemies);
            npc.gameObject.SetActive(false);
        }

        SetClickToKill(_clickToKillEnabled);
    }

    public bool ClickToKillEnabled => _clickToKillEnabled;

    // For future special events: lets the player kill NPCs with a single tap again.
    public void SetClickToKill(bool enabled)
    {
        _clickToKillEnabled = enabled;
        foreach (Transform parent in new[] { ActiveEnemies, InactiveEnemies })
        {
            foreach (Transform npc in parent)
            {
                Button button = npc.GetComponent<Button>();
                if (button != null) button.enabled = enabled;
            }
        }
    }
    // The protest clock. Called every frame by the city (CityRunner), which keeps running while the upgrade
    // menus are open: this object sits under MainGame, which those menus switch off.
    public void Tick(float dt)
    {
        if (!SceneTimer.timerIsRunning) return;
        // Protest rounds keep their own clock (ProtestRound).
        if (ProtestRound.ReplacesCity) return;
        if (UseProtestClock)
        {
            // Counts down only once the city is open to the player, and (by default) while nobody protests.
            CityManager city = CityManager.Instance;
            if (city == null || !city.ProtestsAllowed || city.View == null || city.View.Street == null) return;
            if (_nextProtest < 0f) _nextProtest = NextProtestWait();
            DroneLevelProtests drones = CurrentDroneProtests;
            int maxAtOnce = drones != null ? Mathf.Max(1, drones.MaxAtOnce) : city.MaxProtestsAtOnce;
            if ((WaitForProtestToEnd || drones != null) && city.View.Street.ActiveProtestGroups >= maxAtOnce) return;
            _nextProtest -= dt;
            if (_nextProtest > 0f) return;
            _nextProtest = NextProtestWait();
            StartProtest();
            return;
        }
        _spawnTimer += dt;
        if (_spawnTimer < SpawnInterval) return;
        _spawnTimer = 0f;
        SpawnEnemy();
    }

    private float NextProtestWait()
    {
        DroneLevelProtests drones = CurrentDroneProtests;
        if (drones != null) return 60f * Random.Range(drones.MinMinutes, Mathf.Max(drones.MinMinutes, drones.MaxMinutes));
        return Random.Range(MinSecondsBetweenProtests, Mathf.Max(MinSecondsBetweenProtests, MaxSecondsBetweenProtests));
    }

    // Only when the city isn't there to drive the clock.
    private void Update()
    {
        if (!CityRunner.Running) Tick(Time.deltaTime);
    }

    // Rolls for a new protest: a group of humans of an unlocked district start stealing data together.
    public void SpawnEnemy()
    {
        if (!SceneTimer.timerIsRunning) return;
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || !city.CityAvailable || city.View == null || city.View.Street == null) return;
        StreetView street = city.View.Street;
        if (street.ProtesterCount >= MaxProtesters) return;

        if (Random.Range(0, 101) >= SpawnRate)
        {
            if (SpawnRate > 15) SpawnRate = Random.Range(4, 8);
            else if (4 <= Random.Range(0, 101)) SpawnRate++;
            return;
        }
        StartProtest();
    }

    // The end of a map: every human still alive, in every area, protests at once. Returns how many.
    public int StartUprising()
    {
        if (ProtestRound.ReplacesCity) return 0;
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || city.View == null || city.View.Street == null) return 0;
        int joined = 0;
        for (int d = 0; d < city.Model.Districts.Count; d++)
        {
            CityDistrict district = city.Model.Districts[d];
            if (district.Unlocked && district.InCity > 0) joined += city.View.Street.StartGroupProtest(d, district.InCity);
        }
        if (joined > 0) ProtestStarted?.Invoke();
        return joined;
    }

    // Starts a protest now: a group of humans of an unlocked district start stealing data together.
    public void StartProtest()
    {
        if (!SceneTimer.timerIsRunning) return;
        if (ProtestRound.ReplacesCity)
        {
            // With protest rounds: a round breaks out instead.
            if (ProtestRound.Instance != null) ProtestRound.Instance.StartSoon();
            return;
        }
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || !city.CityAvailable || city.View == null || city.View.Street == null) return;
        StreetView street = city.View.Street;
        DroneLevelProtests drones = CurrentDroneProtests;
        int cap = drones != null ? Mathf.Max(MaxProtesters, drones.MaxAtOnce * drones.MaxPeople) : MaxProtesters;
        if (street.ProtesterCount >= cap) return;

        int district = city.Model.PickBusyDistrict();
        if (district < 0) return;
        if (drones != null)
        {
            // With the research tree: sizes and spread by Deploy Drones level.
            int people = Random.Range(Mathf.Max(1, drones.MinPeople), Mathf.Max(drones.MinPeople, drones.MaxPeople) + 1);
            if (street.StartGroupProtest(district, people, drones.Spread) > 0) ProtestStarted?.Invoke();
            return;
        }
        // A group: bigger with every area unlocked (CityManager's protest sizes).
        if (street.StartGroupProtest(district, city.ProtestSize) > 0) ProtestStarted?.Invoke();
    }

    // A group of humans from one district start protesting together, right next to each other
    // (the first protest after buying Key Loggers). Returns how many joined.
    public int StartGroupProtest(int district, int count)
    {
        if (ProtestRound.ReplacesCity)
            return ProtestRound.Instance != null && ProtestRound.Instance.StartSoon(district) ? count : 0;
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || city.View == null || city.View.Street == null) return 0;
        int joined = city.View.Street.StartGroupProtest(district, count);
        if (joined > 0) ProtestStarted?.Invoke();
        return joined;
    }

    // The first protest with the research tree: a few humans a little way from the first pigeon placed.
    // Returns how many joined (0 when no spot was found).
    public int StartFirstProtestNear(Vector2 pigeon)
    {
        if (ProtestRound.ReplacesCity) return 0;
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || city.View == null || city.View.Street == null) return 0;
        int joined = city.View.Street.StartProtestNear(pigeon, FirstProtestNearest, FirstProtestFarthest, Mathf.Max(1, FirstProtestPeople), 3f);
        if (joined > 0) ProtestStarted?.Invoke();
        return joined;
    }

    // What a kill pays: the data the human stole back with a bonus, plus a few seconds of passive data,
    // all times the kill data boost and the chain kill bonus. Returns the amount given.
    public BigDouble RewardKill(BigDouble stolen, double chainBonus = 1.0)
    {
        if (GameManager.instance == null) return 0;
        BigDouble reward = (stolen * KillRefundMultiplier + GameManager.instance.CurrentResourcePerSecond * KillRewardSeconds) * Boosts.Kill * Boosts.Captcha * chainBonus;
        if (reward > 0) GameManager.instance.RecoverStolenData(stolen, reward);
        return reward;
    }

    // Kept with this exact signature: the NPC buttons in the Main scene call it from the Inspector.
    public void OnEnemyKilled(GameObject killedEnemy)
    {
        OnEnemyKilled(killedEnemy, false);
    }

    // effectsPlayed is true when the kill animation already played the death sound (and blood, if any)
    // at the moment of death, see PlayDeathEffects.
    public void OnEnemyKilled(GameObject killedEnemy, bool effectsPlayed)
    {
        Vector3 killPosition = killedEnemy.transform.position;

        // Give back what this NPC stole, with the kill bonus.
        NpcDragKill drag = killedEnemy.GetComponent<NpcDragKill>();
        if (drag != null)
        {
            BigDouble refund = RewardKill(drag.Stolen);
            if (refund > 0) SpawnFloatingText(killPosition, refund, RefundTextColor, "+");
            // It was one of the city's humans: one fewer in its district.
            if (drag.District >= 0 && CityManager.Instance != null) CityManager.Instance.Model.Kill(drag.District, true);
            else GameStats.Killed(true);
            drag.District = -1;
            drag.ResetForPool();
        }

        killedEnemy.transform.SetParent(InactiveEnemies);
        killedEnemy.SetActive(false);

        if (!effectsPlayed) PlayDeathEffects(killPosition, true);
    }

    // The death sound, plus a blood splash for kills that leave blood. Kill animations call this
    // right at the moment of death (the shot, the explosion, the car hit, the lid closing...).
    public void PlayDeathEffects(Vector3 worldPosition, bool blood)
    {
        SoundManager.PlaySound(SoundType.DEATH);
        if (blood) SpawnBlood(worldPosition);
    }

    // Spawns a blood splash at a world position, e.g. right when a gun fires or a car hits.
    public void SpawnBlood(Vector3 worldPosition)
    {
        if (BloodSplashPrefab == null || Blood == null) return;
        StartCoroutine(BloodSplash(worldPosition));
    }

    // Every protester steals 2% of the player's data per second, whether the city view is open or not
    // (protesters being carried to a kill spot don't steal, and nobody steals while "Welcome back" is open).
    void FixedUpdate()
    {
        if (!CityRunner.Running) FixedTick(Time.fixedDeltaTime);
    }

    public void FixedTick(float dt)
    {
        CityManager city = CityManager.Instance;
        StreetView street = city != null && city.View != null ? city.View.Street : null;
        // Nobody steals while the player is still reading the "Welcome back" window after a load.
        // With protest rounds the protesters steal in the round (ProtestRound), not in the streets.
        if (ProtestRound.ReplacesCity || street == null || GameManager.instance == null || !SceneTimer.timerIsRunning || city.View.HoldsStealing)
        {
            ReductionRate = 0;
            return;
        }

        // Each protester steals StealPerSecond of the data, but all of them together no more than the cap
        // (a lower one during the uprising).
        // Right after "Welcome back": a break, then a build-up to full strength.
        float strength = WelcomeBackStrength(city.View.SecondsSinceWelcomeClosed);
        if (strength <= 0f)
        {
            ReductionRate = 0;
            return;
        }
        int protesters = Mathf.Max(1, street.ProtesterCount);
        float cap = city.UprisingActive ? UprisingMaxStolenSharePerSecond : ProtestMaxStolenSharePerSecond;
        EachEnemyRate = GameManager.instance.CurrentResourceCount * Mathf.Min(StealPerSecond, cap / protesters) * strength;
        BigDouble stolenPerEnemy = EachEnemyRate * dt;
        int stealing = street.Steal(stolenPerEnemy);
        ReductionRate = stolenPerEnemy * stealing;
        if (stealing > 0)
        {
            GameManager.instance.CurrentResourceCount -= ReductionRate;
            GameManager.instance.RefreshResourceUI();
            DataStolen?.Invoke(ReductionRate);
        }
    }

    // How strongly protesters steal, from 0 to 1, given the seconds since "Welcome back" was closed
    // (negative when it wasn't shown this session).
    private float WelcomeBackStrength(float secondsSinceClosed)
    {
        if (secondsSinceClosed < 0f) return 1f;
        float t = secondsSinceClosed - WelcomeBackGraceSeconds;
        if (t < 0f) return 0f;
        return WelcomeBackRampSeconds > 0f ? Mathf.Clamp01(t / WelcomeBackRampSeconds) : 1f;
    }

    private IEnumerator BloodSplash(Vector3 pos)
    {
        GameObject bs = Instantiate(BloodSplashPrefab, pos, Quaternion.identity);
        bs.transform.position = pos;
        bs.transform.SetParent(Blood.transform);
        yield return new WaitForSeconds(2);
        Destroy(bs);
    }

    public void SpawnFloatingText(Vector3 position, BigDouble amount, Color color, string prefix, Transform parent = null)
    {
        if (parent == null && FloatingTextParent != null) parent = FloatingTextParent.transform;
        if (FloatingTextPreFab == null || parent == null) return;
        GameObject ft = Instantiate(FloatingTextPreFab, position, Quaternion.identity);
        ft.transform.SetParent(parent, true);
        ft.transform.position = position;
        ft.GetComponent<FloatingText>().Setup(amount, color, prefix);
    }
}
