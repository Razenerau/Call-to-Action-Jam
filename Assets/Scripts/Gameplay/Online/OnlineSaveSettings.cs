using UnityEngine;

// The settings of the online save (save codes and email recovery), in Assets/Resources/OnlineSaveSettings.asset.
// They're in a file of their own, not in a scene, because the title screen and the game both use them.
public class OnlineSaveSettings : ScriptableObject
{
    [Header("On or off")]
    [Tooltip("Save codes and email recovery. Untick it for a CrazyGames build (that site doesn't allow email logins): " +
             "nothing of it shows then, and the game only saves in the browser, as before.")]
    public bool OnlineSaves = true;
    [Tooltip("The ADD EMAIL and USE MY EMAIL buttons. Untick it until the project can send emails to players (see Tools/OnlineSave/README.md).")]
    public bool EmailRecovery = true;

    [Header("The Supabase project")]
    [Tooltip("The Project URL, like https://abcdefgh.supabase.co")]
    public string ProjectUrl = "";
    [Tooltip("The Publishable key (sb_publishable_...). It's meant to be public. Never put a secret key here: everyone can read what's in a browser game.")]
    public string PublishableKey = "";

    [Header("Asking the player to keep their code")]
    [Tooltip("The Typing Streak level that brings the first offer.")]
    public int OfferAtTypingStreak = 2;
    [Tooltip("After REMIND ME LATER: minutes of play before the next reminder, one number for each reminder. It then comes " +
             "right after the next finished research. After the last one only the dot on the MENU button is left.")]
    public float[] ReminderMinutes = { 10f, 45f };
    [Tooltip("Seconds without a key before the card may open, so it doesn't interrupt typing.")]
    public float QuietSeconds = 3f;

    [Header("Saving online")]
    [Tooltip("Seconds between online saves while the player is playing (only when something changed).")]
    public float UploadSeconds = 60f;
    [Tooltip("The same when nothing was touched for 2 minutes.")]
    public float IdleUploadSeconds = 600f;

    private static OnlineSaveSettings _loaded;
    public static OnlineSaveSettings Current
    {
        get
        {
            if (_loaded == null) _loaded = Resources.Load<OnlineSaveSettings>("OnlineSaveSettings");
            if (_loaded == null) _loaded = CreateInstance<OnlineSaveSettings>();
            return _loaded;
        }
    }

    public bool IsSetUp => ProjectUrl != null && ProjectUrl.Trim().StartsWith("https://") &&
                           !string.IsNullOrWhiteSpace(PublishableKey) && !IsSecret(PublishableKey);

    // A secret key opens the whole database: refused, so it can't be shipped by mistake.
    public static bool IsSecret(string key)
    {
        key = (key ?? "").Trim();
        if (key.StartsWith("sb_secret_")) return true;
        string[] parts = key.Split('.');
        if (parts.Length != 3) return false;
        try
        {
            string middle = parts[1].Replace('-', '+').Replace('_', '/');
            middle = middle.PadRight((middle.Length + 3) / 4 * 4, '=');
            return System.Text.Encoding.UTF8.GetString(System.Convert.FromBase64String(middle)).Contains("service_role");
        }
        catch (System.FormatException) { return false; }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (IsSecret(PublishableKey))
            Debug.LogError("Online save: that's a SECRET key. Use the publishable one (sb_publishable_...), and never ship a secret key.");
    }
#endif
}
