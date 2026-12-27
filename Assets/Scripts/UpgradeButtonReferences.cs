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

    // Prestige: the button takes the tier's color at level 100 (200, 300...), and its text says what a level adds now.
    private int _tier = -1;
    private Color _baseColor;
    private ColorBlock _baseColors;
    private bool _baseSaved;

    private void UpdatePrestige()
    {
        if (ResourceUpgrade == null) return;
        int tier = ResourceUpgrade.PrestigeTier;
        if (tier == _tier) return;
        bool reached = _tier >= 0 && tier > _tier;   // during play, not when the game loads
        _tier = tier;
        Graphic frame = UpgradeButton != null ? UpgradeButton.targetGraphic : null;
        if (frame != null)
        {
            if (!_baseSaved) { _baseSaved = true; _baseColor = frame.color; _baseColors = UpgradeButton.colors; }
            Color[] colors = GameManager.instance != null ? GameManager.instance.PrestigeColors : null;
            if (tier <= 0 || colors == null || colors.Length == 0)
            {
                frame.color = _baseColor;
                UpgradeButton.colors = _baseColors;
            }
            else
            {
                // The button's own tints multiply the frame's color, so the prestige color goes in its tints (normal,
                // highlighted, pressed...) and the frame turns white, or the color would barely show.
                Color c = colors[Mathf.Min(tier, colors.Length) - 1];
                frame.color = Color.white;
                ColorBlock block = _baseColors;
                block.normalColor = c;
                block.highlightedColor = Color.Lerp(c, Color.white, 0.2f);
                block.selectedColor = c;
                block.pressedColor = PlaceholderShapes.Shade(c, 0.8f);
                block.disabledColor = new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, _baseColors.disabledColor.a);
                UpgradeButton.colors = block;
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