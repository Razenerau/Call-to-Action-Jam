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
}
