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

    [Header("Saves from before the research tree")]
    [Tooltip("A save made before the research tree, whose city was already open, starts with these done.")]
    public ResearchItem[] DoneForOldSavesWithCity = new ResearchItem[0];

    // Something changed: an item was picked, finished, or the tree opened.
    public static event Action Changed;
    public static event Action<ResearchItem> Completed;

    private readonly HashSet<string> _done = new HashSet<string>();
    private readonly Dictionary<string, BigDouble> _progress = new Dictionary<string, BigDouble>();
    private bool _unlocked;
    private bool _started;
    private BigDouble _lastTotal;

    public ResearchItem Active { get; private set; }

    public bool Unlocked
    {
        get
        {
            if (_unlocked) return true;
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

    public bool IsDone(ResearchItem item) => item != null && _done.Contains(item.Id);

    public bool PrerequisitesDone(ResearchItem item)
    {
        if (item == null) return false;
        foreach (ResearchItem p in item.Prerequisites)
            if (p != null && !IsDone(p)) return false;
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
        if (IsDone(item)) return item.DataNeeded;
        return _progress.TryGetValue(item.Id, out BigDouble p) ? p : 0;
    }

    public float Fraction(ResearchItem item)
    {
        if (item == null) return 0f;
        if (IsDone(item)) return 1f;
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
            return n;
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

    #endregion

    #region Choosing and progress

    // Starts researching this item (pausing the one before, which keeps its progress).
    public void Choose(ResearchItem item)
    {
        if (!CanResearch(item) || item == Active) return;
        Active = item;
        if (item.DataNeeded <= 0) Finish(item);
        Changed?.Invoke();
        SaveGame.SaveSoon();
    }

    private void Awake()
    {
        if (Instance == null || Instance == this) Instance = this;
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
        if (!_started)
        {
            _started = true;
            // What was mined while the game was closed is already in the total: it counts too.
            _lastTotal = game.TotalResourceCount - (CountMiningWhileAway ? game.EarnedWhileAway : 0);
        }

        if (!_unlocked && Unlocked)
        {
            _unlocked = true;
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

    #region Saving

    public void Capture(SaveData data)
    {
        data.HasResearch = true;
        data.ResearchUnlocked = _unlocked || Unlocked;
        data.ActiveResearch = Active != null ? Active.Id : "";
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

    private void Restore(SaveData data)
    {
        _done.Clear();
        _progress.Clear();
        Active = null;
        if (data == null) return;
        if (!data.HasResearch)
        {
            // A save from before the research tree: what the player already had counts as researched.
            if (data.CityUnlocked)
                foreach (ResearchItem item in DoneForOldSavesWithCity)
                    if (item != null) _done.Add(item.Id);
            _unlocked = data.CityUnlocked;
            return;
        }
        _unlocked = data.ResearchUnlocked;
        foreach (ResearchSave r in data.Research)
        {
            if (r.Done) _done.Add(r.Id);
            else _progress[r.Id] = SaveGame.Join(r.ProgressM, r.ProgressE);
        }
        foreach (ResearchItem item in Items)
            if (item != null && item.Id == data.ActiveResearch && !IsDone(item)) Active = item;
    }

    #endregion
}
