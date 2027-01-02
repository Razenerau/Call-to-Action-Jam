using System;
using System.Collections.Generic;
using BreakInfinity;
using UnityEngine;

// Saving progress (see "Save progress" in the planner doc): data, upgrades, the city and the campaign are
// kept in PlayerPrefs, so leaving the game and coming back carries on where the player was. PlayerPrefs
// also works in the browser build. The game saves every few seconds, after each upgrade and when it's
// closed or put in the background, and loads when the Main scene starts.
//
// Also saved: the typing streak and the humans protesting right now (where they stand and what they've
// stolen). Not saved: power-ups. While the game is closed the automation upgrades keep mining (see
// GameManager.LoadProgress); protesters don't steal in that time.
//
// To start over: in the Unity editor, AI Takeover > Delete saved progress (or untick Save Progress on
// the GameManager to play without saving or loading at all).
[Serializable]
public class SaveData
{
    // 2: saves with the research tree. Older saves are ignored (the game starts fresh).
    public const int CurrentVersion = 2;
    public int Version = CurrentVersion;
    public string SavedAt;

    public double DataM; public long DataE;              // data the player has now
    public double TotalM; public long TotalE;            // total data mined
    public double PerSecondM; public long PerSecondE;    // passive data per second
    public double PerClickM; public long PerClickE;      // data per key

    public List<UpgradeSave> Upgrades = new List<UpgradeSave>();
    // How the data per key and per second came from the upgrades' levels. Saves with an older number get them worked out
    // again from the levels when they load (2: 1.5x every 25 levels, with the same totals as before at 100, 200...).
    public const int CurrentUpgradeFormula = 2;
    public int UpgradeFormula;

    public bool CityUnlocked;                            // Key Loggers bought
    public double MinedSinceCityOpened;                   // data mined since the city opened (the first protest waits for some)
    public bool HasCity;
    public int Stage;                                    // campaign neighborhood
    public string CityName;
    public int MapSeed, StreetSeed;                      // so the neighborhood is laid out the same way again (0: not saved)
    public bool UprisingDone;                            // the uprising here has already been dealt with
    public bool UprisingActive;                          // ...or is going on right now
    public List<ProtesterSave> Protesters = new List<ProtesterSave>();
    public int StreakCount;                              // the typing streak
    public List<DistrictSave> Districts = new List<DistrictSave>();

    public bool HasResearch;                             // false in saves from before the research tree
    public bool ResearchUnlocked;
    public string ActiveResearch;
    public List<ResearchSave> Research = new List<ResearchSave>();
    public List<Vector2> Pigeons = new List<Vector2>();      // pigeons placed on the map (meters), in PigeonCity
    public string PigeonCity;
    public int ResearchKillsMade;                        // every protester killed this run, counted toward research or not
    public int ResearchKillsEarned;                      // protesters killed in protest rounds (research spends them)
    public int ResearchKillsSpent;                       // ...and how many of them research has spent
    public int SnakePlays, SnakeHardPlays, FlappyPlays, FlappyHardPlays;
    public int FlappyGames;                              // Circuit Flapper and Circuit Crusher played to the end
    public bool FlappyWallLives;                         // Circuit Crusher was won at its highest goal: red walls have lives
    public int BricksPlays, PigeonPlays, SwarmPlays, StackPlays;   // the newer captchas' steps (their goal grows)
    public int ProtestRounds;                            // protest rounds played (the first one comes sooner)
    public int ProtestRoundsWon;                         // protest rounds that cleared their area (the board grows)
    public bool ProtestCarTutorialDone;                  // the car tutorial round was played (after Car Hack)
    public bool FreshStart;                              // the next prestige's first start: data and upgrades as in the scene
    public int GamePrestige;                             // prestiges done (Takeover, then a new city): 0 in the first run
    public double RunSeconds;                            // seconds played since this run (prestige) started
    public int ProtestRoundsThisRun;                     // protest rounds played since this run started
    public int ProtestLostInARow;                        // protests in a row that didn't clear their area (backup grows)
    public string ResearchPickOwed;                      // a research was done and the next one not chosen yet (its item)   // captchas played (their goal grows)
}

[Serializable]
public class ResearchSave
{
    public string Id;
    public bool Done;
    public double ProgressM; public long ProgressE;
}

[Serializable]
public class UpgradeSave
{
    public string Id;
    public int Bought;
    public double CostM; public long CostE;
}

[Serializable]
public class ProtesterSave
{
    public int District, Group;
    public float X, Y;                                   // meters
    public float Seconds;                                // how long they had been protesting
    public double StolenM; public long StolenE;
}

[Serializable]
public class DistrictSave
{
    public string Name;
    public double UnlockAt;
    public int Population;
    public int Alive;
    public bool Unlocked;
}

public static class SaveGame
{
    private const string Key = "AITakeover.Save";

    private static SaveData _loaded;
    private static bool _read;

    // The save found when the game started (null when there is none, or saving is off).
    public static SaveData Loaded
    {
        get
        {
            if (!_read)
            {
                _read = true;
                _loaded = Read();
            }
            return _loaded;
        }
    }

    // Reads the save again (the Main scene was loaded again).
    public static void Reload() => _read = false;

    public static bool Enabled => GameManager.instance == null || GameManager.instance.SaveProgress;

    public static SaveData Read()
    {
        if (!PlayerPrefs.HasKey(Key)) return null;
        try
        {
            SaveData data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(Key));
            return data != null && data.Version == SaveData.CurrentVersion ? data : null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("Saved progress couldn't be read, starting fresh: " + e.Message);
            return null;
        }
    }

    // Writes this save as it is (the next prestige's fresh start, see GamePrestige).
    public static void Write(SaveData data)
    {
        if (data == null) return;
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
        _read = false;
    }

    // The save as it's written ("" when there is none), for its online copy (OnlineSave).
    public static string RawJson => PlayerPrefs.GetString(Key, "");

    // Puts progress from online in place of this browser's. The old one is kept aside, in case it's ever needed.
    public static void Replace(string json)
    {
        if (PlayerPrefs.HasKey(Key)) PlayerPrefs.SetString(Key + ".Replaced", PlayerPrefs.GetString(Key));
        PlayerPrefs.SetString(Key, json);
        PlayerPrefs.Save();
        _read = false;
    }

    public static void Delete()
    {
        PlayerPrefs.DeleteKey(Key);
        OnlineSave.Forget();
        WelcomeBackBonus.Forget();
        PlayerPrefs.Save();
        _loaded = null;
        _read = true;
    }

    // Writes what's going on now. Does nothing until the game has really started.
    public static void Save()
    {
        if (!Enabled || GameManager.instance == null || !GameManager.instance.ProgressLoaded) return;
        SaveData data = Capture();
        PlayerPrefs.SetString(Key, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    private static SaveData Capture()
    {
        GameManager game = GameManager.instance;
        var data = new SaveData { SavedAt = DateTime.UtcNow.ToString("o") };
        Split(game.CurrentResourceCount, out data.DataM, out data.DataE);
        Split(game.TotalResourceCount, out data.TotalM, out data.TotalE);
        Split(game.CurrentResourcePerSecond, out data.PerSecondM, out data.PerSecondE);
        Split(game.ResourcePerClickUpgrade, out data.PerClickM, out data.PerClickE);

        foreach (var (id, upgrade) in game.AllUpgrades())
        {
            var u = new UpgradeSave { Id = id, Bought = game.TimesBought(upgrade) };
            Split(upgrade.CurrentUpgradeCost, out u.CostM, out u.CostE);
            data.Upgrades.Add(u);
        }
        data.UpgradeFormula = SaveData.CurrentUpgradeFormula;

        if (KeyboardManager.Instance != null) data.StreakCount = KeyboardManager.Instance.StreakCount;
        if (ResearchTree.Instance != null) ResearchTree.Instance.Capture(data);
        if (CaptchaManager.Instance != null) CaptchaManager.Instance.Capture(data);
        data.ResearchPickOwed = ResearchCompleteWindow.PickOwed;
        if (ProtestRound.Instance != null) ProtestRound.Instance.Capture(data);
        data.GamePrestige = global::GamePrestige.Number;
        data.RunSeconds = global::GamePrestige.RunSeconds;

        CityManager city = CityManager.Instance;
        if (city != null)
        {
            data.CityUnlocked = city.CityAvailable;
            data.MinedSinceCityOpened = city.MinedSinceUnlock;
            SaveData last = Loaded;
            if (city.RestorePending && last != null && last.HasCity)
            {
                // The saved neighborhood hasn't been put back yet: keep it as it was.
                data.HasCity = true;
                data.Stage = last.Stage;
                data.CityName = last.CityName;
                data.MapSeed = last.MapSeed;
                data.StreetSeed = last.StreetSeed;
                data.UprisingDone = last.UprisingDone;
                data.UprisingActive = last.UprisingActive;
                data.Protesters = last.Protesters;
                data.Districts = last.Districts;
            }
            else if (city.InCampaign)
            {
                data.HasCity = true;
                data.Stage = city.Stage;
                // While a neighborhood is still loading only which one it is gets saved (it starts fresh).
                if (city.Model != null && !city.IsLoading)
                {
                    data.CityName = city.Model.CityName;
                    data.MapSeed = city.MapSeed;
                    data.StreetSeed = city.StreetSeed;
                    data.UprisingDone = city.UprisingDone;
                    data.UprisingActive = city.UprisingActive;
                    data.Protesters = city.ProtestersToSave();
                    foreach (CityDistrict d in city.Model.Districts)
                        data.Districts.Add(new DistrictSave { Name = d.Name, UnlockAt = d.UnlockAt, Population = d.Population, Alive = d.Alive, Unlocked = d.Unlocked });
                }
            }
        }
        return data;
    }

    // Saves within the next moment (the runner does it), e.g. right after a research item is picked.
    public static void SaveSoon() => SaveGameRunner.Soon();

    public static void Split(BigDouble value, out double mantissa, out long exponent)
    {
        mantissa = value.Mantissa;
        exponent = value.Exponent;
    }

    public static BigDouble Join(double mantissa, long exponent) => new BigDouble(mantissa, exponent);

#if UNITY_EDITOR
    [UnityEditor.MenuItem("AI Takeover/Delete saved progress")]
    private static void DeleteFromMenu()
    {
        Delete();
        Debug.Log("Saved progress deleted. The next Play starts a new game.");
    }
#endif
}

// Saves every few seconds and when the game is closed or put in the background. Made by GameManager.
public class SaveGameRunner : MonoBehaviour
{
    public float Interval = 5f;
    private float _timer;

    private static SaveGameRunner _instance;
    public static void Soon()
    {
        if (_instance != null) _instance._timer = Mathf.Min(_instance._timer, 0.2f);
    }

    private void Awake() => _instance = this;

    private void OnEnable() => GameManager.UpgradeBought += OnUpgradeBought;
    private void OnDisable() => GameManager.UpgradeBought -= OnUpgradeBought;

    private void OnUpgradeBought(ResourceUpgrade upgrade) => _timer = Mathf.Min(_timer, 0.2f);

    private void Update()
    {
        _timer -= Time.unscaledDeltaTime;
        if (_timer > 0f) return;
        _timer = Interval;
        SaveGame.Save();
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) SaveGame.Save();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) SaveGame.Save();
    }

    private void OnApplicationQuit() => SaveGame.Save();
}
