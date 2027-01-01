using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum SoundType
{
    CORRECT,
    WRONG,
    DEATH,
    UPGRADE
}

[RequireComponent(typeof(AudioSource))]
public class SoundManager : MonoBehaviour
{
    public static SoundManager Instance;
    public AudioSource AudioSource;
    //public AudioSource RocketAudioSource;
    [SerializeField] private AudioClip[] _soundList;
    [Tooltip("The music of each screen. A slot left empty: the main melody goes on.")]
    public MusicManager.Settings Music = new MusicManager.Settings();
    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            MusicManager.Create(this);
        }
        else { Destroy(gameObject); }
    }

    // The sound effects slider in the MENU (all sounds played here; not the music). Saved.
    public const string EffectsVolumeKey = "AITakeover.EffectsVolume";
    private static float _effects = -1f;
    public static float EffectsVolume
    {
        get
        {
            if (_effects < 0f) _effects = PlayerPrefs.GetFloat(EffectsVolumeKey, 1f);
            return _effects;
        }
        set
        {
            _effects = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(EffectsVolumeKey, _effects);
        }
    }

    public static void PlaySound(SoundType sound, float volume = 1f)
    {
        Instance.AudioSource.PlayOneShot(Instance._soundList[(int)sound], volume * EffectsVolume);
    }

    // Plays a sound at a different pitch (e.g. the correct-key sound rising with the typing streak).
    // Uses its own AudioSource so other sounds keep their normal pitch.
    private AudioSource _pitchedSource;

    public static void PlaySound(SoundType sound, float volume, float pitch)
    {
        if (Mathf.Approximately(pitch, 1f))
        {
            PlaySound(sound, volume);
            return;
        }

        if (Instance._pitchedSource == null) Instance._pitchedSource = Instance.AddExtraSource();

        Instance._pitchedSource.pitch = pitch;
        Instance._pitchedSource.PlayOneShot(Instance._soundList[(int)sound], volume * EffectsVolume);
    }

    // Plays any clip at a pitch, on its own AudioSource so it doesn't change other sounds' pitch.
    // Used for the streak tier-up sounds, which are set on the KeyboardManager.
    private AudioSource _clipSource;

    public static void PlayClip(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || Instance == null) return;
        if (Instance._clipSource == null) Instance._clipSource = Instance.AddExtraSource();
        Instance._clipSource.pitch = pitch;
        Instance._clipSource.PlayOneShot(clip, volume * EffectsVolume);
    }

    // Plays a clip on an AudioSource of its own, named by `channel`, so its pitch doesn't change other sounds
    // (the golden key ticks, the captcha sounds).
    private readonly Dictionary<string, AudioSource> _channels = new Dictionary<string, AudioSource>();

    public static void PlayClip(AudioClip clip, float volume, float pitch, string channel)
    {
        if (clip == null || Instance == null) return;
        if (!Instance._channels.TryGetValue(channel, out AudioSource source) || source == null)
            Instance._channels[channel] = source = Instance.AddExtraSource();
        source.pitch = pitch;
        source.PlayOneShot(clip, Mathf.Clamp01(volume) * EffectsVolume);
    }

    // Plays a clip on a channel from its start and returns the AudioSource, so something on screen can follow where
    // the sound is (AudioSource.time; PlayOneShot doesn't tell). Null when it can't play.
    public static AudioSource PlayFollowed(AudioClip clip, float volume, string channel)
    {
        if (clip == null || Instance == null) return null;
        if (!Instance._channels.TryGetValue(channel, out AudioSource source) || source == null)
            Instance._channels[channel] = source = Instance.AddExtraSource();
        source.Stop();
        source.clip = clip;
        source.pitch = 1f;
        source.volume = Instance.AudioSource.volume * Mathf.Clamp01(volume) * EffectsVolume;
        source.Play();
        return source;
    }

    // Stops what a channel is playing (the battery warning when a protest round ends).
    public static void StopChannel(string channel)
    {
        if (Instance != null && Instance._channels.TryGetValue(channel, out AudioSource source) && source != null) source.Stop();
    }

    // Plays a clip that slows down (and drops in pitch) while it plays, like a record winding down.
    // Used when the typing streak timer runs out.
    private AudioSource _slowSource;
    private Coroutine _slowing;

    public static void PlayClipSlowingDown(AudioClip clip, float volume = 1f, float from = 1.1f, float to = 0.35f)
    {
        if (clip == null || Instance == null) return;
        if (Instance._slowSource == null) Instance._slowSource = Instance.AddExtraSource();
        AudioSource source = Instance._slowSource;
        if (Instance._slowing != null) Instance.StopCoroutine(Instance._slowing);
        source.Stop();
        source.clip = clip;
        source.volume = Instance.AudioSource.volume * volume * EffectsVolume;
        source.pitch = from;
        source.Play();
        Instance._slowing = Instance.StartCoroutine(Instance.SlowDown(source, from, to, Mathf.Min(clip.length, 1.2f)));
    }

    private IEnumerator SlowDown(AudioSource source, float from, float to, float duration)
    {
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            source.pitch = Mathf.Lerp(from, to, t / duration);
            yield return null;
        }
        source.Stop();
        source.pitch = 1f;
    }

#if UNITY_EDITOR
    // Editor only: fills an empty sound slot with the file at this path (for OnValidate). True if it did.
    public static bool FillClip(ref AudioClip clip, string path)
    {
        if (clip != null) return false;
        clip = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        return clip != null;
    }

    // Editor only: marks the object (and its scene) changed after OnValidate filled something in.
    public static void MarkChanged(MonoBehaviour owner)
    {
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (owner == null || Application.isPlaying) return;
            UnityEditor.EditorUtility.SetDirty(owner);
            if (owner.gameObject.scene.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(owner.gameObject.scene);
        };
    }
#endif

    private AudioSource AddExtraSource()
    {
        AudioSource main = AudioSource;
        AudioSource extra = gameObject.AddComponent<AudioSource>();
        extra.playOnAwake = false;
        extra.outputAudioMixerGroup = main.outputAudioMixerGroup;
        extra.volume = main.volume;
        extra.spatialBlend = main.spatialBlend;
        return extra;
    }
}
