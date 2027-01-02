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
    [Tooltip("What the next level adds (Add Amount).")]
    public TextMeshProUGUI UpgradeDescriptionText;
    [Tooltip("Everything this upgrade gives, with its milestones (Added Total).")]
    public TextMeshProUGUI TotalText;
    [Tooltip("The level of the next milestone (2X At).")]
    public TextMeshProUGUI MilestoneText;
    public TextMeshProUGUI UpgradeCostText;
    public TextMeshProUGUI UpgradeButtonLevelText;
    public ResourceUpgrade ResourceUpgrade;

    [Header("Texts")]
    [Tooltip("{0}: the amount, {1}: click (or s for the upgrades that mine by themselves).")]
    public string AddFormat = "Add +{0}/{1}";
    public string TotalFormat = "Total: {0}/{1}";
    [Tooltip("{0}: how much the milestone multiplies the total by, {1}: its level. How often they come and how much they " +
             "give is on each upgrade (Milestones).")]
    public string MilestoneFormat = "{0}x at {1}";

    private int _shownLevel = -1;
    private Color? _numberColor;       // once the panel's look is known
    private Color _milestoneColor;
    private readonly Dictionary<TextMeshProUGUI, float> _largest = new Dictionary<TextMeshProUGUI, float>();   // font sizes set in the prefab

    private bool _waitingForPigeons;
    // The price text's own settings, put back once the pigeons are there.
    private bool _savedAutoSize, _savedWrap;
    private float _savedMin, _savedMax, _savedSize;
    private Vector4 _savedMargin;

    [Header("Prestige look")]
    [Tooltip("The Upgrade Panel: the object with the card picture, which changes at each prestige (level 100, 200, " +
             "300...; the pictures are in GameManager > Upgrade prestige > Prestige Designs). Empty: the child called " +
             "Upgrade Panel, else the one showing IMG_3279, else the child called Image.")]
    public Image CardPicture;
    [Tooltip("The color of the lighter panel in the picture, where the description is written: the text and the " +
             "number are checked for contrast against it, times the panel's color.")]
    public Color PanelOwnColor = new Color32(123, 128, 120, 255);
    [Tooltip("No longer used: the prestige color now goes on the Upgrade Panel itself (Card Picture).")]
    [HideInInspector] public Image DescriptionPanel;

    // Prestige: at level 100 (200, 300...) the Upgrade Panel takes the tier's picture, or its color without Prestige
    // Designs (GameManager > Upgrade prestige),
    // and its texts keep a color that reads well on it, with the numbers in bold.
    private int _tier = -1;
    private Color _textColor, _cardColor;
    private RawImage _rainbow;
    private bool _panelRead;
    // The picture now: its design, the card's place and size, and how big one of its pixels is on the card.
    private GameManager.PrestigeDesign _design;
    private Color _titleColor;
    private Vector2 _cardPosition, _cardSize, _cardPixel;
    private RawImage _glow;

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
            _milestoneColor = MilestoneText != null ? MilestoneText.color : Color.black;
            _titleColor = UpgradeTitleText != null ? UpgradeTitleText.color : Color.white;
            _cardColor = card != null ? card.color : Color.white;
            if (card != null)
            {
                _cardPosition = card.rectTransform.anchoredPosition;
                _cardSize = card.rectTransform.sizeDelta;
                _cardPixel = card.sprite != null ? new Vector2(_cardSize.x / card.sprite.rect.width, _cardSize.y / card.sprite.rect.height) : Vector2.one;
            }
            // The layers from earlier versions (over the button, then over the panel) go.
            Transform oldLayer = UpgradeButton != null && UpgradeButton.targetGraphic != null ? UpgradeButton.targetGraphic.transform.Find("Prestige Color") : null;
            if (oldLayer != null) Destroy(oldLayer.gameObject);
            Transform oldPanel = card != null ? card.transform.Find("Prestige Panel") : null;
            if (oldPanel != null) Destroy(oldPanel.gameObject);
        }

        // The tier's picture, in its own colors.
        _design = game != null && card != null ? game.DesignAt(tier) : null;
        if (_design != null) ShowFrame(card);
        ShowGlow(_design != null && _design.RainbowBehind, card, game);

        // Without designs, past the last color: a moving rainbow over the Upgrade Panel.
        bool rainbow = _design == null && game != null && game.IsRainbowTier(tier);
        ShowRainbow(rainbow, card, game);
        // The Upgrade Panel's color: its own before the first prestige, then the tier's (its alpha: how strongly).
        Color tint = _cardColor;
        if (tier > 0 && game != null && !rainbow && _design == null)
        {
            Color c = game.PrestigeColor(tier);
            tint = Color.Lerp(_cardColor, new Color(c.r, c.g, c.b, 1f), c.a);
        }
        tint.a = _cardColor.a;
        if (card != null)
        {
            DOTween.Kill(card);
            if (reached && game != null && game.PrestigeFlash && _design != null)
            {
                // A white flash over the new picture, which fades away.
                card.color = tint;
                Flash(card.rectTransform, game.PrestigeFlashSeconds);
            }
            else if (reached && game != null && game.PrestigeFlash)
            {
                // A white flash, then the new color.
                card.color = Color.white;
                card.DOColor(tint, game.PrestigeFlashSeconds).SetEase(Ease.OutQuad).SetTarget(card);
            }
            else card.color = tint;
        }
        // The lighter panel as it shows: the picture's own color times the tint, or every color the rainbow passes.
        var panels = new List<Color>();
        if (_design != null) panels.Add(_design.DescriptionBack);
        else if (rainbow)
            for (int i = 0; i < 24; i++) panels.Add(Color.Lerp(PanelOwnColor, game.RainbowAt(i / 24f), game.RainbowCover));
        else panels.Add(new Color(PanelOwnColor.r * tint.r, PanelOwnColor.g * tint.g, PanelOwnColor.b * tint.b, 1f));
        if (_design != null && UpgradeTitleText != null)
        {
            // The title in its own color, or black or white if that reads better on this picture.
            var back = new List<Color> { _design.TitleBack };
            Color other = Contrast(Color.black, _design.TitleBack) > Contrast(Color.white, _design.TitleBack) ? Color.black : Color.white;
            UpgradeTitleText.color = LeastContrast(_titleColor, back) >= 4.5f ? _titleColor : other;
        }
        // The texts in their own color, or white if white reads better on this panel (on all of the rainbow).
        Color text = LeastContrast(_textColor, panels) >= LeastContrast(Color.white, panels) ? _textColor : Color.white;
        foreach (TextMeshProUGUI line in new[] { UpgradeDescriptionText, TotalText })
        {
            if (line == null) continue;
            line.color = text;
            line.richText = true;
            if (game == null || game.DescriptionOutlineWidth <= 0f) continue;
            line.outlineWidth = game.DescriptionOutlineWidth;
            line.outlineColor = game.DescriptionOutlineColor;
            // TextMeshPro gives the outlined text a new material without the list's mask (it showed over the top of the
            // screen once its box was scrolled away): this puts the mask back on it.
            line.SetMaterialDirty();
        }
        // The milestone keeps its own color unless it reads worse here than on the plain panel.
        if (MilestoneText != null)
            MilestoneText.color = LeastContrast(_milestoneColor, panels) >= Contrast(_milestoneColor, PanelOwnColor) * 0.9f ? _milestoneColor : text;
        _numberColor = game != null && game.ColorIncreaseNumber ? NumberColor(game, panels, text) : (Color?)null;
        FitTexts();
        WriteAmounts();
        if (reached && game != null) PrestigeReached(game, tier);
    }

    // "Add +8 Bytes/click", "Total: 300 Bytes/click" and "1.5x at 25", for the level now.
    public void WriteAmounts()
    {
        if (ResourceUpgrade == null) return;
        _shownLevel = ResourceUpgrade.Level;
        if (UpgradeDescriptionText != null)
            UpgradeDescriptionText.text = string.Format(AddFormat, Number(ResourceUpgrade.AmountAtLevel(_shownLevel)), ResourceUpgrade.PerWhat);
        if (TotalText != null)
            TotalText.text = string.Format(TotalFormat, Number(ResourceUpgrade.TotalAt(_shownLevel)), ResourceUpgrade.PerWhat);
        if (MilestoneText != null)
        {
            int next = ResourceUpgrade.NextMilestone;
            MilestoneText.text = next > 0 ? string.Format(MilestoneFormat, ResourceUpgrade.MilestoneTimes.ToString("0.##"), next) : "";
        }
    }

    // Each text stays on one line, in the size at which the longest one fits, so every box has the same size.
    private void FitTexts()
    {
        if (ResourceUpgrade == null) return;
        string longest = Styled("1023.99 MB");
        float size = Mathf.Min(SizeFor(UpgradeDescriptionText, string.Format(AddFormat, longest, "click")),
            SizeFor(TotalText, string.Format(TotalFormat, longest, "click")));
        OneLine(UpgradeDescriptionText, size);
        OneLine(TotalText, size);
        OneLine(MilestoneText, SizeFor(MilestoneText, string.Format(MilestoneFormat, ResourceUpgrade.MilestoneTimes.ToString("0.##"), 999)));
    }

    // The biggest font size at which `longest` fits next to the text's margins (at most the one set in the prefab).
    private float SizeFor(TextMeshProUGUI line, string longest)
    {
        if (line == null) return float.MaxValue;
        if (!_largest.TryGetValue(line, out float most)) _largest[line] = most = line.enableAutoSizing ? line.fontSizeMax : line.fontSize;
        line.enableWordWrapping = false;
        line.enableAutoSizing = false;
        line.fontSize = most;
        float margins = line.margin.x + line.margin.z;   // the preferred width has them too
        float width = line.GetPreferredValues(longest, float.PositiveInfinity, float.PositiveInfinity).x - margins;
        float room = line.rectTransform.rect.width - margins;
        return width > room && width > 0f ? most * room / width : most;
    }

    // Anything longer still shrinks instead of leaving the box.
    private static void OneLine(TextMeshProUGUI line, float size)
    {
        if (line == null) return;
        line.fontSizeMax = size;
        line.fontSizeMin = Mathf.Min(line.fontSizeMin, size * 0.5f);
        line.fontSize = size;
        line.enableAutoSizing = true;
    }

    // An amount in bold and, with Color Increase Number, its own color (GameManager > Upgrade
    // prestige): the first of Increase Number Color and then Increase Number Colors that reaches Increase Number Min Contrast on this panel (or the one with the most contrast
    // if none does).
    private string Number(BigDouble amount)
    {
        // No decimals from 100 Bytes on, so those aren't longer than every other amount.
        return Styled(amount == 0 ? "0 Bytes" : Adding.FormatBytesShort(amount, amount < 100 || amount >= 1024));
    }

    private string Styled(string number)
    {
        GameManager game = GameManager.instance;
        if (game == null) return number;
        string start = "", end = "";
        if (_numberColor != null) { start = $"<color=#{ColorUtility.ToHtmlStringRGB(_numberColor.Value)}>"; end = "</color>"; }
        if (game.BoldIncreaseNumber) { start = "<b>" + start; end += "</b>"; }
        if (!Mathf.Approximately(game.IncreaseNumberSize, 1f))
        {
            start = $"<size={Mathf.RoundToInt(game.IncreaseNumberSize * 100f)}%>" + start;
            end += "</size>";
        }
        return start + number + end;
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

    // The design's picture for this moment, at its own size: one of its pixels is as big as in the card's own picture.
    private void ShowFrame(Image card)
    {
        Sprite[] frames = _design.Frames;
        int i = frames.Length > 1 ? (int)(Time.unscaledTimeAsDouble * Mathf.Max(0f, _design.FramesPerSecond) % frames.Length) : 0;
        Sprite frame = frames[i];
        if (frame == null) return;
        if (card.sprite != frame) card.sprite = frame;
        var size = new Vector2(frame.rect.width * _cardPixel.x, frame.rect.height * _cardPixel.y);
        RectTransform r = card.rectTransform;
        if (r.sizeDelta == size) return;
        r.sizeDelta = size;
        // A taller picture (Prestige 6 has an extra row at the bottom) keeps its top edge where the panel's is.
        float extra = Mathf.Max(0f, size.y - _cardSize.y) * 0.5f * r.localScale.y;
        r.anchoredPosition = _cardPosition - new Vector2(0f, extra);
    }

    // The moving rainbow behind the picture (made the first time it's needed): it shows through the picture's
    // transparent parts, and ends inside its outline.
    private void ShowGlow(bool show, Image card, GameManager game)
    {
        if (!show)
        {
            if (_glow != null) _glow.gameObject.SetActive(false);
            return;
        }
        if (_glow == null)
        {
            var go = new GameObject("Prestige Glow", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            go.layer = card.gameObject.layer;
            go.transform.SetParent(card.transform.parent, false);
            go.transform.SetSiblingIndex(card.transform.GetSiblingIndex());   // just behind the card
            _glow = go.GetComponent<RawImage>();
            _glow.raycastTarget = false;
            RectTransform r = _glow.rectTransform, c = card.rectTransform;
            r.anchorMin = c.anchorMin;
            r.anchorMax = c.anchorMax;
            r.pivot = c.pivot;
            r.localScale = c.localScale;
            r.localRotation = c.localRotation;
            r.anchoredPosition = _cardPosition;
            r.sizeDelta = _cardSize - _cardPixel * 5f;   // 2.5 of its pixels in from each side
        }
        _glow.gameObject.SetActive(true);
        _glow.texture = game.GlowTexture;
    }

    // White over the panel that fades away.
    private static void Flash(RectTransform area, float seconds)
    {
        Image white = PlaceholderShapes.AddImage(area, "Prestige Flash", PlaceholderShapes.Square, Color.white, Vector2.zero, Vector2.zero);
        white.raycastTarget = false;
        RectTransform r = white.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.one;
        r.offsetMax = -Vector2.one;
        white.DOFade(0f, seconds).SetEase(Ease.OutQuad).SetTarget(white).OnComplete(() => { if (white != null) Destroy(white.gameObject); });
    }

    // The animation of the picture and the rainbow behind it.
    private void MoveDesign()
    {
        if (_design == null) return;
        if (_design.Frames.Length > 1) ShowFrame(Card);
        GameManager game = GameManager.instance;
        if (_glow == null || !_glow.gameObject.activeInHierarchy || game == null) return;
        _glow.texture = game.GlowTexture;
        _glow.uvRect = new Rect((float)(1.0 - Time.unscaledTimeAsDouble * game.GlowSpeed % 1.0), 0f, Mathf.Max(0.1f, game.GlowCopies), 1f);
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
        Color c = _design != null ? _design.EffectColor : game.PrestigeColor(tier);
        c.a = 1f;
        Image card = Card;
        RectTransform area = card != null ? card.rectTransform : rt;
        if (game.PrestigeShine) Shine(area);
        Canvas canvas = GetComponentInParent<Canvas>();
        Transform top = canvas != null ? canvas.rootCanvas.transform : transform;
        bool rainbow = _design != null && _design.RainbowBehind;
        for (int i = 0; i < game.PrestigeConfetti; i++) Confetti(top, area.position, i % 3 == 0 ? Color.white : rainbow ? Color.HSVToRGB(i / (float)game.PrestigeConfetti, 0.85f, 1f) : c, game);
        if (!string.IsNullOrEmpty(game.PrestigeTitle)) FloatLabel(top, area, string.Format(game.PrestigeTitle, tier, ResourceUpgrade.MilestoneTimes.ToString("0.##")), c);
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
        if (ResourceUpgrade != null && ResourceUpgrade.Level != _shownLevel) WriteAmounts();
        MoveRainbow();
        MoveDesign();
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