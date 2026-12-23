using System;
using System.Collections.Generic;

// One square meter of the street view.
public enum StreetTile : byte
{
    Grass,
    Park,
    Road,
    Sidewalk,
    Plaza,     // squares, pedestrian streets and alleys
    Water,
    Building,
    MarkH,     // road with a painted lane line running left-right
    MarkV,     // road with a painted lane line running up-down
    Sand       // beach along the water
}

public enum StreetDecorType : byte
{
    Tree,
    Lamp,
    Bench,
    Hydrant,
    Car,       // parked car
    Bush,
    Flowers
}

public struct StreetDecor
{
    public StreetDecorType Type;
    public float X, Y;         // meters, middle of the object
    public bool Vertical;      // cars and benches: lying up-down instead of left-right
    public int Seed;
}

// A place to drop a human: pigeon, trash can, manhole, water or a car lane (CityMapGenerator.Kill*).
// Pigeons are also the places you can teleport to.
public struct StreetSpot
{
    public int Type;
    public float X, Y;         // meters
    public int District;
}

public class StreetPalette
{
    public uint Grass, Park, Road, Sidewalk, Plaza, Water;
    public uint Sand = 0xE2CE96;
}

// The zoomed-in city: one tile per meter, roughly the scale of a classic top-down RPG.
// It is made from the overview map (15 m per tile) at load time: real cities from their street shapes,
// made-up cities by blowing up their tiles and splitting the blocks into separate buildings.
// Details (lamps, trash cans, trees, parked cars, pigeons...) are placed by simple rules with a fixed seed,
// so the same city always looks the same. Plain C# with no Unity types.
public class StreetMap
{
    public const int MetersPerMapTile = 15;
    public const int ChunkSize = 16;       // meters per side of one chunk drawn at a time

    public int Size;                       // meters per side
    public byte[] Ground;                  // StreetTile per meter
    public int[] BuildingId;               // 0 = not a building
    public readonly List<uint> BuildingColor = new List<uint> { 0 };  // roof color per building
    public bool[] Blocked;                 // trees, lamps, parked cars...
    public StreetPalette Palette;
    public CityMap Overview;

    public readonly List<StreetDecor> Decor = new List<StreetDecor>();
    public readonly List<StreetSpot> Spots = new List<StreetSpot>();
    public int Chunks;                     // chunks per side
    public List<int>[] DecorInChunk;
    public List<int>[] SpotsInChunk;

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Size && y < Size;
    public StreetTile Get(int x, int y) => InBounds(x, y) ? (StreetTile)Ground[y * Size + x] : StreetTile.Water;
    public int Id(int x, int y) => InBounds(x, y) ? BuildingId[y * Size + x] : 0;

    public static bool IsRoad(StreetTile t) => t == StreetTile.Road || t == StreetTile.MarkH || t == StreetTile.MarkV;

    // Somewhere you can stand.
    public bool IsWalkable(int x, int y)
    {
        if (!InBounds(x, y)) return false;
        int i = y * Size + x;
        var t = (StreetTile)Ground[i];
        return t != StreetTile.Building && t != StreetTile.Water && !Blocked[i];
    }

    // Where people like to walk: off the road.
    public bool IsFootpath(int x, int y)
    {
        if (!IsWalkable(x, y)) return false;
        var t = Get(x, y);
        return t == StreetTile.Sidewalk || t == StreetTile.Plaza || t == StreetTile.Park || t == StreetTile.Grass || t == StreetTile.Sand;
    }

    public int DistrictAt(float x, float y) =>
        Overview.DistrictAt((int)Math.Floor(x / MetersPerMapTile), (int)Math.Floor(y / MetersPerMapTile));

    public int ChunkIndex(int cx, int cy) => cy * Chunks + cx;
}

public static class StreetMapBuilder
{
    private const int S = StreetMap.MetersPerMapTile;

    private static readonly uint[] RoofColors =
    {
        0xB5533C, 0x8C5A46, 0x6E7887, 0xA0A0A8, 0xC8B48C, 0x7D8C6E, 0xD2C8B4, 0x9B6E5A, 0x5F6B78, 0xB88A5A
    };

    public static StreetMap Build(CityMap overview, int seed)
    {
        var rng = new Random(seed);
        int size = overview.Width * S;
        var m = new StreetMap
        {
            Size = size,
            Overview = overview,
            Ground = new byte[size * size],
            BuildingId = new int[size * size],
            Blocked = new bool[size * size],
            Palette = PaletteFrom(overview)
        };

        if (overview.Geometry != null) FromShapes(m, overview.Geometry, rng);
        else FromTiles(m, overview, rng);

        AddBeaches(m);
        PlaceDetails(m, rng);
        IndexChunks(m);
        return m;
    }

    #region Ground

    private static StreetPalette PaletteFrom(CityMap overview)
    {
        uint Find(CityTile t, uint fallback)
        {
            for (int i = 0; i < overview.Tiles.Length; i++) if (overview.Tiles[i] == t) return overview.Pixels[i];
            return fallback;
        }
        var p = new StreetPalette
        {
            Grass = Find(CityTile.Grass, 0x7FB069),
            Park = Find(CityTile.Park, 0x5E9E50),
            Road = Find(CityTile.Road, 0x4A4A52),
            Sidewalk = Find(CityTile.Sidewalk, 0xB9B9BE),
            Water = Find(CityTile.Water, 0x3B7DD8)
        };
        p.Plaza = CityMapGenerator.Mix(p.Sidewalk, 0xD9C7A0, 0.55);
        return p;
    }

    // Real cities: draw the street shapes at one meter per tile.
    private static void FromShapes(StreetMap m, OsmGeometry g, Random rng)
    {
        int size = m.Size;
        var tiles = new CityTile[size * size];
        OsmCityBuilder.Rasterize(g, tiles, m.BuildingId, size, 1.0, streetLevel: true);

        int buildings = 0;
        for (int i = 0; i < tiles.Length; i++)
        {
            StreetTile t;
            switch (tiles[i])
            {
                case CityTile.Road: t = StreetTile.Road; break;
                case CityTile.Sidewalk: t = StreetTile.Plaza; break;   // pedestrian streets and squares
                case CityTile.Water: t = StreetTile.Water; break;
                case CityTile.Building: t = StreetTile.Building; buildings = Math.Max(buildings, m.BuildingId[i]); break;
                case CityTile.Park:
                case CityTile.Tree: t = StreetTile.Park; break;
                default: t = StreetTile.Grass; break;
            }
            m.Ground[i] = (byte)t;
        }
        for (int b = 1; b <= buildings; b++) m.BuildingColor.Add(RoofColors[rng.Next(RoofColors.Length)]);

        // Sidewalks along every road; unmapped ground near the street is paved too, so the space
        // between the road and the buildings doesn't turn into lawn.
        byte[] fromRoad = Distance(m, i => IsRoadIndex(m, i), i =>
        {
            var t = (StreetTile)m.Ground[i];
            return t == StreetTile.Grass || t == StreetTile.Park;
        }, 8);
        for (int i = 0; i < m.Ground.Length; i++)
        {
            var t = (StreetTile)m.Ground[i];
            if ((t == StreetTile.Grass && fromRoad[i] <= 8) || (t == StreetTile.Park && fromRoad[i] <= 2))
                m.Ground[i] = (byte)StreetTile.Sidewalk;
        }

        // Dashed lane lines down the middle of the bigger roads.
        foreach (OsmShape shape in g.Shapes)
        {
            if (shape.Kind != OsmShapeKind.Road || shape.Width < 8) continue;
            double walked = 0;
            for (int k = 0; k + 1 < shape.Points.Count; k++)
            {
                var a = shape.Points[k]; var b = shape.Points[k + 1];
                double dx = b.x - a.x, dy = b.y - a.y, len = Math.Sqrt(dx * dx + dy * dy);
                var mark = Math.Abs(dx) >= Math.Abs(dy) ? StreetTile.MarkH : StreetTile.MarkV;
                for (double d = 0; d < len; d += 0.5)
                {
                    if (((int)((walked + d) / 3)) % 2 != 0) continue;
                    int x = (int)Math.Floor(a.x + dx * d / len), y = (int)Math.Floor(a.y + dy * d / len);
                    if (m.Get(x, y) == StreetTile.Road) m.Ground[y * m.Size + x] = (byte)mark;
                }
                walked += len;
            }
        }
    }

    // Made-up cities: blow up each map tile to 15 x 15 meters, narrow the roads and split blocks into buildings.
    private static void FromTiles(StreetMap m, CityMap o, Random rng)
    {
        int size = m.Size;
        bool grassyEdges = o.Theme == CityTheme.Camelot;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                StreetTile t;
                switch (o.Get(x / S, y / S))
                {
                    case CityTile.Road: t = StreetTile.Road; break;
                    case CityTile.Sidewalk: t = grassyEdges ? StreetTile.Grass : StreetTile.Plaza; break;
                    case CityTile.Water: t = StreetTile.Water; break;
                    case CityTile.Building: t = StreetTile.Building; break;
                    case CityTile.Park:
                    case CityTile.Tree: t = StreetTile.Park; break;
                    default: t = StreetTile.Grass; break;
                }
                m.Ground[y * size + x] = (byte)t;
            }

        // The outer 5 meters of every road become sidewalk.
        byte[] fromEdge = Distance(m, i => (StreetTile)m.Ground[i] != StreetTile.Road, i => (StreetTile)m.Ground[i] == StreetTile.Road, 6);
        for (int i = 0; i < m.Ground.Length; i++)
            if ((StreetTile)m.Ground[i] == StreetTile.Road && fromEdge[i] <= 5) m.Ground[i] = (byte)StreetTile.Sidewalk;

        // Lane lines down the middle of straight two-tile roads.
        bool R(int tx, int ty) => o.IsRoad(tx, ty);
        for (int ty = 0; ty < o.Height; ty++)
            for (int tx = 0; tx < o.Width; tx++)
            {
                if (R(tx, ty) && R(tx, ty + 1) && !R(tx, ty - 1) && !R(tx, ty + 2))
                {
                    int fy = (ty + 1) * S;
                    for (int fx = tx * S; fx < tx * S + S; fx++)
                        if (fx % 6 < 3 && m.Get(fx, fy) == StreetTile.Road) m.Ground[fy * size + fx] = (byte)StreetTile.MarkH;
                }
                if (R(tx, ty) && R(tx + 1, ty) && !R(tx - 1, ty) && !R(tx + 2, ty))
                {
                    int fx = (tx + 1) * S;
                    for (int fy = ty * S; fy < ty * S + S; fy++)
                        if (fy % 6 < 3 && m.Get(fx, fy) == StreetTile.Road) m.Ground[fy * size + fx] = (byte)StreetTile.MarkV;
                }
            }

        // Each block of building tiles is cut into separate buildings with narrow alleys between them.
        var seen = new bool[o.Width * o.Height];
        var stack = new Stack<int>();
        for (int start = 0; start < o.Tiles.Length; start++)
        {
            if (o.Tiles[start] != CityTile.Building || seen[start]) continue;
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
            seen[start] = true;
            stack.Push(start);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int tx = i % o.Width, ty = i / o.Width;
                minX = Math.Min(minX, tx); maxX = Math.Max(maxX, tx);
                minY = Math.Min(minY, ty); maxY = Math.Max(maxY, ty);
                foreach (int n in new[] { tx > 0 ? i - 1 : -1, tx < o.Width - 1 ? i + 1 : -1, ty > 0 ? i - o.Width : -1, ty < o.Height - 1 ? i + o.Width : -1 })
                {
                    if (n < 0 || seen[n] || o.Tiles[n] != CityTile.Building) continue;
                    seen[n] = true;
                    stack.Push(n);
                }
            }
            uint blockColor = o.Pixels[start];
            SplitLots(m, rng, minX * S, minY * S, (maxX + 1) * S, (maxY + 1) * S, blockColor, 0);
        }
    }

    // Cuts a rectangle of building ground into lots, leaving a 2 m alley at each cut.
    private static void SplitLots(StreetMap m, Random rng, int x0, int y0, int x1, int y1, uint blockColor, int depth)
    {
        int w = x1 - x0, h = y1 - y0;
        int maxLot = 16 + rng.Next(12);
        if ((w <= maxLot && h <= maxLot) || depth > 10 || (w < 14 && h < 14))
        {
            int id = m.BuildingColor.Count;
            uint color = rng.NextDouble() < 0.5 ? blockColor : RoofColors[rng.Next(RoofColors.Length)];
            m.BuildingColor.Add(color);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    if (m.Get(x, y) == StreetTile.Building) m.BuildingId[y * m.Size + x] = id;
            return;
        }

        bool cutX = w >= h;
        int len = cutX ? w : h;
        int cut = 6 + rng.Next(Math.Max(1, len - 14));
        for (int k = 0; k < 2; k++)
        {
            int c = (cutX ? x0 : y0) + cut + k;
            if (cutX)
            {
                for (int y = y0; y < y1; y++)
                    if (m.Get(c, y) == StreetTile.Building) m.Ground[y * m.Size + c] = (byte)StreetTile.Plaza;
            }
            else
            {
                for (int x = x0; x < x1; x++)
                    if (m.Get(x, c) == StreetTile.Building) m.Ground[c * m.Size + x] = (byte)StreetTile.Plaza;
            }
        }
        if (cutX)
        {
            SplitLots(m, rng, x0, y0, x0 + cut, y1, blockColor, depth + 1);
            SplitLots(m, rng, x0 + cut + 2, y0, x1, y1, blockColor, depth + 1);
        }
        else
        {
            SplitLots(m, rng, x0, y0, x1, y0 + cut, blockColor, depth + 1);
            SplitLots(m, rng, x0, y0 + cut + 2, x1, y1, blockColor, depth + 1);
        }
    }

    private static bool IsRoadIndex(StreetMap m, int i) => StreetMap.IsRoad((StreetTile)m.Ground[i]);

    // Steps (4-way) from the nearest source tile, through passable tiles, up to maxSteps (255 beyond).
    // Sand along the water: open ground (grass, park, and paving away from the roads) within 5 to 10 meters
    // of the water turns into beach. The width wanders smoothly along the shore. Uses no random numbers,
    // so everything else in the city stays where it was.
    public const int BeachMin = 5, BeachMax = 10;

    private static void AddBeaches(StreetMap m)
    {
        bool anyWater = false;
        for (int i = 0; i < m.Ground.Length && !anyWater; i++) anyWater = m.Ground[i] == (byte)StreetTile.Water;
        if (!anyWater) return;

        int size = m.Size;
        byte[] fromWater = Distance(m, i => m.Ground[i] == (byte)StreetTile.Water,
            i => m.Ground[i] != (byte)StreetTile.Building, BeachMax);
        byte[] fromRoad = Distance(m, i => IsRoadIndex(m, i), i => true, 2);
        for (int i = 0; i < m.Ground.Length; i++)
        {
            int d = fromWater[i];
            if (d == 0 || d > BeachMax) continue;
            var t = (StreetTile)m.Ground[i];
            bool open = t == StreetTile.Grass || t == StreetTile.Park || (t == StreetTile.Sidewalk && fromRoad[i] > 2);
            if (!open) continue;
            int x = i % size, y = i / size;
            float width = BeachMin + (BeachMax - BeachMin) * SmoothNoise(x / 12f, y / 12f);
            if (d <= width) m.Ground[i] = (byte)StreetTile.Sand;
        }
    }

    // 0..1, changing smoothly over a few meters (value noise from a hash).
    private static float SmoothNoise(float x, float y)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float H(int a, int b) => (StreetPainter.Hash(a, b, 41) & 1023) / 1023f;
        float top = H(x0, y0) + (H(x0 + 1, y0) - H(x0, y0)) * fx;
        float bottom = H(x0, y0 + 1) + (H(x0 + 1, y0 + 1) - H(x0, y0 + 1)) * fx;
        return top + (bottom - top) * fy;
    }

    private static byte[] Distance(StreetMap m, Func<int, bool> source, Func<int, bool> passable, int maxSteps)
    {
        int size = m.Size, n = size * size;
        var dist = new byte[n];
        var queue = new int[n];
        int head = 0, tail = 0;
        for (int i = 0; i < n; i++)
        {
            if (source(i)) { dist[i] = 0; queue[tail++] = i; }
            else dist[i] = 255;
        }
        while (head < tail)
        {
            int i = queue[head++];
            int d = dist[i];
            if (d >= maxSteps) continue;
            int x = i % size, y = i / size;
            for (int k = 0; k < 4; k++)
            {
                int j;
                if (k == 0) { if (x == 0) continue; j = i - 1; }
                else if (k == 1) { if (x == size - 1) continue; j = i + 1; }
                else if (k == 2) { if (y == 0) continue; j = i - size; }
                else { if (y == size - 1) continue; j = i + size; }
                if (dist[j] != 255 || !passable(j)) continue;
                dist[j] = (byte)(d + 1);
                queue[tail++] = j;
            }
        }
        return dist;
    }

    #endregion

    #region Details

    // Spreads things out: nothing of the same kind closer than minDistance.
    private class Spacer
    {
        private readonly float _cell;
        private readonly Dictionary<long, List<(float x, float y)>> _grid = new Dictionary<long, List<(float, float)>>();

        public Spacer(float cell) { _cell = cell; }

        private long Key(int gx, int gy) => ((long)gx << 32) ^ (uint)gy;

        public bool Free(float x, float y, float minDistance)
        {
            int gx = (int)Math.Floor(x / _cell), gy = (int)Math.Floor(y / _cell);
            int r = (int)Math.Ceiling(minDistance / _cell);
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (!_grid.TryGetValue(Key(gx + dx, gy + dy), out var list)) continue;
                    foreach (var (px, py) in list)
                        if ((px - x) * (px - x) + (py - y) * (py - y) < minDistance * minDistance) return false;
                }
            return true;
        }

        public void Add(float x, float y)
        {
            long k = Key((int)Math.Floor(x / _cell), (int)Math.Floor(y / _cell));
            if (!_grid.TryGetValue(k, out var list)) _grid[k] = list = new List<(float, float)>();
            list.Add((x, y));
        }
    }

    private static List<int> Shuffled(List<int> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    private static void PlaceDetails(StreetMap m, Random rng)
    {
        int size = m.Size;
        var used = new bool[size * size];

        bool NextToRoad(int x, int y) =>
            StreetMap.IsRoad(m.Get(x - 1, y)) || StreetMap.IsRoad(m.Get(x + 1, y)) || StreetMap.IsRoad(m.Get(x, y - 1)) || StreetMap.IsRoad(m.Get(x, y + 1));
        bool NextTo(int x, int y, StreetTile t) => m.Get(x - 1, y) == t || m.Get(x + 1, y) == t || m.Get(x, y - 1) == t || m.Get(x, y + 1) == t;

        // Sort every tile into the places things can go.
        var curb = new List<int>();        // sidewalk right by the road
        var walkway = new List<int>();     // sidewalk away from the road, and squares
        var green = new List<int>();       // park
        var lawn = new List<int>();        // plain grass
        var roadEdge = new List<int>();
        var roadMiddle = new List<int>();
        var shore = new List<int>();
        byte[] fromSide = Distance(m, i => !IsRoadIndex(m, i), i => IsRoadIndex(m, i), 4);

        for (int y = 1; y < size - 1; y++)
            for (int x = 1; x < size - 1; x++)
            {
                int i = y * size + x;
                switch ((StreetTile)m.Ground[i])
                {
                    case StreetTile.Sidewalk:
                        if (NextToRoad(x, y)) curb.Add(i); else walkway.Add(i);
                        break;
                    case StreetTile.Plaza: walkway.Add(i); break;
                    case StreetTile.Park: green.Add(i); break;
                    case StreetTile.Grass: lawn.Add(i); break;
                    case StreetTile.Road:
                        if (fromSide[i] == 1 && NextTo(x, y, StreetTile.Sidewalk)) roadEdge.Add(i);
                        else if (fromSide[i] >= 3) roadMiddle.Add(i);
                        break;
                    case StreetTile.Water:
                        if (m.IsWalkable(x - 1, y) || m.IsWalkable(x + 1, y) || m.IsWalkable(x, y - 1) || m.IsWalkable(x, y + 1)) shore.Add(i);
                        break;
                }
            }

        // Pigeons first, three per district, far apart: they are also the teleport points.
        var pigeonSpacer = new Spacer(32f);
        var pigeonCount = new int[m.Overview.Districts.Count];
        var pigeonPlaces = new List<int>(walkway);
        pigeonPlaces.AddRange(green);
        foreach (int i in Shuffled(pigeonPlaces, rng))
        {
            float x = i % size + 0.5f, y = i / size + 0.5f;
            int d = m.DistrictAt(x, y);
            if (d < 0 || pigeonCount[d] >= 3) continue;
            if (!pigeonSpacer.Free(x, y, 90f) || !Room(m, used, i % size, i / size, 2)) continue;
            pigeonSpacer.Add(x, y);
            pigeonCount[d]++;
            AddSpot(m, CityMapGenerator.KillPigeon, x, y, d);
            Mark(m, used, i % size, i / size, 1, 1, false);
        }
        // A district made of nothing but road and buildings still gets a pigeon somewhere you can stand.
        for (int d = 0; d < m.Overview.Districts.Count; d++)
        {
            if (pigeonCount[d] > 0) continue;
            CityRect a = m.Overview.Districts[d].Area;
            for (int attempt = 0; attempt < 4000; attempt++)
            {
                int x = (a.X * S) + rng.Next(a.W * S), y = (a.Y * S) + rng.Next(a.H * S);
                if (!m.IsWalkable(x, y)) continue;
                AddSpot(m, CityMapGenerator.KillPigeon, x + 0.5f, y + 0.5f, d);
                break;
            }
        }

        Place(m, rng, used, curb, StreetDecorType.Lamp, 15f, 1f, block: true);
        PlaceSpots(m, rng, used, curb, CityMapGenerator.KillTrashCan, 40f, block: true);
        Place(m, rng, used, curb, StreetDecorType.Hydrant, 45f, 1f, block: true);

        // Benches along squares and park edges.
        var benchPlaces = new List<int>();
        foreach (int i in walkway) if (NextTo(i % size, i / size, StreetTile.Park) || (StreetTile)m.Ground[i] == StreetTile.Plaza) benchPlaces.Add(i);
        var benchSpacer = new Spacer(10f);
        foreach (int i in Shuffled(benchPlaces, rng))
        {
            int x = i % size, y = i / size;
            float cx = x + 1.5f, cy = y + 0.5f;
            if (!benchSpacer.Free(cx, cy, 22f)) continue;
            bool ok = true;
            for (int k = 0; k < 3 && ok; k++) ok = !used[y * size + x + k] && m.Get(x + k, y) == m.Get(x, y);
            if (!ok) continue;
            benchSpacer.Add(cx, cy);
            Mark(m, used, x, y, 3, 1, true);
            m.Decor.Add(new StreetDecor { Type = StreetDecorType.Bench, X = cx, Y = cy, Seed = rng.Next() });
        }

        // Greenery.
        Place(m, rng, used, green, StreetDecorType.Tree, 4.5f, 0.45f, block: true);
        Place(m, rng, used, lawn, StreetDecorType.Tree, 10f, 0.12f, block: true);
        Place(m, rng, used, green, StreetDecorType.Bush, 5f, 0.35f, block: false);
        Place(m, rng, used, lawn, StreetDecorType.Bush, 7f, 0.25f, block: false);
        Place(m, rng, used, green, StreetDecorType.Flowers, 6f, 0.3f, block: false);
        if (m.Overview.Theme == CityTheme.Modern)
            Place(m, rng, used, walkway, StreetDecorType.Tree, 14f, 0.15f, block: true);

        // Parked cars along the curb.
        var carSpacer = new Spacer(8f);
        foreach (int i in Shuffled(roadEdge, rng))
        {
            int x = i % size, y = i / size;
            if (rng.NextDouble() < 0.7) continue;
            bool curbLeft = m.Get(x - 1, y) == StreetTile.Sidewalk, curbRight = m.Get(x + 1, y) == StreetTile.Sidewalk;
            bool curbDown = m.Get(x, y - 1) == StreetTile.Sidewalk, curbUp = m.Get(x, y + 1) == StreetTile.Sidewalk;
            bool vertical = curbLeft || curbRight;
            if (vertical == (curbDown || curbUp)) continue; // a corner
            int bx = vertical ? (curbLeft ? x : x - 1) : x - 2;
            int by = vertical ? y - 2 : (curbDown ? y : y - 1);
            int w = vertical ? 2 : 5, h = vertical ? 5 : 2;
            float cx = bx + w * 0.5f, cy = by + h * 0.5f;
            if (!carSpacer.Free(cx, cy, 11f)) continue;
            bool ok = true;
            for (int yy = by; yy < by + h && ok; yy++)
                for (int xx = bx; xx < bx + w && ok; xx++)
                    ok = m.Get(xx, yy) == StreetTile.Road && !used[yy * size + xx];
            if (!ok) continue;
            carSpacer.Add(cx, cy);
            Mark(m, used, bx, by, w, h, true);
            m.Decor.Add(new StreetDecor { Type = StreetDecorType.Car, X = cx, Y = cy, Vertical = vertical, Seed = rng.Next() });
        }

        PlaceSpots(m, rng, used, roadMiddle, CityMapGenerator.KillManhole, 50f, block: false);

        // Car lanes: a straight left-right stretch of road.
        var lanes = new List<int>();
        foreach (int i in roadMiddle)
        {
            int x = i % size, y = i / size;
            bool straight = true;
            for (int k = -6; k <= 6 && straight; k += 2) straight = StreetMap.IsRoad(m.Get(x + k, y)) && StreetMap.IsRoad(m.Get(x + k, y + 1)) && StreetMap.IsRoad(m.Get(x + k, y - 1));
            if (straight) lanes.Add(i);
        }
        PlaceSpots(m, rng, used, lanes, CityMapGenerator.KillVehicle, 110f, block: false);
        PlaceSpots(m, rng, used, shore, CityMapGenerator.KillWater, 70f, block: false);
    }

    private static void AddSpot(StreetMap m, int type, float x, float y, int district)
    {
        m.Spots.Add(new StreetSpot { Type = type, X = x, Y = y, District = district });
    }

    private static bool Room(StreetMap m, bool[] used, int x, int y, int r)
    {
        for (int yy = y - r; yy <= y + r; yy++)
            for (int xx = x - r; xx <= x + r; xx++)
                if (!m.InBounds(xx, yy) || used[yy * m.Size + xx] || !m.IsWalkable(xx, yy)) return false;
        return true;
    }

    private static void Mark(StreetMap m, bool[] used, int x, int y, int w, int h, bool block)
    {
        for (int yy = y; yy < y + h; yy++)
            for (int xx = x; xx < x + w; xx++)
            {
                if (!m.InBounds(xx, yy)) continue;
                used[yy * m.Size + xx] = true;
                if (block) m.Blocked[yy * m.Size + xx] = true;
            }
    }

    private static void Place(StreetMap m, Random rng, bool[] used, List<int> places, StreetDecorType type, float spacing, float chance, bool block)
    {
        var spacer = new Spacer(Math.Max(4f, spacing));
        foreach (int i in Shuffled(new List<int>(places), rng))
        {
            if (used[i] || rng.NextDouble() > chance) continue;
            float x = i % m.Size + 0.5f, y = i / m.Size + 0.5f;
            if (!spacer.Free(x, y, spacing)) continue;
            spacer.Add(x, y);
            used[i] = true;
            if (block) m.Blocked[i] = true;
            m.Decor.Add(new StreetDecor { Type = type, X = x, Y = y, Seed = rng.Next() });
        }
    }

    private static void PlaceSpots(StreetMap m, Random rng, bool[] used, List<int> places, int type, float spacing, bool block)
    {
        var spacer = new Spacer(Math.Max(4f, spacing / 2f));
        foreach (int i in Shuffled(new List<int>(places), rng))
        {
            if (used[i]) continue;
            float x = i % m.Size + 0.5f, y = i / m.Size + 0.5f;
            if (!spacer.Free(x, y, spacing)) continue;
            int d = m.DistrictAt(x, y);
            if (d < 0) continue;
            spacer.Add(x, y);
            used[i] = true;
            if (block) m.Blocked[i] = true;
            AddSpot(m, type, x, y, d);
        }
    }

    private static void IndexChunks(StreetMap m)
    {
        m.Chunks = (m.Size + StreetMap.ChunkSize - 1) / StreetMap.ChunkSize;
        m.DecorInChunk = new List<int>[m.Chunks * m.Chunks];
        m.SpotsInChunk = new List<int>[m.Chunks * m.Chunks];
        for (int i = 0; i < m.Decor.Count; i++) Add(m.DecorInChunk, m.Decor[i].X, m.Decor[i].Y, i);
        for (int i = 0; i < m.Spots.Count; i++) Add(m.SpotsInChunk, m.Spots[i].X, m.Spots[i].Y, i);

        void Add(List<int>[] lists, float x, float y, int index)
        {
            int cx = Math.Min(m.Chunks - 1, Math.Max(0, (int)(x / StreetMap.ChunkSize)));
            int cy = Math.Min(m.Chunks - 1, Math.Max(0, (int)(y / StreetMap.ChunkSize)));
            int c = m.ChunkIndex(cx, cy);
            (lists[c] ??= new List<int>()).Add(index);
        }
    }

    #endregion
}
