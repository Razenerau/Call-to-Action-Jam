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
            int total = tree.PigeonsTotal;
            return NeedsAllPigeons ? total : Mathf.Min(PigeonsNeeded, total);
        }
    }

    public bool HasEnoughPigeons
    {
        get
        {
            int need = PigeonsRequired;
            return need <= 0 || (ResearchTree.Instance != null && ResearchTree.Instance.PlacedPigeons.Count >= need);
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