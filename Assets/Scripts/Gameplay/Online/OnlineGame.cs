using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Talks to the game's online sheet: the developer statistics (a snapshot every minute plus what happened, in the
// "AI Takeover Stats" Google Sheet) and the leaderboard. The sheet's Apps Script web app is the only server
// (see Tools/Leaderboard/Code.gs and its setup steps). Its URL is public on purpose: a browser game can't
// keep a secret, so the script checks what it's sent instead.
// It sits in the scene as "Online" (AI Takeover > Place script-made objects in the scene), or is made when
// the game starts. Without a Server Url nothing is sent and the leaderboard says it isn't set up.
public class OnlineGame : MonoBehaviour
{
    public static OnlineGame Instance { get; private set; }

    // The "AI Takeover Stats" sheet's web app (its URL is public on purpose, see above).
    public const string SheetUrl = "https://script.google.com/macros/s/AKfycbxplXYl-VvIFVXZSZ9X4e4evtlhtrZmVo0IOrfvqTUE4WUtQxwsk6GFUetKuYXneA3z7A/exec";

    [Tooltip("The Web app URL of the sheet's Apps Script (Deploy > Manage deployments). Empty: offline.")]
    public string ServerUrl = SheetUrl;

    // An Online object put in the scene before the sheet existed has an empty Server Url: it gets the sheet's.
    [SerializeField, HideInInspector] private int _settingsVersion;
    private bool UpgradeSettings()
    {
        if (_settingsVersion >= 1) return false;
        _settingsVersion = 1;
        if (string.IsNullOrEmpty(ServerUrl)) ServerUrl = SheetUrl;
        return true;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (UpgradeSettings()) SoundManager.MarkChanged(this);
    }
#endif
    [Tooltip("Send the developer statistics (anonymous: a random id per browser).")]
    public bool SendStats = true;
    [Tooltip("Seconds of play between snapshots (data, income, upgrades...). Events go with them.")]
    public float SnapshotSeconds = 60f;
    [Tooltip("Seconds between sending the leaderboard scores (they also go when the leaderboard opens).")]
    public float ScoresSeconds = 120f;
    [Tooltip("How many places each leaderboard tab shows.")]
    public int BoardSize = 50;
    [Tooltip("An ad moment is noted when the research being done would take longer than this many minutes.")]
    public float SlowResearchMinutes = 10f;

    public bool IsSetUp => !string.IsNullOrEmpty(ServerUrl) && ServerUrl.StartsWith("https://");

    private float _snapshotTimer, _scoresTimer, _researchCheck;
    private bool _sending;
    private double _stolenAtLastSnapshot, _spentAtLastSnapshot;
    private string _slowResearchNoted;

    public static OnlineGame Create()
    {
        OnlineGame existing = FindObjectOfType<OnlineGame>(true);
        if (existing != null) return existing;
        var go = new GameObject("Online (runtime)");
        go.transform.SetParent(RuntimeObjects.Root, false);
        return go.AddComponent<OnlineGame>();
    }

#if UNITY_EDITOR
    // Puts it in the scene, in the editor. False when it's there already.
    public static bool PlaceInScene()
    {
        if (FindObjectOfType<OnlineGame>(true) != null) return false;
        new GameObject("Online").AddComponent<OnlineGame>();
        return true;
    }
#endif

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
        UpgradeSettings();
    }

    private void Start()
    {
        GameStats.LoadUnsent();
        GameStats.SessionStarted();
        string platform = Platform();
        GameStats.Event("session_start", platform, Screen.width, Screen.height);
        GameManager game = GameManager.instance;
        if (game != null && game.SecondsAway > 60)
        {
            GameStats.Event("came_back", "", game.SecondsAway, game.EarnedWhileAway.ToDouble());
            GameStats.AdMoment("came back after being away", game.SecondsAway);
        }
        EnemyController.DataStolen += OnDataStolen;
        GameManager.UpgradeBought += OnUpgradeBought;
        ResearchTree.Completed += OnResearchDone;
        Boosts.Started += OnBoostStarted;
        _snapshotTimer = Mathf.Min(10f, SnapshotSeconds);   // a first snapshot soon after starting
        _scoresTimer = ScoresSeconds;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        EnemyController.DataStolen -= OnDataStolen;
        GameManager.UpgradeBought -= OnUpgradeBought;
        ResearchTree.Completed -= OnResearchDone;
        Boosts.Started -= OnBoostStarted;
        GameStats.Save();
    }

    private void OnDataStolen(BreakInfinity.BigDouble amount) => GameStats.DataStolen(amount.ToDouble());
    private void OnResearchDone(ResearchItem item) => GameStats.Event("research_done", item != null ? item.Title : "");
    private void OnBoostStarted(BoostType type) => GameStats.Event("power_up", Boosts.Names[(int)type]);

    private void OnUpgradeBought(ResourceUpgrade upgrade)
    {
        // The cost and count come from GameManager.LastPurchase (set just before this).
        GameManager.Purchase last = GameManager.LastPurchase;
        GameStats.UpgradeBought(upgrade != null ? upgrade.Title : "", last.Count, last.Cost, upgrade != null ? upgrade.Level : 0);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool playing = Time.timeScale > 0f && SceneTimer.timerIsRunning && Application.isFocused;
        if (playing) GameStats.AddPlayTime(dt);
        else GameStats.TypingPaused();

        _researchCheck -= dt;
        if (_researchCheck <= 0f)
        {
            _researchCheck = 15f;
            CheckSlowResearch();
        }

        if (!playing) return;
        _snapshotTimer -= dt;
        if (_snapshotTimer <= 0f)
        {
            _snapshotTimer = Mathf.Max(10f, SnapshotSeconds);
            GameStats.Save();
            if (SendStats && IsSetUp && !_sending) StartCoroutine(SendSnapshot());
        }
        _scoresTimer -= dt;
        if (_scoresTimer <= 0f)
        {
            _scoresTimer = Mathf.Max(20f, ScoresSeconds);
            SendScores();
        }
    }

    private void OnApplicationPause(bool paused)
    {
        if (paused) GameStats.Save();
    }

    // The research being done would take a long time at this income: a good moment for a speed-up offer.
    private void CheckSlowResearch()
    {
        ResearchTree tree = ResearchTree.Instance;
        GameManager game = GameManager.instance;
        if (tree == null || game == null || tree.Active == null) return;
        double left = (tree.Active.DataNeeded - tree.Progress(tree.Active)).ToDouble();
        double perSecond = Math.Max(1e-9, game.CurrentResourcePerSecond.ToDouble());
        double minutes = left / perSecond / 60.0;
        if (minutes < SlowResearchMinutes || _slowResearchNoted == tree.Active.Title) return;
        _slowResearchNoted = tree.Active.Title;
        GameStats.AdMoment("research will take long: " + tree.Active.Title, Math.Round(minutes, 1));
    }

    // "computer WebGLPlayer", plus " (dev panel)" for a save the developer panel changed.
    public static string Platform() =>
        $"{(Application.isMobilePlatform ? "mobile" : "computer")} {Application.platform}{(GameStats.DevPanelWasUsed ? " (dev panel)" : "")}";

    #region Snapshots and events

    [Serializable]
    private class StatsMessage
    {
        public string action = "stats", player, session, platform, version;
        public Snapshot snapshot;
        public List<GameStats.StatEvent> events;
    }

    [Serializable]
    private class Snapshot
    {
        public string at, research, upgrades;
        public double play, totalPlay, current, total, perSecond, perClick, spent, spentSince, stolen, stolenSince,
                      kills, streak, bestStreak, typing, multiplier, dataBoost, researchLeft, pigeons;
        public int sessions;
    }

    private Snapshot TakeSnapshot()
    {
        GameManager game = GameManager.instance;
        KeyboardManager keys = KeyboardManager.Instance;
        ResearchTree tree = ResearchTree.Instance;
        var s = new Snapshot
        {
            at = DateTime.UtcNow.ToString("o"),
            play = Math.Round(GameStats.SessionSeconds, 1),
            totalPlay = Math.Round(GameStats.PlaySeconds, 1),
            sessions = GameStats.Sessions,
            spent = GameStats.Spent,
            spentSince = GameStats.Spent - _spentAtLastSnapshot,
            stolen = GameStats.Stolen,
            stolenSince = GameStats.Stolen - _stolenAtLastSnapshot,
            kills = GameStats.Kills,
            bestStreak = GameStats.BestStreak,
            typing = Math.Round(GameStats.BestTyping),
            multiplier = Math.Round(GameStats.BestMultiplier, 3),
            dataBoost = Boosts.Data,
            streak = keys != null ? keys.StreakCount : 0,
        };
        _spentAtLastSnapshot = GameStats.Spent;
        _stolenAtLastSnapshot = GameStats.Stolen;
        if (game != null)
        {
            s.current = Clean(game.CurrentResourceCount.ToDouble());
            s.total = Clean(game.TotalResourceCount.ToDouble());
            s.perSecond = Clean(game.CurrentResourcePerSecond.ToDouble());
            s.perClick = Clean(game.ResourcePerClickUpgrade.ToDouble());
            var levels = new StringBuilder();
            foreach (var (id, upgrade) in game.AllUpgrades())
            {
                if (upgrade.Level <= 0) continue;
                if (levels.Length > 0) levels.Append(", ");
                levels.Append(id).Append(' ').Append(upgrade.Level);
            }
            s.upgrades = levels.ToString();
        }
        if (tree != null)
        {
            s.pigeons = tree.PlacedPigeons.Count;
            if (tree.Active != null)
            {
                s.research = tree.Active.Title;
                s.researchLeft = Clean((tree.Active.DataNeeded - tree.Progress(tree.Active)).ToDouble());
            }
        }
        return s;
    }

    private IEnumerator SendSnapshot()
    {
        _sending = true;
        var events = new List<GameStats.StatEvent>(GameStats.Pending);
        GameStats.Pending.Clear();
        GameStats.Sending.AddRange(events);
        var message = new StatsMessage
        {
            player = GameStats.PlayerId, session = GameStats.SessionId, platform = Platform(),
            version = Application.version, snapshot = TakeSnapshot(), events = events
        };
        bool ok = false;
        yield return Post(JsonUtility.ToJson(message), (success, _) => ok = success);
        foreach (GameStats.StatEvent e in events) GameStats.Sending.Remove(e);
        // Saved again straight away, so the list of unsent events no longer holds the ones that got through (closing
        // the game before the next save would send them twice).
        GameStats.Save();
        PlayerPrefs.Save();
        // Not sent: the events go back in the queue for the next try.
        if (!ok)
        {
            GameStats.Pending.InsertRange(0, events);
            if (GameStats.Pending.Count > GameStats.MaxPending)
                GameStats.Pending.RemoveRange(0, GameStats.Pending.Count - GameStats.MaxPending);
        }
        _sending = false;
    }

    #endregion

    #region Leaderboard

    public static readonly string[] Boards = { "mined", "kills", "typing", "streak", "multiplier" };

    [Serializable]
    private class ScoresMessage
    {
        public string action = "scores", player, platform;
        public double mined, kills, typing, streak, multiplier;
        public string minedText, killsText, typingText, streakText, multiplierText;
    }

    [Serializable]
    public class BoardRow
    {
        public int rank;
        public string name, text;
        public double value;
        public bool me;
    }

    [Serializable]
    public class BoardResult
    {
        public bool ok;
        public string error, board, name;
        public BoardRow[] rows;
        public int myRank, players;
    }

    private string ScoresJson()
    {
        var m = new ScoresMessage { player = GameStats.PlayerId, platform = Platform() };
        m.mined = GameStats.BoardValue("mined"); m.minedText = GameStats.BoardText("mined", m.mined);
        m.kills = GameStats.BoardValue("kills"); m.killsText = GameStats.BoardText("kills", m.kills);
        m.typing = GameStats.BoardValue("typing"); m.typingText = GameStats.BoardText("typing", m.typing);
        m.streak = GameStats.BoardValue("streak"); m.streakText = GameStats.BoardText("streak", m.streak);
        m.multiplier = GameStats.BoardValue("multiplier"); m.multiplierText = GameStats.BoardText("multiplier", m.multiplier);
        return JsonUtility.ToJson(m);
    }

    // The best scores so far (the sheet keeps the highest of each).
    public void SendScores(Action done = null)
    {
        // Not from a save the developer panel changed.
        if (!IsSetUp || GameStats.DevPanelWasUsed) { done?.Invoke(); return; }
        StartCoroutine(Post(ScoresJson(), (_, __) => done?.Invoke()));
    }

    // One tab of the leaderboard: the top places, and where this player is (even before joining).
    public void GetBoard(string board, Action<BoardResult> done)
    {
        if (!IsSetUp) { done(new BoardResult { ok = false, error = "offline" }); return; }
        double mine = GameStats.BoardValue(board);
        string url = ServerUrl + (ServerUrl.Contains("?") ? "&" : "?") +
                     $"action=top&board={board}&size={BoardSize}&player={GameStats.PlayerId}&value={mine.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}";
        StartCoroutine(Get(url, (ok, text) => done(Parse(ok, text))));
    }

    [Serializable]
    private class JoinMessage { public string action = "join", player, name, platform; }

    // Takes a username (the sheet says if it's taken). The scores go with it.
    public void Join(string name, Action<BoardResult> done)
    {
        if (!IsSetUp) { done(new BoardResult { ok = false, error = "offline" }); return; }
        string json = JsonUtility.ToJson(new JoinMessage { player = GameStats.PlayerId, name = name, platform = Platform() });
        StartCoroutine(Post(json, (ok, text) =>
        {
            BoardResult result = Parse(ok, text);
            if (!result.ok)
            {
                done(result);
                return;
            }
            GameStats.PlayerName = string.IsNullOrEmpty(result.name) ? name : result.name;
            // The scores first, so the board shown right after joining has them (not 0).
            SendScores(() => done(result));
        }));
    }

    private static BoardResult Parse(bool ok, string text)
    {
        if (!ok) return new BoardResult { ok = false, error = "unreachable" };
        try
        {
            BoardResult result = JsonUtility.FromJson<BoardResult>(text);
            return result ?? new BoardResult { ok = false, error = "unreachable" };
        }
        catch (Exception) { return new BoardResult { ok = false, error = "unreachable" }; }
    }

    #endregion

    #region HTTP

    // The sheet's script can take over 30 s to answer. Requests run in the background (nothing waits on them),
    // and stats that don't get through go back in the queue for the next try.
    private const int RequestTimeout = 60;

    // Plain text, so the browser sends it straight to the Apps Script (no CORS preflight).
    private IEnumerator Post(string json, Action<bool, string> done)
    {
        using (var request = new UnityWebRequest(ServerUrl, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)) { contentType = "text/plain;charset=utf-8" };
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = RequestTimeout;
            yield return request.SendWebRequest();
            bool ok = request.result == UnityWebRequest.Result.Success;
            done(ok, ok ? request.downloadHandler.text : request.error);
        }
    }

    private IEnumerator Get(string url, Action<bool, string> done)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = RequestTimeout;
            yield return request.SendWebRequest();
            bool ok = request.result == UnityWebRequest.Result.Success;
            done(ok, ok ? request.downloadHandler.text : request.error);
        }
    }

    #endregion

    private static double Clean(double v) => double.IsNaN(v) || double.IsInfinity(v) ? 0 : v;
}
