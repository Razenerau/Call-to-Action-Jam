using UnityEngine;

public enum BoostType
{
    Speed,           // the pigeon walks faster
    TapToKill,       // tap a human to kill it on the spot
    DataMultiplier,  // more data per click, typing and per second
    KillMultiplier   // more data back from each kill
}

// Short power-ups that killed humans sometimes drop in the city. Each lasts a few seconds;
// picking up the same kind again adds its time to what's left (they stack).
public static class Boosts
{
    public static float SpeedFactor = 1.7f;
    public static float DataFactor = 2f;
    public static float KillFactor = 3f;

    private static readonly float[] Ends = new float[4];

    public static readonly float[] Durations = { 20f, 15f, 30f, 30f };
    public static readonly string[] Names = { "Speed boost", "Tap to kill", "Data x2", "Kill data x3" };
    public static readonly string[] Icons = { ">>", "TAP", "x2", "x3" };
    public static readonly Color[] Colors =
    {
        new Color(0.3f, 0.85f, 1f),
        new Color(1f, 0.35f, 0.3f),
        new Color(0.35f, 1f, 0.45f),
        new Color(1f, 0.8f, 0.2f)
    };

    public static event System.Action<BoostType> Started;

    public static void Activate(BoostType type)
    {
        Ends[(int)type] = Mathf.Max(Ends[(int)type], Time.time) + Durations[(int)type];
        Started?.Invoke(type);
    }

    public static bool IsActive(BoostType type) => Time.time < Ends[(int)type];
    public static float Remaining(BoostType type) => Mathf.Max(0f, Ends[(int)type] - Time.time);

    public static float Speed => IsActive(BoostType.Speed) ? SpeedFactor : 1f;
    // Times the permanent bonus from the prestiges done (Takeover, see GamePrestige).
    public static double Data => (IsActive(BoostType.DataMultiplier) ? DataFactor : 1.0) * AllData * GamePrestige.DataBonus;
    public static double Kill => IsActive(BoostType.KillMultiplier) ? KillFactor : 1.0;

    // A captcha's data multiplier: all data mined is multiplied by it for a while. A bigger one replaces it.
    private static double _captchaFactor = 1.0;
    private static float _captchaEnds;
    public static double Captcha => Time.time < _captchaEnds ? _captchaFactor : 1.0;
    public static float CaptchaRemaining => Mathf.Max(0f, _captchaEnds - Time.time);

    public static void StartCaptchaMultiplier(double factor, float seconds)
    {
        if (Time.time < _captchaEnds && _captchaFactor > factor) return;
        _captchaFactor = factor;
        _captchaEnds = Time.time + seconds;
    }

    // The multipliers on all data mined, the data from kills included: a captcha's and the welcome back bonus.
    public static double AllData => Captcha * WelcomeBackBonus.Factor;

    // New game or new scene: nothing carries over (the welcome back bonus does, it's saved).
    public static void Clear()
    {
        for (int i = 0; i < Ends.Length; i++) Ends[i] = 0f;
        _captchaEnds = 0f;
    }
}
