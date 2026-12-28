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

    [Header("Prestige color")]
    [Tooltip("The Upgrade Panel: the object with the card picture (IMG_3279) whose color changes at each prestige " +
             "(level 100, 200, 300...), in the roulette's rarity colors (GameManager > Upgrade prestige). Empty: the " +
             "child called Upgrade Panel, else the one showing IMG_3279, else the child called Image.")]
    public Image CardPicture;
    [Tooltip("The color of the lighter panel in the picture, where the description is written: the text and the " +
             "number are checked for contrast against it, times the panel's color.")]
    public Color PanelOwnColor = new Color32(123, 128, 120, 255);
    [Tooltip("No longer used: the prestige color now goes on the Upgrade Panel itself (Card Picture).")]
    [HideInInspector] public Image DescriptionPanel;

    // Prestige: at level 100 (200, 300...) the Upgrade Panel takes the tier's color (GameManager > Upgrade prestige),
    // and its text says what a level adds now, with the number in bold, in a color picked by its measured contrast.
    private int _tier = -1;
    private Color _textColor, _cardColor;
    private RawImage _rainbow;
    private bool _panelRead;

    private Image Card
    {
        get
        {
            if (CardPicture != null) return CardPicture;
            Transform named = transform.Find("Upgrade Panel");
            if (named != null) CardPicture = named.GetComponent<Image>();
            if (CardPicture == null)
                foreach (Transform child in transform)
                    if (child.TryGetComponent(out Image img) && img.sprite != null && img.sprite.name.StartsWith("IMG_3279"))
                    {
                        CardPicture = img;
                        break;
                    }
            if (CardPicture == null)
            {
                Transform t = transform.Find("Image");
                if (t != null) CardPicture = t.GetComponent<Image>();
            }
            return CardPicture;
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
        Image card = Card;
        if (!_panelRead)
        {
            _panelRead = true;
            _textColor = UpgradeDescriptionText != null ? UpgradeDescriptionText.color : Color.black;
            _cardColor = card != null ? card.color : Color.white;
            // The layers from earlier versions (over the button, then over the panel) go.
            Transform oldLayer = UpgradeButton != null && UpgradeButton.targetGraphic != null ? UpgradeButton.targetGraphic.transform.Find("Prestige Color") : null;
            if (oldLayer != null) Destroy(oldLayer.gameObject);
            Transform oldPanel = card != null ? card.transform.Find("Prestige Panel") : null;
            if (oldPanel != null) Destroy(oldPanel.gameObject);
        }

        // Past the last color: a moving rainbow over the Upgrade Panel.
        bool rainbow = game != null && game.IsRainbowTier(tier);
        ShowRainbow(rainbow, card, game);
        // The Upgrade Panel's color: its own before the first prestige, then the tier's (its alpha: how strongly).
        Color tint = _cardColor;
        if (tier > 0 && game != null && !rainbow)
        {
            Color c = game.PrestigeColor(tier);
            tint = Color.Lerp(_cardColor, new Color(c.r, c.g, c.b, 1f), c.a);
        }
        tint.a = _cardColor.a;
        if (card != null)
        {
            DOTween.Kill(card);
            if (reached && game != null && game.PrestigeFlash)
            {
                // A white flash, then the new color.
                card.color = Color.white;
                card.DOColor(tint, game.PrestigeFlashSeconds).SetEase(Ease.OutQuad).SetTarget(card);
            }
            else card.color = tint;
        }
        // The lighter panel as it shows: the picture's own color times the tint, or every color the rainbow passes.
        var panels = new List<Color>();
        if (rainbow)
            for (int i = 0; i < 24; i++) panels.Add(Color.Lerp(PanelOwnColor, game.RainbowAt(i / 24f), game.RainbowCover));
        else panels.Add(new Color(PanelOwnColor.r * tint.r, PanelOwnColor.g * tint.g, PanelOwnColor.b * tint.b, 1f));
        if (UpgradeDescriptionText != null)
        {
            // The text in its own color, or white if white reads better on this panel (on all of the rainbow).
            Color text = LeastContrast(_textColor, panels) >= LeastContrast(Color.white, panels) ? _textColor : Color.white;
            UpgradeDescriptionText.color = text;
            UpgradeDescriptionText.richText = true;
            if (game != null && game.DescriptionOutlineWidth > 0f)
            {
                UpgradeDescriptionText.outlineWidth = game.DescriptionOutlineWidth;
                UpgradeDescriptionText.outlineColor = game.DescriptionOutlineColor;
            }
            UpgradeDescriptionText.text = game != null
                ? Description(ResourceUpgrade, ResourceUpgrade.Level, NumberColor(game, panels, text))
                : ResourceUpgrade.UpgradeButtonDescription + Adding.FormatBytes(ResourceUpgrade.AmountAtLevel(ResourceUpgrade.Level), false);
        }
        if (reached && game != null) PrestigeReached(game, tier);
    }

    // "Increase data per key by 1.2 KB", with the number in bold and its own color (GameManager > Upgrade prestige):
    // the first of Increase Number Color and then Increase Number Colors that reaches Increase Number Min Contrast on
    // this panel (or the one with the most contrast if none does).
    public static string Description(ResourceUpgrade upgrade, int level, Color panel, Color text)
    {
        GameManager game = GameManager.instance;
        if (game == null) return upgrade.UpgradeButtonDescription + Adding.FormatBytes(upgrade.AmountAtLevel(level), false);
        return Description(upgrade, level, NumberColor(game, new List<Color> { panel }, text));
    }

    public static string Description(ResourceUpgrade upgrade, int level, Color c)
    {
        string number = Adding.FormatBytes(upgrade.AmountAtLevel(level), false);
        GameManager game = GameManager.instance;
        if (game == null) return upgrade.UpgradeButtonDescription + number;
        string start = $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>", end = "</color>";
        if (game.BoldIncreaseNumber) { start = "<b>" + start; end += "</b>"; }
        if (!Mathf.Approximately(game.IncreaseNumberSize, 1f))
        {
            start = $"<size={Mathf.RoundToInt(game.IncreaseNumberSize * 100f)}%>" + start;
            end += "</size>";
        }
        return upgrade.UpgradeButtonDescription + start + number + end;
    }

    // The first color that reaches the contrast on this panel (on every color of the rainbow) and isn't the text's
    // own color (white text on a dark panel: a bright color; black text on a light one: a dark color).
    public static Color NumberColor(GameManager game, List<Color> panels, Color text)
    {
        if (!game.IncreaseNumberByContrast) return game.IncreaseNumberColor;   // one color at every prestige
        Color best = game.IncreaseNumberColor;
        float bestRatio = -1f;
        var tries = new List<Color> { game.IncreaseNumberColor };
        if (game.IncreaseNumberColors != null) tries.AddRange(game.IncreaseNumberColors);
        foreach (Color c in tries)
        {
            if (Mathf.Abs(c.r - text.r) + Mathf.Abs(c.g - text.g) + Mathf.Abs(c.b - text.b) < 0.05f) continue;
            float ratio = LeastContrast(c, panels);
            if (ratio >= game.IncreaseNumberMinContrast) return c;
            if (ratio > bestRatio) { best = c; bestRatio = ratio; }
        }
        return best;
    }

    private static float LeastContrast(Color c, List<Color> panels)
    {
        float least = float.MaxValue;
        foreach (Color p in panels) least = Mathf.Min(least, Contrast(c, p));
        return least;
    }

    // The moving rainbow over the Upgrade Panel (made the first time it's needed).
    private void ShowRainbow(bool show, Image card, GameManager game)
    {
        if (!show)
        {
            if (_rainbow != null) _rainbow.gameObject.SetActive(false);
            return;
        }
        if (card == null || game == null) return;
        if (_rainbow == null)
        {
            var go = new GameObject("Prestige Rainbow", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.transform.SetParent(card.transform, false);
            _rainbow = go.GetComponent<RawImage>();
            _rainbow.raycastTarget = false;
            RectTransform r = _rainbow.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
        }
        _rainbow.gameObject.SetActive(true);
        _rainbow.texture = game.RainbowTexture;
        _rainbow.color = new Color(1f, 1f, 1f, game.RainbowCover);
    }

    private void MoveRainbow()
    {
        if (_rainbow == null || !_rainbow.gameObject.activeInHierarchy) return;
        GameManager game = GameManager.instance;
        if (game == null) return;
        float copies = Mathf.Max(0.1f, game.RainbowCopies);
        _rainbow.uvRect = new Rect(Mathf.Repeat(Time.unscaledTime * game.RainbowSpeed, 1f), 0f, copies, 1f);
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
        Image card = Card;
        RectTransform area = card != null ? card.rectTransform : rt;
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
        MoveRainbow();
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