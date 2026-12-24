using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Holds direct references to elements inside an Upgrade Button prefab.
// This allows other scripts to easily edit the button text without using expensive searching methods like GetComponentInChildren.
public class UpgradeButtonReferences : MonoBehaviour
{
    public Button UpgradeButton;
    public Button BuyMaxButton;
    public TextMeshProUGUI UpgradeTitleText;
    public TextMeshProUGUI UpgradeButtonText;
    public TextMeshProUGUI UpgradeDescriptionText;
    public TextMeshProUGUI UpgradeCostText;
    public TextMeshProUGUI UpgradeButtonLevelText;
    public ResourceUpgrade ResourceUpgrade;
    

    private bool _waitingForPigeons;

    private void Update()
    {
        // Automate upgrades that need more active pigeons say how many instead of their price.
        bool pigeons = ResourceUpgrade.HasEnoughPigeons;
        if (!pigeons)
        {
            if (UpgradeButtonText != null)
            {
                int need = ResourceUpgrade.PigeonsRequired;
                UpgradeButtonText.text = need == 1 ? "NEEDS 1 PIGEON" : $"NEEDS {need} PIGEONS";
            }
            _waitingForPigeons = true;
            UpgradeButton.interactable = false;
            BuyMaxButton.interactable = false;
            return;
        }
        if (_waitingForPigeons)
        {
            _waitingForPigeons = false;
            if (UpgradeButtonText != null) UpgradeButtonText.text = Adding.FormatBytes(ResourceUpgrade.CurrentUpgradeCost);
        }
        if(ResourceUpgrade.CurrentUpgradeCost <= GameManager.instance.CurrentResourceCount)
        {
            UpgradeButton.interactable = true;
            BuyMaxButton.interactable = true;
        }
        else
        {
            UpgradeButton.interactable = false;
            BuyMaxButton.interactable = false;
        }
    }
}