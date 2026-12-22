using System;
using System.Collections.Generic;

// Builds a made-up top-down city (see "NPC: Districts and population" in the planner doc):
// pixel tiles for grass, roads, sidewalks, a river, a lake, parks and buildings, split into a grid
// of districts, plus spots for the ways to kill (pigeons, trash cans, manholes, water, cars).
// Plain C# with no Unity types, so it can be tested outside the editor. The same seed always gives
// the same city. Real street layouts (e.g. from OpenStreetMap) can replace this later.
public enum CityTile : byte
{
    Grass,
    Road,
    Sidewalk,
    Water,
    Building,
    Park,
    Tree
}

// Made-up cities: a modern city, or one of the fictional (public domain legend) cities.
public enum CityTheme
{
    Modern,
    Atlantis,   // rings of canals around the centre, the sea all around
    Camelot,    // castle walls in the middle, lots of fields
    ElDorado    // golden buildings in the jungle
}

public struct CityRect
{
    public int X, Y, W, H;

    public CityRect(int x, int y, int w, int h)
    {
        X = x; Y = y; W = w; H = h;
    }

    public bool Contains(int x, int y) => x >= X && y >= Y && x < X + W && y < Y + H;
}

public class CityDistrictInfo
{
    public string Name;
    public CityRect Area;
}

public struct CityKillSpot
{
    public int Type;        // same order as KillZoneType: 0 pigeon, 1 trash can, 2 manhole, 3 water, 4 vehicle
    public float X, Y;      // tile coordinates (centre of a tile is x + 0.5)
    public int District;
}

public class CityMap
{
    public int Width, Height;
    public CityTile[] Tiles;
    public uint[] Pixels;   // 0xRRGGBB per tile
    public string CityName;
    public string Biome;
    public bool FromOpenStreetMap;  // real streets: show the OpenStreetMap credit
    public OsmGeometry Geometry;    // real street shapes, for the street view (null for made-up cities)
    public CityTheme Theme;
    public readonly List<CityDistrictInfo> Districts = new List<CityDistrictInfo>();
    public readonly List<CityKillSpot> KillSpots = new List<CityKillSpot>();
    public int StartDistrict;

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public CityTile Get(int x, int y) => InBounds(x, y) ? Tiles[y * Width + x] : CityTile.Grass;
    public bool IsRoad(int x, int y) => InBounds(x, y) && Tiles[y * Width + x] == CityTile.Road;

    public int DistrictAt(int x, int y)
    {
        for (int i = 0; i < Districts.Count; i++) if (Districts[i].Area.Contains(x, y)) return i;
        return -1;
    }
}

public static class CityMapGenerator
{
    public const int KillPigeon = 0, KillTrashCan = 1, KillManhole = 2, KillWater = 3, KillVehicle = 4;

    private static readonly string[] CityNames =
    {
        "New York", "San Francisco", "Tokyo", "London", "Paris", "Chicago", "Seoul", "Sydney", "Toronto", "Berlin"
    };

    private static readonly string[] DistrictNames =
    {
        "Downtown", "Harbor", "Old Town", "Midtown", "Uptown", "Riverside", "Market Square", "The Hills", "Airport",
        "Chinatown", "Little Italy", "Financial District", "Westside", "Eastside", "Docklands", "University",
        "Boardwalk", "Main Street", "Park Row", "Elm Corner", "Maple Heights", "Station Square", "Ferry Point",
        "Mill Yard", "Old Market", "Bridge End", "Canal Side", "Garden Row", "Church Hill", "Factory Lane",
        "Oak Park", "Pier Row", "Lighthouse Point", "Union Square", "Library Block", "Theater Row", "College Hill",
        "Hospital Row", "Bakery Lane", "Tower Block", "Cedar Court"
    };

    // Districts are squares of this many map tiles (15 m each): 16 tiles = 240 m, so 6 x 6 districts per city.
    public const int DistrictTiles = 16;

    internal class Palette
    {
        public string Name;
        public uint Grass, Road, RoadLine, Sidewalk, Water, Park, Tree;
        public uint[] Buildings;
    }

    internal static readonly Palette[] Biomes =
    {
        new Palette
        {
            Name = "Temperate", Grass = 0x5A8C46, Road = 0x46464B, RoadLine = 0x8A8A50, Sidewalk = 0x9A9A9E, Water = 0x3270C8,
            Park = 0x4AA050, Tree = 0x2A6A2E,
            Buildings = new uint[] { 0xB45A50, 0xC8AA78, 0x788296, 0xAAAAB4, 0x8C645A, 0xD2C8B4 }
        },
        new Palette
        {
            Name = "Desert", Grass = 0xD2BE8C, Road = 0x5A5046, RoadLine = 0xB4A064, Sidewalk = 0xC8B496, Water = 0x2896B4,
            Park = 0x96AA5A, Tree = 0x5A783C,
            Buildings = new uint[] { 0xE6C8A0, 0xC88C64, 0xF0DCB4, 0xB47850, 0xDCB48C }
        },
        new Palette
        {
            Name = "Snow", Grass = 0xE6EBF0, Road = 0x5A5F69, RoadLine = 0xA0A5AF, Sidewalk = 0xBEC3CD, Water = 0x467DAF,
            Park = 0xC8DCD2, Tree = 0x3C6450,
            Buildings = new uint[] { 0x8C5A50, 0x64788C, 0xA0968C, 0x50505A, 0xB4826E }
        }
    };

    private static readonly Palette AtlantisPalette = new Palette
    {
        Name = "Atlantis", Grass = 0x9CC88C, Road = 0xD2C8AA, RoadLine = 0xE6DCBE, Sidewalk = 0xE6E1D2, Water = 0x1E9BB4,
        Park = 0x78B46E, Tree = 0x3C7846,
        Buildings = new uint[] { 0xF0F0EB, 0xDCE6F0, 0xC8B48C, 0xB4D2DC, 0xE6D2AA }
    };

    private static readonly Palette CamelotPalette = new Palette
    {
        Name = "Camelot", Grass = 0x6E9650, Road = 0x8C785A, RoadLine = 0x9C8A6A, Sidewalk = 0xA59678, Water = 0x3C6EA0,
        Park = 0x9CB45A, Tree = 0x325A2D,
        Buildings = new uint[] { 0x8C6E50, 0xA08264, 0x787878, 0xB49678, 0x6E5A46 }
    };

    private static readonly Palette ElDoradoPalette = new Palette
    {
        Name = "El Dorado", Grass = 0x468C3C, Road = 0xA08C5A, RoadLine = 0xC8AA64, Sidewalk = 0xB4A06E, Water = 0x288C8C,
        Park = 0x3C7832, Tree = 0x1E5A23,
        Buildings = new uint[] { 0xE6B432, 0xF0C850, 0xD29B28, 0xFAD764, 0xC88C1E }
    };

    private const uint CastleStone = 0x8C8C91;

    public static CityMap Generate(int seed, CityTheme theme = CityTheme.Modern, string cityName = null,
        int districtsX = 6, int districtsY = 6, int districtSize = DistrictTiles)
    {
        var rng = new Random(seed);
        var map = new CityMap
        {
            Width = districtsX * districtSize,
            Height = districtsY * districtSize,
            Theme = theme
        };
        int w = map.Width, h = map.Height;
        map.Tiles = new CityTile[w * h];
        map.Pixels = new uint[w * h];
        string randomName = CityNames[rng.Next(CityNames.Length)];
        Palette pal = Biomes[rng.Next(Biomes.Length)];
        switch (theme)
        {
            case CityTheme.Atlantis: pal = AtlantisPalette; randomName = "Atlantis"; break;
            case CityTheme.Camelot: pal = CamelotPalette; randomName = "Camelot"; break;
            case CityTheme.ElDorado: pal = ElDoradoPalette; randomName = "El Dorado"; break;
        }
        map.CityName = string.IsNullOrEmpty(cityName) ? randomName : cityName;
        map.Biome = pal.Name;
        SetupDistricts(map, rng, districtsX, districtsY, districtSize);

        // River: winds across the map, top to bottom or left to right (Atlantis has canals instead).
        bool vertical = rng.Next(2) == 0;
        int span = vertical ? w : h, length = vertical ? h : w;
        double riverPos = span * (0.15 + rng.NextDouble() * 0.2) * (rng.Next(2) == 0 ? 1 : -1) + span / 2.0;
        double phase = rng.NextDouble() * 10;
        for (int t = 0; t < length && theme != CityTheme.Atlantis; t++)
        {
            double centre = riverPos + 6 * Math.Sin(t * 0.07 + phase) + 2.5 * Math.Sin(t * 0.19 + phase * 2);
            for (int k = -2; k <= 1; k++)
            {
                int c = (int)Math.Round(centre) + k;
                if (vertical) Set(map, c, t, CityTile.Water); else Set(map, t, c, CityTile.Water);
            }
        }

        // Lake in a random district that isn't the starting one.
        int lakeDistrict;
        do { lakeDistrict = rng.Next(map.Districts.Count); } while (lakeDistrict == map.StartDistrict && map.Districts.Count > 1);
        CityRect la = map.Districts[lakeDistrict].Area;
        double lx = la.X + la.W * (0.3 + rng.NextDouble() * 0.4), ly = la.Y + la.H * (0.3 + rng.NextDouble() * 0.4);
        double rx = 4 + rng.NextDouble() * 3, ry = 3 + rng.NextDouble() * 3;
        for (int y = (int)(ly - ry - 1); y <= ly + ry + 1; y++)
            for (int x = (int)(lx - rx - 1); x <= lx + rx + 1; x++)
            {
                double ex = (x + 0.5 - lx) / rx, ey = (y + 0.5 - ly) / ry;
                if (ex * ex + ey * ey <= 1.0) Set(map, x, y, CityTile.Water);
            }

        // Roads: a loose grid, 2 tiles wide. Roads cross the river on bridges but stop at the lake.
        var roadXs = RoadLines(w, rng);
        var roadYs = RoadLines(h, rng);
        foreach (int rxl in roadXs)
            for (int y = 0; y < h; y++)
                for (int k = 0; k < 2; k++) PlaceRoad(map, rxl + k, y, lx, ly, rx, ry);
        foreach (int ryl in roadYs)
            for (int x = 0; x < w; x++)
                for (int k = 0; k < 2; k++) PlaceRoad(map, x, ryl + k, lx, ly, rx, ry);

        if (theme == CityTheme.Atlantis) AddAtlantisRings(map);
        if (theme == CityTheme.Camelot) AddCastle(map);

        // Sidewalks next to roads.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (map.Get(x, y) != CityTile.Grass) continue;
                if (map.IsRoad(x + 1, y) || map.IsRoad(x - 1, y) || map.IsRoad(x, y + 1) || map.IsRoad(x, y - 1))
                    Set(map, x, y, CityTile.Sidewalk);
            }

        // Blocks between roads: mostly buildings, sometimes a park.
        var colors = new uint[w * h];
        var xs = new List<int>(roadXs) { w + 1 };
        var ys = new List<int>(roadYs) { h + 1 };
        int prevY = -2;
        foreach (int by in ys)
        {
            int prevX = -2;
            foreach (int bx in xs)
            {
                var block = new CityRect(prevX + 3, prevY + 3, bx - prevX - 4, by - prevY - 4); // inside the sidewalks
                if (block.W > 0 && block.H > 0) FillBlock(map, colors, block, pal, rng, theme);
                prevX = bx;
            }
            prevY = by;
        }

        // Colors.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                uint c;
                switch (map.Tiles[i])
                {
                    case CityTile.Road:
                        bool lineX = roadXs.Contains(x) || roadXs.Contains(x - 1);
                        bool lineY = roadYs.Contains(y) || roadYs.Contains(y - 1);
                        // Dashed centre lines, left out at crossings.
                        bool dash = (lineX ^ lineY) && ((lineX && roadXs.Contains(x - 1) && y % 4 < 2) || (lineY && roadYs.Contains(y - 1) && x % 4 < 2));
                        c = dash ? Mix(pal.Road, pal.RoadLine, 0.35) : pal.Road;
                        break;
                    case CityTile.Sidewalk: c = pal.Sidewalk; break;
                    case CityTile.Water: c = ((x * 7 + y * 13) % 11 == 0) ? Mix(pal.Water, 0xFFFFFF, 0.25) : pal.Water; break;
                    case CityTile.Building: c = colors[i] != 0 ? colors[i] : CastleStone; break;
                    case CityTile.Park: c = pal.Park; break;
                    case CityTile.Tree: c = pal.Tree; break;
                    default: c = ((x * 31 + y * 17) % 7 == 0) ? Mix(pal.Grass, 0x000000, 0.08) : pal.Grass; break;
                }
                map.Pixels[i] = c;
            }

        PlaceKillSpots(map, rng);
        return map;
    }

    private static List<int> RoadLines(int size, Random rng)
    {
        var lines = new List<int>();
        int p = 3 + rng.Next(4);
        while (p < size - 3)
        {
            lines.Add(p);
            p += 9 + rng.Next(5);
        }
        return lines;
    }

    private static void PlaceRoad(CityMap map, int x, int y, double lx, double ly, double rx, double ry)
    {
        if (!map.InBounds(x, y)) return;
        double ex = (x + 0.5 - lx) / (rx + 1), ey = (y + 0.5 - ly) / (ry + 1);
        if (ex * ex + ey * ey <= 1.0) return; // no roads through the lake
        Set(map, x, y, CityTile.Road);
    }

    private static void FillBlock(CityMap map, uint[] colors, CityRect block, Palette pal, Random rng, CityTheme theme)
    {
        double parkChance = theme == CityTheme.Camelot ? 0.45 : theme == CityTheme.ElDorado ? 0.35 : 0.15;
        double treeChance = theme == CityTheme.ElDorado ? 0.5 : 0.18;
        if (rng.NextDouble() < parkChance)
        {
            for (int y = block.Y; y < block.Y + block.H; y++)
                for (int x = block.X; x < block.X + block.W; x++)
                {
                    if (map.Get(x, y) != CityTile.Grass) continue;
                    Set(map, x, y, rng.NextDouble() < treeChance ? CityTile.Tree : CityTile.Park);
                }
            return;
        }

        // Split the block into lots along its longer side; each lot is one building with a 1-tile gap.
        int y0 = block.Y;
        while (y0 < block.Y + block.H)
        {
            int lotH = Math.Min(3 + rng.Next(4), block.Y + block.H - y0);
            int x0 = block.X;
            while (x0 < block.X + block.W)
            {
                int lotW = Math.Min(3 + rng.Next(4), block.X + block.W - x0);
                uint color = pal.Buildings[rng.Next(pal.Buildings.Length)];
                for (int y = y0; y < y0 + lotH - 1 || (lotH == 1 && y == y0); y++)
                    for (int x = x0; x < x0 + lotW - 1 || (lotW == 1 && x == x0); x++)
                    {
                        if (map.Get(x, y) != CityTile.Grass) continue;
                        Set(map, x, y, CityTile.Building);
                        // Roof edge a little darker, so buildings read as boxes.
                        bool edge = x == x0 || y == y0 + lotH - 2;
                        colors[y * map.Width + x] = edge ? Mix(color, 0x000000, 0.18) : color;
                    }
                x0 += lotW;
            }
            y0 += lotH;
        }
    }

    internal static void SetupDistricts(CityMap map, Random rng, int districtsX, int districtsY, int districtSize)
    {
        // Districts: a grid, named at random. The middle one is where the player starts.
        var names = new List<string>(DistrictNames);
        Shuffle(names, rng);
        map.Districts.Clear();
        for (int dy = 0; dy < districtsY; dy++)
            for (int dx = 0; dx < districtsX; dx++)
            {
                map.Districts.Add(new CityDistrictInfo
                {
                    Name = names[(dy * districtsX + dx) % names.Count],
                    Area = new CityRect(dx * districtSize, dy * districtSize, districtSize, districtSize)
                });
            }
        map.StartDistrict = (districtsY / 2) * districtsX + districtsX / 2;
    }

    // Atlantis: three rings of canals around the middle, with the sea beyond (roads cross on bridges).
    private static void AddAtlantisRings(CityMap map)
    {
        double cx = map.Width / 2.0, cy = map.Height / 2.0;
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                double d = Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy));
                bool ring = (d >= 8 && d < 11) || (d >= 19 && d < 22) || (d >= 32 && d < 35);
                if (d >= 50) Set(map, x, y, CityTile.Water);
                else if (ring && !map.IsRoad(x, y)) Set(map, x, y, CityTile.Water);
            }
    }

    // Camelot: square castle walls in the middle with gates where roads pass, and a keep inside.
    private static void AddCastle(CityMap map)
    {
        int cx = map.Width / 2, cy = map.Height / 2;
        const int outer = 12, inner = 10, keep = 3;
        for (int y = cy - outer; y < cy + outer; y++)
            for (int x = cx - outer; x < cx + outer; x++)
            {
                int dx = Math.Abs(x - cx + (x < cx ? 0 : 1)), dy = Math.Abs(y - cy + (y < cy ? 0 : 1));
                int m = Math.Max(dx, dy);
                bool wall = m > inner && m <= outer;
                bool keepTile = m <= keep;
                if ((wall || keepTile) && !map.IsRoad(x, y)) Set(map, x, y, CityTile.Building);
                else if (!wall && !keepTile && map.Get(x, y) == CityTile.Grass) Set(map, x, y, CityTile.Park);
            }
    }

    internal static void PlaceKillSpots(CityMap map, Random rng)
    {
        for (int d = 0; d < map.Districts.Count; d++)
        {
            CityRect a = map.Districts[d].Area;
            var placed = new List<(float, float)>();
            TryPlace(map, rng, d, a, KillPigeon, placed, (x, y) => map.Get(x, y) == CityTile.Building && NextTo(map, x, y, CityTile.Sidewalk));
            TryPlace(map, rng, d, a, KillPigeon, placed, (x, y) => map.Get(x, y) == CityTile.Building && NextTo(map, x, y, CityTile.Sidewalk));
            TryPlace(map, rng, d, a, KillTrashCan, placed, (x, y) => map.Get(x, y) == CityTile.Sidewalk);
            TryPlace(map, rng, d, a, KillManhole, placed, (x, y) => map.IsRoad(x, y) && !IsCrossing(map, x, y));
            TryPlace(map, rng, d, a, KillWater, placed, (x, y) => map.Get(x, y) == CityTile.Water && (NextTo(map, x, y, CityTile.Sidewalk) || NextTo(map, x, y, CityTile.Grass) || NextTo(map, x, y, CityTile.Park)));
            // Cars drive along a straight stretch of a left-right road.
            TryPlace(map, rng, d, a, KillVehicle, placed, (x, y) =>
            {
                for (int k = -4; k <= 4; k++) if (!map.IsRoad(x + k, y) || !map.IsRoad(x + k, y + 1)) return false;
                return !map.IsRoad(x, y - 1) && !map.IsRoad(x, y + 2);
            }, offsetY: 1f);
        }
    }

    private static void TryPlace(CityMap map, Random rng, int district, CityRect a, int type, List<(float, float)> placed,
        Func<int, int, bool> ok, float offsetY = 0.5f)
    {
        for (int attempt = 0; attempt < 300; attempt++)
        {
            int x = a.X + 3 + rng.Next(Math.Max(1, a.W - 6));
            int y = a.Y + 3 + rng.Next(Math.Max(1, a.H - 6));
            if (!ok(x, y)) continue;
            float fx = x + 0.5f, fy = y + offsetY;
            bool tooClose = false;
            foreach (var p in placed)
                if ((p.Item1 - fx) * (p.Item1 - fx) + (p.Item2 - fy) * (p.Item2 - fy) < 64f) { tooClose = true; break; }
            if (tooClose) continue;
            placed.Add((fx, fy));
            map.KillSpots.Add(new CityKillSpot { Type = type, X = fx, Y = fy, District = district });
            return;
        }
    }

    private static bool NextTo(CityMap map, int x, int y, CityTile tile) =>
        map.Get(x + 1, y) == tile || map.Get(x - 1, y) == tile || map.Get(x, y + 1) == tile || map.Get(x, y - 1) == tile;

    private static bool IsCrossing(CityMap map, int x, int y) =>
        (map.IsRoad(x + 2, y) || map.IsRoad(x - 2, y)) && (map.IsRoad(x, y + 2) || map.IsRoad(x, y - 2));

    private static void Set(CityMap map, int x, int y, CityTile tile)
    {
        if (map.InBounds(x, y)) map.Tiles[y * map.Width + x] = tile;
    }

    internal static uint Mix(uint a, uint b, double t)
    {
        uint Ch(uint c, int s) => (c >> s) & 0xFF;
        uint M(int s) => (uint)Math.Round(Ch(a, s) + (Ch(b, s) - (double)Ch(a, s)) * t) & 0xFF;
        return (M(16) << 16) | (M(8) << 8) | M(0);
    }

    private static void Shuffle<T>(List<T> list, Random rng)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}
