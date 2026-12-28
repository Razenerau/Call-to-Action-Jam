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

    [Tooltip("The panel the upgrade's text is written on: it takes the prestige color at level 100 (200, 300...). " +
             "Empty: the description text's parent (Description Holder).")]
    public Image DescriptionPanel;

    // Prestige: at level 100 (200, 300...) the panel the upgrade is written on takes the tier's color (GameManager >
    // Upgrade prestige), and its text says what a level adds now, with the number in bold and a contrasting color.
    private int _tier = -1;
    private Color _panelColor, _textColor, _prestigeColor;
    private bool _panelRead;

    private Image Panel
    {
        get
        {
            if (DescriptionPanel == null && UpgradeDescriptionText != null && UpgradeDescriptionText.transform.parent != null)
                DescriptionPanel = UpgradeDescriptionText.transform.parent.GetComponent<Image>();
            return DescriptionPanel;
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
        Image panel = Panel;
        if (!_panelRead)
        {
            _panelRead = true;
            _panelColor = panel != null ? panel.color : Color.white;
            _textColor = UpgradeDescriptionText != null ? UpgradeDescriptionText.color : Color.black;
        }
        // The old prestige layer over the button (from before the panel took the color) goes.
        Transform oldLayer = UpgradeButton != null && UpgradeButton.targetGraphic != null ? UpgradeButton.targetGraphic.transform.Find("Prestige Color") : null;
        if (oldLayer != null) Destroy(oldLayer.gameObject);

        Color color = _panelColor;
        if (tier > 0 && game != null)
        {
            Color c = game.PrestigeColor(tier);
            color = Color.Lerp(_panelColor, new Color(c.r, c.g, c.b, 1f), c.a);
            color.a = _panelColor.a;
        }
        _prestigeColor = color;
        bool dark = Luminance(color) < 0.45f;
        if (panel != null)
        {
            DOTween.Kill(panel);
            if (reached && game != null && game.PrestigeFlash)
            {
                // A white flash, then the new color.
                panel.color = Color.white;
                panel.DOColor(color, game.PrestigeFlashSeconds).SetEase(Ease.OutQuad).SetTarget(panel);
            }
            else panel.color = color;
        }
        if (UpgradeDescriptionText != null)
        {
            UpgradeDescriptionText.color = tier > 0 && dark ? Color.white : _textColor;
            UpgradeDescriptionText.richText = true;
            UpgradeDescriptionText.text = Description(ResourceUpgrade, ResourceUpgrade.Level, tier > 0 ? color : (Color?)null, dark);
        }
        if (reached && game != null) PrestigeReached(game, tier);
    }

    // "Increase data per key by 1.2 KB", with the number in bold and its own color (GameManager > Upgrade prestige).
    // panel: the prestige color it's written on (null: the plain panel).
    public static string Description(ResourceUpgrade upgrade, int level, Color? panel = null, bool dark = false)
    {
        string number = Adding.FormatBytes(upgrade.AmountAtLevel(level), false);
        GameManager game = GameManager.instance;
        if (game == null) return upgrade.UpgradeButtonDescription + number;
        Color c = game.IncreaseNumberColor;
        if (panel.HasValue && game.IncreaseNumberContrast)
        {
            // The panel's opposite color: dark on a light panel, bright on a dark one.
            Color.RGBToHSV(panel.Value, out float h, out float s, out _);
            c = s < 0.08f ? game.IncreaseNumberColor : Color.HSVToRGB(Mathf.Repeat(h + 0.5f, 1f), dark ? 0.55f : 1f, dark ? 1f : game.IncreaseNumberDarkness);
        }
        string start = $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>", end = "</color>";
        if (game.BoldIncreaseNumber) { start = "<b>" + start; end += "</b>"; }
        if (!Mathf.Approximately(game.IncreaseNumberSize, 1f))
        {
            start = $"<size={Mathf.RoundToInt(game.IncreaseNumberSize * 100f)}%>" + start;
            end += "</size>";
        }
        return upgrade.UpgradeButtonDescription + start + number + end;
    }

    private static float Luminance(Color c) => 0.299f * c.r + 0.587f * c.g + 0.114f * c.b;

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