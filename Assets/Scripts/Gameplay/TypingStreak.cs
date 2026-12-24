using System;
// Typing Streak rules (see "Typing Streak" in the planner doc).
// Plain C# with no Unity calls so the rules are easy to read, tweak and test.
//
// Every correct key adds 1 to the streak; a wrong key resets it to 0.
// The data mined per correct key is multiplied by the tier the streak has reached.
// The streak also has a timer: every correct key adds time to it (up to a limit), and each time it runs out
// the streak drops back to the start of the previous tier (or to 0 before the first tier).
public class TypingStreak
{
    // Streak needed -> multiplier. Must stay sorted by streak.
    public static readonly int[] TierStreaks = { 10, 20, 30, 50, 75, 100 };
    public static readonly double[] TierMultipliers = { 1.05, 1.1, 1.15, 1.4, 1.75, 2.0 };

    public int Count { get; private set; }

    // Seconds each correct key adds to the timer, and the most it can hold.
    public float SecondsPerKey = 1f;
    public float MaxSeconds = 4f;
    public float TimeLeft { get; private set; }
    public float TimeFraction => MaxSeconds > 0f ? TimeLeft / MaxSeconds : 0f;

    // How many tiers can be reached (the Typing Streak research: 0 = no streak at all, 6 = all of them).
    public int MaxTiers = 6;
    private int TopTier => Math.Min(MaxTiers, TierStreaks.Length) - 1;

    // While frozen (Longer Streak V) the timer stays full and any key counts as correct.
    public float FrozenLeft { get; private set; }
    public bool Frozen => FrozenLeft > 0f;
    public void Freeze(float seconds)
    {
        FrozenLeft = Math.Max(FrozenLeft, seconds);
        TimeLeft = MaxSeconds;
    }

    // Index into the tier arrays, or -1 before the first tier.
    public int TierIndex => Math.Min(TierIndexFor(Count), TopTier);
    public double Multiplier => TierIndex < 0 ? 1.0 : TierMultipliers[TierIndex];
    public bool IsMaxed => TopTier >= 0 && TierIndex == TopTier;

    // Streak needed for the next tier, or -1 once maxed.
    public int NextTierStreak => IsMaxed ? -1 : TierStreaks[TierIndex + 1];

    // Puts a saved streak back, with a full timer so the player has time to carry on.
    public void Restore(int count)
    {
        Count = System.Math.Max(0, count);
        TimeLeft = Count > 0 ? MaxSeconds : 0f;
    }

    // Returns true when this key moved the streak into a new tier.
    public bool RegisterCorrect()
    {
        if (MaxTiers <= 0) return false;
        int before = TierIndex;
        Count++;
        TimeLeft = System.Math.Min(MaxSeconds, TimeLeft + SecondsPerKey);
        return TierIndex != before;
    }

    // Returns the streak that was lost.
    public int RegisterWrong()
    {
        FrozenLeft = 0f;
        int lost = Count;
        Count = 0;
        TimeLeft = 0f;
        return lost;
    }

    // Runs the timer. Returns true when it ran out and the streak dropped a tier.
    // After a drop the timer is full again, so the player has time to pick the streak back up.
    public bool Tick(float dt)
    {
        if (FrozenLeft > 0f)
        {
            FrozenLeft -= dt;
            TimeLeft = MaxSeconds;
            return false;
        }
        if (Count == 0) return false;
        TimeLeft -= dt;
        if (TimeLeft > 0f) return false;
        int tier = TierIndex;
        Count = tier >= 1 ? TierStreaks[tier - 1] : 0;
        TimeLeft = Count > 0 ? MaxSeconds : 0f;
        return true;
    }

    public static int TierIndexFor(int streak)
    {
        int index = -1;
        for (int i = 0; i < TierStreaks.Length; i++)
        {
            if (streak >= TierStreaks[i]) index = i;
        }
        return index;
    }

    public static double MultiplierFor(int streak)
    {
        int index = TierIndexFor(streak);
        return index < 0 ? 1.0 : TierMultipliers[index];
    }
}
