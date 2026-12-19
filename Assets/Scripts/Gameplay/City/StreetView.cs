using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

// The zoomed-in city you walk around in, at roughly the scale of a classic top-down RPG (1 tile = 1 meter).
// Only the chunks around the camera exist at any time: each is a small pixel-art texture painted by
// StreetPainter, plus its kill spots and tree crowns. Humans of the unlocked districts wander the
// sidewalks (only the ones near you are drawn); drag one onto a pigeon, trash can, manhole, water or
// car lane to kill it. Locked districts are fogged and can't be entered.
// All art is placeholder shapes and pixels made in code, ready to be swapped for real sprites.
public class StreetView : MonoBehaviour
{
    [Tooltip("Canvas units per meter. About 20 meters fit across the laptop screen at 48.")]
    public float UnitsPerMeter = 48f;
    [Tooltip("Walking speed of the player in meters per second.")]
    public float WalkSpeed = 4.5f;
    public float HumanSpeed = 1.3f;
    public int MaxHumansPerDistrict = 24;
    [Tooltip("Kill spots are built for the clicker screen; this shrinks them to street size.")]
    public float KillZoneScale = 0.55f;

    public Vector2 PlayerPosition => _pos;        // meters
    public int PlayerDistrict => _map != null ? _map.DistrictAt(_pos.x, _pos.y) : -1;
    public System.Action<string> Toast;           // shows a short message (set by CityView)

    private CityManager _city;
    private StreetMap _map;
    private RectTransform _viewport;
    private RectTransform _world, _ground, _zoneLayer, _bloodLayer, _actorLayer, _canopyLayer, _fogLayer;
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

    // The player.
    private Vector2 _pos;
    private Vector2 _facing = Vector2.down;
    private float _walkTime;
    private RectTransform _player, _playerBody, _visor, _legL, _legR;
    private float _lockedToastTimer;

    private class Walker
    {
        public Vector2 Pos, Dir;
        public float Turn, Pause, Phase;
        public int District;
        public Color Clothes, Skin, Hair;
        public RectTransform Rect, LegL, LegR;
        public NpcDragKill Drag;
    }

    private readonly List<Walker> _walkers = new List<Walker>();
    private readonly List<RectTransform> _sortBuffer = new List<RectTransform>();
    private static readonly Vector2[] Directions = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };

    #region Setup

    public static StreetView Create(CityManager city, RectTransform viewport)
    {
        var view = viewport.gameObject.AddComponent<StreetView>();
        view._city = city;
        view._viewport = viewport;
        view.BuildLayers();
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
        _actorLayer = NewLayer("People");
        _canopyLayer = NewLayer("Tree Crowns");
        _fogLayer = NewLayer("Locked Districts");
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
        for (int i = _bloodLayer.childCount - 1; i >= 0; i--) Destroy(_bloodLayer.GetChild(i).gameObject);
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
        SortPeople();
        _lockedToastTimer -= dt;
    }

    private void MovePlayer(Vector2 move, float dt)
    {
        bool moving = move.sqrMagnitude > 0.01f;
        if (moving)
        {
            _facing = Mathf.Abs(move.x) > Mathf.Abs(move.y) ? new Vector2(Mathf.Sign(move.x), 0f) : new Vector2(0f, Mathf.Sign(move.y));
            Vector2 step = move * WalkSpeed * dt;
            // One axis at a time, so you slide along walls instead of sticking to them.
            Vector2 tryX = new Vector2(_pos.x + step.x, _pos.y);
            if (CanStand(tryX)) _pos = tryX;
            Vector2 tryY = new Vector2(_pos.x, _pos.y + step.y);
            if (CanStand(tryY)) _pos = tryY;
            _walkTime += dt;
        }
        else _walkTime = 0f;

        _player.anchoredPosition = _pos * UnitsPerMeter;
        float bob = moving ? Mathf.Abs(Mathf.Sin(_walkTime * 10f)) * 0.06f * UnitsPerMeter : 0f;
        _playerBody.anchoredPosition = new Vector2(0f, bob);
        float swing = moving ? Mathf.Sin(_walkTime * 10f) * 0.08f * UnitsPerMeter : 0f;
        _legL.anchoredPosition = new Vector2(-0.16f * UnitsPerMeter, swing);
        _legR.anchoredPosition = new Vector2(0.16f * UnitsPerMeter, -swing);
        _visor.gameObject.SetActive(_facing.y <= 0f);
        _visor.anchoredPosition = new Vector2(_facing.x * 0.12f * UnitsPerMeter, 1.05f * UnitsPerMeter);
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
        StreetPainter.PaintChunk(_map, cx, cy, _paintBuffer);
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

        // Tree crowns, drawn above the people.
        List<int> decor = _map.DecorInChunk[key];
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
        StartCoroutine(TeleportRoutine(meters, fadeOver));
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

    #region People

    private void BuildPlayer()
    {
        float u = UnitsPerMeter;
        _player = NewRect(_actorLayer, "Player (placeholder robot)");
        _player.anchorMin = _player.anchorMax = Vector2.zero;
        _player.pivot = new Vector2(0.5f, 0f);
        _player.sizeDelta = new Vector2(0.9f * u, 1.7f * u);

        AddPart(_player, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.3f), new Vector2(0.8f, 0.3f), new Vector2(0f, 0.05f));
        _legL = AddPart(_player, "Leg L", PlaceholderShapes.Square, new Color(0.3f, 0.32f, 0.38f), new Vector2(0.18f, 0.35f), new Vector2(-0.16f, 0f), bottomPivot: true);
        _legR = AddPart(_player, "Leg R", PlaceholderShapes.Square, new Color(0.3f, 0.32f, 0.38f), new Vector2(0.18f, 0.35f), new Vector2(0.16f, 0f), bottomPivot: true);
        _playerBody = NewRect(_player, "Body");
        _playerBody.anchorMin = _playerBody.anchorMax = new Vector2(0.5f, 0f);
        _playerBody.pivot = new Vector2(0.5f, 0f);
        _playerBody.sizeDelta = Vector2.zero;
        var metal = new Color(0.78f, 0.81f, 0.87f);
        AddPart(_playerBody, "Antenna", PlaceholderShapes.Square, new Color(0.35f, 0.37f, 0.42f), new Vector2(0.05f, 0.25f), new Vector2(0f, 1.38f), bottomPivot: true);
        AddPart(_playerBody, "Antenna Light", PlaceholderShapes.Circle, new Color(1f, 0.25f, 0.2f), new Vector2(0.14f, 0.14f), new Vector2(0f, 1.66f));
        AddPart(_playerBody, "Torso", PlaceholderShapes.Square, PlaceholderShapes.Shade(metal, 0.85f), new Vector2(0.72f, 0.6f), new Vector2(0f, 0.3f), bottomPivot: true);
        AddPart(_playerBody, "Chest Light", PlaceholderShapes.Circle, new Color(0.3f, 0.95f, 1f), new Vector2(0.14f, 0.14f), new Vector2(0f, 0.6f));
        AddPart(_playerBody, "Head", PlaceholderShapes.Square, metal, new Vector2(0.62f, 0.5f), new Vector2(0f, 0.88f), bottomPivot: true);
        _visor = AddPart(_playerBody, "Visor", PlaceholderShapes.Square, new Color(0.2f, 0.9f, 1f), new Vector2(0.4f, 0.14f), new Vector2(0f, 1.05f));
    }

    private RectTransform AddPart(RectTransform parent, string name, Sprite sprite, Color color, Vector2 sizeMeters, Vector2 posMeters, bool bottomPivot = false)
    {
        Image img = PlaceholderShapes.AddImage(parent, name, sprite, color, sizeMeters * UnitsPerMeter, Vector2.zero);
        RectTransform rt = img.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        if (bottomPivot) rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = posMeters * UnitsPerMeter;
        return rt;
    }

    // Keeps the wandering humans in step with the population (humans out on the clicker aren't here).
    private void SyncWalkers()
    {
        CityModel model = _city.Model;
        for (int d = 0; d < model.Districts.Count; d++)
        {
            CityDistrict district = model.Districts[d];
            int want = district.Unlocked ? Mathf.Min(district.InCity, MaxHumansPerDistrict) : 0;
            int have = 0;
            foreach (Walker w in _walkers) if (w.District == d && (w.Drag == null || !w.Drag.IsDying)) have++;
            for (int i = have; i < want; i++) SpawnWalker(d);
            for (int i = _walkers.Count - 1; i >= 0 && have > want; i--)
            {
                Walker w = _walkers[i];
                if (w.District != d || (w.Drag != null && (w.Drag.IsHeld || w.Drag.IsDying))) continue;
                if (w.Rect != null) Destroy(w.Rect.gameObject);
                _walkers.RemoveAt(i);
                have--;
            }
        }

        // Only the humans near the camera get drawn.
        Vector2 half = _viewport.rect.size * 0.5f / UnitsPerMeter + new Vector2(6f, 6f);
        Vector2 cam = -_world.anchoredPosition / UnitsPerMeter;
        foreach (Walker w in _walkers)
        {
            bool near = Mathf.Abs(w.Pos.x - cam.x) < half.x && Mathf.Abs(w.Pos.y - cam.y) < half.y;
            if (near && w.Rect == null) BuildWalker(w);
            else if (!near && w.Rect != null && !w.Drag.IsHeld && !w.Drag.IsDying)
            {
                Destroy(w.Rect.gameObject);
                w.Rect = null;
                w.Drag = null;
            }
        }
    }

    private void SpawnWalker(int district)
    {
        CityRect a = _map.Overview.Districts[district].Area;
        int s = StreetMap.MetersPerMapTile;
        for (int attempt = 0; attempt < 400; attempt++)
        {
            int x = a.X * s + Random.Range(0, a.W * s), y = a.Y * s + Random.Range(0, a.H * s);
            StreetTile t = _map.Get(x, y);
            if ((t != StreetTile.Sidewalk && t != StreetTile.Plaza) || !_map.IsWalkable(x, y)) continue;
            _walkers.Add(new Walker
            {
                Pos = new Vector2(x + 0.5f, y + 0.5f),
                Dir = Directions[Random.Range(0, 4)],
                Turn = Random.Range(2f, 6f),
                Phase = Random.value * 10f,
                District = district,
                Clothes = Color.HSVToRGB(Random.value, 0.55f, 0.9f),
                Skin = Color.Lerp(new Color(0.98f, 0.85f, 0.72f), new Color(0.45f, 0.3f, 0.2f), Random.value),
                Hair = Color.Lerp(new Color(0.1f, 0.08f, 0.06f), new Color(0.85f, 0.7f, 0.4f), Random.value * Random.value)
            });
            return;
        }
    }

    private void BuildWalker(Walker w)
    {
        float u = UnitsPerMeter;
        // An invisible box over the whole body catches the drag.
        Image hit = PlaceholderShapes.AddImage(_actorLayer, "Human", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0f), new Vector2(0.9f, 1.8f) * u, Vector2.zero);
        hit.raycastTarget = true;
        RectTransform rt = hit.rectTransform;
        rt.anchorMin = rt.anchorMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = w.Pos * u;

        AddPart(rt, "Shadow", PlaceholderShapes.Circle, new Color(0f, 0f, 0f, 0.28f), new Vector2(0.65f, 0.25f), new Vector2(0f, 0.05f));
        var trousers = PlaceholderShapes.Shade(w.Clothes, 0.45f);
        w.LegL = AddPart(rt, "Leg L", PlaceholderShapes.Square, trousers, new Vector2(0.16f, 0.5f), new Vector2(-0.12f, 0.02f), bottomPivot: true);
        w.LegR = AddPart(rt, "Leg R", PlaceholderShapes.Square, trousers, new Vector2(0.16f, 0.5f), new Vector2(0.12f, 0.02f), bottomPivot: true);
        AddPart(rt, "Body", PlaceholderShapes.Square, w.Clothes, new Vector2(0.52f, 0.6f), new Vector2(0f, 0.48f), bottomPivot: true);
        AddPart(rt, "Head", PlaceholderShapes.Circle, w.Skin, new Vector2(0.44f, 0.44f), new Vector2(0f, 1.3f));
        AddPart(rt, "Hair", PlaceholderShapes.Circle, w.Hair, new Vector2(0.46f, 0.24f), new Vector2(0f, 1.46f));

        var drag = hit.gameObject.AddComponent<NpcDragKill>();
        drag.ZoneGroup = 1;
        drag.District = w.District;
        drag.HeldScale = 1.25f;
        drag.Init();
        drag.ResetForSpawn();
        drag.Killed = OnHumanKilled;
        drag.DeathEffects = OnDeathEffects;
        w.Rect = rt;
        w.Drag = drag;
    }

    // Humans stroll along sidewalks and squares in their own district, turning now and then.
    private void MoveWalkers(float dt)
    {
        int s = StreetMap.MetersPerMapTile;
        foreach (Walker w in _walkers)
        {
            if (w.Drag != null && (w.Drag.IsHeld || w.Drag.IsDying)) continue;
            CityRect a = _map.Overview.Districts[w.District].Area;
            bool walking = w.Pause <= 0f;
            if (!walking) w.Pause -= dt;
            else
            {
                w.Turn -= dt;
                Vector2 next = w.Pos + w.Dir * HumanSpeed * dt;
                if (w.Turn <= 0f || !CanWalk(next + w.Dir * 0.4f, a, s))
                {
                    w.Turn = Random.Range(2f, 7f);
                    if (Random.value < 0.25f) w.Pause = Random.Range(0.8f, 2.5f);
                    var options = new List<Vector2>(4);
                    foreach (Vector2 dir in Directions)
                        if (CanWalk(w.Pos + dir * 1.2f, a, s)) options.Add(dir);
                    if (options.Count > 0) w.Dir = options[Random.Range(0, options.Count)];
                }
                else w.Pos = next;
                w.Phase += dt;
            }

            if (w.Rect == null) continue;
            w.Rect.anchoredPosition = w.Pos * UnitsPerMeter;
            float swing = walking ? Mathf.Sin(w.Phase * 9f) * 0.07f * UnitsPerMeter : 0f;
            w.LegL.anchoredPosition = new Vector2(-0.12f * UnitsPerMeter, 0.02f * UnitsPerMeter + Mathf.Max(0f, swing));
            w.LegR.anchoredPosition = new Vector2(0.12f * UnitsPerMeter, 0.02f * UnitsPerMeter + Mathf.Max(0f, -swing));
        }
    }

    private bool CanWalk(Vector2 p, CityRect a, int s)
    {
        if (p.x < a.X * s || p.y < a.Y * s || p.x >= (a.X + a.W) * s || p.y >= (a.Y + a.H) * s) return false;
        return _map.IsFootpath(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y));
    }

    // People lower on the screen are drawn in front.
    private void SortPeople()
    {
        _sortBuffer.Clear();
        RectTransform held = null;
        foreach (Walker w in _walkers)
        {
            if (w.Rect == null) continue;
            if (w.Drag.IsHeld || w.Drag.IsDying) { held = w.Rect; continue; }
            _sortBuffer.Add(w.Rect);
        }
        if (_player != null) _sortBuffer.Add(_player);
        _sortBuffer.Sort((a, b) => b.anchoredPosition.y.CompareTo(a.anchoredPosition.y));
        for (int i = 0; i < _sortBuffer.Count; i++)
            if (_sortBuffer[i].GetSiblingIndex() != i) _sortBuffer[i].SetSiblingIndex(i);
        if (held != null) held.SetAsLastSibling();
    }

    private void OnHumanKilled(NpcDragKill npc)
    {
        for (int i = _walkers.Count - 1; i >= 0; i--)
        {
            if (_walkers[i].Drag != npc) continue;
            _walkers.RemoveAt(i);
            break;
        }
        _city.Model.Kill(npc.District, false);
        npc.DOKill();
        npc.transform.DOKill();
        Destroy(npc.gameObject);
    }

    private void OnDeathEffects(NpcDragKill npc, Vector3 worldPosition, bool blood)
    {
        SoundManager.PlaySound(SoundType.DEATH);
        if (!blood || EnemyController.Instance == null || EnemyController.Instance.BloodSplashPrefab == null) return;
        StartCoroutine(Blood(worldPosition));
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
