using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using BreakInfinity;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

// The online copy of the saved game. Once Typing Streak II is researched the progress also goes to the Supabase
// database, under a short code such as PIGEON7-CLOUD42-BAGEL9. The code (or an email, if the player adds one) brings it
// back in any browser. SaveCodeWindow shows all of it; the database is set up by Tools/OnlineSave/setup.sql.
//
// The save in the browser stays the one the game plays from. Everything here happens in the background: when the
// database can't be reached, the game goes on as before and this tries again later.
//
// Nothing is replaced without asking. Each online save has a number that goes up; sending on top of a number this
// browser hasn't seen is refused (the player played on another device since), and the player picks which one to keep.
// It makes itself when the game starts and stays through scene changes.
public class OnlineSave : MonoBehaviour
{
    public static OnlineSave Instance { get; private set; }
    private static OnlineSaveSettings Config => OnlineSaveSettings.Current;

    // Off for CrazyGames, or not set up yet: nothing of it shows.
    public static bool Available => Instance != null && Config.OnlineSaves && Config.IsSetUp;
    public static bool EmailAvailable => Available && Config.EmailRecovery;

    #region What's remembered in this browser

    [Serializable]
    private class Memory
    {
        public string Code = "";
        public int Revision;          // the online save's number this browser last had
        public string Writer = "";    // this browser (a random id)
        public bool Kept;             // the player has the code safe (said so, added an email, or used the code)
        public bool HasEmail;
        public string Email = "";     // k***@gmail.com
        public bool Due;              // Typing Streak II was reached
        public int TimesAsked;
        public double AskAgainAt;     // seconds played
        public bool DontAsk;
    }

    private const string MemoryKey = "AITakeover.OnlineSave";
    private static Memory _memory;
    private static Memory M
    {
        get
        {
            if (_memory != null) return _memory;
            try { _memory = JsonUtility.FromJson<Memory>(PlayerPrefs.GetString(MemoryKey, "")); }
            catch (Exception) { _memory = null; }
            if (_memory == null) _memory = new Memory();
            if (string.IsNullOrEmpty(_memory.Writer)) _memory.Writer = Guid.NewGuid().ToString("N");
            return _memory;
        }
    }

    private static void Remember()
    {
        PlayerPrefs.SetString(MemoryKey, JsonUtility.ToJson(M));
        PlayerPrefs.Save();
    }

    public static string Code => M.Code ?? "";
    public static bool HasCode => !string.IsNullOrEmpty(M.Code);
    public static bool Kept => M.Kept;
    public static bool Offered => M.Due;   // Typing Streak II was reached
    public static bool HasEmail => M.HasEmail;
    public static string Email => M.Email ?? "";
    // There's a code the player hasn't put somewhere safe: a dot on the MENU button.
    public static bool NeedsKeeping => Available && ((HasCode && !M.Kept) || TwoSaves);

    // Erase progress: the next game gets a code of its own. The old code still brings the old progress back.
    public static void Forget()
    {
        _memory = new Memory { Writer = M.Writer };
        Remember();
        if (Instance != null) Instance.StartOver();
    }

    #endregion

    #region Messages

    [Serializable]
    public class Summary
    {
        public double m; public long e;   // total data mined
        public int prestige;
        public string at;                 // when it was saved
    }

    [Serializable]
    private class Payload
    {
        public int v = 1;
        public string save, stats, player, name;
    }

    [Serializable]
    public class Listed { public string code, summary; }

    [Serializable]
    public class Reply
    {
        public bool ok;
        public string error, code, data, summary;
        public int revision;
        public bool has_email;
        public Listed[] saves;
    }

    [Serializable] private class CreateMessage { public string p_data, p_summary, p_writer; }
    [Serializable] private class PutMessage { public string p_code; public int p_revision; public string p_data, p_summary, p_writer; }
    [Serializable] private class CodeMessage { public string p_code; }
    [Serializable] private class OtpMessage { public string email; public bool create_user; }
    [Serializable] private class VerifyMessage { public string type = "email", email, token; }
    [Serializable] private class AuthReply { public string access_token, error_code, msg; }

    #endregion

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void SetUp()
    {
        if (Instance != null) return;
        var go = new GameObject(ObjectName);
        DontDestroyOnLoad(go);
        go.AddComponent<OnlineSave>();
    }
    private const string ObjectName = "Online Save";

    private void Awake()
    {
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        KeyboardManager.KeyTyped += OnKeyTyped;
        ResearchTree.Completed += OnResearchDone;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        KeyboardManager.KeyTyped -= OnKeyTyped;
        ResearchTree.Completed -= OnResearchDone;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        _checkedLocal = false;
        _researchDone = false;
        _quietFor = 0f;
        if (Available && scene.name == "Title") TitleSaveCode.Create();
    }

    private float _lastKey, _lastTouch, _quietFor;
    private Vector3 _mouse;
    private bool _researchDone, _checkedLocal;
    private float _tick;

    private void OnKeyTyped(string letter) => _lastKey = Time.unscaledTime;
    private void OnResearchDone(ResearchItem item) => _researchDone = true;

    private void Update()
    {
        if (!Available) return;
        if (Input.anyKey || Input.touchCount > 0 || Input.mousePosition != _mouse)
        {
            _lastTouch = Time.unscaledTime;
            _mouse = Input.mousePosition;
        }
        _quietFor = Quiet() ? _quietFor + Time.unscaledDeltaTime : 0f;

        _tick -= Time.unscaledDeltaTime;
        if (_tick > 0f) return;
        _tick = 0.25f;
        if (!InGame) return;
        CheckUnlock();
        CheckLocal();
        KeepOnline();
        Ask();
    }

    private static bool InGame => GameManager.instance != null && GameManager.instance.ProgressLoaded && SaveGame.Enabled;

    private void CheckUnlock()
    {
        if (M.Due) return;
        if (ResearchTree.BoughtLevel(ResearchEffect.TypingStreak) < Config.OfferAtTypingStreak && GamePrestige.Number <= 0) return;
        M.Due = true;
        Remember();
    }

    // There's an online save, but the game found none it could read in this browser and started over: that new game
    // must not replace the online one by itself.
    private void CheckLocal()
    {
        if (_checkedLocal) return;
        _checkedLocal = true;
        if (HasCode && SaveGame.Loaded == null) TwoSaves = true;
    }

    #region Keeping the online save up to date

    public enum OnlineState { NoCode, Saved, Unreachable, TwoSaves }

    // The online save has progress this browser doesn't know. Nothing is sent until the player picks one.
    public static bool TwoSaves { get; private set; }
    public static OnlineState State =>
        !HasCode ? (Instance != null && Instance._failures > 0 ? OnlineState.Unreachable : OnlineState.NoCode)
        : TwoSaves ? OnlineState.TwoSaves
        : Instance != null && Instance._failures > 0 ? OnlineState.Unreachable : OnlineState.Saved;
    // When the last online save got through, in this visit (unscaled time; below 0: not yet).
    public static float SavedOnlineAt { get; private set; } = -1f;

    private bool _sending;
    private int _failures;
    private float _nextSend;
    private string _lastSent;
    private int _game;   // goes up when the game in this browser is replaced: answers about the old one are ignored

    private void StartOver()
    {
        _game++;
        _sending = false;
        _failures = 0;
        _nextSend = 0f;
        _lastSent = null;
        TwoSaves = false;
        SavedOnlineAt = -1f;
    }

    private void KeepOnline()
    {
        if (_sending || TwoSaves || !M.Due || Time.unscaledTime < _nextSend) return;
        Send(null);
    }

    // Makes the online save (and its code), or brings it up to date. done: whether it worked.
    public void Send(Action<bool> done)
    {
        if (_sending || TwoSaves) { done?.Invoke(false); return; }
        if (InGame) SaveGame.Save();
        string save = SaveGame.RawJson;
        if (string.IsNullOrEmpty(save)) { done?.Invoke(false); return; }
        if (HasCode && save == _lastSent) { ScheduleNext(); done?.Invoke(true); return; }

        string data = JsonUtility.ToJson(new Payload
        {
            save = save, stats = GameStats.Export(), player = GameStats.PlayerId, name = GameStats.PlayerName
        });
        string summary = JsonUtility.ToJson(Summarize(SaveGame.Read()));
        bool making = !HasCode;
        string message = making
            ? JsonUtility.ToJson(new CreateMessage { p_data = data, p_summary = summary, p_writer = M.Writer })
            : JsonUtility.ToJson(new PutMessage { p_code = M.Code, p_revision = M.Revision, p_data = data, p_summary = summary, p_writer = M.Writer });
        int game = _game;
        _sending = true;
        StartCoroutine(Rpc(making ? "save_create" : "save_put", message, null, reply =>
        {
            if (game != _game) return;
            _sending = false;
            if (reply.ok)
            {
                if (making) M.Code = reply.code;
                M.Revision = reply.revision;
                if (!making) M.HasEmail = reply.has_email;
                Remember();
                _lastSent = save;
                _failures = 0;
                SavedOnlineAt = Time.unscaledTime;
                ScheduleNext();
            }
            else if (!making && reply.error == "newer")
            {
                TwoSaves = true;
                _failures = 0;
            }
            else if (!making && reply.error == "not_found")
            {
                // The code was deleted from the database: this game gets a new one, and the player is asked again.
                M.Code = "";
                M.Kept = M.HasEmail = M.DontAsk = false;
                M.Email = "";
                M.TimesAsked = 0;
                Remember();
                _nextSend = 0f;
            }
            else
            {
                // 30 seconds, then 1, 2, 4, 8 and at most 10 minutes.
                _failures++;
                _nextSend = Time.unscaledTime + Mathf.Min(600f, 30f * Mathf.Pow(2f, Mathf.Min(_failures - 1, 5)));
            }
            done?.Invoke(reply.ok);
        }));
    }

    private void ScheduleNext()
    {
        bool idle = Time.unscaledTime - _lastTouch > 120f;
        _nextSend = Time.unscaledTime + Mathf.Max(15f, idle ? Config.IdleUploadSeconds : Config.UploadSeconds);
    }

    // Leaving the game or its tab: one more save, if the last one isn't fresh.
    private void OnApplicationPause(bool paused) { if (paused) SendBeforeLeaving(); }
    private void OnApplicationFocus(bool focused) { if (!focused) SendBeforeLeaving(); }
    private void SendBeforeLeaving()
    {
        if (!Available || !HasCode || !InGame || TwoSaves || _failures > 0 || Time.unscaledTime - SavedOnlineAt < 10f) return;
        Send(null);
    }

    public static Summary Summarize(SaveData data) => data == null ? null : new Summary
    {
        m = data.TotalM, e = data.TotalE, prestige = data.GamePrestige, at = data.SavedAt
    };

    public static Summary ReadSummary(string json)
    {
        try { return JsonUtility.FromJson<Summary>(json); }
        catch (Exception) { return null; }
    }

    // "2.5 Terabytes mined, prestige 2, saved 3 hours ago"
    public static string Describe(Summary s)
    {
        if (s == null) return "Saved progress";
        string text = $"{Adding.FormatBytesTitle(new BigDouble(s.m, s.e))} mined";
        if (s.prestige > 0) text += $", prestige {s.prestige}";
        if (DateTime.TryParse(s.at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime at))
            text += $", saved {Ago((DateTime.UtcNow - at.ToUniversalTime()).TotalSeconds)}";
        return text;
    }

    public static string Ago(double seconds)
    {
        if (seconds < 60) return "just now";
        if (seconds < 3600) return Count((int)(seconds / 60), "minute");
        if (seconds < 86400) return Count((int)(seconds / 3600), "hour");
        return Count((int)(seconds / 86400), "day");
    }
    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")} ago";

    #endregion

    #region Asking the player

    // A good moment for a window: playing, nothing else on the screen and nothing going on.
    private bool Quiet()
    {
        if (!InGame || !SceneTimer.timerIsRunning || Time.timeScale <= 0f || !Application.isFocused) return false;
        if (SaveCodeWindow.IsOpen || KeyboardManager.TypingInField || Input.anyKey || Input.touchCount > 0) return false;
        if (ProtestRound.Busy || ProtestRound.WaitingForTap || GamePrestige.Showing) return false;
        if (CaptchaManager.Instance != null && CaptchaManager.Instance.IsOpen) return false;
        if (ResearchCompleteWindow.Showing || !string.IsNullOrEmpty(ResearchCompleteWindow.PickOwed)) return false;
        if (ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen) return false;
        if (GameManager.instance.UpgradeScreenOpen || (CityManager.Instance != null && CityManager.Instance.IsOpen)) return false;
        if (DevPanel.Instance != null && DevPanel.Instance.IsOpen) return false;
        return true;
    }

    private float _askTwoSavesAt;

    private void Ask()
    {
        if (_quietFor < 0.5f || Time.unscaledTime - _lastKey < Config.QuietSeconds) return;
        if (TwoSaves)
        {
            if (Time.unscaledTime >= _askTwoSavesAt) SaveCodeWindow.OpenTwoSaves();
            return;
        }
        if (!HasCode || M.Kept || M.DontAsk) return;
        if (M.TimesAsked == 0) SaveCodeWindow.OpenOffer(false, RemindersLeft > 0);
        else if (M.TimesAsked <= Reminders && _researchDone && GameStats.PlaySeconds >= M.AskAgainAt)
            SaveCodeWindow.OpenOffer(true, RemindersLeft > 0);
    }

    private static int Reminders => Config.ReminderMinutes != null ? Config.ReminderMinutes.Length : 0;
    private static int RemindersLeft => Reminders - M.TimesAsked;

    public static void RemindLater()
    {
        if (M.TimesAsked < Reminders) M.AskAgainAt = GameStats.PlaySeconds + Math.Max(0f, Config.ReminderMinutes[M.TimesAsked]) * 60.0;
        M.TimesAsked++;
        if (Instance != null) Instance._researchDone = false;
        Remember();
    }

    public static void StopAsking()
    {
        M.DontAsk = true;
        Remember();
    }

    public static void MarkKept()
    {
        M.Kept = true;
        Remember();
    }

    public static void DecideLater()
    {
        if (Instance != null) Instance._askTwoSavesAt = Time.unscaledTime + 600f;
    }

    // The developer panel: shows the card or the reminder straight away, as if its time had come.
    public static void DevAsk(bool reminder)
    {
        M.Due = true;
        M.Kept = M.DontAsk = false;
        M.TimesAsked = reminder ? 1 : 0;
        M.AskAgainAt = 0;
        if (Instance != null)
        {
            Instance._researchDone = true;
            Instance._nextSend = 0f;
        }
        Remember();
    }

    public static string DevState => !Config.OnlineSaves ? "Off" : !Config.IsSetUp ? "Not set up"
        : $"{(HasCode ? Code : "No code yet")}, {State}{(M.Kept ? ", kept" : "")}";

    #endregion

    #region Bringing progress back

    public void Get(string code, Action<Reply> done) =>
        StartCoroutine(Rpc("save_get", JsonUtility.ToJson(new CodeMessage { p_code = code }), null, done));

    // Puts online progress in this browser and starts the game from it. Returns what went wrong, or null.
    public static string Restore(Reply online)
    {
        Payload p = null;
        SaveData data = null;
        try
        {
            p = JsonUtility.FromJson<Payload>(online.data);
            if (p != null && !string.IsNullOrEmpty(p.save)) data = JsonUtility.FromJson<SaveData>(p.save);
        }
        catch (Exception) { }
        if (data == null) return "That progress can't be read.";
        if (data.Version > SaveData.CurrentVersion) return "That progress is from a newer version of the game. Reload the page and try again.";
        if (data.Version < SaveData.CurrentVersion) return "That progress is from an older version of the game that can't be loaded any more.";

        if (GameManager.instance != null) GameManager.instance.SaveProgress = false;   // no autosave over it on the way out
        SaveGame.Replace(p.save);
        GameStats.Import(p.stats, p.player, p.name);
        WelcomeBackBonus.Forget();
        GamePrestige.ForgetSession();
        _memory = new Memory
        {
            Writer = M.Writer, Code = online.code, Revision = online.revision, HasEmail = online.has_email, Kept = true, Due = true
        };
        Remember();
        if (Instance != null) Instance.StartOver();
        Time.timeScale = 1f;
        SceneManager.LoadScene("Main");
        return null;
    }

    // Two saves: the player keeps the one in this browser. It goes on top of the online one they were shown.
    public void KeepThisOne(Reply online)
    {
        M.Revision = online.revision;
        M.HasEmail = online.has_email;
        Remember();
        StartOver();
    }

    #endregion

    #region Email

    private string _login;   // the email login, only while the window that asked for it is open

    public static bool LooksLikeEmail(string email)
    {
        int at = email.IndexOf('@');
        return at > 0 && at == email.LastIndexOf('@') && email.IndexOf('.', at) > at + 1 && !email.EndsWith(".") && email.IndexOf(' ') < 0;
    }

    // Emails a code to type in. forRecovery: only to an address that was added before. The player isn't told whether
    // it was, so nobody can find out here who plays.
    public void SendEmailCode(string email, bool forRecovery, Action<string> done) =>
        StartCoroutine(Post("/auth/v1/otp", JsonUtility.ToJson(new OtpMessage { email = email, create_user = !forRecovery }), null, (ok, status, text) =>
        {
            AuthReply reply = ok ? null : Parse<AuthReply>(text);
            string error = reply != null ? reply.error_code : null;
            if (ok || (forRecovery && (error == "otp_disabled" || error == "signup_disabled" || error == "user_not_found"))) { done(null); return; }
            if (reply != null) Debug.LogWarning($"Online save: the email wasn't sent ({status} {error}: {reply.msg})");
            done(status == 429 ? "Too many emails right now. Wait a few minutes and try again."
               : error == "email_address_invalid" || error == "validation_failed" ? "That email address doesn't look right."
               : status == 0 ? "No connection. Try again later."
               : "The email couldn't be sent. Try again later.");
        }));

    private void Login(string email, string token, Action<string> done) =>
        StartCoroutine(Post("/auth/v1/verify", JsonUtility.ToJson(new VerifyMessage { email = email, token = token }), null, (ok, status, text) =>
        {
            AuthReply reply = Parse<AuthReply>(text);
            _login = ok && reply != null ? reply.access_token : null;
            done(!string.IsNullOrEmpty(_login) ? null
               : status == 0 ? "No connection. Try again later."
               : status == 429 ? "Too many tries. Wait a few minutes."
               : "That code is wrong or too old.");
        }));

    // Adds the email to this game's online save.
    public void AddEmail(string email, string token, Action<string> done) => Login(email, token, error =>
    {
        if (error != null) { done(error); return; }
        int game = _game;
        StartCoroutine(Rpc("save_link_email", JsonUtility.ToJson(new CodeMessage { p_code = M.Code }), _login, reply =>
        {
            _login = null;
            if (game != _game) return;
            if (!reply.ok)
            {
                done(reply.error == "other_email" ? "This game already has a different email." : Explain(reply.error));
                return;
            }
            M.HasEmail = M.Kept = true;
            M.Email = Mask(email);
            Remember();
            done(null);
        }));
    });

    // The saves that have this email: the ones played last.
    public void FindByEmail(string email, string token, Action<string, Listed[]> done) => Login(email, token, error =>
    {
        if (error != null) { done(error, null); return; }
        StartCoroutine(Rpc("save_list_mine", "{}", _login, reply =>
        {
            _login = null;
            if (!reply.ok) done(Explain(reply.error), null);
            else if (reply.saves == null || reply.saves.Length == 0) done("No saved progress has this email.", null);
            else done(null, reply.saves);
        }));
    });

    private static string Mask(string email)
    {
        int at = email.IndexOf('@');
        return at > 0 ? email.Substring(0, 1) + "***" + email.Substring(at) : "";
    }

    #endregion

    #region HTTP

    public static string Explain(string error) =>
        error == "not_found" ? "No progress has that code. Check each word and number."
      : error == "slow_down" ? "Too many tries. Wait an hour and try again."
      : "Couldn't reach the online save. Try again later.";

    private IEnumerator Rpc(string function, string json, string login, Action<Reply> done) =>
        Post("/rest/v1/rpc/" + function, json, login, (ok, status, text) =>
        {
            Reply reply = ok ? Parse<Reply>(text) : null;
            if (!ok && status != 0) Debug.LogWarning($"Online save: {function} answered {status}. Was Tools/OnlineSave/setup.sql run? {text}");
            done(reply ?? new Reply { ok = false, error = "unreachable" });
        });

    private static T Parse<T>(string text) where T : class
    {
        try { return JsonUtility.FromJson<T>(text); }
        catch (Exception) { return null; }
    }

    // done: whether it worked, the HTTP status (0: no connection) and the answer.
    private static IEnumerator Post(string path, string json, string login, Action<bool, long, string> done)
    {
        using (var request = new UnityWebRequest(Config.ProjectUrl.Trim().TrimEnd('/') + path, "POST"))
        {
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json)) { contentType = "application/json" };
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("apikey", Config.PublishableKey.Trim());
            if (!string.IsNullOrEmpty(login)) request.SetRequestHeader("Authorization", "Bearer " + login);
            request.timeout = 20;
            yield return request.SendWebRequest();
            bool ok = request.result == UnityWebRequest.Result.Success;
            done(ok, request.responseCode, request.downloadHandler.text ?? "");
        }
    }

    #endregion

    #region Copying and downloading the code (BrowserBridge.jslib)

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern void SaveCode_ArmCopy(string target, string text);
    [DllImport("__Internal")] private static extern void SaveCode_Copy(string target, string text);
    [DllImport("__Internal")] private static extern int SaveCode_Download(string code, string hint);
#endif

    private static Action<bool> _copied;
    private static bool _copyAnswered;

    // The finger went down on COPY: browsers only let a page copy while they handle the tap itself, so the page does
    // it when the finger goes up, before the game hears about it.
    public static void ArmCopy(Action<bool> done)
    {
        _copied = done;
        _copyAnswered = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        SaveCode_ArmCopy(ObjectName, Code);
#endif
    }

    // COPY was pressed. If the page hasn't answered by then, it's asked directly.
    public static void Copy(Action<bool> done)
    {
        _copied = done;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (!_copyAnswered) SaveCode_Copy(ObjectName, Code);
#else
        GUIUtility.systemCopyBuffer = Code;
        done(true);
#endif
    }

    // From the page: "1" copied, "0" the browser didn't allow it.
    public void OnCodeCopied(string worked)
    {
        _copyAnswered = true;
        _copied?.Invoke(worked == "1");
    }

    // Saves a picture with the code. False where that isn't possible (the editor).
    public static bool DownloadImage()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        return SaveCode_Download(Code, "To get your progress back, choose \"I have a code\" on the title screen.") == 1;
#else
        return false;
#endif
    }

    #endregion
}
