using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// Runs the city (see "NPC: Districts and population", "NPC: City view screen" and "NPC: Ghost towns"
// in the planner doc). The game is the New York campaign (NycCampaign): it starts in Coney Island,
// Brooklyn, and each neighborhood that's emptied of humans opens the next one; clearing a whole borough
// opens the next borough, and clearing all five wins. With Campaign off, the player picks a city instead:
// one of 10 popular real cities, one of 3 fictional ones, or any city they type.
// Real streets come from OpenStreetMap: baked into the game when available, otherwise downloaded. If that
// fails, a made-up city with the same name is used. Districts unlock as data is mined, humans of the
// unlocked districts start protests (EnemyController), and once nobody is left the player moves on.
// The city view stays closed until the player buys the "Key Loggers" upgrade; a few seconds later a group
// of humans starts the first protest in the starting district. Untick LockCityUntilUpgrade to have
// the city open from the start instead.
// EnemyController adds this by itself when the scene doesn't have one. Add it to a scene object
// yourself to tune the numbers below in the Inspector.
public class CityManager : MonoBehaviour
{
    public static CityManager Instance { get; private set; }

    [Tooltip("Play the New York campaign, neighborhood by neighborhood. Off: the player picks any city.")]
    public bool Campaign = true;

    [Tooltip("Without the campaign: show the city picker at the start. Off: a made-up city is used straight away.")]
    public bool AskForCity = true;

    [Header("Opening the city")]
    [Tooltip("Optional: a button in the scene that opens the city. Empty: a copy of the Hack button named City is put in the footer.")]
    public UnityEngine.UI.Button CityButton;
    [Tooltip("Show the City button in the footer. Off: it stays hidden and Automate takes its place; with protest rounds " +
             "the map of cleared areas opens from SEE MAP on a protest's results instead. Turn it on for the old walkable " +
             "city (Protest Round > Replace City Gameplay off).")]
    public bool ShowCityButton = false;
    [Tooltip("With the City button made by the game: lay out Hack, City and Automate evenly across the footer.")]
    public bool ArrangeFooterButtons = true;
    [Tooltip("Keep the city view (and protests) off until the player buys the upgrade below. Off: the city is open from the start.")]
    public bool LockCityUntilUpgrade = true;
    [Tooltip("The title of the upgrade that opens the city.")]
    public string UnlockUpgradeTitle = "Key Loggers";
    [Tooltip("Seconds after buying it before the first protest starts.")]
    public float FirstProtestDelay = 4f;

    [Header("Protests")]
    [Tooltip("How many humans protest together while only the first area is open (the first protest after Key Loggers too).")]
    public int ProtestSizeFirstArea = 3;
    [Tooltip("How many protest together once every area of the map is open. Areas in between go up step by step.")]
    public int ProtestSizeLastArea = 15;
    [Tooltip("Only 1 protest at a time while the first area is open; one more is allowed for every this many areas unlocked.")]
    public int AreasPerExtraProtest = 2;
    [Tooltip("Once every area is open, all the humans still alive protest at once (with \"!\" windows and a special message).")]
    public bool UprisingWhenAllOpen = true;
    [Tooltip("Seconds after the last area opens before everyone protests.")]
    public float UprisingDelay = 6f;

    [Header("Districts")]
    [Tooltip("Data to mine in a neighborhood (after arriving) to unlock the second district. The first is open from the start.")]
    public double FirstUnlockAt = 300;
    [Tooltip("Each district after that needs this many times more than the one before.")]
    public double UnlockGrowth = 1.8;
    [Tooltip("Each campaign neighborhood's unlock costs are this many times the previous neighborhood's.")]
    public double NeighborhoodGrowth = 2.5;
    [Tooltip("Humans living in the first district; later districts have more, up to MaxPopulation.")]
    public int MinPopulation = 3;
    public int MaxPopulation = 6;
    [Tooltip("Seconds between two areas unlocking, even when the player has already mined enough for both.")]
    public float SecondsBetweenUnlocks = 20f;
    [Tooltip("Districts with less sidewalk than this (in square meters), like open sea, have nobody living there.")]
    public int MinFootpath = 300;

    [Header("City view, map, phone and notifications")]
    public CityView.Settings ViewSettings = new CityView.Settings();

    [Header("Streets (walking around, kill items, protests, gravestones)")]
    public StreetView.Settings StreetSettings = new StreetView.Settings();

    [Header("Ghost town ambience (areas with nobody left)")]
    [Tooltip("In an area with no humans left the music fades out and the Extinct tracks play instead.")]
    public GhostTownAmbience.Settings Ambience = new GhostTownAmbience.Settings();

    [Header("Objects in the scene")]
    [Tooltip("The City Runner object, which keeps the city going and holds the City View. Empty: it's made when the game starts. " +
             "AI Takeover > Place script-made objects in the scene fills it in.")]
    public CityRunner SceneRunner;

    [Header("OpenStreetMap")]
    public string GeocodeUrl = "https://nominatim.openstreetmap.org/search";
    [Tooltip("Public OpenStreetMap servers, tried in order until one answers. The main one is often busy.")]
    public string[] OverpassUrls =
    {
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    };
    [Tooltip("Seconds to wait for each server before trying the next one (and in the end a made-up city).")]
    public int DownloadTimeout = 90;
    [Tooltip("How many times to go through the whole list of servers before giving up.")]
    public int DownloadRounds = 2;

    public CityMap Map { get; private set; }
    public CityModel Model { get; private set; }
    public StreetMap Street { get; private set; }   // the zoomed-in streets you walk around in
    public CityView View { get; private set; }
    public bool IsReady => Model != null;
    public bool IsLoading => _loading;
    public bool IsOpen => View != null && View.IsOpen;
    public int CityNumber { get; private set; }

    // The campaign: which neighborhood (counted from Coney Island) and of which borough.
    public int Stage { get; private set; }
    public CampaignBorough Borough { get; private set; }
    public CityChoice Neighborhood { get; private set; }
    public bool CampaignWon { get; private set; }
    public bool InCampaign => Campaign && !CampaignWon && Neighborhood != null;

    // False until the player buys Key Loggers (always true with LockCityUntilUpgrade off). With the research tree
    // in the scene: until Deploy Drones I is researched.
    // After the first prestige (Takeover) the city is open from the start (see GamePrestige).
    public bool CityAvailable => !LockCityUntilUpgrade || _cityUnlocked || GamePrestige.ProtestsFromStartNow;

    [Header("With the research tree")]
    [Tooltip("Protests start with Deploy Drones II, or once this much data (bytes) has been mined after Deploy Drones I.")]
    public float ProtestsStartAfterBytes = 25f * 1024f;
    private double _minedSinceUnlock;
    public double MinedSinceUnlock => _minedSinceUnlock;
    private double _lastTotalMined = -1;

    // Protests may start: the city is open and, with the research tree, Deploy Drones II is done or enough data
    // has been mined since Deploy Drones I.
    public bool ProtestsAllowed
    {
        get
        {
            if (!CityAvailable) return false;
            if (GamePrestige.ProtestsFromStartNow) return true;   // a new city after Takeover: protests right away
            if (ResearchTree.Instance == null || ResearchTree.Has(ResearchEffect.DeployDrones, 2)) return true;
            return _minedSinceUnlock >= ProtestsStartAfterBytes;
        }
    }

    private CityRunner _runner;
    private bool _cityUnlocked;
    private float _lockedHintTimer;
    private CityPicker _picker;
    private bool _loading;
    private bool _initialized;

    // Set on a second CityManager in the scene: it does nothing itself and passes OpenCity on to the first one.
    private bool _duplicate;
    private float _unlockWait;

    public static CityManager Ensure(GameObject host)
    {
        if (Instance != null) return Instance;
        CityManager manager = FindObjectOfType<CityManager>();
        if (manager == null) manager = host.AddComponent<CityManager>();
        manager.Init();
        return manager;
    }

    private void Awake() => Init();

    private void Init()
    {
        if (_initialized) return;
        _initialized = true;
        // With two, the one on its own object wins over the old one on Enemies (next to EnemyController).
        if (Instance != null && Instance != this && Instance.GetComponent<EnemyController>() != null && GetComponent<EnemyController>() == null)
            Instance.Demote();
        if (Instance != null && Instance != this)
        {
            // Two CityManagers would run two cities side by side: double notifications, and a button on this
            // one would open a city without the protesters. Only the first one runs.
            _duplicate = true;
            Debug.LogWarning($"There are two CityManager components in the scene (on \"{Instance.name}\" and on \"{name}\"). " +
                $"Only the one on \"{Instance.name}\" is used: remove the other one.", this);
            return;
        }
        Instance = this;

        // Runs the city from an object that the upgrade menus don't switch off (see CityRunner).
        _runner = SceneRunner;
        if (_runner == null)
        {
            var host = new GameObject("City Runner");
            host.transform.SetParent(RuntimeObjects.Root, false);
            _runner = host.AddComponent<CityRunner>();
        }
        _runner.City = this;
        GhostTownAmbience.Create(this, _runner.gameObject);
        GameManager.UpgradeBought += OnUpgradeBought;
        ResearchTree.Completed += OnResearchDone;
        ResearchTree.PigeonPlaced += OnPigeonPlaced;
    }

#if UNITY_EDITOR
    // Fills empty sound slots with the sounds in the SFX folder.
    private void OnValidate()
    {
        bool changed = SoundManager.FillClip(ref StreetSettings.ExplosionSound, "Assets/SFX/Humans/small NPC explosion.mp3");
        changed |= SoundManager.FillClip(ref StreetSettings.ChainExplosionSound, "Assets/SFX/Humans/Chained Explosion.mp3");
        if (Ambience.Tracks == null || Ambience.Tracks.Length < 4) System.Array.Resize(ref Ambience.Tracks, 4);
        for (int i = 0; i < Ambience.Tracks.Length; i++)
            changed |= SoundManager.FillClip(ref Ambience.Tracks[i], $"Assets/SFX/Dead City Ambience/Extinct {i + 1}.mp3");
        if (changed) SoundManager.MarkChanged(this);
    }
#endif

    // Turns this one into a stand-in that passes OpenCity on (another CityManager runs the city).
    private void Demote()
    {
        GameManager.UpgradeBought -= OnUpgradeBought;
        ResearchTree.Completed -= OnResearchDone;
        ResearchTree.PigeonPlaced -= OnPigeonPlaced;
        if (_runner != null && _runner != SceneRunner) Destroy(_runner.gameObject);
        _runner = null;
        _duplicate = true;
        Debug.LogWarning($"There are two CityManager components in the scene. The one on \"{name}\" is not used: remove it " +
            "(the settings that count are on the other one).", this);
        if (Instance == this) Instance = null;
    }

    private void OnDestroy()
    {
        if (_duplicate) return;
        GameManager.UpgradeBought -= OnUpgradeBought;
        ResearchTree.Completed -= OnResearchDone;
        ResearchTree.PigeonPlaced -= OnPigeonPlaced;
        if (_runner != null && _runner != SceneRunner) Destroy(_runner.gameObject);
        if (Instance == this) Instance = null;
    }

    // The object that runs the city's every-frame work and timed routines.
    public GameObject Host => _runner != null ? _runner.gameObject : SceneRunner != null ? SceneRunner.gameObject : gameObject;

    // Starts a timed routine that keeps going while the upgrade menus are open.
    public Coroutine Run(IEnumerator routine) => _runner != null ? _runner.StartCoroutine(routine) : StartCoroutine(routine);

    // For a button's On Click in the Inspector (for example an invisible button over the whole monitor):
    // opens the city view, once the player has bought Key Loggers.
    public void OpenCity()
    {
        if (_duplicate)
        {
            if (Instance != null && Instance != this) Instance.OpenCity();
            return;
        }
        if (View == null || !IsReady) return;
        if (!CityAvailable)
        {
            if (_lockedHintTimer <= 0f)
            {
                _lockedHintTimer = 4f;
                View.ShowToast(ResearchTree.Instance != null ? "Research Deploy Drones I to hack into the city" : $"Buy {UnlockUpgradeTitle} to hack into the city");
            }
            return;
        }
        View.Open();
    }

    private void OnUpgradeBought(ResourceUpgrade upgrade)
    {
        // With the research tree the city opens with Deploy Drones I instead (OnResearchDone).
        if (ResearchTree.Instance != null) return;
        if (_cityUnlocked || upgrade == null || string.IsNullOrEmpty(UnlockUpgradeTitle)) return;
        if (!string.Equals(upgrade.Title?.Trim(), UnlockUpgradeTitle.Trim(), System.StringComparison.OrdinalIgnoreCase)) return;
        UnlockCity($"Your key loggers reached {(Model != null ? Model.CityName : "the city")}.\nTap City at the bottom to go there.");
    }

    private void OnResearchDone(ResearchItem item)
    {
        if (_duplicate || item == null || item.Effect != ResearchEffect.DeployDrones || _cityUnlocked) return;
        UnlockCity($"Your pigeon drones reached {(Model != null ? Model.CityName : "the city")}.\nTap City at the bottom to go there.");
    }

    // With First Pigeon Opens Its Area: the first pigeon's area becomes the one open area (in place of the one
    // that was open quietly for the clicker's humans), and you're moved there. Games that already have several
    // areas open keep them.
    private void OnPigeonPlaced(Vector2 at)
    {
        if (ProtestRound.ReplacesCity) return;   // protest rounds place research pigeons by themselves
        if (_duplicate || Model == null || Street == null) return;
        ResearchTree tree = ResearchTree.Instance;
        if (tree == null || !tree.FirstPigeonOpensItsArea || tree.PlacedPigeons.Count != 1 || Model.UnlockedCount > 1) return;
        int to = Street.DistrictAt(at.x, at.y);
        if (to < 0 || to >= Model.Districts.Count) return;
        if (!Model.Districts[to].Unlocked)
        {
            int from = Model.Districts.FindIndex(d => d.Unlocked);
            if (from >= 0) Model.MoveFirstArea(from, to);
            else
            {
                // Nothing open at all: this one opens with the cheapest cost.
                int cheapest = 0;
                for (int i = 1; i < Model.Districts.Count; i++)
                    if (Model.Districts[i].UnlockAt < Model.Districts[cheapest].UnlockAt) cheapest = i;
                if (cheapest != to)
                {
                    Model.Districts[cheapest].Unlocked = true;
                    Model.MoveFirstArea(cheapest, to);
                }
                else Model.UpdateUnlocks(double.MaxValue, 1, d => d == to);
            }
        }
        if (View != null && View.Street != null) View.Street.MovePlayerTo(at);
        SaveGame.SaveSoon();
    }

    private void UnlockCity(string message)
    {
        _cityUnlocked = true;
        _minedSinceUnlock = 0;
        if (!LockCityUntilUpgrade) return;
        if (ProtestRound.ReplacesCity)
        {
            // Protest rounds: no first pigeon to place and no first protest in the streets. The rounds start
            // by themselves once protests are allowed; SEE MAP on a protest's results (or the City button, when
            // Show City Button is on) shows the map of cleared areas.
            if (View != null && ViewSettings.UnlockNotifications && !GamePrestige.ProtestsFromStartNow)
                View.ShowAd("PIGEONS DEPLOYED", $"Protests will break out in {(Model != null ? Model.CityName : "the city")}.\n" +
                    (ShowCityButton ? "Tap City to see which areas are cleared." : "Automate is open: its upgrades make your pigeons mine more."),
                    new Color(0.2f, 0.55f, 0.95f), 6f, ShowCityButton ? OpenCity : (System.Action)null);
            return;
        }
        Run(FirstProtest());
        ResearchTree tree = ResearchTree.Instance;
        if (tree != null && tree.OpenMapForFirstPigeon && tree.PigeonsToPlace > 0)
        {
            // Deploy Drones I: straight to the big map to place the first pigeon.
            Run(OpenMapToPlacePigeon());
            return;
        }
        if (View != null && ViewSettings.UnlockNotifications)
            View.ShowAd("CITY VIEW UNLOCKED", message, new Color(0.2f, 0.55f, 0.95f), 6f, OpenCity);
    }

    // The developer panel: open the city now, and go to the big map to place a pigeon.
    public void DevUnlockCity()
    {
        if (!_cityUnlocked) UnlockCity($"{(Model != null ? Model.CityName : "The city")} is open.\nTap City at the bottom to go there.");
    }

    public void DevPlacePigeon()
    {
        if (!_cityUnlocked) DevUnlockCity();
        else Run(OpenMapToPlacePigeon());
    }

    private IEnumerator OpenMapToPlacePigeon()
    {
        while (View == null || !IsReady || _loading || !SceneTimer.timerIsRunning) yield return null;
        // After the Research Complete window and the next pick.
        while (ResearchCompleteWindow.Showing || (ResearchScreen.Instance != null && ResearchScreen.Instance.MustChoose)) yield return null;
        // Out of the research screen and the upgrade menus first.
        ResearchScreen.Instance?.Hide();
        OpenCity();
        yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, ViewSettings.OpenSeconds + 0.1f));
        if (View.IsOpen) View.OpenMap();
    }

    // Data mined since the city opened (for ProtestsAllowed).
    private void CountMinedSinceUnlock()
    {
        GameManager game = GameManager.instance;
        if (game == null || !game.ProgressLoaded) return;
        double total = game.TotalResourceCount.ToDouble();
        if (_lastTotalMined >= 0 && _cityUnlocked && total > _lastTotalMined) _minedSinceUnlock += total - _lastTotalMined;
        _lastTotalMined = total;
    }

    // The whole map is open: a few seconds later every human still alive goes out to protest.
    private IEnumerator Uprising()
    {
        float wait = UprisingDelay;
        while (wait > 0f || !SceneTimer.timerIsRunning) { wait -= Time.deltaTime; yield return null; }
        if (EnemyController.Instance == null || Model == null || View == null) yield break;
        UprisingActive = true; // set first, so the usual "protest" notification stays quiet
        int joined = EnemyController.Instance.StartUprising();
        if (joined <= 0)
        {
            UprisingActive = false;
            UprisingDone = true;
            yield break;
        }
        View.ShowUprising(joined);
    }

    // A few seconds after Key Loggers: a group of humans protests in the starting district.
    // A game saved after Deploy Drones I but before the first pigeon was placed: the big map opens again to place
    // it, and the first protest comes near it, as when Deploy Drones I was done.
    private IEnumerator ResumeFirstPigeon()
    {
        while (!IsReady || _loading || ResearchTree.Instance == null) yield return null;
        yield return null;
        if (ProtestRound.ReplacesCity) yield break;   // protest rounds: no first pigeon, no first street protest
        ResearchTree tree = ResearchTree.Instance;
        if (tree.PlacedPigeons.Count > 0)
        {
            // The first pigeon is out but protests weren't allowed yet (under 25 KB mined, no Deploy Drones II),
            // so the first protest hasn't come: it still comes near that pigeon once they are.
            if (!ProtestsAllowed) Run(FirstProtest());
            yield break;
        }
        Run(FirstProtest());
        if (tree.OpenMapForFirstPigeon && tree.PigeonsToPlace > 0) Run(OpenMapToPlacePigeon());
    }

    private IEnumerator FirstProtest()
    {
        float wait = FirstProtestDelay;
        while (wait > 0f || !SceneTimer.timerIsRunning || !IsReady || _loading || !ProtestsAllowed)
        {
            wait -= Time.deltaTime;
            yield return null;
        }
        if (EnemyController.Instance == null || Map == null) yield break;
        ResearchTree tree = ResearchTree.Instance;
        if (tree != null)
        {
            // With the research tree: a couple of humans a little way from the first pigeon, once it's placed.
            while (tree.PlacedPigeons.Count == 0 || !SceneTimer.timerIsRunning || _loading) yield return null;
            if (EnemyController.Instance.StartFirstProtestNear(tree.PlacedPigeons[0]) > 0) yield break;
        }
        EnemyController.Instance.StartGroupProtest(Map.StartDistrict, ProtestSize);
    }

    // How many protests may go on at once now: 1 at first, more as areas unlock.
    public int MaxProtestsAtOnce => Model == null ? 1 : 1 + Mathf.Max(0, Model.UnlockedCount - 1) / Mathf.Max(1, AreasPerExtraProtest);

    // Everyone left is protesting (the whole map is open).
    public bool UprisingActive { get; private set; }
    // The uprising here is over (every protester dealt with). Saved, so it doesn't start again after a restart.
    public bool UprisingDone { get; private set; }
    private bool _uprisingStarted;

    // How many humans protest together now: grows with every unlocked area, from ProtestSizeFirstArea
    // to ProtestSizeLastArea once the whole map is open.
    public int ProtestSize => Model == null ? Mathf.Max(1, ProtestSizeFirstArea) : ProtestSizeFor(Model.UnlockedCount - 1, Model.Districts.Count);

    private int ProtestSizeFor(int areaIndex, int areaCount)
    {
        float t = areaCount <= 1 ? 1f : Mathf.Clamp01(areaIndex / (float)(areaCount - 1));
        return Mathf.Max(1, Mathf.RoundToInt(Mathf.Lerp(ProtestSizeFirstArea, ProtestSizeLastArea, t)));
    }

    private void Start()
    {
        if (_duplicate) return;

        // Carry on from the saved game (see SaveGame): Key Loggers, and which neighborhood and how it looked.
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        if (saved != null)
        {
            _cityUnlocked = saved.CityUnlocked;
            _minedSinceUnlock = saved.MinedSinceCityOpened;
            if (saved.HasCity && Campaign) _restore = saved;
            if (_cityUnlocked && LockCityUntilUpgrade) Run(ResumeFirstPigeon());
        }

        View = CityView.Create(this);

        if (View == null || (!Campaign && !AskForCity))
        {
            SetCity(CityMapGenerator.Generate(Random.Range(1, int.MaxValue)));
            return;
        }

        _picker = View.Picker != null ? View.Picker : CityPicker.Build(View.UiRoot, View.Font);
        _picker.Connect();
        _picker.Chosen += choice => { if (!_loading) Run(Load(choice)); };
        // A new game starts in the first neighborhood; after Takeover, in the next city (GamePrestige).
        if (Campaign) StartStage(_restore != null && NycCampaign.Stage(_restore.Stage, out _, out _) != null ? _restore.Stage : GamePrestige.StartStage);
    }

    // The saved neighborhood, put back the way it was once its streets are loaded.
    private SaveData _restore;
    public bool RestorePending => _restore != null;

    // The random numbers this neighborhood was laid out with (district names, which one you start in, streets),
    // saved so a saved game gets the same districts back.
    public int MapSeed { get; private set; }
    public int StreetSeed { get; private set; }

    // A seed: the saved one while a saved neighborhood is being put back, otherwise a new one.
    private int SeedFor(int saved) => _restore != null && saved != 0 && _restore.Stage == Stage ? saved : Random.Range(1, int.MaxValue);

    // The protesters from the saved game, put back once the streets are built (see Tick).
    private List<ProtesterSave> _savedProtesters;
    private bool _savedUprisingActive;

    public List<ProtesterSave> ProtestersToSave() =>
        _savedProtesters ?? (View != null && View.Street != null ? View.Street.SaveProtesters() : new List<ProtesterSave>());

    // True if the saved districts were put back.
    private bool RestoreDistricts()
    {
        SaveData saved = _restore;
        _restore = null;
        if (saved == null || !InCampaign || saved.Stage != Stage || saved.Districts.Count != Model.Districts.Count) return false;
        // Districts are in the same places every time (a grid over the same streets); only their names are drawn
        // at random. Saves from before the seeds were kept can have other names, so they're put back too.
        for (int i = 0; i < saved.Districts.Count; i++)
        {
            DistrictSave s = saved.Districts[i];
            CityDistrict d = Model.Districts[i];
            if (!string.IsNullOrEmpty(s.Name))
            {
                d.Name = s.Name;
                if (i < Map.Districts.Count) Map.Districts[i].Name = s.Name;
            }
            d.UnlockAt = s.UnlockAt;
            d.Population = s.Population;
            d.Alive = Mathf.Clamp(s.Alive, 0, s.Population);
            d.Unlocked = s.Unlocked;
            d.OnClicker = 0;
        }
        return true;
    }

    private void StartStage(int stage)
    {
        CityChoice hood = NycCampaign.Stage(stage, out CampaignBorough borough, out _);
        if (hood == null) return;
        Stage = stage;
        Borough = borough;
        Neighborhood = hood;
        Run(Load(hood));
    }

    // Every frame, from CityRunner.
    // With the research tree an area also needs a pigeon in it before it opens (the first area is open for free).
    public bool CanOpen(int district)
    {
        if (ProtestRound.ReplacesCity) return true;
        ResearchTree tree = ResearchTree.Instance;
        return tree == null || !tree.AreasNeedAPigeon || tree.HasPigeonIn(district);
    }

    public void Tick()
    {
        _lockedHintTimer -= Time.deltaTime;
        CountMinedSinceUnlock();
        if (Model == null) return;
        if (ProtestRound.ReplacesCity)
        {
            // Protest rounds: every area is open (the research items for the city don't count for now), and
            // nobody protests in the streets (the saved street protesters of an older game don't come back).
            if (!Model.AllUnlocked) Model.UpdateUnlocks(double.MaxValue);
            _savedProtesters = null;
            _uprisingStarted = true;
            if (View != null && Model.NoHumansLeft && !_loading && (_picker == null || !_picker.gameObject.activeSelf))
                View.ShowNoHumansLeft();
            return;
        }
        // One area at a time, with a pause between two.
        _unlockWait -= Time.deltaTime;
        if (_unlockWait <= 0f && Model.UpdateUnlocks(TotalDataMined(), 1, CanOpen) > 0) _unlockWait = SecondsBetweenUnlocks;
        // The protesters of the saved game come back once the streets are there.
        if (_savedProtesters != null && !_loading && View != null && View.Street != null && View.Street.HasMap)
        {
            int back = View.Street.RestoreProtesters(_savedProtesters);
            _savedProtesters = null;
            if (back > 0 && _savedUprisingActive)
            {
                _uprisingStarted = true;
                UprisingActive = true;
            }
        }
        if (UprisingWhenAllOpen && !_uprisingStarted && Model.AllUnlocked && CityAvailable && !_loading && View != null && View.Street != null)
        {
            _uprisingStarted = true;
            Run(Uprising());
        }
        if (UprisingActive && View != null && View.Street != null && View.Street.ProtesterCount == 0)
        {
            UprisingActive = false;
            UprisingDone = true;
        }
        if (View != null && Model.NoHumansLeft && !_loading && (_picker == null || !_picker.gameObject.activeSelf))
            View.ShowNoHumansLeft();
    }

    // What the "no humans left" prompt says, and its button.
    public string ClearedMessage(out string button)
    {
        if (InCampaign)
        {
            CityChoice next = NycCampaign.Stage(Stage + 1, out CampaignBorough nextBorough, out _);
            if (next == null)
            {
                button = "Keep playing: pick a city";
                return "New York City is yours.\nAll five boroughs taken over. You win!";
            }
            if (nextBorough != Borough)
            {
                button = $"Go to {nextBorough.Name}";
                return $"{Borough.Name} is clean!\n{nextBorough.Name} is open: first stop, {next.CityName}.";
            }
            button = $"Go to {next.CityName}";
            return $"{Neighborhood.CityName} is clean!\nNext: {next.CityName}, {Borough.Name}.";
        }
        button = "Next city";
        return "There are no humans left.\nMove to the next city?";
    }

    // Called from the "no humans left" prompt. For now this keeps your data;
    // the prestige reset and development points come with the end game and prestige task.
    public void MoveToNextCity()
    {
        if (InCampaign)
        {
            if (NycCampaign.Stage(Stage + 1, out _, out _) != null)
            {
                StartStage(Stage + 1);
                return;
            }
            CampaignWon = true;
        }
        if (_picker != null) _picker.ShowChoices("Choose your next city");
        else SetCity(CityMapGenerator.Generate(Random.Range(1, int.MaxValue)));
    }

    #region Loading a city

    private IEnumerator Load(CityChoice choice)
    {
        _loading = true;
        int seed = SeedFor(_restore != null ? _restore.MapSeed : 0);
        MapSeed = seed;
        CityMap map = null;
        string note = null;

        if (choice.Fictional)
        {
            map = CityMapGenerator.Generate(seed, choice.Theme, choice.CityName);
        }
        else
        {
            // 1. Streets baked into the game.
            if (!string.IsNullOrEmpty(choice.BakedFile))
            {
                var baked = Resources.Load<TextAsset>("Cities/" + choice.BakedFile);
                if (baked != null) map = FromSavedText(baked.text, seed);
            }

            // 2. Streets downloaded on an earlier visit and saved on this device.
            if (map == null) map = FromSavedText(ReadCache(choice), seed);

            // 3. Download them.
            if (map == null)
            {
                double lat = choice.Lat, lon = choice.Lon;
                bool found = string.IsNullOrEmpty(choice.Query);
                if (!found)
                {
                    _picker.ShowStatus($"Finding {choice.CityName}...");
                    yield return Geocode(choice.Query, (la, lo) => { lat = la; lon = lo; found = true; });
                }

                if (found)
                {
                    _picker.ShowStatus($"Downloading the streets of {choice.CityName}\nfrom OpenStreetMap...", Title(choice));
                    string json = null;
                    yield return DownloadStreets(lat, lon, choice, result => json = result);
                    OsmGeometry geometry = json != null ? OsmCityBuilder.Parse(json, lat, lon, choice.CityName) : null;
                    if (geometry != null)
                    {
                        WriteCache(choice, geometry);
                        map = OsmCityBuilder.BuildFromGeometry(geometry, seed);
                    }
                }

                if (map == null)
                {
                    note = found
                        ? $"Couldn't download the streets of {choice.CityName}, so this is a made-up {choice.CityName}."
                        : $"Couldn't find {choice.CityName} on the map, so this is a made-up {choice.CityName}.";
                }
            }

            // 4. A made-up city with that name.
            if (map == null) map = CityMapGenerator.Generate(seed, CityTheme.Modern, choice.CityName);
        }

        if (note != null)
        {
            _picker.ShowStatus(note);
            yield return new WaitForSeconds(2.5f);
        }

        _picker.ShowStatus($"Building the streets of {map.CityName}...", Title(choice));
        yield return null;
        yield return null;
        _picker.Hide();
        SetCity(map);
        _loading = false;
    }

    private string Title(CityChoice choice) =>
        InCampaign && choice == Neighborhood ? $"New York, {Borough.Name}\nNeighborhood {Stage + 1} of {NycCampaign.StageCount}" : "";

    private IEnumerator Geocode(string query, System.Action<double, double> found)
    {
        string url = $"{GeocodeUrl}?format=json&limit=1&q={UnityWebRequest.EscapeURL(query)}";
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = DownloadTimeout;
#if !UNITY_WEBGL || UNITY_EDITOR
            // OpenStreetMap's search asks apps to say who they are (browsers send the page address instead).
            request.SetRequestHeader("User-Agent", "AITakeoverGame/0.1 (Unity)");
#endif
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) yield break;

            if (MiniJson.Parse(request.downloadHandler.text) is List<object> results && results.Count > 0 &&
                results[0] is Dictionary<string, object> first &&
                first.TryGetValue("lat", out object la) && first.TryGetValue("lon", out object lo) &&
                double.TryParse(la as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(lo as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double lon))
            {
                found(lat, lon);
            }
        }
    }

    // Tries each server in turn, twice over: the public servers are often busy for a minute.
    private IEnumerator DownloadStreets(double lat, double lon, CityChoice choice, System.Action<string> done)
    {
        string query = OsmCityBuilder.OverpassQuery(lat, lon);
        for (int round = 0; round < DownloadRounds; round++)
        {
            if (round > 0)
            {
                _picker.ShowStatus($"The map servers are busy.\nTrying again for {choice.CityName}...", Title(choice));
                yield return new WaitForSeconds(5f);
            }
            foreach (string url in OverpassUrls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                var form = new WWWForm();
                form.AddField("data", query);
                using (UnityWebRequest request = UnityWebRequest.Post(url, form))
                {
                    request.timeout = DownloadTimeout;
                    yield return request.SendWebRequest();
                    string text = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.text : null;
                    string problem = text == null ? request.error : StreetsProblem(text);
                    if (problem == null)
                    {
                        done(text);
                        yield break;
                    }
                    Debug.LogWarning($"City: OpenStreetMap download from {url} failed: {problem}");
                }
            }
        }
    }

    // A busy server can answer "OK" with an error page, or with map data cut short by its own time limit.
    private static string StreetsProblem(string text)
    {
        string start = text.Length > 400 ? text.Substring(0, 400) : text;
        if (!start.TrimStart().StartsWith("{")) return "server sent an error page";
        int remark = text.LastIndexOf("\"remark\"", System.StringComparison.Ordinal);
        if (remark >= 0 && text.IndexOf("error", remark, System.StringComparison.OrdinalIgnoreCase) >= 0) return "server ran out of time";
        return null;
    }

    private CityMap FromSavedText(string text, int seed)
    {
        if (string.IsNullOrEmpty(text)) return null;
        try
        {
            if (!OsmGeometry.LooksLikeGeometry(text)) return OsmCityBuilder.Deserialize(text, seed);
            OsmGeometry geometry = OsmGeometry.Deserialize(text);
            return geometry != null ? OsmCityBuilder.BuildFromGeometry(geometry, seed) : null;
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"City: a saved map couldn't be read ({e.Message}), downloading it again.");
            return null;
        }
    }

    // Downloaded streets are kept on the device, so each place is only downloaded once.
    private static string CachePath(CityChoice choice)
    {
        string key = !string.IsNullOrEmpty(choice.BakedFile) ? choice.BakedFile
            : $"{choice.CityName}-{choice.Lat:0.0000}-{choice.Lon:0.0000}";
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) key = key.Replace(c, '_');
        return System.IO.Path.Combine(Application.persistentDataPath, "Cities", key + ".txt");
    }

    private static string ReadCache(CityChoice choice)
    {
        if (!string.IsNullOrEmpty(choice.Query)) return null; // typed places are found again each time
        try
        {
            string path = CachePath(choice);
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllText(path) : null;
        }
        catch (System.Exception) { return null; }
    }

    private static void WriteCache(CityChoice choice, OsmGeometry geometry)
    {
        if (!string.IsNullOrEmpty(choice.Query)) return;
        try
        {
            string path = CachePath(choice);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, geometry.Serialize());
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"City: couldn't save the downloaded streets ({e.Message}).");
        }
    }

    private void SetCity(CityMap map)
    {
        CityNumber++;
        Map = map;
        StreetSeed = SeedFor(_restore != null ? _restore.StreetSeed : 0);
        Street = StreetMapBuilder.Build(map, StreetSeed);
        var names = new List<string>();
        foreach (CityDistrictInfo d in map.Districts) names.Add(d.Name);

        // Districts with nowhere to walk (open sea, rail yards...) have nobody living there.
        int[] room = FootpathPerDistrict(Street);
        if (room[map.StartDistrict] < MinFootpath) map.StartDistrict = BestStart(map, room);

        // Unlock costs count data mined since arriving here, and grow from one neighborhood to the next.
        List<int> order = UnlockOrder(map);
        double now = TotalDataMined();
        double scale = InCampaign ? System.Math.Pow(NeighborhoodGrowth, Stage) : 1.0;
        var thresholds = new List<double>();
        var populations = new List<int>();
        for (int i = 0; i < order.Count; i++)
        {
            thresholds.Add(i == 0 ? 0 : now + FirstUnlockAt * scale * System.Math.Pow(UnlockGrowth, i - 1));
            int people = MinPopulation + Mathf.RoundToInt((MaxPopulation - MinPopulation) * i / (float)Mathf.Max(1, order.Count - 1));
            // Enough people for the protests that happen once this area is open.
            people = Mathf.Max(people, ProtestSizeFor(i, order.Count));
            populations.Add(room[order[i]] < MinFootpath ? 0 : people);
        }

        Model = new CityModel(InCampaign ? $"{map.CityName}, {Borough.Name}" : map.CityName, names, order, thresholds, populations, Random.Range(1, int.MaxValue));
        bool uprisingDone = _restore != null && _restore.UprisingDone;
        SaveData saved = _restore;
        bool restored = RestoreDistricts();
        _savedProtesters = restored && saved.Protesters != null && saved.Protesters.Count > 0 ? saved.Protesters : null;
        _savedUprisingActive = restored && saved.UprisingActive;
        // With First Pigeon Opens Its Area: no area is open until the first pigeon is placed (its area opens then).
        // An older save with only its untouched starting area open and no pigeon yet closes it again.
        // Otherwise the starting district opens quietly (only when none is open: a loaded game keeps its own open
        // areas, and later areas open in Tick, with a pigeon in them).
        ResearchTree tree = ResearchTree.Instance != null ? ResearchTree.Instance : FindObjectOfType<ResearchTree>(true);
        bool pigeonsHere = restored && saved.Pigeons != null && saved.Pigeons.Count > 0;
        if (tree != null && tree.FirstPigeonOpensItsArea && tree.AreasNeedAPigeon && !pigeonsHere)
        {
            if (Model.UnlockedCount == 1)
            {
                CityDistrict open = Model.Districts.Find(d => d.Unlocked);
                if (open.Alive >= open.Population) open.Unlocked = false;
            }
        }
        else if (Model.UnlockedCount == 0) Model.UpdateUnlocks(TotalDataMined(), 1);
        _unlockWait = SecondsBetweenUnlocks;
        Model.DistrictUnlocked += OnDistrictUnlocked;
        // An uprising that was already dealt with doesn't start again after a restart.
        UprisingDone = restored && uprisingDone;
        _uprisingStarted = UprisingDone;
        UprisingActive = false;

        if (View != null) View.BuildCity();
    }

    #endregion

    // Square meters of sidewalk and squares in each district, where humans can be.
    private static int[] FootpathPerDistrict(StreetMap street)
    {
        var room = new int[street.Overview.Districts.Count];
        for (int y = 0; y < street.Size; y++)
            for (int x = 0; x < street.Size; x++)
            {
                StreetTile t = street.Get(x, y);
                if ((t != StreetTile.Sidewalk && t != StreetTile.Plaza && t != StreetTile.Sand) || !street.IsWalkable(x, y)) continue;
                int d = street.DistrictAt(x, y);
                if (d >= 0) room[d]++;
            }
        return room;
    }

    // The district with room to walk that's closest to the middle of the map.
    private int BestStart(CityMap map, int[] room)
    {
        int best = map.StartDistrict;
        float bestDistance = float.MaxValue;
        for (int d = 0; d < map.Districts.Count; d++)
        {
            if (room[d] < MinFootpath) continue;
            CityRect a = map.Districts[d].Area;
            float dx = a.X + a.W * 0.5f - map.Width * 0.5f, dy = a.Y + a.H * 0.5f - map.Height * 0.5f;
            float distance = dx * dx + dy * dy;
            if (distance < bestDistance) { bestDistance = distance; best = d; }
        }
        return best;
    }

    // The starting district first, then the ones closest to it.
    private static List<int> UnlockOrder(CityMap map)
    {
        var order = new List<int>();
        for (int i = 0; i < map.Districts.Count; i++) order.Add(i);
        CityRect start = map.Districts[map.StartDistrict].Area;
        order.Sort((a, b) =>
        {
            int da = Distance(map.Districts[a].Area, start), db = Distance(map.Districts[b].Area, start);
            return da != db ? da.CompareTo(db) : a.CompareTo(b);
        });
        return order;
    }

    private static int Distance(CityRect a, CityRect b) => Mathf.Abs(a.X - b.X) / Mathf.Max(1, a.W) + Mathf.Abs(a.Y - b.Y) / Mathf.Max(1, a.H);

    private static double TotalDataMined() =>
        GameManager.instance != null ? GameManager.instance.TotalResourceCount.ToDouble() : 0.0;

    private void OnDistrictUnlocked(int district)
    {
        // Before Key Loggers the city isn't there yet, so its districts open quietly (and with protest rounds,
        // where every area is open at once).
        if (ProtestRound.ReplacesCity || View == null || !CityAvailable || !ViewSettings.UnlockNotifications) return;
        View.ShowAd("NEW AREA UNLOCKED", $"{Model.Districts[district].Name} is open.\nIts humans are waiting.", new Color(0.2f, 0.7f, 0.35f), 5f, OpenCity);
    }
}
