using BreakInfinity;
using DG.Tweening;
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
    // The price text's own settings, put back once the pigeons are there.
    private bool _savedAutoSize, _savedWrap;
    private float _savedMin, _savedMax, _savedSize;
    private Vector4 _savedMargin;

    // Prestige: at level 100 (200, 300...) a layer of the tier's color covers the button (the button's picture is
    // dark, so tinting it can't make it bright), and its text says what a level adds now.
    private int _tier = -1;
    private Image _prestigeLayer;
    private Color _prestigeColor;

    private void UpdatePrestige()
    {
        if (ResourceUpgrade == null) return;
        int tier = ResourceUpgrade.PrestigeTier;
        if (_prestigeLayer != null)
        {
            // Dimmer while the button can't be pressed, like the button itself.
            bool on = UpgradeButton == null || UpgradeButton.interactable;
            Color c = _prestigeColor;
            c.a *= on ? 1f : 0.45f;
            if (_prestigeLayer.color != c) _prestigeLayer.color = c;
        }
        if (tier == _tier) return;
        bool reached = _tier >= 0 && tier > _tier;   // during play, not when the game loads
        _tier = tier;
        Graphic frame = UpgradeButton != null ? UpgradeButton.targetGraphic : null;
        if (frame != null)
        {
            GameManager game = GameManager.instance;
            if (tier <= 0 || game == null)
            {
                if (_prestigeLayer != null) _prestigeLayer.gameObject.SetActive(false);
            }
            else
            {
                if (_prestigeLayer == null)
                {
                    var rt = (RectTransform)frame.transform;
                    _prestigeLayer = PlaceholderShapes.AddImage(rt, "Prestige Color", PlaceholderShapes.Square, Color.white, Vector2.zero, Vector2.zero);
                    RectTransform layer = _prestigeLayer.rectTransform;
                    layer.anchorMin = Vector2.zero;
                    layer.anchorMax = Vector2.one;
                    float inset = game.PrestigeInset;
                    layer.offsetMin = new Vector2(inset, inset);
                    layer.offsetMax = new Vector2(-inset, -inset);
                    layer.SetAsFirstSibling();   // under the button's text
                    _prestigeLayer.raycastTarget = false;
                }
                _prestigeLayer.gameObject.SetActive(true);
                _prestigeColor = game.PrestigeColor(tier);
                _prestigeLayer.color = _prestigeColor;
            }
        }
        if (UpgradeDescriptionText != null)
            UpgradeDescriptionText.text = ResourceUpgrade.UpgradeButtonDescription + Adding.FormatBytes(ResourceUpgrade.AmountAtLevel(ResourceUpgrade.Level), false);
        if (reached)
        {
            var rt = (RectTransform)transform;
            DOTween.Complete(rt);
            rt.DOPunchScale(Vector3.one * 0.12f, 0.4f, 6).SetTarget(rt);
            SoundManager.PlaySound(SoundType.UPGRADE, 1f, 1.3f);
        }
    }

    private void Update()
    {
        UpdatePrestige();
        // Automate upgrades that need more active pigeons say how many instead of their price.
        bool pigeons = ResourceUpgrade.HasEnoughPigeons;
        if (!pigeons)
        {
            if (UpgradeButtonText != null)
            {
                if (!_waitingForPigeons)
                {
                    // One line that shrinks to fit the button.
                    _savedAutoSize = UpgradeButtonText.enableAutoSizing;
                    _savedWrap = UpgradeButtonText.enableWordWrapping;
                    _savedMin = UpgradeButtonText.fontSizeMin;
                    _savedMax = UpgradeButtonText.fontSizeMax;
                    _savedSize = UpgradeButtonText.fontSize;
                    _savedMargin = UpgradeButtonText.margin;
                    // Clear of the button's border on both sides (6% of its width each).
                    float side = UpgradeButtonText.rectTransform.rect.width * 0.06f;
                    UpgradeButtonText.margin = new Vector4(_savedMargin.x + side, _savedMargin.y, _savedMargin.z + side, _savedMargin.w);
                    UpgradeButtonText.enableWordWrapping = false;
                    UpgradeButtonText.fontSizeMax = UpgradeButtonText.fontSize;
                    UpgradeButtonText.fontSizeMin = Mathf.Min(8f, UpgradeButtonText.fontSize);
                    UpgradeButtonText.enableAutoSizing = true;
                }
                int need = ResourceUpgrade.PigeonsRequired;
                string text = need == 1 ? "NEEDS 1 PIGEON" : $"NEEDS {need} PIGEONS";
                if (UpgradeButtonText.text != text) UpgradeButtonText.text = text;
            }
            _waitingForPigeons = true;
            UpgradeButton.interactable = false;
            BuyMaxButton.interactable = false;
            return;
        }
        if (_waitingForPigeons)
        {
            _waitingForPigeons = false;
            if (UpgradeButtonText != null)
            {
                UpgradeButtonText.enableAutoSizing = _savedAutoSize;
                UpgradeButtonText.enableWordWrapping = _savedWrap;
                UpgradeButtonText.fontSizeMin = _savedMin;
                UpgradeButtonText.fontSizeMax = _savedMax;
                UpgradeButtonText.fontSize = _savedSize;
                UpgradeButtonText.margin = _savedMargin;
                UpgradeButtonText.text = Adding.FormatBytes(ResourceUpgrade.CurrentUpgradeCost);
            }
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