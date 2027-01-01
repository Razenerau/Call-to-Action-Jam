using System;
using System.Globalization;
using UnityEngine;

// The welcome back bonus: a player who comes back to the game at least 3 hours after their last one gets all
// data x2 for 5 minutes, as long as Cloud Computing I isn't researched (from then on the game mines while it's
// closed instead). The hours, minutes and multiplier are on the GameManager (Welcome Back Hours and so on).
//
// "Comes back" is opening the game, or going back to it after its tab or app was in the background for a while.
// Playing for 3 hours without a break doesn't give one. The first 3 hours count from the first time the game is
// played. Both times are real time and are saved: the 5 minutes also run while the game is paused or closed, and
// reloading the page neither stops nor restarts them. The next prestige keeps them, erasing progress forgets them.
//
// The time left is shown under the data counter (CaptchaManager.UpdateBonusLabel). Made by GameManager.
public class WelcomeBackBonus : MonoBehaviour
{
    private const string LastKey = "AITakeover.WelcomeBack.Last";
    private const string EndsKey = "AITakeover.WelcomeBack.Ends";
    private const double AwaySeconds = 60;   // the game stood still this long: the player was away

    private static DateTime _ends = DateTime.MinValue;

    // Seconds of the bonus left, 0 when it isn't running.
    public static float Remaining
    {
        get
        {
            GameManager game = GameManager.instance;
            if (game == null) return 0f;
            double left = (_ends - DateTime.UtcNow).TotalSeconds;
            // More than a whole bonus left: the device's clock was set back.
            return left > 0 && left <= game.WelcomeBackMinutes * 60.0 + 1.0 ? (float)left : 0f;
        }
    }

    // What all data mined is multiplied by right now.
    public static double Factor => Remaining > 0f ? GameManager.instance.WelcomeBackMultiplier : 1.0;

    // Starts the bonus now, and the wait for the next one.
    public static void Give()
    {
        GameManager game = GameManager.instance;
        if (game == null || game.WelcomeBackMinutes <= 0f) return;
        DateTime now = DateTime.UtcNow;
        _ends = now.AddMinutes(game.WelcomeBackMinutes);
        if (SaveGame.Enabled)
        {
            WriteTime(EndsKey, _ends);
            WriteTime(LastKey, now);
            PlayerPrefs.Save();
        }
        GameStats.Event("power_up", "Welcome back", game.WelcomeBackMultiplier);
    }

    // Erase progress.
    public static void Forget()
    {
        PlayerPrefs.DeleteKey(LastKey);
        PlayerPrefs.DeleteKey(EndsKey);
        _ends = DateTime.MinValue;
    }

    private bool _cameBack = true;   // opening the game counts
    private DateTime _lastFrame;

    private void Awake()
    {
        _lastFrame = DateTime.UtcNow;
        _ends = SaveGame.Enabled && ReadTime(EndsKey, out DateTime ends) ? ends : DateTime.MinValue;
    }

    private void Update()
    {
        // In the background the game stands still (a hidden browser tab, a phone app that isn't in front).
        DateTime now = DateTime.UtcNow;
        if ((now - _lastFrame).TotalSeconds >= AwaySeconds) _cameBack = true;
        _lastFrame = now;

        // Not before the game can be played, so loading the city doesn't use up any of it.
        if (!_cameBack || !SceneTimer.timerIsRunning || !SaveGame.Enabled) return;
        _cameBack = false;
        Check(now);
    }

    private static void Check(DateTime now)
    {
        GameManager game = GameManager.instance;
        if (game == null) return;
        if (!ReadTime(LastKey, out DateTime last))
        {
            // Never had one: the wait starts now, or when a game from before this bonus was last saved.
            SaveData save = SaveGame.Loaded;
            if (save == null || !ParseTime(save.SavedAt, out last)) last = now;
            WriteTime(LastKey, last);
        }
        // The device's clock was set back: the wait starts again, instead of lasting until that later time.
        if (last > now)
        {
            WriteTime(LastKey, now);
            return;
        }
        if ((now - last).TotalHours < game.WelcomeBackHours) return;
        if (ResearchTree.BoughtLevel(ResearchEffect.CloudComputing) >= 1) return;
        Give();
    }

    private static void WriteTime(string key, DateTime time) =>
        PlayerPrefs.SetString(key, time.ToString("o", CultureInfo.InvariantCulture));

    private static bool ReadTime(string key, out DateTime time) => ParseTime(PlayerPrefs.GetString(key, ""), out time);

    private static bool ParseTime(string text, out DateTime time)
    {
        bool ok = DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out time);
        if (ok) time = time.ToUniversalTime();
        return ok;
    }
}
