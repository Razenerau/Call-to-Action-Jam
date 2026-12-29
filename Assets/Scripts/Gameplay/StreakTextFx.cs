using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Effects for the typing streak label (see "Typing Streak" in the planner doc):
//  - Wave: the letters bob up and down one after another, like a wavy text box effect.
//    The wave grows with the streak and is at its biggest at streak 100.
//  - Tier-up burst: copies of the label grow and fade out behind it, one copy per tier
//    (1 at tier 1, 2 at tier 2, and so on). The last tier's copies are the biggest,
//    brightest and rainbow colored.
// KeyboardManager adds this to the streak label by itself.
[RequireComponent(typeof(TMP_Text))]
public class StreakTextFx : MonoBehaviour
{
    // Everything to tune, shown on KeyboardManager in the Inspector (Streak Text Effects).
    [System.Serializable]
    public class Settings
    {
        [Header("Wave")]
        [Tooltip("How high the letters move at streak 100, as a fraction of the font size.")]
        public float MaxWaveHeight = 0.16f;
        [Tooltip("How fast the wave moves.")]
        public float WaveSpeed = 5f;
        [Tooltip("How far apart neighbouring letters are in the wave.")]
        public float WaveSpacing = 0.55f;
        [Tooltip("The streak where the wave reaches its biggest.")]
        public int FullWaveStreak = 100;

        [Header("Tier-up burst")]
        [Tooltip("Seconds between copies.")]
        public float BurstInterval = 0.12f;
        [Tooltip("Seconds for one copy to grow and fade out.")]
        public float BurstDuration = 0.6f;
        [Tooltip("How big copies grow at tier 1 and at tier 5.")]
        public float FirstTierBurstScale = 1.4f;
        public float FifthTierBurstScale = 1.9f;
        [Tooltip("How big copies grow at the last tier.")]
        public float MaxTierBurstScale = 2.6f;
        [Range(0f, 1f)] public float BurstStartAlpha = 0.6f;

        [Header("Rainbow (after beating the best streak)")]
        [Tooltip("Rainbows per second moving across the letters, and how much of the rainbow one letter covers.")]
        public float RainbowSpeed = 0.5f;
        public float RainbowLetterSpread = 0.07f;
        [Range(0f, 1f)] public float RainbowSaturation = 0.75f, RainbowBrightness = 1f;
        [Tooltip("A soft rainbow glow behind the letters (0: none): how far it spreads and how soft it is.")]
        [Range(0f, 1f)] public float GlowSize = 0.45f, GlowSoftness = 0.8f;
        [Range(0f, 1f)] public float GlowAlpha = 0.8f;
    }

    public Settings Config = new Settings();

    private float MaxWaveHeight => Config.MaxWaveHeight;
    private float WaveSpeed => Config.WaveSpeed;
    private float WaveSpacing => Config.WaveSpacing;
    private int FullWaveStreak => Config.FullWaveStreak;
    private float BurstInterval => Config.BurstInterval;
    private float BurstDuration => Config.BurstDuration;
    private float FirstTierBurstScale => Config.FirstTierBurstScale;
    private float FifthTierBurstScale => Config.FifthTierBurstScale;
    private float MaxTierBurstScale => Config.MaxTierBurstScale;
    private float BurstStartAlpha => Config.BurstStartAlpha;

    private TMP_Text _text;
    private float _waviness;
    private bool _waving;
    private bool _rainbow, _glowing;

    // The streak beat the best one: the letters glow in a moving rainbow.
    public bool Rainbow
    {
        get => _rainbow;
        set
        {
            if (_rainbow == value) return;
            _rainbow = value;
            if (!value) StopGlow();
        }
    }
    private Vector3 _baseScale;

    private void Awake()
    {
        _text = GetComponent<TMP_Text>();
        _baseScale = transform.localScale;
    }

    // 0 turns the wave off; FullWaveStreak and above is the biggest wave.
    public void SetStreak(int streak)
    {
        _waviness = Mathf.Clamp01(streak / (float)Mathf.Max(1, FullWaveStreak));
    }

    private void LateUpdate()
    {
        bool wave = _waviness > 0.001f;
        if (!wave && !_rainbow)
        {
            if (_waving)
            {
                _waving = false;
                _text.ForceMeshUpdate(); // put the letters back in line, in their own color
            }
            return;
        }
        _waving = true;

        _text.ForceMeshUpdate();
        TMP_TextInfo info = _text.textInfo;
        float height = MaxWaveHeight * _waviness * _text.fontSize;
        float time = Time.time * WaveSpeed;
        float hue = Time.unscaledTime * Config.RainbowSpeed;

        for (int c = 0; c < info.characterCount; c++)
        {
            TMP_CharacterInfo ch = info.characterInfo[c];
            if (!ch.isVisible) continue;
            int v = ch.vertexIndex;

            if (wave)
            {
                float phase = time - c * WaveSpacing;
                Vector3 offset = new Vector3(Mathf.Cos(phase) * height * 0.25f, Mathf.Sin(phase) * height, 0f);
                Vector3[] vertices = info.meshInfo[ch.materialReferenceIndex].vertices;
                vertices[v] += offset;
                vertices[v + 1] += offset;
                vertices[v + 2] += offset;
                vertices[v + 3] += offset;
            }
            if (_rainbow)
            {
                Color32[] colors = info.meshInfo[ch.materialReferenceIndex].colors32;
                byte a = colors[v].a;
                Color32 left = RainbowAt(hue - c * Config.RainbowLetterSpread), right = RainbowAt(hue - (c + 0.7f) * Config.RainbowLetterSpread);
                left.a = right.a = a;
                colors[v] = colors[v + 1] = left;
                colors[v + 2] = colors[v + 3] = right;
            }
        }
        _text.UpdateVertexData(_rainbow ? TMP_VertexDataUpdateFlags.Vertices | TMP_VertexDataUpdateFlags.Colors32 : TMP_VertexDataUpdateFlags.Vertices);
        if (_rainbow) Glow(RainbowAt(hue + 0.5f));
    }

    private Color RainbowAt(float hue) => Color.HSVToRGB(Mathf.Repeat(hue, 1f), Config.RainbowSaturation, Config.RainbowBrightness);

    // A soft glow behind the letters (the font's underlay), in a color moving through the rainbow.
    private void Glow(Color color)
    {
        if (Config.GlowSize <= 0f || Config.GlowAlpha <= 0f) { StopGlow(); return; }
        Material m = _text.fontMaterial;   // this label's own copy
        if (m == null || !m.HasProperty(ShaderUtilities.ID_UnderlayColor)) return;
        if (!_glowing)
        {
            _glowing = true;
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, 0f);
        }
        m.SetFloat(ShaderUtilities.ID_UnderlayDilate, Config.GlowSize);
        m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, Config.GlowSoftness);
        color.a = Config.GlowAlpha;
        m.SetColor(ShaderUtilities.ID_UnderlayColor, color);
    }

    private void StopGlow()
    {
        if (!_glowing || _text == null) return;
        _glowing = false;
        Material m = _text.fontMaterial;
        if (m != null) m.DisableKeyword(ShaderUtilities.Keyword_Underlay);
    }

    // tier: 0 for the first tier (streak 10) up to the last tier.
    public void Burst(int tier, bool isMaxTier)
    {
        if (!isActiveAndEnabled || string.IsNullOrEmpty(_text.text)) return;
        StartCoroutine(BurstRoutine(Mathf.Max(0, tier), isMaxTier));
    }

    private IEnumerator BurstRoutine(int tier, bool isMaxTier)
    {
        int copies = tier + 1;
        float scale = isMaxTier
            ? MaxTierBurstScale
            : Mathf.Lerp(FirstTierBurstScale, FifthTierBurstScale, Mathf.Clamp01(tier / 4f));

        for (int i = 0; i < copies; i++)
        {
            SpawnCopy(scale, isMaxTier, i / (float)copies);
            yield return new WaitForSeconds(BurstInterval);
        }
    }

    private void SpawnCopy(float scale, bool rainbow, float hueOffset)
    {
        var source = (RectTransform)transform;
        var go = new GameObject("Streak Burst (placeholder)", typeof(RectTransform));
        go.transform.SetParent(source.parent, false);
        go.transform.SetSiblingIndex(source.GetSiblingIndex()); // behind the label
        go.AddComponent<LayoutElement>().ignoreLayout = true;

        var rt = (RectTransform)go.transform;
        rt.anchorMin = source.anchorMin;
        rt.anchorMax = source.anchorMax;
        rt.pivot = source.pivot;
        rt.anchoredPosition = source.anchoredPosition;
        rt.sizeDelta = source.sizeDelta;
        rt.localRotation = source.localRotation;
        rt.localScale = _baseScale;

        var copy = go.AddComponent<TextMeshProUGUI>();
        copy.font = _text.font;
        copy.fontSharedMaterial = _text.fontSharedMaterial;
        copy.fontStyle = _text.fontStyle;
        copy.enableAutoSizing = false;
        copy.fontSize = _text.fontSize;
        copy.alignment = _text.alignment;
        copy.enableWordWrapping = _text.enableWordWrapping;
        copy.overflowMode = TextOverflowModes.Overflow;
        copy.characterSpacing = _text.characterSpacing;
        copy.raycastTarget = false;
        copy.text = _text.text;

        if (rainbow)
        {
            // Bright rainbow across the letters, each copy starting at a different color.
            copy.color = Color.white;
            copy.enableVertexGradient = true;
            copy.colorGradient = new VertexGradient(
                Color.HSVToRGB(Mathf.Repeat(hueOffset, 1f), 0.6f, 1f),
                Color.HSVToRGB(Mathf.Repeat(hueOffset + 0.33f, 1f), 0.6f, 1f),
                Color.HSVToRGB(Mathf.Repeat(hueOffset + 0.17f, 1f), 0.6f, 1f),
                Color.HSVToRGB(Mathf.Repeat(hueOffset + 0.5f, 1f), 0.6f, 1f));
            copy.alpha = 1f;
        }
        else
        {
            Color c = Color.Lerp(_text.color, Color.white, 0.3f);
            c.a = BurstStartAlpha;
            copy.color = c;
        }

        float duration = rainbow ? BurstDuration * 1.3f : BurstDuration;
        rt.DOScale(_baseScale * scale, duration).SetEase(Ease.OutCubic);
        if (rainbow) rt.DORotate(new Vector3(0f, 0f, Random.Range(-8f, 8f)), duration);
        copy.DOFade(0f, duration).SetEase(Ease.InQuad).OnComplete(() =>
        {
            if (go == null) return;
            rt.DOKill();
            Destroy(go);
        });
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        StopGlow();
    }
}
