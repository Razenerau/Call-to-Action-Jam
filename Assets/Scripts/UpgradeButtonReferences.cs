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

    [Header("Prestige panel")]
    [Tooltip("The card picture with the lighter panel the upgrade's text is written on. Empty: this upgrade's child " +
             "called Image.")]
    public Image CardPicture;
    [Tooltip("Where that lighter panel is in the card picture, as parts of its width and height from the bottom left " +
             "(x, y, width, height). A flat layer covers it and takes the prestige color at level 100 (200, 300...).")]
    public Rect PrestigePanelArea = new Rect(55f / 119f, 6f / 51f, 57f / 119f, 38f / 51f);
    [Tooltip("The color of that lighter panel in the picture (the prestige color is mixed into it, and the number's " +
             "contrast is measured against it on a plain card).")]
    public Color PanelOwnColor = new Color32(123, 128, 120, 255);
    [Tooltip("The flat layer over the lighter panel. Empty: made when the game starts, as the card picture's child " +
             "\"Prestige Panel\".")]
    public Image DescriptionPanel;

    // Prestige: at level 100 (200, 300...) the panel the upgrade is written on takes the tier's color (GameManager >
    // Upgrade prestige), and its text says what a level adds now, with the number in bold, in a color picked by its
    // measured contrast with the panel.
    private int _tier = -1;
    private Color _textColor;
    private bool _panelRead, _panelChecked;

    private Image Card
    {
        get
        {
            if (CardPicture == null)
            {
                Transform t = transform.Find("Image");
                if (t != null) CardPicture = t.GetComponent<Image>();
            }
            return CardPicture;
        }
    }

    // The flat layer over the card's lighter panel (Description Holder's own Image is switched off in the prefab).
    private Image Panel
    {
        get
        {
            if (!_panelChecked)
            {
                _panelChecked = true;
                // An Image that's switched off (like Description Holder's in the prefab) would never show the color.
                if (DescriptionPanel != null && !DescriptionPanel.enabled && DescriptionPanel.name != "Prestige Panel")
                    DescriptionPanel = null;
            }
            if (DescriptionPanel == null && Card != null)
            {
                Transform old = Card.transform.Find("Prestige Panel");
                DescriptionPanel = old != null ? old.GetComponent<Image>() : null;
                if (DescriptionPanel == null)
                {
                    var go = new GameObject("Prestige Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    go.transform.SetParent(Card.transform, false);
                    DescriptionPanel = go.GetComponent<Image>();
                    DescriptionPanel.raycastTarget = false;
                }
            }
            if (DescriptionPanel != null && DescriptionPanel.transform.parent == (Card != null ? Card.transform : null))
            {
                RectTransform r = DescriptionPanel.rectTransform;
                r.anchorMin = PrestigePanelArea.min;
                r.anchorMax = PrestigePanelArea.max;
                r.offsetMin = r.offsetMax = Vector2.zero;
            }
            return DescriptionPanel;
        }
    }

    // The lighter panel's color as it shows (the picture's own color times the card's tint).
    private Color OwnColor
    {
        get
        {
            Color c = PanelOwnColor * (Card != null ? Card.color : Color.white);
            c.a = 1f;
            return c;
        }
    }

    private void UpdatePrestige()
    {
        if (ResourceUpgrade == null) return;
        int tier = ResourceUpgrade.PrestigeTier;
        if (tier == _tier) return;
        bool reached = _tier >= 0 && tier > _tier;   // during play, not when the game loads
        _tier = tier;
        GameManager game = GameManager.instance;
        if (!_panelRead)
        {
            _panelRead = true;
            _textColor = UpgradeDescriptionText != null ? UpgradeDescriptionText.color : Color.black;
        }
        // The old prestige layer over the button (from before the panel took the color) goes.
        Transform oldLayer = UpgradeButton != null && UpgradeButton.targetGraphic != null ? UpgradeButton.targetGraphic.transform.Find("Prestige Color") : null;
        if (oldLayer != null) Destroy(oldLayer.gameObject);

        // The panel as it will show: the tier's color mixed into the picture's own (by the color's alpha), or on a
        // plain card the picture's own, unless GameManager > Plain Panel Color covers it.
        Color own = OwnColor;
        Color color = own;
        bool layer = false;
        if (tier > 0 && game != null)
        {
            Color c = game.PrestigeColor(tier);
            color = Color.Lerp(own, new Color(c.r, c.g, c.b, 1f), c.a);
            layer = true;
        }
        else if (game != null && game.PlainPanelColor.a > 0f)
        {
            Color c = game.PlainPanelColor;
            color = Color.Lerp(own, new Color(c.r, c.g, c.b, 1f), c.a);
            layer = true;
        }
        color.a = 1f;
        Image panel = Panel;
        if (panel != null)
        {
            DOTween.Kill(panel);
            panel.enabled = layer;
            if (layer && reached && game != null && game.PrestigeFlash)
            {
                // A white flash, then the new color.
                panel.color = Color.white;
                panel.DOColor(color, game.PrestigeFlashSeconds).SetEase(Ease.OutQuad).SetTarget(panel);
            }
            else panel.color = color;
        }
        if (UpgradeDescriptionText != null)
        {
            // The text in its own color, or white if white reads better on this panel.
            Color text = Contrast(_textColor, color) >= Contrast(Color.white, color) ? _textColor : Color.white;
            UpgradeDescriptionText.color = text;
            UpgradeDescriptionText.richText = true;
            UpgradeDescriptionText.text = Description(ResourceUpgrade, ResourceUpgrade.Level, color);
        }
        if (reached && game != null) PrestigeReached(game, tier);
    }

    // "Increase data per key by 1.2 KB", with the number in bold and its own color (GameManager > Upgrade prestige):
    // the first of Increase Number Color and then Increase Number Colors that reaches Increase Number Min Contrast on
    // this panel (or the one with the most contrast if none does).
    public static string Description(ResourceUpgrade upgrade, int level, Color panel)
    {
        string number = Adding.FormatBytes(upgrade.AmountAtLevel(level), false);
        GameManager game = GameManager.instance;
        if (game == null) return upgrade.UpgradeButtonDescription + number;
        Color c = NumberColor(game, panel);
        string start = $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>", end = "</color>";
        if (game.BoldIncreaseNumber) { start = "<b>" + start; end += "</b>"; }
        if (!Mathf.Approximately(game.IncreaseNumberSize, 1f))
        {
            start = $"<size={Mathf.RoundToInt(game.IncreaseNumberSize * 100f)}%>" + start;
            end += "</size>";
        }
        return upgrade.UpgradeButtonDescription + start + number + end;
    }

    public static Color NumberColor(GameManager game, Color panel)
    {
        Color best = game.IncreaseNumberColor;
        float bestRatio = Contrast(best, panel);
        if (bestRatio >= game.IncreaseNumberMinContrast) return best;
        if (game.IncreaseNumberColors != null)
            foreach (Color c in game.IncreaseNumberColors)
            {
                float ratio = Contrast(c, panel);
                if (ratio >= game.IncreaseNumberMinContrast) return c;
                if (ratio > bestRatio) { best = c; bestRatio = ratio; }
            }
        return best;
    }

    // Contrast ratio of two colors as WCAG measures it (1 to 21; 4.5 or more reads comfortably).
    public static float Contrast(Color a, Color b)
    {
        float la = RelativeLuminance(a), lb = RelativeLuminance(b);
        return (Mathf.Max(la, lb) + 0.05f) / (Mathf.Min(la, lb) + 0.05f);
    }

    private static float RelativeLuminance(Color c)
    {
        static float Lin(float v) => v <= 0.04045f ? v / 12.92f : Mathf.Pow((v + 0.055f) / 1.055f, 2.4f);
        return 0.2126f * Lin(c.r) + 0.7152f * Lin(c.g) + 0.0722f * Lin(c.b);
    }

    // A new prestige during play: the upgrade jumps and shakes, a shine runs across its panel, confetti bursts out of
    // it, "PRESTIGE 2!" floats up, and a rising chord plays (all in GameManager > Prestige unlock effects).
    private void PrestigeReached(GameManager game, int tier)
    {
        var rt = (RectTransform)transform;
        DOTween.Complete(rt);
        rt.DOPunchScale(Vector3.one * game.PrestigePunch, 0.5f, 7).SetTarget(rt);
        rt.DOShakeRotation(0.45f, new Vector3(0f, 0f, game.PrestigeShakeDegrees), 18, 90f, true).SetTarget(rt);
        Color c = game.PrestigeColor(tier);
        c.a = 1f;
        Image panel = Panel;
        RectTransform area = panel != null ? panel.rectTransform : rt;
        if (game.PrestigeShine) Shine(area);
        Canvas canvas = GetComponentInParent<Canvas>();
        Transform top = canvas != null ? canvas.rootCanvas.transform : transform;
        for (int i = 0; i < game.PrestigeConfetti; i++) Confetti(top, area.position, i % 3 == 0 ? Color.white : c, game);
        if (!string.IsNullOrEmpty(game.PrestigeLabel)) FloatLabel(top, area, string.Format(game.PrestigeLabel, tier, ResourceUpgrade.PrestigeAmountTimes), c);
        for (int i = 0; i < Mathf.Max(1, game.PrestigeSoundSteps); i++)
        {
            float pitch = game.PrestigeSoundPitch + game.PrestigeSoundPitchStep * i;
            if (i == 0) SoundManager.PlaySound(SoundType.UPGRADE, 1f, pitch);
            else DOVirtual.DelayedCall(game.PrestigeSoundGap * i, () => SoundManager.PlaySound(SoundType.UPGRADE, 1f, pitch), true);
        }
    }

    // A bright bar that runs across the panel.
    private static void Shine(RectTransform area)
    {
        Image bar = PlaceholderShapes.AddImage(area, "Prestige Shine", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.75f), Vector2.zero, Vector2.zero);
        bar.raycastTarget = false;
        RectTransform b = bar.rectTransform;
        float w = area.rect.width;
        b.anchorMin = new Vector2(0f, 0f);
        b.anchorMax = new Vector2(0f, 1f);
        b.sizeDelta = new Vector2(Mathf.Max(20f, w * 0.12f), 0f);
        b.anchoredPosition = new Vector2(-w * 0.1f, 0f);
        b.SetAsLastSibling();
        DOTween.Sequence()
            .Append(b.DOAnchorPosX(w * 1.1f, 0.45f).SetEase(Ease.InOutQuad))
            .Join(bar.DOFade(0f, 0.45f).SetEase(Ease.InQuad))
            .OnComplete(() => { if (bar != null) Destroy(bar.gameObject); })
            .SetTarget(bar);
    }

    // A little square that flies out of the panel, spins and fades.
    private static void Confetti(Transform top, Vector3 from, Color color, GameManager game)
    {
        float size = game.PrestigeConfettiSize * Random.Range(0.7f, 1.3f);
        Image bit = PlaceholderShapes.AddImage(top, "Prestige Confetti", PlaceholderShapes.Square, color, new Vector2(size, size), Vector2.zero);
        bit.raycastTarget = false;
        RectTransform r = bit.rectTransform;
        r.position = from;
        r.SetAsLastSibling();
        Vector2 dir = Random.insideUnitCircle.normalized;
        dir.y = Mathf.Abs(dir.y) * 0.8f + 0.2f;   // mostly up and to the sides
        Vector2 to = r.anchoredPosition + dir * game.PrestigeConfettiDistance * Random.Range(0.5f, 1f);
        float seconds = Random.Range(0.6f, 0.9f);
        DOTween.Sequence()
            .Append(r.DOAnchorPos(to, seconds).SetEase(Ease.OutCubic))
            .Join(r.DORotate(new Vector3(0f, 0f, Random.Range(-540f, 540f)), seconds, RotateMode.FastBeyond360))
            .Join(r.DOScale(0.3f, seconds).SetEase(Ease.InQuad))
            .Insert(seconds * 0.5f, bit.DOFade(0f, seconds * 0.5f))
            .OnComplete(() => { if (bit != null) Destroy(bit.gameObject); })
            .SetTarget(bit);
    }

    // "PRESTIGE 2!" in the tier's color, popping up over the panel and floating away.
    private void FloatLabel(Transform top, RectTransform area, string text, Color color)
    {
        var go = new GameObject("Prestige Label", typeof(RectTransform));
        go.transform.SetParent(top, false);
        var r = (RectTransform)go.transform;
        r.sizeDelta = new Vector2(700f, 120f);
        r.position = area.position;
        r.SetAsLastSibling();
        var t = go.AddComponent<TextMeshProUGUI>();
        if (UpgradeTitleText != null) t.font = UpgradeTitleText.font;
        t.text = text;
        t.fontSize = 64f;
        t.fontStyle = FontStyles.Bold;
        t.alignment = TextAlignmentOptions.Center;
        t.color = color;
        t.outlineWidth = 0.25f;
        t.outlineColor = Color.black;
        t.raycastTarget = false;
        r.localScale = Vector3.one * 0.3f;
        DOTween.Sequence()
            .Append(r.DOScale(1.15f, 0.25f).SetEase(Ease.OutBack))
            .Append(r.DOScale(1f, 0.1f))
            .Join(r.DOAnchorPosY(r.anchoredPosition.y + 160f, 1.1f).SetEase(Ease.OutQuad))
            .Insert(0.8f, t.DOFade(0f, 0.5f))
            .OnComplete(() => { if (go != null) Destroy(go); })
            .SetTarget(go);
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