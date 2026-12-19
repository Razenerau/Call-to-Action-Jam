// Typing Streak rules (see "Typing Streak" in the planner doc).
// Plain C# with no Unity calls so the rules are easy to read, tweak and test.
//
// Every correct key adds 1 to the streak; a wrong key resets it to 0.
// The data mined per correct key is multiplied by the tier the streak has reached.
public class TypingStreak
{
    // Streak needed -> multiplier. Must stay sorted by streak.
    public static readonly int[] TierStreaks = { 10, 20, 30, 50, 75, 100 };
    public static readonly double[] TierMultipliers = { 1.05, 1.1, 1.15, 1.4, 1.75, 2.0 };

    public int Count { get; private set; }

    // Index into the tier arrays, or -1 before the first tier.
    public int TierIndex => TierIndexFor(Count);
    public double Multiplier => MultiplierFor(Count);
    public bool IsMaxed => TierIndex == TierStreaks.Length - 1;

    // Streak needed for the next tier, or -1 once maxed.
    public int NextTierStreak => IsMaxed ? -1 : TierStreaks[TierIndex + 1];

    // Returns true when this key moved the streak into a new tier.
    public bool RegisterCorrect()
    {
        int before = TierIndex;
        Count++;
        return TierIndex != before;
    }

    // Returns the streak that was lost.
    public int RegisterWrong()
    {
        int lost = Count;
        Count = 0;
        return lost;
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
