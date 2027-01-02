using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BreakInfinity;

// Abstract base class representing a generic upgrade.
// Uses ScriptableObject so individual upgrades can be created as data assets in Unity project files.
public abstract class ResourceUpgrade : ScriptableObject
{
    public BigDouble UpgradeAmount;
    public bool canBuy = false;
    public bool isLast = false;

    public string Title;
    public int Level = 0;
    public BigDouble OrignalUpgradeCost = 100;
    public BigDouble CurrentUpgradeCost = 100;
    public BigDouble CostIncreaseMultiplierPerPurchase = 0.05f; // Cost increases by 5% each purchase
    
    public string UpgradeButtonText;
    [Tooltip("No longer shown: the texts are on the Upgrades prefab (Add Format, Total Format, Milestone Format).")]
    [TextArea(3, 10)] // Gives multi-line text input field inside Unity Inspector
    public string UpgradeButtonDescription;

    [Header("Prestige")]
    [Tooltip("At this level (and every this many levels after it) the panel the upgrade is written on changes (GameManager's Prestige " +
             "Designs). 0: never.")]
    public int PrestigeEvery = 100;
    [Tooltip("How fast the upgrade grows: what each prestige's levels give in all is this many times the one before. The totals at " +
             "level 100, 200, 300... are always Upgrade Amount x 100, x 1,100, x 11,100... (with 10), whatever the steps and " +
             "milestones below are.")]
    public float PrestigeAmountTimes = 10f;
    [Tooltip("What one level adds goes up every this many levels (50: twice per prestige). By how much is worked out from the " +
             "totals above, so a level adds less than Upgrade Amount at first: the milestones make up for it.")]
    public int AmountStepEvery = 50;

    // 0 before the first prestige, 1 from level 100, 2 from level 200...
    public int PrestigeTier => PrestigeEvery > 0 ? Mathf.Max(0, Level) / PrestigeEvery : 0;

    [Header("Milestones")]
    [Tooltip("Every this many levels (25, 50, 75...) everything this upgrade gives in all is multiplied by Milestone Times. " +
             "What one level adds stays the same. 0: never.")]
    public int MilestoneEvery = 25;
    [Tooltip("The milestones stack: 1.5 at level 25, 1.5 x 1.5 at level 50...")]
    public float MilestoneTimes = 1.5f;

    // What the data is counted per, for the texts: "click", or "s" for the upgrades that mine by themselves.
    public virtual string PerWhat => "click";

    // The level of the next milestone (0: none).
    public int NextMilestone => MilestoneEvery > 0 ? (Mathf.Max(0, Level) / MilestoneEvery + 1) * MilestoneEvery : 0;

    // Everything `level` levels give, without the milestones, and what the next level adds.
    //
    // At each prestige the total has to be what it was when every level past a prestige added 10 times more: 100, 1,100,
    // 11,100... times Upgrade Amount. Taking the milestones out of that gives what the levels of each prestige add
    // together, and that's split into steps that keep growing.
    private BigDouble Plain(int level, out BigDouble adds)
    {
        level = Mathf.Max(0, level);
        adds = UpgradeAmount;
        if (PrestigeEvery <= 0) return UpgradeAmount * level;
        int step = AmountStepEvery > 0 && PrestigeEvery % AmountStepEvery == 0 ? AmountStepEvery : PrestigeEvery;
        int steps = PrestigeEvery / step;
        BigDouble sum = 0, before = 0;
        for (int tier = 0; ; tier++)
        {
            BigDouble levels = TierAdds(tier);
            // Each step grows as much as the prestiges do (the first prestige: as much as the second grows).
            BigDouble growth = tier == 0 ? TierAdds(1) / levels : levels / before;
            double ratio = System.Math.Pow(System.Math.Max(1.0, growth.ToDouble()), 1.0 / steps), shares = 0;
            for (int i = 0; i < steps; i++) shares += System.Math.Pow(ratio, i);
            adds = levels / (step * shares);
            for (int i = 0; i < steps; i++)
            {
                int left = level - tier * PrestigeEvery - i * step;
                sum += adds * Mathf.Min(left, step);
                if (left < step) return sum;
                adds *= ratio;
            }
            before = levels;
        }
    }

    // What the levels of a prestige add together, without the milestones.
    private BigDouble TierAdds(int tier)
    {
        BigDouble start = 0;
        for (int i = 0; i < tier; i++) start += UpgradeAmount * PrestigeEvery * BigDouble.Pow(PrestigeAmountTimes, i);
        BigDouble end = start + UpgradeAmount * PrestigeEvery * BigDouble.Pow(PrestigeAmountTimes, tier);
        return end / Milestones((tier + 1) * PrestigeEvery) - start / Milestones(tier * PrestigeEvery);
    }

    private BigDouble Milestones(int level) => BigDouble.Pow(MilestoneTimes, MilestoneEvery > 0 ? Mathf.Max(0, level) / MilestoneEvery : 0);

    // Everything `level` levels give.
    public BigDouble TotalAt(int level) => Plain(level, out _) * Milestones(level);

    // What the next level bought from `level` adds (a milestone it reaches comes on top).
    public BigDouble AmountAtLevel(int level)
    {
        Plain(level, out BigDouble adds);
        return adds;
    }

    // The price of the next level from `level`: the original one, going up by the same share each level. The first levels
    // are cheaper (GameManager > Early upgrade prices), because they give less than they did before the milestones.
    public BigDouble PriceAt(int level)
    {
        level = Mathf.Max(0, level);
        BigDouble price = OrignalUpgradeCost * BigDouble.Pow(1 + CostIncreaseMultiplierPerPurchase, level);
        GameManager game = GameManager.instance;
        return game != null ? price * game.EarlyPriceShare(level) : price;
    }

    // What buying `times` more levels changes in all, from the level now, with the milestones on the way.
    public BigDouble AmountFor(int times) => TotalAt(Level + times) - TotalAt(Level);

    [Header("Pigeons (with the research tree)")]
    [Tooltip("Pigeons that must be active (placed on the City map) before this can be bought. 0: none needed.")]
    public int PigeonsNeeded = 0;
    [Tooltip("On: every pigeon the city has must be active (for the last upgrade, AI Takeover).")]
    public bool NeedsAllPigeons = false;

    // How many active pigeons it takes now (never more than the city has). 0 without a research tree.
    public int PigeonsRequired
    {
        get
        {
            ResearchTree tree = ResearchTree.Instance;
            if (tree == null) return 0;
            // With protest rounds: the pigeons unlocked for protests (at most as many as can be unlocked).
            int total = ProtestRound.ReplacesCity ? ProtestRound.MostPigeons : tree.PigeonsTotal;
            return NeedsAllPigeons ? total : Mathf.Min(PigeonsNeeded, total);
        }
    }

    public bool HasEnoughPigeons
    {
        get
        {
            int need = PigeonsRequired;
            if (need <= 0 || ResearchTree.Instance == null) return need <= 0;
            int have = ProtestRound.ReplacesCity ? ProtestRound.PigeonsUnlocked : ResearchTree.Instance.PlacedPigeons.Count;
            return have >= need;
        }
    }
    
    // Abstract method: Every child class must define what actually happens when purchased
    public abstract void ApplyUpgrade();

    // Buying it several times at once (Buy Max): child classes add it all up in one go.
    public virtual void ApplyUpgrade(int times)
    {
        for (int i = 0; i < times; i++) ApplyUpgrade();
    }

    // Runs automatically in the Unity Editor whenever values are changed in the Inspector
    private void OnValidate() {
        CurrentUpgradeCost = OrignalUpgradeCost;
    }
}