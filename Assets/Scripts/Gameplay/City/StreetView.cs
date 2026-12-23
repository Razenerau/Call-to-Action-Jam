using System.Collections;
using System.Collections.Generic;
using BreakInfinity;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The zoomed-in city you walk around in, at roughly the scale of a classic top-down RPG (1 tile = 1 meter).
// Only the chunks around the camera exist at any time: each is a small pixel-art texture painted by
// StreetPainter, plus its kill spots and tree crowns. You are a pigeon. Humans of the unlocked districts
// wander the sidewalks (only the ones near you are drawn); drag one onto a pigeon, trash can, manhole or
// water to kill it (car lanes are off for now, see RoadKills). Now and then a human starts a protest: they
// stop, hold up a sign and steal the player's data until they're killed. A gravestone drops from the sky
// where each human died and explodes, killing anyone standing close; their gravestones explode too, and
// every human in such a chain pays more (1.2x, 1.4x, 1.6x...). Some leave a power-up behind (see Boosts).
// Locked districts are fogged and can't be entered.
// All art is placeholder shapes and pixels made in code, ready to be swapped for real sprites.
public class StreetView : MonoBehaviour
{
    // Everything to tune, shown on CityManager in the Inspector (Street View) and changeable while playing.
    [System.Serializable]
    public class Settings
    {
        [Tooltip("Canvas units per meter: how zoomed in the streets are. Kill items scale with it.")]
        public float UnitsPerMeter = 96f;
        [Tooltip("Walking speed of the player in meters per second.")]
        public float WalkSpeed = 6f;
        [Tooltip("Walking speed of the humans in meters per second.")]
        public float HumanSpeed = 1.3f;
        [Tooltip("At most this many humans of one district walk around at once.")]
        public int MaxHumansPerDistrict = 24;
        [Tooltip("Size of the kill items (pigeons, trash cans, manholes). 1 = life size next to the humans.")]
        public float KillItemScale = 1f;
        [Tooltip("Car lanes as kill spots. Off for now.")]
        public bool RoadKills = false;
        [Tooltip("Humans dropped on a road stay there (and walk back to the pavement). Off: they're put on the nearest pavement.")]
        public bool HumansOnRoads = true;
        [Tooltip("A human dropped in the water drowns. (The old water puddle kill spots are gone.)")]
        public bool WaterKills = true;

        [Header("Protests")]
        [Tooltip("Protests start next to a kill item, so there's always a way to kill the protesters close by.")]
        public bool ProtestNearKillItem = true;
        [Tooltip("How far from that kill item the protesters stand, in meters: somewhere between these two " +
                 "(1 to 6 m is 3 to 20 feet).")]
        public float ProtestDistanceMin = 1f;
        public float ProtestDistanceMax = 6f;

        [Header("Cars")]
        [Tooltip("Tap a parked car and it drives off straight ahead until it hits something, then explodes. Anyone in its way dies.")]
        public bool CarsDrive = true;
        [Tooltip("Top speed in meters per second.")]
        public float CarSpeed = 14f;
        [Tooltip("Meters per second gained every second.")]
        public float CarAcceleration = 9f;
        [Tooltip("Humans within this many meters of the car's side die when it passes.")]
        public float CarHitWidth = 1.2f;
        [Tooltip("Humans within this many meters of the crash die in the explosion.")]
        public float CarExplosionRadius = 4f;
        [Tooltip("A car that hasn't hit anything after this many meters explodes anyway.")]
        public float CarMaxDistance = 250f;

        [Header("Dragging humans")]
        [Tooltip("How much bigger a human gets while held.")]
        public float HeldScale = 1.25f;
        [Tooltip("Size of the Drag Cursor arrow holding a human, in meters.")]
        public float CursorSize = 0.9f;

        [Header("Gravestones and power-ups")]
        [Tooltip("Seconds after a kill before the gravestone drops.")]
        public float GraveDelay = 1.2f;
        [Tooltip("Gravestones explode only when tapped. Off: they explode by themselves.")]
        public bool TapGravesToExplode = true;
        [Tooltip("Seconds a gravestone shakes before it explodes (after the tap, or after landing).")]
        public float ExplodeDelay = 0.4f;
        [Tooltip("Humans within this many meters of an exploding gravestone die too.")]
        public float ExplosionRadius = 3f;
        [Tooltip("Each human after the first in a chain kill adds this to the data multiplier (1.2x, 1.4x, 1.6x...).")]
        public float ChainStep = 0.2f;
        [Tooltip("Chance that a killed human drops a power-up.")]
        [Range(0f, 1f)] public float DropChance = 0.35f;
        [Tooltip("Seconds a dropped power-up waits to be picked up.")]
        public float DropLifetime = 25f;

        [Header("Explosion sounds")]
        [Tooltip("Every exploding gravestone (SFX/small NPC explosion).")]
        public AudioClip ExplosionSound;
        [Range(0f, 1f)] public float ExplosionVolume = 0.8f;
        [Tooltip("Once per chain, when it reaches Many Explosions At humans (SFX/Chained Explosion).")]
        public AudioClip ChainExplosionSound;
        [Range(0f, 1f)] public float ChainExplosionVolume = 1f;
        public int ManyExplosionsAt = 3;
    }

    [System.NonSerialized] public Settings Config = new Settings();   // CityManager's Street Settings

    private float UnitsPerMeter => Config.UnitsPerMeter;
    private float WalkSpeed => Config.WalkSpeed;
    private float HumanSpeed => Config.HumanSpeed;
    private int MaxHumansPerDistrict => Config.MaxHumansPerDistrict;
    private bool RoadKills => Config.RoadKills;
    private float GraveDelay => Config.GraveDelay;
    private float ExplodeDelay => Config.ExplodeDelay;
    private float ExplosionRadius => Config.ExplosionRadius;
    private float ChainStep => Config.ChainStep;
    private float DropChance => Config.DropChance;
    private float DropLifetime => Config.DropLifetime;

    // The kill items are drawn in canvas units for the clicker screen; at 0.55 they're life size
    // when the streets are at 48 units per meter, so they grow and shrink with the zoom.
    private float KillZoneScale => 0.55f * Config.KillItemScale * UnitsPerMeter / 48f;

    public static readonly string[] Slogans = { "NO AI!", "HUMANS FIRST", "STOP THE BOTS", "UNPLUG IT!", "MY DATA!", "AI OUT!" };

    public Vector2 PlayerPosition => _pos;        // meters
    public int PlayerDistrict => _map != null ? _map.DistrictAt(_pos.x, _pos.y) : -1;
    public System.Action<string> Toast;           // shows a short message (set by CityView)
    public TMP_FontAsset Font;                    // for signs and power-ups (set by CityView)
    // Humans protesting right now, wherever they are in the city.
    public int ProtesterCount
    {
        get { int n = 0; foreach (Walker w in _walkers) if (w.Protest) n++; return n; }
    }

    // How many separate protests (groups) are going on.
    public int ActiveProtestGroups
    {
        get
        {
            var groups = new HashSet<int>();
            foreach (Walker w in _walkers) if (w.Protest) groups.Add(w.Group);
            return groups.Count;
        }
    }

    private int _nextGroup;

    // Seconds the longest-running protest that's still going has lasted (0 when nobody protests).
    public float OldestProtestSeconds
    {
        get
        {
            float oldest = 0f;
            foreach (Walker w in _walkers) if (w.Protest) oldest = Mathf.Max(oldest, Time.time - w.ProtestSince);
            return oldest;
        }
    }

    private CityManager _city;
    private StreetMap _map;
    [Header("Objects in the scene (filled in by AI Takeover > Place script-made objects in the scene)")]
    [SerializeField] private RectTransform _viewport;
    [SerializeField] private RectTransform _world, _ground, _zoneLayer, _bloodLayer, _graveLayer, _pickupLayer, _actorLayer, _canopyLayer, _fogLayer, _effectLayer;
    [SerializeField] private RectTransform _carLayer;
    private readonly List<Image> _fog = new List<Image>();

    private class Chunk
    {
        public RawImage Image;
        public Texture2D Texture;
        public readonly List<KillZone> Zones = new List<KillZone>();
        public readonly List<int> ZoneDistricts = new List<int>();
        public readonly List<GameObject> Things = new List<GameObject>();
    }

    private readonly Dictionary<int, Chunk> _chunks = new Dictionary<int, Chunk>();
    private readonly Stack<Texture2D> _texturePool = new Stack<Texture2D>();
    private uint[] _paintBuffer;
    private Color32[] _colorBuffer;

    // The player: a pigeon.
    private Vector2 _pos;
    private Vector2 _facing = Vector2.down;
    private float _walkTime;
    private RectTransform _player, _playerBody, _head, _legL, _legR;
    private float _lockedToastTimer;
    private float _drainTimer;

    private class Pickup
    {
        public BoostType Type;
        public Vector2 Pos;
        public float Life;
        public RectTransform Rect;
    }

    private readonly List<Pickup> _pickups = new List<Pickup>();
    private readonly List<(Vector2 pos, GameObject go)> _graves = new List<(Vector2, GameObject)>();
    private readonly Dictionary<NpcDragKill, Vector2> _deathSpots = new Dictionary<NpcDragKill, Vector2>();

    // A chain kill: everyone killed by one kill's gravestone, their gravestones, and so on.
    private class Chain
    {
        public int Count = 1;
        public bool BigSoundPlayed;
    }

    private float _lastExplosionSound;

    private readonly Dictionary<NpcDragKill, Chain> _chainOf = new Dictionary<NpcDragKill, Chain>();

    private class Walker
    {
        public Vector2 Pos, Dir;
        public float Turn, Pause, Phase;
        public int District;
        public Color Clothes, Skin, Hair;
        public RectTransform Rect, LegL, LegR, ArmL, ArmR, HeadGroup, Sign;
        public NpcDragKill Drag;
        public bool Protest;          // stopped, holding a sign and stealing data
        public float ProtestSince;    // Time.time when the protest started
        public int Group;             // humans who started protesting together share a number
        public BigDouble Stolen;      // data stolen so far, given back (with a bonus) on the kill
        public string Slogan;
    }

    private readonly List<Walker> _walkers = new List<Walker>();
    private readonly List<RectTransform> _sortBuffer = new List<RectTransform>();
    private static readonly Vector2[] Directions = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };

    #region Setup

    public static StreetView Create(CityManager city, RectTransform viewport)
    {
        var view = viewport.GetComponent<StreetView>();
        if (view == null) view = viewport.gameObject.AddComponent<StreetView>();
        view._city = city;
        if (city.StreetSettings != null) view.Config = city.StreetSettings;
        view._viewport = viewport;
        if (view._world == null) view.BuildLayers();
        if (view._carLayer == null)
        {
            // Parked cars, above the gravestones and below the people (made here when the scene doesn't have it).
            view._carLayer = view.NewLayer("Cars");
            view._carLayer.SetSiblingIndex(view._graveLayer.GetSiblingIndex() + 1);
        }
        return view;
    }

    private void BuildLayers()
    {
        _world = NewRect(_viewport, "Street World");
        _world.anchorMin = _world.anchorMax = new Vector2(0.5f, 0.5f);
        _world.pivot = Vector2.zero;
        _world.SetAsFirstSibling();
        _ground = NewLayer("Ground");
        _zoneLayer = NewLayer("Kill Spots");
        _bloodLayer = NewLayer("Blood");
        _graveLayer = NewLayer("Gravestones");
        _pickupLayer = NewLayer("Power-ups");
        _actorLayer = NewLayer("People");
        _canopyLayer = NewLayer("Tree Crowns");
        _fogLayer = NewLayer("Locked Districts");
        _effectLayer = NewLayer("Effects");
    }

    // Shows a new city: clears everything and puts the player in the starting district.
    public void SetMap(StreetMap map)
    {
        Clear();
        _map = map;
        if (map == null) return;

        _world.sizeDelta = new Vector2(map.Size, map.Size) * UnitsPerMeter;

        // Fog over the districts: locked ones are dark, emptied ones dim.
        foreach (CityDistrictInfo d in map.Overview.Districts)
        {
            Image fog = PlaceholderShapes.AddImage(_fogLayer, "Fog " + d.Name, PlaceholderShapes.Square, Color.clear, Vector2.zero, Vector2.zero);
            RectTransform rt = fog.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(d.Area.X, d.Area.Y) * StreetMap.MetersPerMapTile * UnitsPerMeter;
            rt.sizeDelta = new Vector2(d.Area.W, d.Area.H) * StreetMap.MetersPerMapTile * UnitsPerMeter;
            _fog.Add(fog);
        }

        BuildPlayer();
        CityRect start = map.Overview.Districts[map.Overview.StartDistrict].Area;
        Vector2 middle = new Vector2(start.X + start.W * 0.5f, start.Y + start.H * 0.5f) * StreetMap.MetersPerMapTile;
        _pos = NearestWalkable(middle, 200);
        RefreshDistricts();
        UpdateCamera(true);
    }

    private void Clear()
    {
        foreach (Chunk c in _chunks.Values) DestroyChunk(c);
        _chunks.Clear();
        foreach (Walker w in _walkers) if (w.Rect != null) Destroy(w.Rect.gameObject);
        _walkers.Clear();
        foreach (Image f in _fog) if (f != null) Destroy(f.gameObject);
        _fog.Clear();
        if (_player != null) Destroy(_player.gameObject);
        foreach (RectTransform layer in new[] { _bloodLayer, _graveLayer, _pickupLayer, _effectLayer, _carLayer })
            for (int i = layer.childCount - 1; i >= 0; i--)
            {
                layer.GetChild(i).DOKill();
                Destroy(layer.GetChild(i).gameObject);
            }
        _graves.Clear();
        _pickups.Clear();
        _cars.Clear();
        _parkedCars.Clear();
        _goneCars.Clear();
        _deathSpots.Clear();
        _chainOf.Clear();
    }

    private void OnDestroy()
    {
        foreach (Chunk c in _chunks.Values) if (c.Texture != null) Destroy(c.Texture);
        while (_texturePool.Count > 0) Destroy(_texturePool.Pop());
    }

    #endregion

    #region Every frame

    // Called by CityView while the street view is showing. move is the joystick (or keys), length 0..1.
    public void Tick(Vector2 move, float dt)
    {
        if (_map == null) return;
        MovePlayer(move, dt);
        UpdateCamera(false);
        SyncWalkers();
        MoveWalkers(dt);
        UpdatePickups(dt);
        UpdateCars(dt);
        ShowDataDrain(dt);
        CullGraves();
        SortPeople();
        _lockedToastTimer -= dt;
    }

    private void MovePlayer(Vector2 move, float dt)
    {
        bool moving = move.sqrMagnitude > 0.01f;
        if (moving)
        {
            _facing = Mathf.Abs(move.x) > Mathf.Abs(move.y) ? new Vector2(Mathf.Sign(move.x), 0f) : new Vector2(0f, Mathf.Sign(move.y));
            Vector2 step = move * WalkSpeed * Boosts.Speed * dt;
            // One axis at a time, so you slide along walls instead of sticking to them.
            Vector2 tryX = new Vector2(_pos.x + step.x, _pos.y);
            if (CanStand(tryX)) _pos = tryX;
            Vector2 tryY = new Vector2(_pos.x, _pos.y + step.y);
            if (CanStand(tryY)) _pos = tryY;
            _walkTime += dt;
        }
        else _walkTime = 0f;

        _player.anchoredPosition = _pos * UnitsPerMeter;
        // Pigeons walk with a head that pumps back and forth and little hops of the feet.
        float u = UnitsPerMeter, t = _walkTime * 13f;
        if (Mathf.Abs(move.x) > 0.1f) _playerBody.localScale = new Vector3(move.x < 0f ? -1f : 1f, 1f, 1f);
        float bob = moving ? Mathf.Abs(Mathf.Sin(t)) * 0.04f * u : 0f;
        _playerBody.anchoredPosition = new Vector2(0f, bob);
        _head.anchoredPosition = new Vector2((0.27f + (moving ? Mathf.Sin(t) * 0.06f : 0f)) * u, 0.62f * u);
        float step2 = moving ? Mathf.Sin(t) * 0.05f * u : 0f;
        _legL.anchoredPosition = new Vector2(-0.07f * u + step2, Mathf.Max(0f, step2) * 0.6f);
        _legR.anchoredPosition = new Vector2(0.07f * u - step2, Mathf.Max(0f, -step2) * 0.6f);
    }

    private bool CanStand(Vector2 p)
    {
        const float half = 0.3f;
        if (!Free(p.x - half, p.y) || !Free(p.x + half, p.y) || !Free(p.x - half, p.y + 0.3f) || !Free(p.x + half, p.y + 0.3f))
            return false;
        int d = _map.DistrictAt(p.x, p.y);
        if (d < 0 || _city.Model.Districts[d].Unlocked) return true;
        if (_lockedToastTimer <= 0f)
        {
            _lockedToastTimer = 3f;
            CityDistrict district = _city.Model.Districts[d];
            Toast?.Invoke($"{district.Name} is locked: mine {Adding.FormatBytesTitle(district.UnlockAt)} in total");
        }
        return false;
    }

    private bool Free(float x, float y) => _map.IsWalkable(Mathf.FloorToInt(x), Mathf.FloorToInt(y));

    private void UpdateCamera(bool loadEverything)
    {
        Vector2 half = _viewport.rect.size * 0.5f / UnitsPerMeter;
        Vector2 cam = _pos + new Vector2(0f, 0.8f);
        cam.x = Mathf.Clamp(cam.x, half.x, Mathf.Max(half.x, _map.Size - half.x));
        cam.y = Mathf.Clamp(cam.y, half.y, Mathf.Max(half.y, _map.Size - half.y));
        _world.anchoredPosition = new Vector2(Mathf.Round(-cam.x * UnitsPerMeter), Mathf.Round(-cam.y * UnitsPerMeter));

        // Chunks in view plus a margin get made; ones well outside are dropped.
        int cs = StreetMap.ChunkSize;
        int x0 = Mathf.FloorToInt((cam.x - half.x - 4f) / cs), x1 = Mathf.FloorToInt((cam.x + half.x + 4f) / cs);
        int y0 = Mathf.FloorToInt((cam.y - half.y - 4f) / cs), y1 = Mathf.FloorToInt((cam.y + half.y + 4f) / cs);
        int budget = loadEverything ? int.MaxValue : 3;
        for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                if (cx < 0 || cy < 0 || cx >= _map.Chunks || cy >= _map.Chunks) continue;
                int key = _map.ChunkIndex(cx, cy);
                if (_chunks.ContainsKey(key) || budget <= 0) continue;
                _chunks[key] = MakeChunk(cx, cy);
                budget--;
            }

        List<int> drop = null;
        foreach (var pair in _chunks)
        {
            int cx = pair.Key % _map.Chunks, cy = pair.Key / _map.Chunks;
            if (cx >= x0 - 1 && cx <= x1 + 1 && cy >= y0 - 1 && cy <= y1 + 1) continue;
            bool busy = false;
            foreach (KillZone z in pair.Value.Zones) if (z != null && z.IsBusy) busy = true;
            if (busy) continue;
            (drop ??= new List<int>()).Add(pair.Key);
        }
        if (drop != null)
            foreach (int key in drop)
            {
                DestroyChunk(_chunks[key]);
                _chunks.Remove(key);
            }
    }

    // Draws everything around the camera right away (after opening or resizing).
    public void ShowNow()
    {
        if (_map != null) UpdateCamera(true);
    }

    #endregion

    #region Chunks

    private Chunk MakeChunk(int cx, int cy)
    {
        var chunk = new Chunk();
        int px = StreetPainter.ChunkPixels;
        _paintBuffer ??= new uint[px * px];
        _colorBuffer ??= new Color32[px * px];
        StreetPainter.PaintChunk(_map, cx, cy, _paintBuffer, skipCars: Config.CarsDrive);
        for (int i = 0; i < _paintBuffer.Length; i++)
        {
            uint c = _paintBuffer[i];
            _colorBuffer[i] = new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        }

        Texture2D tex = _texturePool.Count > 0 ? _texturePool.Pop() : new Texture2D(px, px, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            name = "Street Chunk"
        };
        tex.SetPixels32(_colorBuffer);
        tex.Apply(false);
        chunk.Texture = tex;

        float size = StreetMap.ChunkSize * UnitsPerMeter;
        RectTransform rt = NewRect(_ground, $"Chunk {cx},{cy}");
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(cx, cy) * size;
        rt.sizeDelta = new Vector2(size, size);
        chunk.Image = rt.gameObject.AddComponent<RawImage>();
        chunk.Image.texture = tex;
        chunk.Image.raycastTarget = false;

        int key = _map.ChunkIndex(cx, cy);

        // Kill spots.
        List<int> spots = _map.SpotsInChunk[key];
        if (spots != null)
            foreach (int i in spots)
            {
                StreetSpot spot = _map.Spots[i];
                if (!SpotUsed(spot)) continue;
                KillZone zone = KillZone.Create(_zoneLayer, (KillZoneType)spot.Type, Vector2.zero);
                zone.Group = 1;
                var zr = (RectTransform)zone.transform;
                zr.anchorMin = zr.anchorMax = Vector2.zero;
                zr.anchoredPosition = new Vector2(spot.X, spot.Y) * UnitsPerMeter;
                zr.localScale = Vector3.one * KillZoneScale;
                zone.Radius *= KillZoneScale;
                chunk.Zones.Add(zone);
                chunk.ZoneDistricts.Add(spot.District);
                CityDistrict d = _city.Model.Districts[spot.District];
                zone.gameObject.SetActive(d.Unlocked && !d.IsGhostTown);
            }

        // Tree crowns, drawn above the people. Parked cars you can tap.
        List<int> decor = _map.DecorInChunk[key];
        if (decor != null && Config.CarsDrive)
            foreach (int i in decor)
                if (_map.Decor[i].Type == StreetDecorType.Car && !_goneCars.Contains(i)) chunk.Things.Add(MakeParkedCar(i).gameObject);
        if (decor != null)
            foreach (int i in decor)
            {
                StreetDecor d = _map.Decor[i];
                if (d.Type != StreetDecorType.Tree) continue;
                float r = (3.2f + (d.Seed & 7) * 0.15f) * UnitsPerMeter;
                Vector2 at = new Vector2(d.X, d.Y + 1.1f) * UnitsPerMeter;
                var green = Color.HSVToRGB(0.27f + ((d.Seed >> 3) & 7) * 0.012f, 0.55f, 0.42f + ((d.Seed >> 6) & 3) * 0.04f);
                Image crown = PlaceholderShapes.AddImage(_canopyLayer, "Tree", PlaceholderShapes.Circle, green, new Vector2(r, r * 0.9f), Vector2.zero);
                crown.rectTransform.anchorMin = crown.rectTransform.anchorMax = Vector2.zero;
                crown.rectTransform.anchoredPosition = at;
                PlaceholderShapes.AddImage(crown.transform, "Light", PlaceholderShapes.Circle, PlaceholderShapes.Shade(green, 1.25f),
                    new Vector2(r * 0.55f, r * 0.45f), new Vector2(-r * 0.12f, r * 0.15f));
                chunk.Things.Add(crown.gameObject);
            }

        return chunk;
    }

    private void DestroyChunk(Chunk c)
    {
        foreach (KillZone z in c.Zones) if (z != null) Destroy(z.gameObject);
        foreach (GameObject g in c.Things) if (g != null) Destroy(g);
        if (c.Image != null) Destroy(c.Image.gameObject);
        if (c.Texture != null) _texturePool.Push(c.Texture);
    }

    // Locked districts are fogged; emptied ones are dim and have no kill spots left.
    public void RefreshDistricts()
    {
        if (_map == null || _city.Model == null) return;
        for (int d = 0; d < _fog.Count && d < _city.Model.Districts.Count; d++)
        {
            CityDistrict district = _city.Model.Districts[d];
            _fog[d].color = !district.Unlocked ? new Color(0.08f, 0.08f, 0.12f, 0.88f)
                : district.IsGhostTown ? new Color(0.05f, 0.05f, 0.15f, 0.35f) : Color.clear;
        }
        foreach (Chunk c in _chunks.Values)
            for (int i = 0; i < c.Zones.Count; i++)
            {
                if (c.Zones[i] == null || c.Zones[i].IsBusy) continue;
                CityDistrict d = _city.Model.Districts[c.ZoneDistricts[i]];
                c.Zones[i].gameObject.SetActive(d.Unlocked && !d.IsGhostTown);
            }
    }

    #endregion

    #region Teleport

    // Moves the player next to a pigeon, with a quick fade.
    public void TeleportTo(Vector2 meters, RectTransform fadeOver)
    {
        _city.Run(TeleportRoutine(meters, fadeOver));
    }

    private IEnumerator TeleportRoutine(Vector2 meters, RectTransform fadeOver)
    {
        Image flash = PlaceholderShapes.AddImage(fadeOver, "Teleport Flash", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0f), Vector2.zero, Vector2.zero);
        flash.rectTransform.anchorMin = Vector2.zero;
        flash.rectTransform.anchorMax = Vector2.one;
        flash.rectTransform.sizeDelta = Vector2.zero;
        flash.transform.SetAsLastSibling();
        yield return flash.DOFade(1f, 0.15f).SetUpdate(true).WaitForCompletion();
        _pos = NearestWalkable(meters + new Vector2(0f, -1.5f), 30);
        _facing = Vector2.up;
        UpdateCamera(true);
        yield return flash.DOFade(0f, 0.3f).SetUpdate(true).WaitForCompletion();
        Destroy(flash.gameObject);
    }

    private Vector2 NearestWalkable(Vector2 p, int radius)
    {
        int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y);
        for (int r = 0; r <= radius; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                    int x = x0 + dx, y = y0 + dy;
                    if (_map.IsWalkable(x, y) && _map.IsWalkable(x - 1, y) && _map.IsWalkable(x + 1, y) && _map.IsWalkable(x, y + 1))
                        return new Vector2(x + 0.5f, y + 0.2f);
                }
        return p;
    }

    #endregion

    #region The pigeon

    private void BuildPlayer()
    {
        float u = UnitsPerMeter;
        _player = NewRect(_actorLayer, "Player (placeholder pigeon)");
        _player.anchorMin = _player.anchorMax = Vector2.zero;
        _player.pivot = new Vector2(0.5f, 0f);
        _player.sizeDelta = new Vector2(0.9f * u, 0.85f * u);

        var grey = new Color(0.6f, 0.63f, 0.7f);
        AddPart(_player, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.3f), new Vector2(0.7f, 0.2f), new Vector2(0f, 0.04f));
        _playerBody = NewRect(_player, "Body");
        _playerBody.anchorMin = _playerBody.anchorMax = new Vector2(0.5f, 0f);
        _playerBody.pivot = new Vector2(0.5f, 0f);
        _playerBody.sizeDelta = Vector2.zero;
        var feet = new Color(0.95f, 0.45f, 0.5f);
        _legL = AddPart(_playerBody, "Foot L", PlaceholderShapes.Square, feet, new Vector2(0.05f, 0.14f), new Vector2(-0.07f, 0f), bottomPivot: true);
        _legR = AddPart(_playerBody, "Foot R", PlaceholderShapes.Square, feet, new Vector2(0.05f, 0.14f), new Vector2(0.07f, 0f), bottomPivot: true);
        RectTransform tail = AddPart(_playerBody, "Tail", PlaceholderShapes.Square, PlaceholderShapes.Shade(grey, 0.6f), new Vector2(0.32f, 0.12f), new Vector2(-0.34f, 0.33f));
        tail.localRotation = Quaternion.Euler(0f, 0f, 18f);
        AddPart(_playerBody, "Body", PlaceholderShapes.Circle, grey, new Vector2(0.7f, 0.44f), new Vector2(-0.02f, 0.36f));
        AddPart(_playerBody, "Belly", PlaceholderShapes.Circle, PlaceholderShapes.Shade(grey, 1.12f), new Vector2(0.4f, 0.22f), new Vector2(0.08f, 0.26f));
        AddPart(_playerBody, "Wing", PlaceholderShapes.Circle, PlaceholderShapes.Shade(grey, 0.82f), new Vector2(0.42f, 0.26f), new Vector2(-0.08f, 0.4f));
        AddPart(_playerBody, "Wing Bar 1", PlaceholderShapes.Square, new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.035f), new Vector2(-0.14f, 0.37f));
        AddPart(_playerBody, "Wing Bar 2", PlaceholderShapes.Square, new Color(0.15f, 0.15f, 0.18f), new Vector2(0.2f, 0.035f), new Vector2(-0.12f, 0.43f));
        AddPart(_playerBody, "Neck", PlaceholderShapes.Circle, new Color(0.38f, 0.58f, 0.52f), new Vector2(0.26f, 0.3f), new Vector2(0.2f, 0.5f));
        AddPart(_playerBody, "Neck Shine", PlaceholderShapes.Circle, new Color(0.55f, 0.4f, 0.65f), new Vector2(0.14f, 0.14f), new Vector2(0.24f, 0.46f));
        _head = NewRect(_playerBody, "Head");
        _head.anchorMin = _head.anchorMax = new Vector2(0.5f, 0f);
        _head.sizeDelta = Vector2.zero;
        _head.anchoredPosition = new Vector2(0.27f, 0.62f) * u;
        AddPart(_head, "Head", PlaceholderShapes.Circle, PlaceholderShapes.Shade(grey, 0.95f), new Vector2(0.24f, 0.22f), new Vector2(0f, 0.05f));
        AddPart(_head, "Beak", PlaceholderShapes.Square, new Color(0.25f, 0.25f, 0.28f), new Vector2(0.11f, 0.04f), new Vector2(0.15f, 0.02f));
        AddPart(_head, "Cere", PlaceholderShapes.Circle, new Color(0.92f, 0.92f, 0.9f), new Vector2(0.05f, 0.04f), new Vector2(0.11f, 0.05f));
        AddPart(_head, "Eye", PlaceholderShapes.Circle, new Color(1f, 0.5f, 0.1f), new Vector2(0.065f, 0.065f), new Vector2(0.04f, 0.08f));
        AddPart(_head, "Pupil", PlaceholderShapes.Circle, Color.black, new Vector2(0.03f, 0.03f), new Vector2(0.045f, 0.08f));
    }

    // Where a human's legs join the body (meters above the feet).
    private const float HipHeight = 0.54f;

    private RectTransform AddPart(RectTransform parent, string name, Sprite sprite, Color color, Vector2 sizeMeters, Vector2 posMeters, bool bottomPivot = false, bool topPivot = false)
    {
        Image img = PlaceholderShapes.AddImage(parent, name, sprite, color, sizeMeters * UnitsPerMeter, Vector2.zero);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        if (bottomPivot) rt.pivot = new Vector2(0.5f, 0f);
        if (topPivot) rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = posMeters * UnitsPerMeter;
        return rt;
    }

    #endregion

    #region Humans and protests

    // Keeps the humans in step with the population: InCity of each district wander around, and
    // OnClicker of them are protesting.
    private void SyncWalkers()
    {
        CityModel model = _city.Model;
        for (int d = 0; d < model.Districts.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            int wantWalkers = district.Unlocked ? Mathf.Min(district.InCity, MaxHumansPerDistrict) : 0;
            int wantProtest = district.OnClicker;
            int haveWalkers = 0, haveProtest = 0;
            foreach (Walker w in _walkers)
                if (w.District == d) { if (w.Protest) haveProtest++; else haveWalkers++; }
            for (int i = haveWalkers; i < wantWalkers; i++) SpawnWalker(d);
            for (int i = haveProtest; i < wantProtest; i++) { Walker w = SpawnWalker(d); if (w != null) MakeProtester(w, -(d + 1)); }
            for (int i = _walkers.Count - 1; i >= 0 && (haveWalkers > wantWalkers || haveProtest > wantProtest); i--)
            {
                Walker w = _walkers[i];
                if (w.District != d || (w.Drag != null && w.Drag.IsBusy)) continue;
                if (w.Protest) { if (haveProtest <= wantProtest) continue; haveProtest--; }
                else { if (haveWalkers <= wantWalkers) continue; haveWalkers--; }
                if (w.Rect != null) Destroy(w.Rect.gameObject);
                _walkers.RemoveAt(i);
            }
        }

        // Only the humans near the camera get drawn.
        Vector2 half = _viewport.rect.size * 0.5f / UnitsPerMeter + new Vector2(6f, 6f);
        Vector2 cam = -_world.anchoredPosition / UnitsPerMeter;
        foreach (Walker w in _walkers)
        {
            bool near = Mathf.Abs(w.Pos.x - cam.x) < half.x && Mathf.Abs(w.Pos.y - cam.y) < half.y;
            if (near && w.Rect == null) BuildWalker(w);
            else if (!near && w.Rect != null && !w.Drag.IsBusy)
            {
                Destroy(w.Rect.gameObject);
                w.Rect = null;
                w.Drag = null;
            }
        }
    }

    // A human of this district starts protesting (the city model already counts them as protesting).
    // Works while the city view is closed too, so the minimap knows where they are.
    public void StartProtest(int district)
    {
        if (_map == null) return;
        var candidates = new List<Walker>();
        foreach (Walker w in _walkers)
            if (w.District == district && !w.Protest && (w.Drag == null || !w.Drag.IsBusy)) candidates.Add(w);
        Walker chosen = candidates.Count > 0 ? candidates[Random.Range(0, candidates.Count)] : SpawnWalker(district);
        if (chosen != null) MakeProtester(chosen);
    }

    // A group of humans of this district protest together, standing next to each other. Returns how many.
    public int StartGroupProtest(int district, int count)
    {
        if (_map == null || district < 0 || district >= _city.Model.Districts.Count) return 0;
        Vector2? center = (Config.ProtestNearKillItem ? FootpathNearKillItem(district) : null) ?? RandomFootpath(district);
        if (center == null) return 0;
        var placed = new List<Vector2>();
        int group = ++_nextGroup;
        for (int i = 0; i < count; i++)
        {
            if (!_city.Model.TakeHumanFrom(district)) break;
            Walker w = SpawnWalker(district);
            if (w == null) break;
            // Somewhere close to the others, on the pavement, not on top of anyone.
            for (int attempt = 0; attempt < 60; attempt++)
            {
                Vector2 p = center.Value + Random.insideUnitCircle * (1.5f + attempt * 0.08f);
                if (!_map.IsFootpath(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y)) || _map.DistrictAt(p.x, p.y) != district) continue;
                bool crowded = false;
                foreach (Vector2 o in placed) if ((o - p).sqrMagnitude < 1.1f * 1.1f) crowded = true;
                if (crowded) continue;
                w.Pos = p;
                break;
            }
            placed.Add(w.Pos);
            MakeProtester(w, group);
        }
        return placed.Count;
    }

    // A spot on the pavement a few meters from one of this district's kill items (picked at random),
    // or null when the district has none with pavement around it.
    private Vector2? FootpathNearKillItem(int district)
    {
        var spots = new List<StreetSpot>();
        foreach (StreetSpot spot in _map.Spots)
            if (spot.District == district && SpotUsed(spot)) spots.Add(spot);
        for (int i = spots.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (spots[i], spots[j]) = (spots[j], spots[i]);
        }
        float near = Mathf.Max(0.5f, Config.ProtestDistanceMin), far = Mathf.Max(near, Config.ProtestDistanceMax);
        foreach (StreetSpot spot in spots)
        {
            var at = new Vector2(spot.X, spot.Y);
            for (int attempt = 0; attempt < 40; attempt++)
            {
                Vector2 p = at + Random.insideUnitCircle.normalized * Random.Range(near, far);
                int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
                if (_map.IsFootpath(x, y) && _map.IsWalkable(x, y) && _map.DistrictAt(p.x, p.y) == district) return p;
            }
        }
        return null;
    }

    private Vector2? RandomFootpath(int district)
    {
        CityRect a = _map.Overview.Districts[district].Area;
        int s = StreetMap.MetersPerMapTile;
        for (int attempt = 0; attempt < 600; attempt++)
        {
            int x = a.X * s + Random.Range(0, a.W * s), y = a.Y * s + Random.Range(0, a.H * s);
            if (_map.IsFootpath(x, y) && _map.IsWalkable(x, y)) return new Vector2(x + 0.5f, y + 0.5f);
        }
        return null;
    }

    public bool HasMap => _map != null;

    // The humans protesting right now, for the saved game.
    public List<ProtesterSave> SaveProtesters()
    {
        var list = new List<ProtesterSave>();
        foreach (Walker w in _walkers)
        {
            if (!w.Protest || (w.Drag != null && w.Drag.IsDying)) continue;
            var p = new ProtesterSave { District = w.District, Group = w.Group, X = w.Pos.x, Y = w.Pos.y, Seconds = Time.time - w.ProtestSince };
            SaveGame.Split(w.Stolen, out p.StolenM, out p.StolenE);
            list.Add(p);
        }
        return list;
    }

    // Puts saved protesters back where they stood, still holding what they stole. Returns how many.
    public int RestoreProtesters(List<ProtesterSave> saved)
    {
        if (_map == null || saved == null) return 0;
        int n = 0;
        foreach (ProtesterSave p in saved)
        {
            if (!_city.Model.TakeHumanFrom(p.District)) continue;
            Walker w = SpawnWalker(p.District);
            if (w == null) continue;
            var at = new Vector2(p.X, p.Y);
            if (_map.IsWalkable(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)) && _map.DistrictAt(at.x, at.y) == p.District) w.Pos = at;
            MakeProtester(w, p.Group != 0 ? p.Group : -(p.District + 1));
            if (p.Group > _nextGroup) _nextGroup = p.Group;
            w.ProtestSince = Time.time - Mathf.Max(0f, p.Seconds);
            w.Stolen = SaveGame.Join(p.StolenM, p.StolenE);
            n++;
        }
        return n;
    }

    private void MakeProtester(Walker w, int group = 0)
    {
        w.Group = group != 0 ? group : ++_nextGroup;
        w.Protest = true;
        w.ProtestSince = Time.time;
        w.Stolen = 0;
        w.Pause = 0f;
        w.Slogan = Slogans[Random.Range(0, Slogans.Length)];
        if (w.Rect != null)
        {
            Destroy(w.Rect.gameObject);
            w.Rect = null;
            w.Drag = null;
        }
    }

    // Each protester steals this much (not while being carried off). Returns how many are stealing.
    public int Steal(BigDouble amountEach)
    {
        int n = 0;
        foreach (Walker w in _walkers)
        {
            if (!w.Protest || (w.Drag != null && (w.Drag.IsHeld || w.Drag.IsDying))) continue;
            w.Stolen += amountEach;
            n++;
        }
        return n;
    }

    // Where the protesters are, in meters (for the maps).
    public void GetProtesters(List<Vector2> into)
    {
        into.Clear();
        foreach (Walker w in _walkers) if (w.Protest) into.Add(w.Pos);
    }

    // Red "-data" numbers over the protesters you can see, once a second.
    private void ShowDataDrain(float dt)
    {
        _drainTimer += dt;
        if (_drainTimer < 1f) return;
        _drainTimer = 0f;
        EnemyController enemies = EnemyController.Instance;
        if (enemies == null || enemies.EachEnemyRate <= 0) return;
        foreach (Walker w in _walkers)
        {
            if (!w.Protest || w.Rect == null || w.Drag.IsBusy) continue;
            enemies.SpawnFloatingText(WorldAt(w.Pos + new Vector2(0f, 2.3f)), enemies.EachEnemyRate, Color.red, "-", _effectLayer);
        }
    }

    private Walker SpawnWalker(int district)
    {
        CityRect a = _map.Overview.Districts[district].Area;
        int s = StreetMap.MetersPerMapTile;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int x = a.X * s + Random.Range(0, a.W * s), y = a.Y * s + Random.Range(0, a.H * s);
            StreetTile t = _map.Get(x, y);
            if ((t != StreetTile.Sidewalk && t != StreetTile.Plaza && t != StreetTile.Sand) || !_map.IsWalkable(x, y)) continue;
            var w = new Walker
            {
                Pos = new Vector2(x + 0.5f, y + 0.5f),
                Dir = Directions[Random.Range(0, 4)],
                Turn = Random.Range(2f, 6f),
                Phase = Random.value * 10f,
                District = district,
                Clothes = Color.HSVToRGB(Random.value, 0.55f, 0.9f),
                Skin = Color.Lerp(new Color(0.98f, 0.85f, 0.72f), new Color(0.45f, 0.3f, 0.2f), Random.value),
                Hair = Color.Lerp(new Color(0.1f, 0.08f, 0.06f), new Color(0.85f, 0.7f, 0.4f), Random.value * Random.value)
            };
            _walkers.Add(w);
            return w;
        }
        return null;
    }

    // Humans are about twice as tall as the pigeon.
    private void BuildWalker(Walker w)
    {
        float u = UnitsPerMeter;
        // An invisible box over the whole body catches the drag (or the tap, with the tap to kill power-up).
        Image hit = PlaceholderShapes.AddImage(_actorLayer, w.Protest ? "Protester" : "Human", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0f),
            new Vector2(0.9f, w.Protest ? 2.3f : 1.7f) * u, Vector2.zero);
        hit.raycastTarget = true;
        RectTransform rt = hit.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = w.Pos * u;

        if (w.Protest)
        {
            Image ring = AddPart(rt, "Alarm", PlaceholderShapes.Circle, new Color(1f, 0.15f, 0.1f, 0.45f), new Vector2(1.3f, 0.5f), new Vector2(0f, 0.05f)).GetComponent<Image>();
            ring.DOFade(0.1f, 0.5f).SetLoops(-1, LoopType.Yoyo).SetTarget(rt);
        }
        AddPart(rt, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.28f), new Vector2(0.65f, 0.25f), new Vector2(0f, 0.05f));
        var trousers = PlaceholderShapes.Shade(w.Clothes, 0.45f);
        // Arms and legs hang from the shoulder and hip, so they can dangle when the human is picked up.
        w.LegL = AddPart(rt, "Leg L", PlaceholderShapes.Square, trousers, new Vector2(0.16f, 0.52f), new Vector2(-0.12f, HipHeight), topPivot: true);
        w.LegR = AddPart(rt, "Leg R", PlaceholderShapes.Square, trousers, new Vector2(0.16f, 0.52f), new Vector2(0.12f, HipHeight), topPivot: true);
        AddPart(rt, "Body", PlaceholderShapes.Square, w.Clothes, new Vector2(0.52f, 0.62f), new Vector2(0f, 0.5f), bottomPivot: true);
        w.ArmL = w.ArmR = null;
        if (!w.Protest)
        {
            var sleeves = PlaceholderShapes.Shade(w.Clothes, 0.85f);
            w.ArmL = AddPart(rt, "Arm L", PlaceholderShapes.Square, sleeves, new Vector2(0.11f, 0.48f), new Vector2(-0.31f, 1.08f), topPivot: true);
            w.ArmR = AddPart(rt, "Arm R", PlaceholderShapes.Square, sleeves, new Vector2(0.11f, 0.48f), new Vector2(0.31f, 1.08f), topPivot: true);
        }
        RectTransform head = NewRect(rt, "Head Group");
        head.anchorMin = head.anchorMax = new Vector2(0.5f, 0f);
        head.sizeDelta = Vector2.zero;
        head.anchoredPosition = new Vector2(0f, 1.12f) * u;
        AddPart(head, "Head", PlaceholderShapes.Circle, w.Skin, new Vector2(0.44f, 0.44f), new Vector2(0f, 0.22f));
        AddPart(head, "Hair", PlaceholderShapes.Circle, w.Hair, new Vector2(0.46f, 0.24f), new Vector2(0f, 0.38f));
        w.HeadGroup = head;

        w.Sign = null;
        if (w.Protest)
        {
            // Both arms up, holding a sign on a stick.
            RectTransform sign = NewRect(rt, "Sign");
            sign.anchorMin = sign.anchorMax = new Vector2(0.5f, 0f);
            sign.sizeDelta = Vector2.zero;
            AddPart(sign, "Arm L", PlaceholderShapes.Square, w.Clothes, new Vector2(0.1f, 0.42f), new Vector2(-0.2f, 0.95f), bottomPivot: true);
            AddPart(sign, "Arm R", PlaceholderShapes.Square, w.Clothes, new Vector2(0.1f, 0.42f), new Vector2(0.2f, 0.95f), bottomPivot: true);
            AddPart(sign, "Stick", PlaceholderShapes.Square, new Color(0.55f, 0.38f, 0.2f), new Vector2(0.06f, 0.75f), new Vector2(0f, 1.25f), bottomPivot: true);
            AddPart(sign, "Board Edge", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.22f), new Vector2(1.06f, 0.5f), new Vector2(0f, 1.95f));
            RectTransform board = AddPart(sign, "Board", PlaceholderShapes.Square, new Color(0.98f, 0.97f, 0.92f), new Vector2(1f, 0.44f), new Vector2(0f, 1.95f));
            if (Font != null)
            {
                RectTransform tr = NewRect(board, "Slogan");
                tr.anchorMin = Vector2.zero;
                tr.anchorMax = Vector2.one;
                tr.offsetMin = tr.offsetMax = Vector2.zero;
                var text = tr.gameObject.AddComponent<TextMeshProUGUI>();
                text.font = Font;
                text.text = w.Slogan;
                text.color = new Color(0.85f, 0.1f, 0.1f);
                text.alignment = TextAlignmentOptions.Center;
                text.enableAutoSizing = true;
                text.fontSizeMin = 4f;
                text.fontSizeMax = 0.3f * u;
                text.raycastTarget = false;
            }
            w.Sign = sign;
        }

        var drag = hit.gameObject.AddComponent<NpcDragKill>();
        drag.ZoneGroup = 1;
        drag.District = w.District;
        drag.HeldScale = Config.HeldScale;
        drag.Init();
        drag.ResetForSpawn();
        drag.Killed = OnHumanKilled;
        drag.DeathEffects = OnDeathEffects;
        drag.Dropped = OnHumanDropped;
        drag.DroppedOnDeadlyGround = OnHumanDroppedOnDeadlyGround;
        drag.Limbs = w.ArmL != null ? new[] { w.LegL, w.LegR, w.ArmL, w.ArmR } : new[] { w.LegL, w.LegR };
        drag.Head = w.HeadGroup;
        drag.CursorSize = Config.CursorSize * u;
        drag.CursorLayer = _effectLayer;
        w.Rect = rt;
        w.Drag = drag;
    }

    // Humans stroll along sidewalks and squares in their own district, turning now and then.
    // Protesters stay put and wave their signs.
    private void MoveWalkers(float dt)
    {
        int s = StreetMap.MetersPerMapTile;
        foreach (Walker w in _walkers)
        {
            if (w.Drag != null && w.Drag.IsBusy) continue;
            w.Phase += dt;
            if (w.Protest)
            {
                if (w.Rect == null) continue;
                w.Rect.anchoredPosition = w.Pos * UnitsPerMeter;
                if (w.Sign != null) w.Sign.anchoredPosition = new Vector2(0f, Mathf.Abs(Mathf.Sin(w.Phase * 5f)) * 0.12f * UnitsPerMeter);
                w.LegL.anchoredPosition = new Vector2(-0.12f, HipHeight) * UnitsPerMeter;
                w.LegR.anchoredPosition = new Vector2(0.12f, HipHeight) * UnitsPerMeter;
                continue;
            }

            CityRect a = _map.Overview.Districts[w.District].Area;
            bool walking = w.Pause <= 0f;
            if (!walking) w.Pause -= dt;
            else
            {
                w.Turn -= dt;
                Vector2 next = w.Pos + w.Dir * HumanSpeed * dt;
                bool offPath = !_map.IsFootpath(Mathf.FloorToInt(w.Pos.x), Mathf.FloorToInt(w.Pos.y));
                if (w.Turn <= 0f || !CanWalk(next + w.Dir * 0.4f, a, s, offPath))
                {
                    w.Turn = Random.Range(2f, 7f);
                    if (Random.value < 0.25f) w.Pause = Random.Range(0.8f, 2.5f);
                    var options = new List<Vector2>(4);
                    foreach (Vector2 dir in Directions)
                        if (CanWalk(w.Pos + dir * 1.2f, a, s, offPath)) options.Add(dir);
                    if (options.Count > 0) w.Dir = options[Random.Range(0, options.Count)];
                }
                else w.Pos = next;
            }

            if (w.Rect == null) continue;
            w.Rect.anchoredPosition = w.Pos * UnitsPerMeter;
            float swing = walking ? Mathf.Sin(w.Phase * 9f) * 0.07f * UnitsPerMeter : 0f;
            w.LegL.anchoredPosition = new Vector2(-0.12f * UnitsPerMeter, HipHeight * UnitsPerMeter + Mathf.Max(0f, swing));
            w.LegR.anchoredPosition = new Vector2(0.12f * UnitsPerMeter, HipHeight * UnitsPerMeter + Mathf.Max(0f, -swing));
            if (w.ArmL != null)
            {
                float arm = walking ? Mathf.Sin(w.Phase * 9f) * 14f : 0f;
                w.ArmL.localRotation = Quaternion.Euler(0f, 0f, arm);
                w.ArmR.localRotation = Quaternion.Euler(0f, 0f, -arm);
            }
        }
    }

    // Humans keep to the pavement; one standing on the road (dropped there) may cross it to get back.
    private bool CanWalk(Vector2 p, CityRect a, int s, bool offPath = false)
    {
        if (p.x < a.X * s || p.y < a.Y * s || p.x >= (a.X + a.W) * s || p.y >= (a.Y + a.H) * s) return false;
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
        return _map.IsFootpath(x, y) || (offPath && _map.IsWalkable(x, y));
    }

    // Kill spots in use: no water puddles (the water itself kills), no car lanes unless Road Kills is on.
    private bool SpotUsed(StreetSpot spot) =>
        spot.Type != CityMapGenerator.KillWater && (RoadKills || spot.Type != CityMapGenerator.KillVehicle);

    // People lower on the screen are drawn in front.
    private void SortPeople()
    {
        _sortBuffer.Clear();
        RectTransform held = null;
        foreach (Walker w in _walkers)
        {
            if (w.Rect == null) continue;
            if (w.Drag.IsBusy) { held = w.Rect; continue; }
            _sortBuffer.Add(w.Rect);
        }
        if (_player != null) _sortBuffer.Add(_player);
        _sortBuffer.Sort((a, b) => b.anchoredPosition.y.CompareTo(a.anchoredPosition.y));
        for (int i = 0; i < _sortBuffer.Count; i++)
            if (_sortBuffer[i].GetSiblingIndex() != i) _sortBuffer[i].SetSiblingIndex(i);
        if (held != null) held.SetAsLastSibling();
    }

    #endregion

    #region Kills, gravestones and power-ups

    private void OnHumanKilled(NpcDragKill npc)
    {
        Walker walker = null;
        for (int i = _walkers.Count - 1; i >= 0; i--)
        {
            if (_walkers[i].Drag != npc) continue;
            walker = _walkers[i];
            _walkers.RemoveAt(i);
            break;
        }

        if (!_deathSpots.TryGetValue(npc, out Vector2 at)) at = MetersAt(npc.WorldCenter);
        _deathSpots.Remove(npc);
        if (!_chainOf.TryGetValue(npc, out Chain chain)) chain = new Chain();
        _chainOf.Remove(npc);
        KillWalker(walker, npc.District, at, chain);

        npc.DOKill();
        npc.transform.DOKill();
        Destroy(npc.gameObject);
    }

    // Counts the death, pays for it (more in a chain), and drops the gravestone that will explode.
    private void KillWalker(Walker walker, int district, Vector2 at, Chain chain)
    {
        bool protest = walker != null && walker.Protest;
        _city.Model.Kill(district, protest);

        // The data it stole comes back with a bonus, plus a little for every kill, times the chain bonus.
        float bonus = 1f + ChainStep * (chain.Count - 1);
        if (EnemyController.Instance != null)
        {
            BigDouble reward = EnemyController.Instance.RewardKill(walker != null ? walker.Stolen : 0, bonus);
            if (reward > 0)
                EnemyController.Instance.SpawnFloatingText(WorldAt(at + new Vector2(0f, 2f)), reward, EnemyController.Instance.RefundTextColor, "+", _effectLayer);
        }
        if (chain.Count > 1) ShowChainText(at, chain.Count, bonus);

        Vector2 ground = NearestWalkable(at, 6);
        _city.Run(DropGrave(ground, chain));
        if (Random.value < DropChance) SpawnPickup(ground, (BoostType)Random.Range(0, 4));
    }

    // Where a human let go of lands: a bit below where it hung (it falls), on the pavement of its own district.
    private Vector3 OnHumanDropped(NpcDragKill npc, Vector3 feet)
    {
        Walker walker = null;
        foreach (Walker w in _walkers) if (w.Drag == npc) { walker = w; break; }
        Vector2 target = (Vector2)feet / UnitsPerMeter + new Vector2(0f, -0.35f);
        if (walker == null || _map == null) return target * UnitsPerMeter;

        CityRect a = _map.Overview.Districts[walker.District].Area;
        float s = StreetMap.MetersPerMapTile;
        target.x = Mathf.Clamp(target.x, a.X * s + 0.6f, (a.X + a.W) * s - 0.6f);
        target.y = Mathf.Clamp(target.y, a.Y * s + 0.6f, (a.Y + a.H) * s - 0.6f);
        bool road = Config.HumansOnRoads && StreetMap.IsRoad(_map.Get(Mathf.FloorToInt(target.x), Mathf.FloorToInt(target.y)))
                    && _map.IsWalkable(Mathf.FloorToInt(target.x), Mathf.FloorToInt(target.y));
        walker.Pos = road ? target : NearestFootpath(target, walker.District, 12);
        walker.Pause = Random.Range(0.6f, 1.4f); // a little dazed
        return walker.Pos * UnitsPerMeter;
    }

    private Vector2 NearestFootpath(Vector2 p, int district, int radius)
    {
        int x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y);
        if (_map.IsFootpath(x0, y0)) return p;
        for (int r = 1; r <= radius; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                    int x = x0 + dx, y = y0 + dy;
                    if (_map.IsFootpath(x, y) && _map.DistrictAt(x + 0.5f, y + 0.5f) == district) return new Vector2(x + 0.5f, y + 0.5f);
                }
        return NearestWalkable(p, radius);
    }

    // "CHAIN KILL x3" with the multiplier, over the latest victim.
    private void ShowChainText(Vector2 at, int count, float bonus)
    {
        if (Font == null) return;
        float u = UnitsPerMeter;
        RectTransform rt = NewRect(_effectLayer, "Chain Kill");
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.sizeDelta = new Vector2(6f, 1.6f) * u;
        rt.anchoredPosition = (at + new Vector2(0f, 3.2f)) * u;
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = Font;
        text.text = $"<b>CHAIN KILL x{count}</b>\n<size=80%>{bonus:0.0}x data</size>";
        text.color = new Color(1f, 0.6f + Mathf.Min(0.35f, count * 0.04f), 0.1f);
        text.alignment = TextAlignmentOptions.Center;
        text.enableAutoSizing = true;
        text.fontSizeMin = 4f;
        text.fontSizeMax = 0.6f * u;
        text.raycastTarget = false;
        rt.localScale = Vector3.one * 0.3f;
        rt.DOScale(1f + Mathf.Min(0.6f, count * 0.08f), 0.35f).SetEase(Ease.OutBack);
        rt.DOAnchorPosY(rt.anchoredPosition.y + 1.5f * u, 1.6f).SetEase(Ease.OutQuad);
        text.DOFade(0f, 0.5f).SetDelay(1.2f).OnComplete(() => { if (rt != null) Destroy(rt.gameObject); });
    }

    private void OnDeathEffects(NpcDragKill npc, Vector3 worldPosition, bool blood)
    {
        _deathSpots[npc] = MetersAt(worldPosition);
        SoundManager.PlaySound(SoundType.DEATH);
        if (!blood || EnemyController.Instance == null || EnemyController.Instance.BloodSplashPrefab == null) return;
        _city.Run(Blood(worldPosition));
    }

    private IEnumerator Blood(Vector3 worldPosition)
    {
        GameObject splash = Instantiate(EnemyController.Instance.BloodSplashPrefab, worldPosition, Quaternion.identity);
        splash.transform.SetParent(_bloodLayer, true);
        splash.transform.position = worldPosition;
        splash.transform.localScale *= 0.6f;
        yield return new WaitForSeconds(2f);
        if (splash != null) Destroy(splash);
    }

    // A moment after the kill, a gravestone falls from the sky onto the spot, then explodes and leaves a crater.
    private IEnumerator DropGrave(Vector2 at, Chain chain)
    {
        yield return new WaitForSeconds(GraveDelay);
        if (_map == null) yield break;
        float u = UnitsPerMeter;

        RectTransform grave = NewRect(_graveLayer, "Gravestone (placeholder)");
        grave.anchorMin = grave.anchorMax = Vector2.zero;
        grave.pivot = new Vector2(0.5f, 0f);
        grave.anchoredPosition = at * u;
        grave.sizeDelta = new Vector2(0.7f, 1f) * u;
        _graves.Add((at, grave.gameObject));

        Image shadow = AddPart(grave, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0f), new Vector2(0.75f, 0.24f), new Vector2(0f, 0.04f)).GetComponent<Image>();
        RectTransform stone = NewRect(grave, "Stone");
        stone.anchorMin = stone.anchorMax = new Vector2(0.5f, 0f);
        stone.pivot = new Vector2(0.5f, 0f);
        stone.sizeDelta = Vector2.zero;
        var grey = new Color(0.58f, 0.6f, 0.64f);
        AddPart(stone, "Top", PlaceholderShapes.Circle, grey, new Vector2(0.56f, 0.56f), new Vector2(0f, 0.5f));
        AddPart(stone, "Slab", PlaceholderShapes.Square, grey, new Vector2(0.56f, 0.5f), new Vector2(0f, 0f), bottomPivot: true);
        AddPart(stone, "Side", PlaceholderShapes.Square, PlaceholderShapes.Shade(grey, 0.75f), new Vector2(0.08f, 0.5f), new Vector2(0.24f, 0f), bottomPivot: true);
        AddPart(stone, "Cross V", PlaceholderShapes.Square, PlaceholderShapes.Shade(grey, 0.55f), new Vector2(0.06f, 0.3f), new Vector2(0f, 0.38f));
        AddPart(stone, "Cross H", PlaceholderShapes.Square, PlaceholderShapes.Shade(grey, 0.55f), new Vector2(0.2f, 0.06f), new Vector2(0f, 0.44f));
        AddPart(grave, "Dirt", PlaceholderShapes.Circle, new Color(0.38f, 0.27f, 0.17f), new Vector2(0.8f, 0.2f), new Vector2(0f, 0.02f)).SetSiblingIndex(1);

        // Falls in, with its shadow growing underneath, then a thud and a puff of dust.
        const float height = 10f, fall = 0.45f;
        stone.anchoredPosition = new Vector2(0f, height * u);
        shadow.transform.localScale = Vector3.one * 0.3f;
        shadow.DOFade(0.35f, fall).SetTarget(grave);
        shadow.transform.DOScale(1f, fall).SetTarget(grave);
        yield return stone.DOAnchorPosY(0f, fall).SetEase(Ease.InQuad).SetTarget(grave).WaitForCompletion();
        if (grave == null) yield break;
        stone.localScale = new Vector3(1.15f, 0.8f, 1f);
        stone.DOScale(1f, 0.2f).SetEase(Ease.OutBack).SetTarget(grave);
        for (int i = 0; i < 5; i++)
        {
            float side = (i - 2) * 0.22f;
            RectTransform puff = AddPart(grave, "Dust", PlaceholderShapes.Circle, new Color(0.8f, 0.77f, 0.7f, 0.8f), new Vector2(0.22f, 0.18f), new Vector2(side, 0.05f));
            puff.DOAnchorPos(new Vector2(side * 2.2f, 0.25f + Random.value * 0.2f) * u, 0.5f).SetEase(Ease.OutQuad).SetTarget(grave);
            puff.DOScale(1.8f, 0.5f).SetTarget(grave);
            Image img = puff.GetComponent<Image>();
            img.DOFade(0f, 0.5f).SetTarget(grave).OnComplete(() => { if (img != null) Destroy(img.gameObject); });
        }

        // It waits for a tap, glowing a little red to show it's ready.
        if (Config.TapGravesToExplode)
        {
            bool tapped = false;
            Image hit = PlaceholderShapes.AddImage(grave, "Tap To Explode", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0f), new Vector2(1.6f, 2f) * u, Vector2.zero);
            hit.rectTransform.anchorMin = hit.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            hit.rectTransform.anchoredPosition = new Vector2(0f, 0.8f * u);
            hit.raycastTarget = true;
            var button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => tapped = true);
            var glows = new List<Tween>();
            foreach (Image part in stone.GetComponentsInChildren<Image>())
                glows.Add(part.DOColor(Color.Lerp(part.color, new Color(1f, 0.4f, 0.3f), 0.45f), 0.7f).SetLoops(-1, LoopType.Yoyo).SetTarget(grave));
            while (!tapped)
            {
                if (grave == null || _map == null) yield break;
                yield return null;
            }
            foreach (Tween t in glows) t.Kill();
            Destroy(hit.gameObject);
        }

        // It shakes, glows red and blows up.
        stone.DOShakeAnchorPos(ExplodeDelay, new Vector2(0.06f, 0.02f) * u, 40).SetTarget(grave);
        foreach (Image part in stone.GetComponentsInChildren<Image>())
            part.DOColor(new Color(1f, 0.35f, 0.2f), ExplodeDelay).SetTarget(grave);
        yield return new WaitForSeconds(ExplodeDelay);
        if (grave == null || _map == null) yield break;
        Explode(at, grave, chain);
    }

    private void Explode(Vector2 at, RectTransform grave, Chain chain)
    {
        float u = UnitsPerMeter;
        // A small bang for each (not too many in the same instant), and a big one once a chain gets long.
        if (Config.ExplosionSound != null && Time.unscaledTime - _lastExplosionSound > 0.06f)
        {
            _lastExplosionSound = Time.unscaledTime;
            SoundManager.PlayClip(Config.ExplosionSound, Config.ExplosionVolume);
        }
        else if (Config.ExplosionSound == null) SoundManager.PlaySound(SoundType.DEATH);

        // Bits of stone fly off, then the grave is gone and a scorched crater stays.
        var grey = new Color(0.58f, 0.6f, 0.64f);
        for (int i = 0; i < 7; i++)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, i * 51f + Random.Range(-15f, 15f)) * Vector2.up;
            RectTransform bit = AddPart(_effectLayer, "Stone Bit", PlaceholderShapes.Square, PlaceholderShapes.Shade(grey, Random.Range(0.6f, 1.1f)),
                new Vector2(0.18f, 0.14f), at + new Vector2(0f, 0.5f));
            bit.anchorMin = bit.anchorMax = Vector2.zero;
            bit.anchoredPosition = (at + new Vector2(0f, 0.5f)) * u;
            bit.DOJumpAnchorPos((at + dir * Random.Range(1.2f, 2.4f)) * u, Random.Range(0.6f, 1.2f) * u, 1, 0.55f).SetEase(Ease.Linear);
            bit.DORotate(new Vector3(0f, 0f, Random.Range(-540f, 540f)), 0.55f, RotateMode.FastBeyond360);
            Image img = bit.GetComponent<Image>();
            img.DOFade(0f, 0.25f).SetDelay(0.45f).OnComplete(() => { if (bit != null) Destroy(bit.gameObject); });
        }

        // The blast: a flash and a ring that grow to the kill radius.
        Image flash = AddPart(_effectLayer, "Blast", PlaceholderShapes.Circle, new Color(1f, 0.85f, 0.3f, 0.9f), new Vector2(1f, 1f), Vector2.zero).GetComponent<Image>();
        RectTransform fr = flash.rectTransform;
        fr.anchorMin = fr.anchorMax = Vector2.zero;
        fr.anchoredPosition = (at + new Vector2(0f, 0.4f)) * u;
        fr.DOScale(ExplosionRadius * 1.6f, 0.3f).SetEase(Ease.OutQuad);
        flash.DOColor(new Color(1f, 0.3f, 0.1f, 0f), 0.35f).OnComplete(() => { if (fr != null) Destroy(fr.gameObject); });
        Image ring = AddPart(_effectLayer, "Blast Ring", PlaceholderShapes.Ring, new Color(1f, 0.95f, 0.7f, 0.9f), new Vector2(1f, 0.6f), Vector2.zero).GetComponent<Image>();
        RectTransform rr = ring.rectTransform;
        rr.anchorMin = rr.anchorMax = Vector2.zero;
        rr.anchoredPosition = at * u;
        rr.DOScale(ExplosionRadius * 2f, 0.4f).SetEase(Ease.OutCubic);
        ring.DOFade(0f, 0.4f).OnComplete(() => { if (rr != null) Destroy(rr.gameObject); });

        for (int i = grave.childCount - 1; i >= 0; i--) Destroy(grave.GetChild(i).gameObject);
        DOTween.Kill(grave);
        grave.name = "Crater";
        AddPart(grave, "Scorch", PlaceholderShapes.Circle, new Color(0.08f, 0.07f, 0.06f, 0.55f), new Vector2(1.6f, 0.7f), new Vector2(0f, 0.1f));
        AddPart(grave, "Hole", PlaceholderShapes.Circle, new Color(0.2f, 0.15f, 0.1f, 0.85f), new Vector2(0.8f, 0.34f), new Vector2(0f, 0.1f));

        // Anyone standing close dies too, and their gravestones carry the chain on.
        float r2 = ExplosionRadius * ExplosionRadius;
        var caught = new List<Walker>();
        foreach (Walker w in _walkers)
            if ((w.Pos - at).sqrMagnitude <= r2 && (w.Drag == null || !w.Drag.IsBusy)) caught.Add(w);
        caught.Sort((a, b) => (a.Pos - at).sqrMagnitude.CompareTo((b.Pos - at).sqrMagnitude));
        foreach (Walker w in caught)
        {
            chain.Count++;
            BlowAway(w, at, chain);
        }
        if (!chain.BigSoundPlayed && chain.Count >= Config.ManyExplosionsAt && Config.ChainExplosionSound != null)
        {
            chain.BigSoundPlayed = true;
            SoundManager.PlayClip(Config.ChainExplosionSound, Config.ChainExplosionVolume);
        }
    }

    // A human caught in a blast is thrown through the air, then counted as a kill of that chain.
    private void BlowAway(Walker w, Vector2 blast, Chain chain)
    {
        if (w.Rect == null || w.Drag == null)
        {
            _walkers.Remove(w);
            KillWalker(w, w.District, w.Pos, chain);
            return;
        }
        NpcDragKill npc = w.Drag;
        npc.BeginDeath();
        _chainOf[npc] = chain;
        float u = UnitsPerMeter;
        Vector2 away = (w.Pos - blast).sqrMagnitude > 0.01f ? (w.Pos - blast).normalized : Random.insideUnitCircle.normalized;
        Vector2 landing = w.Pos + away * 1.8f;
        RectTransform rt = w.Rect;
        rt.SetAsLastSibling();
        OnDeathEffects(npc, WorldAt(landing), true);
        rt.DOKill();
        rt.DOJumpAnchorPos(landing * u, 1.4f * u, 1, 0.6f);
        rt.DORotate(new Vector3(0f, 0f, away.x >= 0f ? -540f : 540f), 0.6f, RotateMode.FastBeyond360);
        npc.Group.DOFade(0f, 0.25f).SetDelay(0.4f).OnComplete(() =>
        {
            if (npc != null) OnHumanKilled(npc);
        });
    }

    private void SpawnPickup(Vector2 at, BoostType type)
    {
        float u = UnitsPerMeter;
        Vector2 landing = NearestWalkable(at + Random.insideUnitCircle.normalized * 1.3f, 4);
        RectTransform rt = NewRect(_pickupLayer, Boosts.Names[(int)type] + " (power-up)");
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.sizeDelta = new Vector2(0.8f, 0.8f) * u;
        rt.anchoredPosition = at * u;
        Color c = Boosts.Colors[(int)type];

        AddPart(rt, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.3f), new Vector2(0.6f, 0.2f), new Vector2(0f, 0.08f));
        RectTransform floaty = NewRect(rt, "Float");
        floaty.anchorMin = floaty.anchorMax = new Vector2(0.5f, 0f);
        floaty.sizeDelta = Vector2.zero;
        RectTransform glow = AddPart(floaty, "Glow", PlaceholderShapes.Circle, new Color(c.r, c.g, c.b, 0.35f), new Vector2(0.95f, 0.95f), new Vector2(0f, 0.6f));
        glow.DOScale(1.2f, 0.6f).SetLoops(-1, LoopType.Yoyo).SetTarget(rt);
        AddPart(floaty, "Coin", PlaceholderShapes.Circle, c, new Vector2(0.62f, 0.62f), new Vector2(0f, 0.6f));
        AddPart(floaty, "Ring", PlaceholderShapes.Ring, Color.white, new Vector2(0.62f, 0.62f), new Vector2(0f, 0.6f));
        if (Font != null)
        {
            RectTransform tr = NewRect(floaty, "Icon");
            tr.anchorMin = tr.anchorMax = new Vector2(0.5f, 0f);
            tr.sizeDelta = new Vector2(0.55f, 0.4f) * u;
            tr.anchoredPosition = new Vector2(0f, 0.6f) * u;
            var text = tr.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = Font;
            text.text = Boosts.Icons[(int)type];
            text.color = new Color(0.1f, 0.1f, 0.12f);
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.enableAutoSizing = true;
            text.fontSizeMin = 4f;
            text.fontSizeMax = 0.3f * u;
            text.raycastTarget = false;
        }
        floaty.DOAnchorPosY(0.15f * u, 0.7f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetTarget(rt);

        // Pops out of the body and lands next to the gravestone.
        rt.DOJumpAnchorPos(landing * u, 1.2f * u, 1, 0.5f).SetTarget(rt);
        _pickups.Add(new Pickup { Type = type, Pos = landing, Life = DropLifetime, Rect = rt });
    }

    // Walk over a power-up to pick it up. They blink before they vanish.
    private void UpdatePickups(float dt)
    {
        for (int i = _pickups.Count - 1; i >= 0; i--)
        {
            Pickup p = _pickups[i];
            p.Life -= dt;
            bool taken = p.Life < DropLifetime - 0.5f && (p.Pos - _pos).sqrMagnitude < 0.9f * 0.9f;
            if (taken || p.Life <= 0f)
            {
                _pickups.RemoveAt(i);
                if (p.Rect == null) continue;
                RectTransform rt = p.Rect;
                rt.DOKill();
                if (taken)
                {
                    Boosts.Activate(p.Type);
                    Toast?.Invoke($"{Boosts.Names[(int)p.Type]}! ({Mathf.CeilToInt(Boosts.Remaining(p.Type))} seconds)");
                    rt.DOScale(1.8f, 0.25f).SetTarget(rt);
                    foreach (Image img in rt.GetComponentsInChildren<Image>()) img.DOFade(0f, 0.25f).SetTarget(rt);
                    DOVirtual.DelayedCall(0.3f, () => { if (rt != null) Destroy(rt.gameObject); });
                }
                else Destroy(rt.gameObject);
                continue;
            }
            if (p.Life < 5f && p.Rect != null) p.Rect.gameObject.SetActive(Mathf.Repeat(p.Life, 0.4f) > 0.15f);
        }
    }

    // Only the gravestones near the camera are switched on.
    private void CullGraves()
    {
        Vector2 half = _viewport.rect.size * 0.5f / UnitsPerMeter + new Vector2(4f, 4f);
        Vector2 cam = -_world.anchoredPosition / UnitsPerMeter;
        foreach (var (pos, go) in _graves)
        {
            if (go == null) continue;
            bool near = Mathf.Abs(pos.x - cam.x) < half.x && Mathf.Abs(pos.y - cam.y) < half.y + 1f;
            if (go.activeSelf != near) go.SetActive(near);
        }
    }

    #region Water and cars

    // Let go of over the water: the human drowns.
    private bool OnHumanDroppedOnDeadlyGround(NpcDragKill npc, Vector3 feet)
    {
        if (!Config.WaterKills || _map == null) return false;
        Vector2 at = (Vector2)feet / UnitsPerMeter + new Vector2(0f, -0.35f);
        if (_map.Get(Mathf.FloorToInt(at.x), Mathf.FloorToInt(at.y)) != StreetTile.Water) return false;
        Walker walker = _walkers.Find(w => w.Drag == npc);
        if (walker == null || walker.Rect == null) return false;
        Drown(npc, walker.Rect, at);
        return true;
    }

    private void Drown(NpcDragKill npc, RectTransform rt, Vector2 at)
    {
        float u = UnitsPerMeter;
        npc.BeginDeath();
        _deathSpots[npc] = at;
        SoundManager.PlaySound(SoundType.DEATH);
        rt.DOKill();
        rt.anchoredPosition = at * u;
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one;

        // A splash, rings on the water and bubbles while it sinks.
        for (int i = 0; i < 3; i++)
        {
            Image ring = PlaceholderShapes.AddImage(_effectLayer, "Splash Ring", PlaceholderShapes.Ring, new Color(0.85f, 0.95f, 1f, 0.9f),
                new Vector2(0.9f, 0.4f) * u, Vector2.zero);
            RectTransform r = ring.rectTransform;
            r.anchorMin = r.anchorMax = Vector2.zero;
            r.anchoredPosition = (at + new Vector2(0f, 0.1f)) * u;
            r.DOScale(2.6f, 1.1f).SetDelay(i * 0.3f).SetEase(Ease.OutQuad);
            ring.DOFade(0f, 1.1f).SetDelay(i * 0.3f).OnComplete(() => { if (r != null) Destroy(r.gameObject); });
        }
        for (int i = 0; i < 6; i++)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, i * 60f + Random.Range(-20f, 20f)) * Vector2.up;
            Image drop = PlaceholderShapes.AddImage(_effectLayer, "Splash", PlaceholderShapes.Circle, new Color(0.8f, 0.92f, 1f, 0.95f),
                new Vector2(0.14f, 0.14f) * u, Vector2.zero);
            RectTransform d = drop.rectTransform;
            d.anchorMin = d.anchorMax = Vector2.zero;
            d.anchoredPosition = (at + new Vector2(0f, 0.3f)) * u;
            d.DOJumpAnchorPos((at + dir * Random.Range(0.5f, 1f)) * u, 0.6f * u, 1, 0.45f);
            drop.DOFade(0f, 0.2f).SetDelay(0.3f).OnComplete(() => { if (d != null) Destroy(d.gameObject); });
        }
        rt.DOAnchorPosY((at.y - 0.9f) * u, 1.1f).SetEase(Ease.InQuad);
        rt.DOScaleY(0.6f, 1.1f);
        rt.DOShakeRotation(1.1f, new Vector3(0f, 0f, 25f), 12);
        npc.Group.DOFade(0f, 0.9f).SetDelay(0.2f).OnComplete(() =>
        {
            if (npc != null) OnHumanKilled(npc);
        });
    }

    private class Car
    {
        public RectTransform Rect;
        public Vector2 Pos, Dir;
        public float Speed, Driven;
        public Chain Chain;
        public int Kills;
    }

    private readonly List<Car> _cars = new List<Car>();                                  // driving
    private readonly Dictionary<int, RectTransform> _parkedCars = new Dictionary<int, RectTransform>();
    private readonly HashSet<int> _goneCars = new HashSet<int>();                         // driven off or blown up
    private readonly Dictionary<int, Texture2D> _carTextures = new Dictionary<int, Texture2D>();

    private RectTransform MakeParkedCar(int index)
    {
        StreetDecor d = _map.Decor[index];
        float u = UnitsPerMeter;
        RectTransform rt = NewRect(_carLayer, "Parked Car (tap to drive)");
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = new Vector2(d.X, d.Y) * u;
        float size = StreetPainter.CarSpritePixels / (float)StreetPainter.PixelsPerMeter;
        rt.sizeDelta = new Vector2(size, size) * u;
        var image = rt.gameObject.AddComponent<RawImage>();
        image.texture = CarTexture(d);
        image.raycastTarget = false;

        Image hit = PlaceholderShapes.AddImage(rt, "Tap To Drive", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0f),
            (d.Vertical ? new Vector2(2.2f, 5f) : new Vector2(5f, 2.2f)) * u, Vector2.zero);
        hit.raycastTarget = true;
        var button = hit.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        button.onClick.AddListener(() => StartCar(index));
        _parkedCars[index] = rt;
        return rt;
    }

    // Cars look the same for the same color and direction, so they share a picture.
    private Texture2D CarTexture(StreetDecor d)
    {
        int key = (int)((uint)d.Seed % 64u) | (d.Vertical ? 1 << 8 : 0);
        if (_carTextures.TryGetValue(key, out Texture2D tex) && tex != null) return tex;
        int n = StreetPainter.CarSpritePixels;
        var pixels = new uint[n * n];
        StreetPainter.PaintCarSprite(d, pixels);
        var colors = new Color32[n * n];
        for (int i = 0; i < pixels.Length; i++)
        {
            uint c = pixels[i];
            colors[i] = c == StreetPainter.Clear ? new Color32(0, 0, 0, 0) : new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, 255);
        }
        tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Car" };
        tex.SetPixels32(colors);
        tex.Apply(false);
        _carTextures[key] = tex;
        return tex;
    }

    private static void CarFootprint(StreetDecor d, out int bx, out int by, out int w, out int h)
    {
        w = d.Vertical ? 2 : 5;
        h = d.Vertical ? 5 : 2;
        bx = Mathf.RoundToInt(d.X - w * 0.5f);
        by = Mathf.RoundToInt(d.Y - h * 0.5f);
    }

    private void FreeCarSpace(StreetDecor d)
    {
        CarFootprint(d, out int bx, out int by, out int w, out int h);
        for (int y = by; y < by + h; y++)
            for (int x = bx; x < bx + w; x++)
                if (_map.InBounds(x, y)) _map.Blocked[y * _map.Size + x] = false;
    }

    // Takes a parked car off its spot: its object, and the space it blocked. Returns its object.
    private RectTransform Unpark(int index)
    {
        _goneCars.Add(index);
        FreeCarSpace(_map.Decor[index]);
        if (!_parkedCars.TryGetValue(index, out RectTransform rt)) return null;
        _parkedCars.Remove(index);
        if (rt != null) foreach (Chunk c in _chunks.Values) c.Things.Remove(rt.gameObject);
        return rt;
    }

    private void StartCar(int index)
    {
        if (_map == null || _goneCars.Contains(index)) return;
        StreetDecor d = _map.Decor[index];
        int district = _map.DistrictAt(d.X, d.Y);
        if (district >= 0 && !_city.Model.Districts[district].Unlocked) return;
        RectTransform rt = Unpark(index);
        if (rt == null) return;
        Button button = rt.GetComponentInChildren<Button>();
        if (button != null) Destroy(button.gameObject);
        var (fx, fy) = StreetPainter.CarForward(d);
        var car = new Car { Rect = rt, Pos = new Vector2(d.X, d.Y), Dir = new Vector2(fx, fy), Chain = new Chain() };
        car.Chain.Count = 0;
        _cars.Add(car);
        rt.DOShakeAnchorPos(0.25f, 0.08f * UnitsPerMeter, 30);
        SoundManager.PlaySound(SoundType.UPGRADE, 0.6f, 0.6f);
    }

    private void UpdateCars(float dt)
    {
        if (_cars.Count == 0) return;
        float u = UnitsPerMeter;
        var hit = new List<Walker>();
        for (int i = _cars.Count - 1; i >= 0; i--)
        {
            Car car = _cars[i];
            if (car.Rect == null) { _cars.RemoveAt(i); continue; }
            car.Speed = Mathf.Min(Config.CarSpeed, car.Speed + Config.CarAcceleration * dt);
            float step = car.Speed * dt;
            car.Pos += car.Dir * step;
            car.Driven += step;
            car.Rect.anchoredPosition = car.Pos * u;

            // Anyone in its way is run over.
            hit.Clear();
            foreach (Walker w in _walkers)
            {
                if (w.Drag != null && w.Drag.IsBusy) continue;
                Vector2 rel = w.Pos - car.Pos;
                float along = Vector2.Dot(rel, car.Dir), side = Mathf.Abs(rel.x * car.Dir.y - rel.y * car.Dir.x);
                if (along > -2.6f && along < 2.8f && side < Config.CarHitWidth) hit.Add(w);
            }
            foreach (Walker w in hit) RunOver(car, w);

            // It drives on until it hits a building, the water, the edge of the city or another car.
            Vector2 front = car.Pos + car.Dir * 2.6f;
            int other = ParkedCarAt(front);
            if (car.Driven > Config.CarMaxDistance || other >= 0 || Hard(front) ||
                Hard(front + new Vector2(car.Dir.y, car.Dir.x) * 0.8f) || Hard(front - new Vector2(car.Dir.y, car.Dir.x) * 0.8f))
            {
                _cars.RemoveAt(i);
                CarExplodes(car.Rect, front, car.Chain);
                if (other >= 0)
                {
                    StreetDecor d = _map.Decor[other];
                    CarExplodes(Unpark(other), new Vector2(d.X, d.Y), car.Chain);
                }
            }
        }
    }

    private bool Hard(Vector2 p)
    {
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
        if (!_map.InBounds(x, y)) return true;
        StreetTile t = _map.Get(x, y);
        return t == StreetTile.Building || t == StreetTile.Water;
    }

    // The parked car standing on this spot, or -1.
    private int ParkedCarAt(Vector2 p)
    {
        int cx = Mathf.FloorToInt(p.x / StreetMap.ChunkSize), cy = Mathf.FloorToInt(p.y / StreetMap.ChunkSize);
        for (int ny = cy - 1; ny <= cy + 1; ny++)
            for (int nx = cx - 1; nx <= cx + 1; nx++)
            {
                if (nx < 0 || ny < 0 || nx >= _map.Chunks || ny >= _map.Chunks) continue;
                List<int> list = _map.DecorInChunk[_map.ChunkIndex(nx, ny)];
                if (list == null) continue;
                foreach (int i in list)
                {
                    StreetDecor d = _map.Decor[i];
                    if (d.Type != StreetDecorType.Car || _goneCars.Contains(i)) continue;
                    CarFootprint(d, out int bx, out int by, out int w, out int h);
                    if (p.x >= bx && p.x < bx + w && p.y >= by && p.y < by + h) return i;
                }
            }
        return -1;
    }

    private void RunOver(Car car, Walker w)
    {
        if (car.Kills > 0) car.Chain.Count++;
        else car.Chain.Count = 1;
        car.Kills++;
        BlowAway(w, car.Pos - car.Dir * 1.5f, car.Chain);
    }

    // A crash: a big blast that kills anyone close, and a burnt patch left on the ground.
    private void CarExplodes(RectTransform carRect, Vector2 at, Chain chain)
    {
        float u = UnitsPerMeter;
        if (Config.ExplosionSound != null) SoundManager.PlayClip(Config.ExplosionSound, Config.ExplosionVolume);
        else SoundManager.PlaySound(SoundType.DEATH);
        if (Config.ChainExplosionSound != null) SoundManager.PlayClip(Config.ChainExplosionSound, Config.ChainExplosionVolume * 0.8f);

        float radius = Config.CarExplosionRadius;
        Image flash = PlaceholderShapes.AddImage(_effectLayer, "Car Blast", PlaceholderShapes.Circle, new Color(1f, 0.8f, 0.25f, 0.95f), new Vector2(1f, 1f), Vector2.zero);
        RectTransform fr = flash.rectTransform;
        fr.anchorMin = fr.anchorMax = Vector2.zero;
        fr.anchoredPosition = at * u;
        fr.DOScale(radius * 2f * u, 0.35f).SetEase(Ease.OutQuad);
        flash.DOColor(new Color(0.9f, 0.2f, 0.05f, 0f), 0.5f).OnComplete(() => { if (fr != null) Destroy(fr.gameObject); });
        for (int i = 0; i < 8; i++)
        {
            Vector2 dir = Quaternion.Euler(0f, 0f, i * 45f + Random.Range(-15f, 15f)) * Vector2.up;
            Image bit = PlaceholderShapes.AddImage(_effectLayer, "Car Part", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.22f), new Vector2(0.35f, 0.2f) * u, Vector2.zero);
            RectTransform b = bit.rectTransform;
            b.anchorMin = b.anchorMax = Vector2.zero;
            b.anchoredPosition = at * u;
            b.DOJumpAnchorPos((at + dir * Random.Range(2f, 4f)) * u, Random.Range(1f, 2f) * u, 1, 0.7f);
            b.DORotate(new Vector3(0f, 0f, Random.Range(-720f, 720f)), 0.7f, RotateMode.FastBeyond360);
            bit.DOFade(0f, 0.25f).SetDelay(0.6f).OnComplete(() => { if (b != null) Destroy(b.gameObject); });
        }
        Image burn = PlaceholderShapes.AddImage(_bloodLayer, "Burnt Patch", PlaceholderShapes.Circle, new Color(0.06f, 0.05f, 0.05f, 0.6f), new Vector2(3.2f, 2.2f) * u, Vector2.zero);
        burn.rectTransform.anchorMin = burn.rectTransform.anchorMax = Vector2.zero;
        burn.rectTransform.anchoredPosition = at * u;
        if (carRect != null)
        {
            carRect.DOKill();
            RawImage img = carRect.GetComponent<RawImage>();
            if (img != null) img.DOColor(new Color(0.15f, 0.12f, 0.1f, 0f), 0.4f);
            Destroy(carRect.gameObject, 0.45f);
        }

        float r2 = radius * radius;
        var caught = new List<Walker>();
        foreach (Walker w in _walkers)
            if ((w.Pos - at).sqrMagnitude <= r2 && (w.Drag == null || !w.Drag.IsBusy)) caught.Add(w);
        foreach (Walker w in caught)
        {
            chain.Count = Mathf.Max(1, chain.Count + (chain.Count > 0 ? 1 : 0));
            BlowAway(w, at, chain);
        }
    }

    #endregion

    // World position of a point in meters, and back.
    private Vector3 WorldAt(Vector2 meters) => _world.TransformPoint(meters * UnitsPerMeter);
    private Vector2 MetersAt(Vector3 world) => (Vector2)_world.InverseTransformPoint(world) / UnitsPerMeter;

    #endregion

    #region Helpers

    private RectTransform NewLayer(string name)
    {
        RectTransform rt = NewRect(_world, name);
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.sizeDelta = Vector2.zero;
        return rt;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    #endregion
}
