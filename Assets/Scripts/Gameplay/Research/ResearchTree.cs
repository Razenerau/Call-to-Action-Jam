using System;
using System.Collections.Generic;
using BreakInfinity;
using UnityEngine;

// The research tree's rules and progress (see "Research Tree" in the planner doc). Sits on the "Research"
// object in the scene, which stays switched on; its screen (ResearchScreen) is a child that opens and closes.
//
// The tree opens once Phishing reaches level 3. The player picks one item at a time. Nothing is spent: every
// bit of data mined from then on (typing, passive income, kill bonuses, and what was mined while the game was
// closed) goes into that item's bar until it reaches the item's Data Needed. Picking another item pauses the
// first one, which keeps its progress.
//
// The protest round upgrades are paid with protesters killed instead: every protester killed in a round adds
// one to spend, and researching one of them spends its Kills Needed at once (the kill totals for the stats and
// the leaderboard never go down).
public class ResearchTree : MonoBehaviour
{
    public static ResearchTree Instance { get; private set; }

    [Header("Opening the tree")]
    [Tooltip("The upgrade (its Title) that opens the research tree...")]
    public string UnlockUpgradeTitle = "Phishing";
    [Tooltip("...once it reaches this level.")]
    public int UnlockLevel = 3;

    [Header("Items")]
    [Tooltip("Every item of the tree. Made by AI Takeover > Make research tree (Assets/Research/Items).")]
    public ResearchItem[] Items = new ResearchItem[0];
    [Tooltip("Names and pictures show for the items that can be researched now and this many steps further. " +
             "The rest show \"???\".")]
    public int RevealSteps = 1;
    [Tooltip("Data mined while the game was closed also fills the bar of the item being researched.")]
    public bool CountMiningWhileAway = true;

    [Header("Pigeons")]
    [Tooltip("Pigeons per populated district in all: what the Deploy Drones items give plus the bonus boxes.")]
    public float PigeonsPerDistrict = 3f;
    [Tooltip("How far (meters) a placed pigeon spots protests, by Deploy Drones level: the first entry is for none " +
             "done, the second for Deploy Drones I, then II, III, IV and V.")]
    public float[] SpotRadiusByDronesLevel = { 0f, 15f, 25f, 35f, 50f, 50f };
    // Settings that changed after the scene was saved are brought up to date once (see UpgradeSettings).
    [SerializeField, HideInInspector] private int _settingsVersion;
    [Tooltip("Protests this close to you (meters) show on the maps too.")]
    public float PlayerSpotRadius = 50f;
    [Tooltip("On: pigeons go in open areas and in locked areas right next to one. Off: open areas only.")]
    public bool PlaceNextToOpenAreas = true;
    [Tooltip("On: the first pigeon can only go in an open area (the first protest starts near it, on an open area's pavement). " +
             "Later pigeons follow Place Next To Open Areas.")]
    public bool FirstPigeonInOpenArea = true;
    [Tooltip("On: the first pigeon can go anywhere, and its area becomes the one open area (you're moved there). " +
             "Games that already have several areas open keep them. Off: First Pigeon In Open Area decides.")]
    public bool FirstPigeonOpensItsArea = true;
    [Tooltip("An area opens only once a pigeon is placed in it and its data amount is mined (the first area is open " +
             "for free). Off: areas open with data alone.")]
    public bool AreasNeedAPigeon = true;
    [Tooltip("When Deploy Drones I is done, the city and its big map open so the first pigeon can be placed.")]
    public bool OpenMapForFirstPigeon = true;
    [Tooltip("Optional picture for placed pigeons on the big map. Empty: the placeholder pigeon.")]
    public Sprite PlacedPigeonIcon;
    [Tooltip("Data per second each placed pigeon mines (bytes).")]
    public double PigeonBytesPerSecond = 1;
    [Tooltip("Size of a placed pigeon on the big map (canvas units). Small enough for its spotting circle to show around it.")]
    public float PlacedPigeonIconSize = 22f;
    public Color SpotAreaColor = new Color(0.3f, 0.85f, 1f, 0.18f);

    [Header("Takeover III")]
    [Tooltip("How many humans one pick-up lifts at most (the one you grab included).")]
    public int CarryAtOnce = 3;
    [Tooltip("Others standing this close (meters) to the one you grab come along.")]
    public float CarryRadius = 3f;

    // Something changed: an item was picked, finished, or the tree opened.
    public static event Action Changed;
    public static event Action<ResearchItem> Completed;

    private readonly HashSet<string> _done = new HashSet<string>();
    private readonly Dictionary<string, BigDouble> _progress = new Dictionary<string, BigDouble>();
    private bool _unlocked;
    private bool _started;
    private BigDouble _lastTotal;

    public ResearchItem Active { get; private set; }

    // Protesters killed in protest rounds, and how many of them research has spent.
    public int KillsEarned { get; private set; }
    public int KillsSpent { get; private set; }
    public int KillsToSpend => Mathf.Max(0, KillsEarned - KillsSpent);
    // Every protester killed in protest rounds this run, counted or not (for the ending's stats).
    public int KillsMade { get; private set; }

    [Tooltip("On: a kill only counts toward the protest upgrades while one is open (the one before it is done), and " +
             "only up to the most an open one costs. Kills made while every protest upgrade is locked, or while the " +
             "open ones are already paid for and not clicked yet, don't count: the player has to research the one " +
             "before first. Off: every kill is kept to spend later.")]
    public bool KillsOnlyForOpenUpgrades = true;

    // The most kills that can be kept now: what the dearest open protest upgrade costs (0: none is open).
    public int KillRoom
    {
        get
        {
            int most = 0;
            foreach (ResearchItem item in Items)
                if (item != null && item.PaidWithKills && CanResearch(item)) most = Mathf.Max(most, item.KillsNeeded);
            return most;
        }
    }

    public void AddKill()
    {
        KillsMade++;
        if (!KillsOnlyForOpenUpgrades || KillsToSpend < KillRoom) KillsEarned++;
        Changed?.Invoke();
    }

    public bool CanAfford(ResearchItem item) => item != null && (!item.PaidWithKills || KillsToSpend >= item.KillsNeeded);

    // Something to pick for the data bar (not the items bought with kills).
    public bool CanMine(ResearchItem item) => CanResearch(item) && !item.PaidWithKills;

    // An item paid with kills that can be bought now.
    public bool CanBuyWithKills(ResearchItem item) => item != null && item.PaidWithKills && CanResearch(item) && CanAfford(item);

    // Pigeons placed on the map of the current city (meters). A new city starts with none placed.
    public readonly List<Vector2> PlacedPigeons = new List<Vector2>();
    private string _pigeonCity = "";
    public static event Action<Vector2> PigeonPlaced;

    // True from the moment research unlocks in a new game until the Research screen has opened for it.
    public bool JustUnlocked { get; set; }

    // After a prestige (the next city), protests and the kill upgrades are there from the start, so the Research
    // button is too (Game Prestige > Protests From Start / Kill Upgrades From Start).
    private static bool OpenFromPrestige => GamePrestige.ProtestsFromStartNow || GamePrestige.KillUpgradesOpenNow;

    public bool Unlocked
    {
        get
        {
            if (_unlocked) return true;
            if (OpenFromPrestige) return true;
            if (GameManager.instance == null) return false;
            foreach (var (_, upgrade) in GameManager.instance.AllUpgrades())
                if (string.Equals(upgrade.Title?.Trim(), UnlockUpgradeTitle?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    upgrade.Level >= UnlockLevel)
                    return true;
            return false;
        }
    }

    #region What the game asks

    // The highest level done of this kind (0: none), e.g. Level(ResearchEffect.TypingStreak) == 3 after
    // Typing Streak III. Without a research tree in the scene every feature counts as fully researched.
    public static int Level(ResearchEffect effect)
    {
        if (Instance == null) return int.MaxValue;
        int level = 0;
        foreach (ResearchItem item in Instance.Items)
            if (item != null && item.Effect == effect && Instance.IsDone(item)) level = Mathf.Max(level, item.Level);
        return level;
    }

    public static bool Has(ResearchEffect effect, int level = 1) => Level(effect) >= level;

    // Like Level, but 0 without a research tree in the scene (protest upgrades aren't free then).
    public static int BoughtLevel(ResearchEffect effect) => Instance == null ? 0 : Level(effect);

    // The level of this kind done in a save, before the tree has loaded it (offline earnings are worked out
    // first thing). -1 when there's no research tree in the scene.
    public static int SavedLevel(SaveData data, ResearchEffect effect)
    {
        ResearchTree tree = Instance != null ? Instance : FindObjectOfType<ResearchTree>(true);
        if (tree == null) return -1;
        var done = new HashSet<string>();
        if (data != null && data.HasResearch)
            foreach (ResearchSave r in data.Research) { if (r.Done) done.Add(r.Id); }
        int level = 0;
        foreach (ResearchItem item in tree.Items)
            if (item != null && item.Effect == effect && done.Contains(item.Id)) level = Mathf.Max(level, item.Level);
        return level;
    }

    public bool IsDone(ResearchItem item) => item != null && _done.Contains(item.Id);

    public bool PrerequisitesDone(ResearchItem item)
    {
        if (item == null) return false;
        // After Takeover (a new city) the protest upgrades are open from the start: only the protest upgrades
        // before them count, not the data research (Deploy Drones I).
        bool killsOnly = item.PaidWithKills && GamePrestige.KillUpgradesOpenNow;
        foreach (ResearchItem p in item.Prerequisites)
            if (p != null && !IsDone(p) && (!killsOnly || p.PaidWithKills)) return false;
        return true;
    }

    public bool CanResearch(ResearchItem item) => Unlocked && item != null && !IsDone(item) && PrerequisitesDone(item);

    // How many steps it is from something that can be researched now (0: it can be, or is done).
    public int StepsAway(ResearchItem item) => StepsAway(item, 0);

    private int StepsAway(ResearchItem item, int depth)
    {
        if (item == null || depth > 50) return 99;
        if (IsDone(item) || PrerequisitesDone(item)) return 0;
        int most = 0;
        foreach (ResearchItem p in item.Prerequisites)
            if (p != null && !IsDone(p)) most = Mathf.Max(most, StepsAway(p, depth + 1) + 1);
        return most;
    }

    public bool IsRevealed(ResearchItem item) => Unlocked && StepsAway(item) <= RevealSteps;

    public BigDouble Progress(ResearchItem item)
    {
        if (item == null) return 0;
        if (item.PaidWithKills) return IsDone(item) ? item.KillsNeeded : Mathf.Min(KillsToSpend, item.KillsNeeded);
        if (IsDone(item)) return item.DataNeeded;
        return _progress.TryGetValue(item.Id, out BigDouble p) ? p : 0;
    }

    public float Fraction(ResearchItem item)
    {
        if (item == null) return 0f;
        if (IsDone(item)) return 1f;
        if (item.PaidWithKills) return item.KillsNeeded <= 0 ? 1f : Mathf.Clamp01(KillsToSpend / (float)item.KillsNeeded);
        BigDouble need = item.DataNeeded;
        if (need <= 0) return 0f;
        return Mathf.Clamp01((float)(Progress(item) / need).ToDouble());
    }

    // Pigeons from the Deploy Drones items done so far plus the bonus boxes of the items done so far.
    public int PigeonsEarned
    {
        get
        {
            int n = 0;
            foreach (ResearchItem item in Items)
                if (item != null && IsDone(item)) n += item.Pigeons + BonusPigeons(item);
            return n + DevExtraPigeons;
        }
    }

    // The bonus pigeons of one item: 3 per populated district in all, minus what Deploy Drones gives, split
    // over the items by their Bonus Pigeon Weight (the biggest remainders get the leftover ones).
    public int BonusPigeons(ResearchItem item)
    {
        if (item == null || item.BonusPigeonWeight <= 0f) return 0;
        Dictionary<string, int> split = BonusSplit();
        return split.TryGetValue(item.Id, out int n) ? n : 0;
    }

    private Dictionary<string, int> _split;
    private int _splitDistricts = -1;

    private Dictionary<string, int> BonusSplit()
    {
        int districts = PopulatedDistricts();
        if (_split != null && districts == _splitDistricts) return _split;
        _splitDistricts = districts;
        _split = new Dictionary<string, int>();
        int given = 0;
        float weights = 0f;
        foreach (ResearchItem item in Items)
        {
            if (item == null) continue;
            given += item.Pigeons;
            weights += Mathf.Max(0f, item.BonusPigeonWeight);
        }
        int total = Mathf.Max(0, Mathf.RoundToInt(districts * PigeonsPerDistrict) - given);
        if (total == 0 || weights <= 0f) return _split;
        var rest = new List<(string id, float frac)>();
        int handed = 0;
        foreach (ResearchItem item in Items)
        {
            if (item == null || item.BonusPigeonWeight <= 0f) continue;
            float share = total * item.BonusPigeonWeight / weights;
            int whole = Mathf.FloorToInt(share);
            _split[item.Id] = whole;
            handed += whole;
            rest.Add((item.Id, share - whole));
        }
        rest.Sort((a, b) => b.frac.CompareTo(a.frac));
        for (int i = 0; i < rest.Count && handed < total; i++, handed++) _split[rest[i].id]++;
        return _split;
    }

    // Districts with humans in the city now (before the city is loaded: an estimate of 8).
    private static int PopulatedDistricts()
    {
        CityManager city = CityManager.Instance;
        if (city == null || city.Model == null) return 8;
        int n = 0;
        foreach (CityDistrict d in city.Model.Districts) if (d.Population > 0) n++;
        return Mathf.Max(1, n);
    }

    // All the pigeons this city can have: what every Deploy Drones item and bonus box gives.
    public int PigeonsTotal
    {
        get
        {
            int n = 0;
            foreach (ResearchItem item in Items)
                if (item != null) n += item.Pigeons + BonusPigeons(item);
            return n;
        }
    }

    // Pigeons earned but not placed on this city's map yet.
    public int PigeonsToPlace
    {
        get
        {
            SyncPigeonCity();
            return Mathf.Max(0, PigeonsEarned - PlacedPigeons.Count);
        }
    }

    // A pigeon is placed in this district of the current city.
    public bool HasPigeonIn(int district)
    {
        CityManager city = CityManager.Instance;
        if (city == null || city.Street == null) return false;
        SyncPigeonCity();
        foreach (Vector2 p in PlacedPigeons)
            if (city.Street.DistrictAt(p.x, p.y) == district) return true;
        return false;
    }

    public void PlacePigeon(Vector2 meters)
    {
        if (PigeonsToPlace <= 0) return;
        PlacedPigeons.Add(meters);
        UpdatePigeonIncome();
        PigeonPlaced?.Invoke(meters);
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    // Pigeon income is always the active pigeons times Pigeon Bytes Per Second.
    public void UpdatePigeonIncome()
    {
        if (GameManager.instance != null) GameManager.instance.SetPigeonIncome(PlacedPigeons.Count * PigeonBytesPerSecond);
    }

    // How far placed pigeons spot protests now.
    public float SpotRadius
    {
        get
        {
            if (SpotRadiusByDronesLevel == null || SpotRadiusByDronesLevel.Length == 0) return 0f;
            int level = Mathf.Clamp(Level(ResearchEffect.DeployDrones), 0, SpotRadiusByDronesLevel.Length - 1);
            return SpotRadiusByDronesLevel[level];
        }
    }

    // Whether a protest at this spot shows on the maps: close to you or to a placed pigeon. Without a research
    // tree in the scene every protest shows.
    public static bool Spotted(Vector2 at, Vector2 player)
    {
        ResearchTree tree = Instance;
        if (tree == null) return true;
        if ((at - player).sqrMagnitude <= tree.PlayerSpotRadius * tree.PlayerSpotRadius) return true;
        float r = tree.SpotRadius;
        if (r <= 0f) return false;
        tree.SyncPigeonCity();
        foreach (Vector2 p in tree.PlacedPigeons) if ((at - p).sqrMagnitude <= r * r) return true;
        return false;
    }

    // Placed pigeons belong to one city: moving on to the next one lets them be placed again.
    private void SyncPigeonCity()
    {
        CityManager city = CityManager.Instance;
        if (city == null || city.Model == null || city.IsLoading) return;
        string name = city.Model.CityName ?? "";
        if (name == _pigeonCity) return;
        if (!string.IsNullOrEmpty(_pigeonCity))
        {
            PlacedPigeons.Clear();
            UpdatePigeonIncome();
        }
        _pigeonCity = name;
    }

    #endregion

    #region Choosing and progress

    // Starts researching this item (pausing the one before, which keeps its progress).
    public void Choose(ResearchItem item)
    {
        if (!CanResearch(item) || item == Active) return;
        if (item.PaidWithKills)
        {
            // Bought at once with protesters killed; the research being mined carries on.
            if (!CanAfford(item)) return;
            KillsSpent += Mathf.Max(0, item.KillsNeeded);
            GameStats.Event("research_bought", item.Title, item.KillsNeeded);
            ResearchCompleteWindow.Quiet = true;   // no "research complete" window: the tree is open already
            try { Finish(item); }
            finally { ResearchCompleteWindow.Quiet = false; }
            return;
        }
        Active = item;
        GameStats.Event("research_chosen", item.Title);
        if (item.DataNeeded <= 0) Finish(item);
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
        UpgradeSettings();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (UpgradeSettings()) SoundManager.MarkChanged(this);
    }
#endif

    // Version 1: Deploy Drones I pigeons see 15 m (they saw nothing before). Version 2: placed pigeons are
    // drawn smaller on the big map, so their 15 m circle shows around them. True when something changed.
    private bool UpgradeSettings()
    {
        if (_settingsVersion >= 2) return false;
        if (_settingsVersion < 1 && SpotRadiusByDronesLevel != null && SpotRadiusByDronesLevel.Length > 1 && SpotRadiusByDronesLevel[1] <= 0f)
            SpotRadiusByDronesLevel[1] = 15f;
        if (_settingsVersion < 2 && Mathf.Approximately(PlacedPigeonIconSize, 44f)) PlacedPigeonIconSize = 22f;
        _settingsVersion = 2;
        return true;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        Restore(GameManager.instance != null && GameManager.instance.SaveProgress ? SaveGame.Loaded : null);
    }

    private void Update()
    {
        GameManager game = GameManager.instance;
        if (game == null || !game.ProgressLoaded) return;
        // A new city takes the old pigeons (and their income) away straight away.
        SyncPigeonCity();
        if (!_started)
        {
            _started = true;
            // What was mined while the game was closed is already in the total: it counts too.
            _lastTotal = game.TotalResourceCount - (CountMiningWhileAway ? game.EarnedWhileAway : 0);
        }

        if (!_unlocked && Unlocked)
        {
            _unlocked = true;
            // The very first time (a new game): the Research screen opens by itself at the first item.
            // Not in a new city after a prestige: there it's open from the start, and the protests come first.
            if (_done.Count == 0 && Active == null && !OpenFromPrestige) JustUnlocked = true;
            Changed?.Invoke();
        }

        BigDouble total = game.TotalResourceCount;
        BigDouble mined = total - _lastTotal;
        _lastTotal = total;
        if (mined <= 0 || Active == null || IsDone(Active)) return;
        BigDouble now = Progress(Active) + mined;
        _progress[Active.Id] = now;
        if (now >= Active.DataNeeded) Finish(Active);
    }

    private void Finish(ResearchItem item)
    {
        _done.Add(item.Id);
        _progress.Remove(item.Id);
        if (Active == item) Active = null;
        Completed?.Invoke(item);
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    #endregion

    #region Developer panel

    // Pigeons given by the developer panel (not saved).
    [NonSerialized] public int DevExtraPigeons;

    public void DevGivePigeons(int count)
    {
        DevUnlock();
        DevExtraPigeons += count;
        Changed?.Invoke();
    }

    public void DevUnlock()
    {
        if (_unlocked) return;
        _unlocked = true;
        Changed?.Invoke();
    }

    // Marks an item done (with everything that happens when it's researched) or not done again. Undoing
    // doesn't take back what it already did (an opened city stays open).
    public void DevSetDone(ResearchItem item, bool done)
    {
        if (item == null) return;
        DevUnlock();
        if (done)
        {
            ResearchCompleteWindow.Quiet = true;   // no window for each item the panel finishes
            try { if (!IsDone(item)) Finish(item); }
            finally { ResearchCompleteWindow.Quiet = false; }
            return;
        }
        if (!_done.Remove(item.Id)) return;
        UpdatePigeonIncome();
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    public void DevSetKillsToSpend(int count)
    {
        KillsEarned = KillsSpent + Mathf.Max(0, count);
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    public void DevRemovePlacedPigeons()
    {
        PlacedPigeons.Clear();
        UpdatePigeonIncome();
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    // Data typed into the panel's total isn't counted as mined for the research being done.
    public void DevIgnoreMined()
    {
        if (GameManager.instance != null) _lastTotal = GameManager.instance.TotalResourceCount;
    }

    #endregion

    #region Saving

    public void Capture(SaveData data)
    {
        data.HasResearch = true;
        data.ResearchUnlocked = _unlocked || Unlocked;
        data.ActiveResearch = Active != null ? Active.Id : "";
        data.Pigeons = new List<Vector2>(PlacedPigeons);
        data.PigeonCity = _pigeonCity;
        data.ResearchKillsEarned = KillsEarned;
        data.ResearchKillsMade = Mathf.Max(KillsMade, KillsEarned);
        data.ResearchKillsSpent = KillsSpent;
        foreach (ResearchItem item in Items)
        {
            if (item == null) continue;
            bool done = IsDone(item);
            BigDouble p = Progress(item);
            if (!done && p <= 0) continue;
            var r = new ResearchSave { Id = item.Id, Done = done };
            if (!done) SaveGame.Split(p, out r.ProgressM, out r.ProgressE);
            data.Research.Add(r);
        }
    }

    // Items bought with kills that are gone from the tree (Fast Pigeons, replaced by Extra Drone): a save that bought
    // them gets their kills back, once (the item is no longer saved as done after that).
    private static readonly Dictionary<string, int> RemovedKillItems = new Dictionary<string, int>
    {
        { "Fast Pigeons I", 6 }, { "Fast Pigeons II", 9 }, { "Fast Pigeons III", 28 }, { "Fast Pigeons IV", 40 }, { "Fast Pigeons V", 55 },
        // Folded into the other Battery Saver and Water Pressure levels in the ring ladder (they cost what they did).
        { "Battery Saver IV", 25 }, { "Battery Saver V", 30 }, { "Battery Saver VI", 32 }, { "Battery Saver VII", 35 },
        { "Battery Saver VIII", 38 }, { "Battery Saver IX", 40 }, { "Battery Saver X", 45 }, { "Water Pressure III", 30 },
    };

    private void RefundRemovedItems()
    {
        foreach (var removed in RemovedKillItems)
        {
            if (!_done.Contains(removed.Key) || Array.Exists(Items, i => i != null && i.Id == removed.Key)) continue;
            _done.Remove(removed.Key);
            KillsSpent = Mathf.Max(0, KillsSpent - removed.Value);
        }
    }

    private void Restore(SaveData data)
    {
        _done.Clear();
        _progress.Clear();
        PlacedPigeons.Clear();
        _pigeonCity = "";
        Active = null;
        KillsEarned = KillsSpent = KillsMade = 0;
        if (data == null) return;
        if (!data.HasResearch) return;
        KillsEarned = Mathf.Max(0, data.ResearchKillsEarned);
        KillsSpent = Mathf.Clamp(data.ResearchKillsSpent, 0, KillsEarned);
        KillsMade = Mathf.Max(KillsEarned, data.ResearchKillsMade);
        _unlocked = data.ResearchUnlocked;
        PlacedPigeons.Clear();
        if (data.Pigeons != null) PlacedPigeons.AddRange(data.Pigeons);
        _pigeonCity = data.PigeonCity ?? "";
        foreach (ResearchSave r in data.Research)
        {
            if (r.Done) _done.Add(r.Id);
            else _progress[r.Id] = SaveGame.Join(r.ProgressM, r.ProgressE);
        }
        RefundRemovedItems();
        foreach (ResearchItem item in Items)
            if (item != null && item.Id == data.ActiveResearch && !IsDone(item)) Active = item;
    }

    #endregion
}
