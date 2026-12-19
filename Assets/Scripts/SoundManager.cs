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
    void Awake()
    {
        if (Instance == null) { Instance = this; }
        else { Destroy(gameObject); }
    }

    public static void PlaySound(SoundType sound, float volume = 1f)
    {
        Instance.AudioSource.PlayOneShot(Instance._soundList[(int)sound], volume);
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
        Instance._pitchedSource.PlayOneShot(Instance._soundList[(int)sound], volume);
    }

    // Plays any clip at a pitch, on its own AudioSource so it doesn't change other sounds' pitch.
    // Used for the streak tier-up sounds, which are set on the KeyboardManager.
    private AudioSource _clipSource;

    public static void PlayClip(AudioClip clip, float volume = 1f, float pitch = 1f)
    {
        if (clip == null || Instance == null) return;
        if (Instance._clipSource == null) Instance._clipSource = Instance.AddExtraSource();
        Instance._clipSource.pitch = pitch;
        Instance._clipSource.PlayOneShot(clip, volume);
    }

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
