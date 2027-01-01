using System;
using System.Collections.Generic;
using UnityEngine;

// Statistics and leaderboard records (see "Statistics" and "Leaderboard" in the planner doc).
// The game reports what happens here (keys, streaks, kills, protests, upgrades, bonuses...). The records
// (best streak, fastest typing, kills...) are kept in this browser and go to the leaderboard; the events and
// a snapshot every minute go to the developer statistics sheet (OnlineGame sends them).
// Players are anonymous: a random id made in this browser, and a username only if they join the leaderboard.
public static class GameStats
{
    private const string RecordsKey = "AITakeover.Stats";
    private const string PlayerKey = "AITakeover.PlayerId";
    private const string NameKey = "AITakeover.PlayerName";
    private const string UnsentKey = "AITakeover.StatsUnsent";

    [Serializable]
    private class Records
    {
        public double Kills, ProtestersKilled, BestMultiplier = 1, Spent, Stolen, PlaySeconds, BestMined;
        public int BestStreak, Sessions, Protests, Bonuses, CaptchasWon, CaptchasLost, UpgradesBought;
        public float BestTyping;
        public bool DevPanel;
    }

    private static Records _records;
    private static Records R
    {
        get
        {
            if (_records != null) return _records;
            string json = PlayerPrefs.GetString(RecordsKey, "");
            try { _records = string.IsNullOrEmpty(json) ? new Records() : JsonUtility.FromJson<Records>(json); }
            catch (Exception) { _records = new Records(); }
            if (_records == null) _records = new Records();
            return _records;
        }
    }

    // This browser's player: a random id, made once. It stays when progress is erased.
    public static string PlayerId
    {
        get
        {
            string id = PlayerPrefs.GetString(PlayerKey, "");
            if (string.IsNullOrEmpty(id))
            {
                id = Guid.NewGuid().ToString("N");
                PlayerPrefs.SetString(PlayerKey, id);
                PlayerPrefs.Save();
            }
            return id;
        }
    }

    // The leaderboard username, or "" before joining.
    public static string PlayerName
    {
        get => PlayerPrefs.GetString(NameKey, "");
        set { PlayerPrefs.SetString(NameKey, value ?? ""); PlayerPrefs.Save(); }
    }
    public static bool Joined => !string.IsNullOrEmpty(PlayerName);

    // This visit: a new id each time the game starts.
    public static readonly string SessionId = Guid.NewGuid().ToString("N").Substring(0, 12);
    // Seconds played this visit (counted by OnlineGame while the game runs).
    public static double SessionSeconds;

    #region Records (the leaderboard)

    public static double Kills => R.Kills;
    public static int BestStreak => R.BestStreak;
    public static float BestTyping => R.BestTyping;
    public static double BestMultiplier => R.BestMultiplier;
    public static double Spent => R.Spent;
    public static double Stolen => R.Stolen;
    public static double PlaySeconds => R.PlaySeconds;
    public static int Sessions => R.Sessions;

    // Total data mined: the save's total, or the best it ever was (it starts over when progress is erased).
    public static double BestMined
    {
        get
        {
            double now = GameManager.instance != null ? Safe(GameManager.instance.TotalResourceCount.ToDouble()) : 0;
            if (now > R.BestMined) R.BestMined = now;
            return R.BestMined;
        }
    }

    // The value of a leaderboard tab, and how it's shown.
    public static double BoardValue(string board)
    {
        switch (board)
        {
            case "mined": return BestMined;
            case "kills": return R.Kills;
            case "typing": return Math.Round(R.BestTyping);
            case "streak": return R.BestStreak;
            case "multiplier": return Math.Round(R.BestMultiplier, 2);
        }
        return 0;
    }

    public static string BoardText(string board, double value)
    {
        switch (board)
        {
            case "mined": return Adding.FormatBytesTitle(value);
            case "kills": return $"{value:N0}";
            case "typing": return $"{value:0} letters/min";
            case "streak": return $"{value:N0}";
            case "multiplier": return $"x{value:0.##}";
        }
        return value.ToString();
    }

    #endregion

    #region What the game reports

    // Events waiting to be sent (OnlineGame takes them every minute). Capped, oldest dropped.
    [Serializable]
    public class StatEvent
    {
        public string type, detail, at;
        public double value, value2, play;
    }
    public static readonly List<StatEvent> Pending = new List<StatEvent>();
    public const int MaxPending = 400;
    // Events on their way to the sheet (its script can take half a minute to answer). Saved with the ones waiting,
    // so closing the game before an answer doesn't lose them.
    public static readonly List<StatEvent> Sending = new List<StatEvent>();

    [Serializable]
    private class EventList { public List<StatEvent> Items = new List<StatEvent>(); }

    // Events saved by an earlier session that never reached the sheet go first in the queue.
    public static void LoadUnsent()
    {
        string json = PlayerPrefs.GetString(UnsentKey, "");
        if (string.IsNullOrEmpty(json)) return;
        try
        {
            EventList list = JsonUtility.FromJson<EventList>(json);
            if (list != null && list.Items != null) Pending.InsertRange(0, list.Items);
        }
        catch (Exception) { }
        if (Pending.Count > MaxPending) Pending.RemoveRange(0, Pending.Count - MaxPending);
        PlayerPrefs.DeleteKey(UnsentKey);
    }

    private static void SaveUnsent()
    {
        var list = new EventList();
        list.Items.AddRange(Sending);
        list.Items.AddRange(Pending);
        if (list.Items.Count > MaxPending) list.Items.RemoveRange(0, list.Items.Count - MaxPending);
        if (list.Items.Count == 0) PlayerPrefs.DeleteKey(UnsentKey);
        else PlayerPrefs.SetString(UnsentKey, JsonUtility.ToJson(list));
    }

    public static void Event(string type, string detail = "", double value = 0, double value2 = 0)
    {
        if (Pending.Count >= MaxPending) Pending.RemoveAt(0);
        Pending.Add(new StatEvent
        {
            type = type, detail = detail ?? "", value = Safe(value), value2 = Safe(value2),
            at = DateTime.UtcNow.ToString("o"), play = Math.Round(SessionSeconds, 1)
        });
    }

    // A moment where an ad offering a bonus would be most welcome (the reason says why).
    public static void AdMoment(string reason, double value = 0) => Event("ad_moment", reason, value);

    private static readonly Queue<float> _keyTimes = new Queue<float>();
    public const float TypingWindowSeconds = 10f;

    // A right key (not a held golden key): the streak it reached and everything multiplying its data.
    public static void CorrectKey(int streak, double multiplier, bool held)
    {
        if (streak > R.BestStreak)
        {
            if (R.BestStreak > 0 && streak % 25 == 0) Event("streak_record", "", streak);
            R.BestStreak = streak;
        }
        if (multiplier > R.BestMultiplier + 1e-9)
        {
            R.BestMultiplier = multiplier;
            Event("multiplier_record", "", multiplier);
        }
        if (held) return;
        // Fastest typing: right letters in the last 10 seconds, per minute.
        float now = Time.unscaledTime;
        _keyTimes.Enqueue(now);
        while (_keyTimes.Count > 0 && now - _keyTimes.Peek() > TypingWindowSeconds) _keyTimes.Dequeue();
        float perMinute = _keyTimes.Count * (60f / TypingWindowSeconds);
        if (perMinute > R.BestTyping) R.BestTyping = perMinute;
    }

    // The game paused (menu, research): the typing window starts over, so the pause doesn't count.
    public static void TypingPaused() => _keyTimes.Clear();

    // The streak was lost to a wrong key (or dropped a tier when its timer ran out).
    public static void StreakEnded(int lost, string why)
    {
        if (lost <= 0) return;
        Event("streak_" + why, "", lost);
        if (why == "wrong" && lost >= 50) AdMoment("lost a big streak", lost);
    }

    public static void Killed(bool protester)
    {
        R.Kills++;
        if (protester) R.ProtestersKilled++;
    }

    // Protests: when each group started, how many joined, and what they stole.
    private class Protest { public float Started; public int People, Left; public double Stolen; }
    private static readonly Dictionary<int, Protest> _protests = new Dictionary<int, Protest>();

    public static void ProtesterJoined(int group)
    {
        if (!_protests.TryGetValue(group, out Protest p))
        {
            p = new Protest { Started = Time.time };
            _protests[group] = p;
            R.Protests++;
        }
        p.People++;
        p.Left++;
    }

    // A protester was killed, after protesting this many seconds with this much data stolen.
    public static void ProtesterKilled(int group, float seconds, double stolen)
    {
        if (!_protests.TryGetValue(group, out Protest p))
        {
            // A protest from before a reload: counted from here on.
            p = new Protest { Started = Time.time - seconds, People = 1, Left = 1 };
            _protests[group] = p;
        }
        p.Stolen += Safe(stolen);
        p.Left--;
        if (p.Left > 0) return;
        _protests.Remove(group);
        float took = Time.time - p.Started;
        Event("protest_answered", $"{p.People} people", took, p.Stolen);
        double current = GameManager.instance != null ? Safe(GameManager.instance.CurrentResourceCount.ToDouble()) : 0;
        if (p.Stolen > 0 && current > 0 && p.Stolen >= current * 0.1) AdMoment("a protest stole a lot", p.Stolen);
    }

    // A protest round ended: whoever is left of it isn't waited for any more.
    public static void ProtestOver(int group) => _protests.Remove(group);

    public static void DataStolen(double amount) => R.Stolen += Safe(amount);

    public static void UpgradeBought(string upgrade, int count, double cost, int level)
    {
        R.Spent += Safe(cost);
        R.UpgradesBought += count;
        Event("upgrade", upgrade, level, cost);
    }

    public static void Bonus(string what, double value)
    {
        R.Bonuses++;
        Event("bonus", what, value);
    }

    public static void Captcha(bool won, string game, int lives)
    {
        if (won) R.CaptchasWon++; else R.CaptchasLost++;
        Event(won ? "captcha_won" : "captcha_lost", game, lives);
        if (!won) AdMoment("lost a captcha");
    }

    #endregion

    // The developer panel changed something in this save: its scores don't go to the leaderboard any more, and its
    // statistics are marked (until progress is erased).
    public static bool DevPanelWasUsed => R.DevPanel;

    public static void DevPanelUsed(string what)
    {
        Event("dev_panel", what);
        if (R.DevPanel) return;
        R.DevPanel = true;
        Save();
    }

    // Counted by OnlineGame while the game runs.
    public static void AddPlayTime(double seconds)
    {
        SessionSeconds += seconds;
        R.PlaySeconds += seconds;
    }

    public static void SessionStarted()
    {
        R.Sessions++;
        Save();
    }

    public static void Save()
    {
        SaveUnsent();
        if (_records == null) return;
        PlayerPrefs.SetString(RecordsKey, JsonUtility.ToJson(_records));
    }

    // The records as text, to go with the online save, and back (with the player they belong to).
    public static string Export() => JsonUtility.ToJson(R);

    public static void Import(string records, string playerId, string playerName)
    {
        try { _records = string.IsNullOrEmpty(records) ? null : JsonUtility.FromJson<Records>(records); }
        catch (Exception) { _records = null; }
        if (_records == null) _records = new Records();
        PlayerPrefs.SetString(RecordsKey, JsonUtility.ToJson(_records));
        if (!string.IsNullOrEmpty(playerId)) PlayerPrefs.SetString(PlayerKey, playerId);
        PlayerPrefs.SetString(NameKey, playerName ?? "");
        PlayerPrefs.Save();
    }

    // Erase Progress: the records start over too (the leaderboard keeps the best ever sent).
    // The player id and username stay.
    public static void ResetProgress()
    {
        _records = new Records();
        Save();
        PlayerPrefs.Save();
    }

    private static double Safe(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;
}
