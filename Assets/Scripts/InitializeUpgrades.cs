using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using BreakInfinity;

// Dynamically creates UI buttons in the upgrade menu based on data objects
public class InitializeUpgrades : MonoBehaviour
{
    // Takes an array of upgrade data, creates a button for each, and configures them
    public void Initialize(ResourceUpgrade[] upgrades, GameObject UIToSpawn, Transform spawnParent)
    {
        for (int i = 0; i < upgrades.Length; i++)
        {
            int currentIndex = i;

            // Instantiate (clone) a UI button prefab into the designated layout container
            GameObject go = Instantiate(UIToSpawn, spawnParent);

            // Reset current cost back to initial starting cost
            upgrades[currentIndex].CurrentUpgradeCost = upgrades[currentIndex].OrignalUpgradeCost;
            // Upgrades are assets, so in the editor their level would carry over from the last Play: start at 0
            // (a saved game puts it back, see GameManager).
            upgrades[currentIndex].Level = 0;

            // Grab component references on the newly created button to update its text
            UpgradeButtonReferences buttonRef = go.GetComponent<UpgradeButtonReferences>();
            buttonRef.ResourceUpgrade = upgrades[currentIndex];
            buttonRef.UpgradeTitleText.text = upgrades[currentIndex].Title;
            buttonRef.UpgradeButtonText.text = Adding.FormatBytes(upgrades[currentIndex].CurrentUpgradeCost, false); //upgrades[currentIndex].UpgradeButtonText;
            buttonRef.UpgradeDescriptionText.text = upgrades[currentIndex].UpgradeButtonDescription + Adding.FormatBytes(upgrades[currentIndex].UpgradeAmount, false);
            buttonRef.UpgradeCostText.text = "";//"Cost: " + Adding.FormatBytes(upgrades[currentIndex].CurrentUpgradeCost, false);
            if (buttonRef.UpgradeButtonLevelText != null) buttonRef.UpgradeButtonLevelText.text = "Lvl: 0";

            // Assign a click listener so clicking the button calls GameManager purchase logic
            buttonRef.UpgradeButton.onClick.AddListener(delegate { GameManager.instance.OnUpgradeButtonClick(upgrades[currentIndex], buttonRef); });

            if (buttonRef.BuyMaxButton != null)
            {
                buttonRef.BuyMaxButton.onClick.AddListener(delegate {
                    GameManager.instance.OnBuyMaxButton(upgrades[currentIndex], buttonRef);
                });
            }
        }
    }
}