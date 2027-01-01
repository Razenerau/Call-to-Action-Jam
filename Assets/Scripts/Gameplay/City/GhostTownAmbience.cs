using System.Collections.Generic;
using UnityEngine;

// Dead city ambience: while the player walks through an area with no humans left (a ghost town), the music
// fades out and the Extinct tracks (SFX/Dead City Ambience) fade in. One of them is the base, always playing
// slowed down; the other three drift in and out at random, each time at a different speed and pitch, muffled
// and with a cave echo, so it sounds dark, empty and a little wrong. Back in an area with humans (or back on
// the clicker) the ambience fades out and the music comes back.
// CityManager adds this by itself; its settings are on CityManager (Ghost Town Ambience).
public class GhostTownAmbience : MonoBehaviour
{
    [System.Serializable]
    public class Settings
    {
        public bool Enabled = true;
        [Tooltip("The Extinct tracks. Filled in by itself in the editor from SFX/Dead City Ambience.")]
        public AudioClip[] Tracks = new AudioClip[4];
        [Tooltip("Which track (0 = the first) is the base melody that always plays.")]
        public int BaseTrack = 0;
        [Tooltip("The music to fade out. Empty: the looping music in the scene (the Sound object) is found by itself.")]
        public AudioSource Music;

        [Tooltip("Seconds to fade between the music and the ambience.")]
        public float FadeSeconds = 3f;
        [Range(0f, 1f)] public float BaseVolume = 0.7f;
        [Tooltip("Speed and pitch of the base track (below 1 is slower and lower).")]
        public float BasePitch = 0.82f;
        [Tooltip("How far the base pitch slowly wobbles up and down.")]
        public float BasePitchWobble = 0.03f;

        [Header("The other tracks")]
        [Range(0f, 1f)] public float LayerVolume = 0.5f;
        [Tooltip("Speed and pitch of the other tracks: a random value between these each time one comes in.")]
        public float LayerPitchMin = 0.5f;
        public float LayerPitchMax = 1.05f;
        [Tooltip("Seconds between one track coming in and the next (random between the two).")]
        public float LayerGapMin = 4f;
        public float LayerGapMax = 12f;
        [Tooltip("Seconds a track stays before fading out again (random between the two).")]
        public float LayerHoldMin = 6f;
        public float LayerHoldMax = 18f;

        [Header("Effects (not in browser builds)")]
        [Tooltip("Muffle the tracks and add a cave echo.")]
        public bool UseFilters = true;
        public float MuffleCutoff = 1800f;
        public AudioReverbPreset Echo = AudioReverbPreset.Cave;
    }

    public Settings Config = new Settings();
    public CityManager City;

    private class Layer
    {
        public AudioSource Source;
        public float Volume;        // 0..1 of its own fade
        public float Target;        // where Volume is heading
        public float FadeSpeed;
        public float Hold;          // seconds left at full volume
        public float PitchTarget;
        public bool On;
    }

    private readonly List<Layer> _layers = new List<Layer>();
    private Layer _base;
    private float _mix;             // 0 = music, 1 = ambience
    private float _musicVolume = -1f;
    private float _nextLayer;

    public static GhostTownAmbience Create(CityManager city, GameObject host)
    {
        var ambience = new GameObject("Ghost Town Ambience").AddComponent<GhostTownAmbience>();
        ambience.transform.SetParent(host.transform, false);
        ambience.City = city;
        if (city.Ambience != null) ambience.Config = city.Ambience;
        return ambience;
    }

    // True while the player stands in an open area with nobody left alive.
    public bool InGhostTown
    {
        get
        {
            if (City == null || !City.IsOpen || City.Model == null || City.View == null || City.View.Street == null) return false;
            int d = City.View.Street.PlayerDistrict;
            return d >= 0 && d < City.Model.Districts.Count && City.Model.Districts[d].IsGhostTown;
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        bool want = Config.Enabled && InGhostTown && HasTracks();
        _mix = Mathf.MoveTowards(_mix, want ? 1f : 0f, dt / Mathf.Max(0.05f, Config.FadeSeconds));

        FadeMusic(1f - _mix);

        if (_mix <= 0f)
        {
            StopAll();
            return;
        }
        EnsureSources();
        UpdateBase(dt);
        UpdateLayers(dt);
    }

    private void FadeMusic(float level)
    {
        MusicManager manager = MusicManager.Instance;
        if (manager != null && (Config.Music == null || Config.Music == manager.Main))
        {
            manager.Duck = level;   // whichever track is playing
            return;
        }
        AudioSource music = FindMusic();
        if (music == null) return;
        if (_musicVolume < 0f) _musicVolume = music.volume;
        music.volume = _musicVolume * level;
    }

    private bool HasTracks()
    {
        if (Config.Tracks == null) return false;
        foreach (AudioClip clip in Config.Tracks) if (clip != null) return true;
        return false;
    }

    private AudioSource FindMusic()
    {
        if (Config.Music != null) return Config.Music;
        foreach (AudioSource source in FindObjectsOfType<AudioSource>())
        {
            if (!source.loop || source.clip == null || source.transform.IsChildOf(transform)) continue;
            if (SoundManager.Instance != null && source.gameObject == SoundManager.Instance.gameObject) continue;
            Config.Music = source;
            return source;
        }
        return null;
    }

    private void EnsureSources()
    {
        if (_layers.Count > 0 || _base != null) return;
        int baseIndex = Mathf.Clamp(Config.BaseTrack, 0, Config.Tracks.Length - 1);
        for (int i = 0; i < Config.Tracks.Length; i++)
        {
            AudioClip clip = Config.Tracks[i];
            if (clip == null) continue;
            var go = new GameObject(clip.name);
            go.transform.SetParent(transform, false);
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = 0f;
            source.spatialBlend = 0f;
            if (Config.UseFilters)
            {
                go.AddComponent<AudioLowPassFilter>().cutoffFrequency = Config.MuffleCutoff;
                go.AddComponent<AudioReverbFilter>().reverbPreset = Config.Echo;
            }
            var layer = new Layer { Source = source, PitchTarget = 1f };
            if (i == baseIndex || _base == null && i == Config.Tracks.Length - 1 && baseIndex >= Config.Tracks.Length) _base = layer;
            else _layers.Add(layer);
        }
        if (_base == null && _layers.Count > 0)
        {
            _base = _layers[0];
            _layers.RemoveAt(0);
        }
        _nextLayer = Random.Range(1f, 3f);
    }

    private void UpdateBase(float dt)
    {
        if (_base == null) return;
        AudioSource s = _base.Source;
        if (!s.isPlaying)
        {
            s.time = Random.Range(0f, s.clip.length * 0.5f);
            s.Play();
        }
        s.pitch = Config.BasePitch + Mathf.Sin(Time.unscaledTime * 0.21f) * Config.BasePitchWobble
                                   + Mathf.Sin(Time.unscaledTime * 0.067f + 1.3f) * Config.BasePitchWobble * 0.6f;
        s.volume = Config.BaseVolume * _mix;
    }

    private void UpdateLayers(float dt)
    {
        _nextLayer -= dt;
        if (_nextLayer <= 0f)
        {
            _nextLayer = Random.Range(Config.LayerGapMin, Mathf.Max(Config.LayerGapMin, Config.LayerGapMax));
            var idle = _layers.FindAll(l => !l.On);
            if (idle.Count > 0) StartLayer(idle[Random.Range(0, idle.Count)]);
        }

        foreach (Layer layer in _layers)
        {
            if (!layer.On) continue;
            if (layer.Volume >= layer.Target && layer.Target > 0f)
            {
                layer.Hold -= dt;
                if (layer.Hold <= 0f) layer.Target = 0f;
            }
            layer.Volume = Mathf.MoveTowards(layer.Volume, layer.Target, layer.FadeSpeed * dt);
            // The pitch glides slowly, so a track bends while it plays.
            layer.Source.pitch = Mathf.MoveTowards(layer.Source.pitch, layer.PitchTarget, 0.02f * dt);
            if (Random.value < dt * 0.1f) layer.PitchTarget = RandomPitch();
            layer.Source.volume = Config.LayerVolume * layer.Volume * _mix;
            if (layer.Target <= 0f && layer.Volume <= 0f)
            {
                layer.On = false;
                layer.Source.Stop();
            }
        }
    }

    private void StartLayer(Layer layer)
    {
        AudioSource s = layer.Source;
        s.pitch = RandomPitch();
        layer.PitchTarget = RandomPitch();
        s.time = Random.Range(0f, s.clip.length * 0.8f);
        s.volume = 0f;
        s.Play();
        layer.On = true;
        layer.Volume = 0f;
        layer.Target = Random.Range(0.45f, 1f);
        layer.FadeSpeed = layer.Target / Random.Range(3f, 7f);
        layer.Hold = Random.Range(Config.LayerHoldMin, Mathf.Max(Config.LayerHoldMin, Config.LayerHoldMax));
    }

    private float RandomPitch() => Random.Range(Config.LayerPitchMin, Mathf.Max(Config.LayerPitchMin, Config.LayerPitchMax));

    private void StopAll()
    {
        if (_base != null && _base.Source.isPlaying) _base.Source.Stop();
        foreach (Layer layer in _layers)
        {
            if (layer.Source.isPlaying) layer.Source.Stop();
            layer.On = false;
            layer.Volume = 0f;
        }
    }
}
