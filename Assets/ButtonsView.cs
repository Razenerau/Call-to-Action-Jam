using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class ButtonsView : MonoBehaviour
{
    public GameManager gameManager;

    [Header("Buttons")]
    public GameObject HackButton;
    public GameObject AutomateButton;

    [Header("Visuals")]
    public Color InitialColor;
    public Color SelectedColor;

    [Header("Upgrades")]
    public List<ResourceUpgrade> CodingUpgradesList;
    public List<ResourceUpgrade> AIUpgradesList;

    private void Awake()
    {
        InitialColor = HackButton.GetComponent<Image>().color;
    }

    // Update is called once per frame
    void LateUpdate()
    {
        HackButton.GetComponent<Image>().color = InitialColor;
        HackButton.GetComponent<Animator>().enabled = false;

        AutomateButton.GetComponent<Image>().color = InitialColor;
        AutomateButton.GetComponent<Animator>().enabled = false;

        BigDouble resourceCount = gameManager.CurrentResourceCount;

        foreach (ResourceUpgrade upgrade in CodingUpgradesList)
        {
            if (upgrade.CurrentUpgradeCost <= resourceCount)
            {
                HackButton.GetComponent<Image>().color = SelectedColor;
                HackButton.GetComponent<Animator>().enabled = true;
            }
        }
        foreach (ResourceUpgrade upgrade in AIUpgradesList)
        {
            if (upgrade.CurrentUpgradeCost <= resourceCount && upgrade.HasEnoughPigeons)
            {
                AutomateButton.GetComponent<Image>().color = SelectedColor;
                AutomateButton.GetComponent<Animator>().enabled = true;
            }
        }
    }
}
