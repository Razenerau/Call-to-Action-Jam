using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

// The music of each screen (see "Music / SFX" in the planner doc): typing, the upgrade screens and the city share
// one track per streak tier; the Research tab, protests and each captcha game have their own. The tracks are
// dropped into the slots on the SoundManager (Music). A slot left empty changes nothing: what was playing (the main
// melody) just goes on.
// - Tracks fade into each other. The streak tracks keep their place in the song: the new one comes in at the same
//   point, so they should have the same bars and sections.
// - After a captcha or a protest the music goes on from where it was. Captcha and protest tracks start from their
//   beginning each time.
// SoundManager adds this by itself.
public class MusicManager : MonoBehaviour
{
    [Serializable]
    public class Track
    {
        public AudioClip Clip;
        [Range(0f, 1f)] public float Volume = 1f;
    }

    [Serializable]
    public class Settings
    {
        [Tooltip("The main melody. Empty: the looping music in the scene (the Sound object) is found by itself.")]
        public AudioSource MainMelody;
        [Tooltip("Seconds one track takes to fade into another.")]
        public float FadeSeconds = 1f;

        [Header("Typing and upgrades (empty: the main melody)")]
        [Tooltip("No streak yet.")]
        public Track NoStreak = new Track();
        [Tooltip("From a streak of 10.")]
        public Track StreakI = new Track();
        [Tooltip("From a streak of 20. The main melody was made for this one, so it can stay empty.")]
        public Track StreakII = new Track();
        [Tooltip("From a streak of 30 (rainbow and dancing pigeons).")]
        public Track StreakIII = new Track();
        [Tooltip("From a streak of 50 (rainbow gradient).")]
        public Track StreakIV = new Track();
        [Tooltip("From a streak of 75 (the matrix).")]
        public Track StreakV = new Track();
        [Tooltip("From a streak of 100 (the fractal).")]
        public Track StreakVI = new Track();

        [Header("Other screens (empty: the music goes on)")]
        [Tooltip("If it's as long as the track it takes over from, it comes in at the same point of the song.")]
        public Track Research = new Track();
        public Track Protest = new Track();

        [Header("Captchas (empty: the music goes on)")]
        public Track Snake = new Track();
        [FormerlySerializedAs("FlappyBird")] public Track CircuitFlapper = new Track();
        [Tooltip("Galaga.")]
        public Track BugSwarm = new Track();
        // Was Block Drop's slot: a track put there before is kept.
        [FormerlySerializedAs("BlockDrop")] public Track ServerStack = new Track();
        [Tooltip("The platformer.")]
        public Track RooftopPigeon = new Track();
        [Tooltip("Pong (breakout).")]
        public Track BrickBounce = new Track();
    }

    public static MusicManager Instance { get; private set; }

    public Settings Config = new Settings();
    // Turns all the music down (0: silent). The ghost town ambience fades the music out with it.
    [NonSerialized] public float Duck = 1f;
    public AudioSource Main => _main != null ? _main.Source : null;

    private enum Kind { Typing, Research, Protest, Captcha }

    // One track that is playing, fading, or waiting to go on. The same clip in two slots is one voice.
    private class Voice
    {
        public AudioSource Source;
        public Kind Kind;
        public bool KeepsPlace;       // goes along with the typing music's place in the song
        public float Volume = 1f;     // of its slot
        public float Gain;            // where its fade is, 0 to Volume
        public float Time;            // seconds into the clip, kept while it's stopped
        public float Written = -1f;   // the volume last given to the source
    }

    private readonly Dictionary<AudioClip, Voice> _voices = new Dictionary<AudioClip, Voice>();
    private Voice _main, _current;
    private float _mainVolume = 1f;
    private float _place;             // where the typing music is, as a share of its track (0 to 1)

    public static MusicManager Create(SoundManager sound)
    {
        var music = new GameObject("Music").AddComponent<MusicManager>();
        music.transform.SetParent(sound.transform, false);
        if (sound.Music != null) music.Config = sound.Music;
        return music;
    }

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        AudioSource source = Config.MainMelody != null ? Config.MainMelody : FindMelody();
        if (source == null || source.clip == null) return;
        _mainVolume = source.volume;
        _main = new Voice { Source = source, KeepsPlace = true, Gain = 1f, Written = source.volume };
        _voices[source.clip] = _main;
        if (Choose(out _, out _) == source.clip)
        {
            _current = _main;
            return;
        }
        // Another track starts the game: the main melody doesn't play first.
        source.Stop();
        _main.Gain = 0f;
    }

    // The looping music in the scene.
    private AudioSource FindMelody()
    {
        foreach (AudioSource source in FindObjectsOfType<AudioSource>())
            if (source.loop && source.clip != null && !source.transform.IsChildOf(transform.parent)) return source;
        return null;
    }

    private void Update()
    {
        foreach (Voice v in _voices.Values)
            if (v.Source.isPlaying) v.Time = v.Source.time % Mathf.Max(0.01f, v.Source.clip.length);
        if (_current != null && _current.KeepsPlace && _current.Source.isPlaying) _place = Place(_current);

        AudioClip clip = Choose(out Kind kind, out float volume);
        if (clip == null) _current = null;   // no main melody in the scene: what was playing fades out
        else if (Ready(clip)) SwitchTo(clip, kind, volume);

        float step = Time.unscaledDeltaTime / Mathf.Max(0.05f, Config.FadeSeconds);
        foreach (Voice v in _voices.Values)
        {
            v.Gain = Mathf.MoveTowards(v.Gain, v == _current ? v.Volume : 0f, step);
            float level = _mainVolume * v.Gain * Duck;
            if (!Mathf.Approximately(level, v.Written)) v.Source.volume = v.Written = level;
            if (v != _current && v.Gain <= 0f && v.Source.isPlaying) v.Source.Stop();   // Time keeps its place
        }
        ForgetPlaces();
    }

    private void SwitchTo(AudioClip clip, Kind kind, float volume)
    {
        if (!_voices.TryGetValue(clip, out Voice next)) _voices[clip] = next = AddVoice(clip);
        next.Volume = volume;
        next.Kind = kind;
        next.KeepsPlace = kind == Kind.Typing || kind == Kind.Research && SameLength(clip);
        if (next == _current) return;
        // Still fading out: it just comes back up. Otherwise it starts, silent, at its place.
        if (!next.Source.isPlaying)
        {
            float time = next.KeepsPlace ? _place * clip.length : next.Time;
            if (time >= clip.length - 0.05f) time = 0f;
            next.Source.volume = next.Written = 0f;
            next.Source.Play();
            next.Source.time = next.Time = time;
        }
        _current = next;
    }

    private Voice AddVoice(AudioClip clip)
    {
        var go = new GameObject(clip.name);
        go.transform.SetParent(transform, false);
        AudioSource source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = clip;
        source.loop = true;
        source.volume = 0f;
        source.spatialBlend = 0f;
        source.priority = 0;   // never dropped when many sounds play at once
        if (Main != null) source.outputAudioMixerGroup = Main.outputAudioMixerGroup;
        return new Voice { Source = source, Written = 0f };
    }

    // The next captcha or protest starts its track from the beginning. One that only waits behind another screen
    // goes on from its place.
    private void ForgetPlaces()
    {
        bool captcha = CaptchaManager.Instance != null && CaptchaManager.Instance.GamePlaying >= 0;
        foreach (Voice v in _voices.Values)
        {
            if (v.Source.isPlaying) continue;
            if (v.Kind == Kind.Captcha && !captcha || v.Kind == Kind.Protest && !ProtestRound.CoversClicker) v.Time = 0f;
        }
    }

    private static float Place(Voice v) => v.Time / Mathf.Max(0.01f, v.Source.clip.length);

    // As long as the typing track that plays now (within 1%): a version of the same song.
    private bool SameLength(AudioClip clip)
    {
        AudioClip typing = TypingClip(out _);
        return typing != null && Mathf.Abs(typing.length - clip.length) <= typing.length * 0.01f;
    }

    #region Which track

    // The track for what's on the screen now.
    private AudioClip Choose(out Kind kind, out float volume)
    {
        Track track = null;
        kind = Kind.Typing;
        if (ProtestRound.CoversClicker)
        {
            kind = Kind.Protest;
            track = Config.Protest;
        }
        else if (ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen)
        {
            kind = Kind.Research;
            track = Config.Research;
        }
        else if (CaptchaManager.Instance != null && StreakBackground.ClickerVisible)
        {
            kind = Kind.Captcha;
            track = CaptchaTrack(CaptchaManager.Instance.GamePlaying);
        }
        if (Usable(track))
        {
            volume = track.Volume;
            return track.Clip;
        }
        kind = Kind.Typing;
        return TypingClip(out volume);
    }

    // The same numbers as CaptchaManager.Open. -1: no captcha, or it's still asking "I'm not a robot".
    private Track CaptchaTrack(int game)
    {
        switch (game)
        {
            case 0: return Config.Snake;
            case 1: return Config.CircuitFlapper;
            case 2: return Config.BrickBounce;
            case 3: return Config.RooftopPigeon;
            case 4: return Config.BugSwarm;
            case 5: return Config.ServerStack;
        }
        return null;
    }

    // The streak's track, or the main melody when its slot is empty.
    private AudioClip TypingClip(out float volume)
    {
        Track track = StreakTrack(KeyboardManager.Instance != null ? KeyboardManager.Instance.StreakTier : -1);
        bool own = Usable(track);
        volume = own ? track.Volume : 1f;
        return own ? track.Clip : Main != null ? Main.clip : null;
    }

    private Track StreakTrack(int tier)
    {
        switch (tier)
        {
            case 0: return Config.StreakI;
            case 1: return Config.StreakII;
            case 2: return Config.StreakIII;
            case 3: return Config.StreakIV;
            case 4: return Config.StreakV;
            case 5: return Config.StreakVI;
        }
        return Config.NoStreak;
    }

    // A file that couldn't be loaded counts as an empty slot.
    private static bool Usable(Track track) =>
        track != null && track.Clip != null && track.Clip.loadState != AudioDataLoadState.Failed;

    // Whether the clip can start now. If it isn't loaded yet it's asked for, and the music goes on until it is.
    private static bool Ready(AudioClip clip)
    {
        if (clip.loadType == AudioClipLoadType.Streaming || clip.loadState == AudioDataLoadState.Loaded) return true;
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        return false;
    }

    #endregion
}
