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

        if (Instance._pitchedSource == null)
        {
            AudioSource main = Instance.AudioSource;
            AudioSource pitched = Instance.gameObject.AddComponent<AudioSource>();
            pitched.playOnAwake = false;
            pitched.outputAudioMixerGroup = main.outputAudioMixerGroup;
            pitched.volume = main.volume;
            pitched.spatialBlend = main.spatialBlend;
            Instance._pitchedSource = pitched;
        }

        Instance._pitchedSource.pitch = pitch;
        Instance._pitchedSource.PlayOneShot(Instance._soundList[(int)sound], volume);
    }
}
