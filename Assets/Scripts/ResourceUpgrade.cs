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
    [TextArea(3, 10)] // Gives multi-line text input field inside Unity Inspector
    public string UpgradeButtonDescription;

    [Header("Prestige")]
    [Tooltip("At this level (and every this many levels after it) the panel the upgrade is written on changes color (GameManager's Prestige " +
             "Colors) and each level from then on adds much more. 0: never.")]
    public int PrestigeEvery = 100;
    [Tooltip("Each prestige multiplies what one level adds by this (10: level 101 adds 10 times what level 1 did).")]
    public float PrestigeAmountTimes = 10f;

    // 0 before the first prestige, 1 from level 100, 2 from level 200...
    public int PrestigeTier => PrestigeEvery > 0 ? Mathf.Max(0, Level) / PrestigeEvery : 0;

    // What the next level bought from `level` adds.
    public BigDouble AmountAtLevel(int level) =>
        UpgradeAmount * BigDouble.Pow(PrestigeAmountTimes, PrestigeEvery > 0 ? Mathf.Max(0, level) / PrestigeEvery : 0);

    // What buying `times` more levels adds, from the level now.
    public BigDouble AmountFor(int times)
    {
        BigDouble sum = 0;
        int level = Level, left = times;
        while (left > 0)
        {
            int inTier = PrestigeEvery > 0 ? Mathf.Min(left, PrestigeEvery - level % PrestigeEvery) : left;
            sum += AmountAtLevel(level) * inTier;
            level += inTier;
            left -= inTier;
        }
        return sum;
    }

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