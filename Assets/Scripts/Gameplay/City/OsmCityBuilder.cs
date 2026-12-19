using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Turns real streets from OpenStreetMap into the game's pixel city: roads, buildings, water and parks
// around a point, squashed into the same tile grid and districts as the made-up cities.
// Map data © OpenStreetMap contributors, available under the Open Database License (ODbL):
// the game must show that credit wherever these maps appear.
// Plain C# with no Unity types, so it can be tested outside the editor.
public static class OsmCityBuilder
{
    public const int MapTiles = 96;          // 3 x 3 districts of 32 tiles
    public const double MetersPerTile = 15;  // so the map covers about 1.4 km x 1.4 km

    // The area to ask OpenStreetMap for: south, west, north, east.
    public static void BoundingBox(double lat, double lon, out double s, out double w, out double n, out double e)
    {
        double half = MapTiles * MetersPerTile / 2.0;
        double dLat = half / 111320.0;
        double dLon = half / (111320.0 * Math.Cos(lat * Math.PI / 180.0));
        s = lat - dLat; n = lat + dLat; w = lon - dLon; e = lon + dLon;
    }

    // The Overpass API query for roads, buildings, water and parks in that area.
    public static string OverpassQuery(double lat, double lon)
    {
        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        string bbox = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6},{2:F6},{3:F6}", s, w, n, e);
        return "[out:json][timeout:25];(" +
               $"way[\"highway\"~\"^(motorway|trunk|primary|secondary|tertiary|unclassified|residential|living_street|pedestrian|motorway_link|trunk_link|primary_link|secondary_link|tertiary_link)$\"]({bbox});" +
               $"way[\"building\"]({bbox});" +
               $"way[\"natural\"=\"water\"]({bbox});" +
               $"way[\"waterway\"~\"^(river|canal)$\"]({bbox});" +
               $"way[\"leisure\"~\"^(park|garden|pitch)$\"]({bbox});" +
               $"way[\"landuse\"~\"^(grass|forest|meadow|recreation_ground|village_green)$\"]({bbox});" +
               ");out tags geom;" + WaterEdgeQueryPart(bbox);
    }

    // Wide rivers, bays and the sea are not single shapes in OpenStreetMap: rivers are made of many
    // bank lines, and the sea is only a coastline. This asks for those lines so the water can be filled in.
    public static string WaterEdgeQuery(double lat, double lon)
    {
        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        string bbox = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6},{2:F6},{3:F6}", s, w, n, e);
        return "[out:json][timeout:25];" + WaterEdgeQueryPart(bbox);
    }

    private static string WaterEdgeQueryPart(string bbox) =>
        $"(relation[\"natural\"=\"water\"]({bbox});relation[\"waterway\"=\"riverbank\"]({bbox});)->.lakes;" +
        $"(way(r.lakes)({bbox});way[\"natural\"=\"coastline\"]({bbox}););out tags geom;";

    // Builds the city from an Overpass API answer. Returns null if the answer has nothing usable.
    public static CityMap Build(string overpassJson, double lat, double lon, string cityName, int seed)
    {
        if (!(MiniJson.Parse(overpassJson) is Dictionary<string, object> root)) return null;
        if (!root.TryGetValue("elements", out object elementsObj) || !(elementsObj is List<object> elements)) return null;

        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        int size = MapTiles;
        var tiles = new CityTile[size * size];

        var parks = new List<List<(double, double)>>();
        var waterAreas = new List<List<(double, double)>>();
        var rivers = new List<(List<(double, double)>, int)>();
        var buildings = new List<List<(double, double)>>();
        var roads = new List<(List<(double, double)>, int)>();
        var waterEdges = new List<List<(double, double)>>();
        var coastlines = new List<List<(double, double)>>();

        foreach (object o in elements)
        {
            if (!(o is Dictionary<string, object> el)) continue;
            if (!el.TryGetValue("geometry", out object geomObj) || !(geomObj is List<object> geom)) continue;
            var tags = el.TryGetValue("tags", out object t) ? t as Dictionary<string, object> : null;

            var points = new List<(double, double)>(geom.Count);
            foreach (object p in geom)
            {
                if (!(p is Dictionary<string, object> pt)) continue;
                if (!(pt.TryGetValue("lat", out object la) && la is double plat)) continue;
                if (!(pt.TryGetValue("lon", out object lo) && lo is double plon)) continue;
                points.Add(((plon - w) / (e - w) * size, (plat - s) / (n - s) * size));
            }
            if (points.Count < 2) continue;

            // Lines with no tags are the edges of a lake or river shape.
            if (tags == null || tags.Count == 0) { waterEdges.Add(points); continue; }

            if (tags.TryGetValue("natural", out object nat) && (nat as string) == "coastline")
            {
                coastlines.Add(points);
                waterEdges.Add(points);
            }
            else if (tags.TryGetValue("highway", out object hw))
            {
                int roadWidth = RoadWidth(hw as string);
                if (roadWidth > 0) roads.Add((points, roadWidth));
            }
            else if (tags.ContainsKey("building")) buildings.Add(points);
            else if (tags.TryGetValue("waterway", out object ww)) rivers.Add((points, (ww as string) == "river" ? 6 : 3));
            else if (nat as string == "water") waterAreas.Add(points);
            else parks.Add(points);
        }

        if (roads.Count == 0 && buildings.Count == 0) return null;

        // Drawn from the bottom layer up: parks, water, buildings, then roads on top (bridges included).
        foreach (var poly in parks) FillPolygon(tiles, size, poly, CityTile.Park);
        if (waterEdges.Count > 0) FillOpenWater(tiles, size, waterEdges, coastlines, rivers, buildings);
        foreach (var poly in waterAreas) FillPolygon(tiles, size, poly, CityTile.Water);
        foreach (var (line, width) in rivers) DrawLine(tiles, size, line, width, CityTile.Water);
        foreach (var poly in buildings) FillPolygon(tiles, size, poly, CityTile.Building);
        foreach (var (line, width) in roads) DrawLine(tiles, size, line, width, CityTile.Road);

        // Trees dotted around the parks.
        var rng = new Random(seed);
        for (int i = 0; i < tiles.Length; i++)
            if (tiles[i] == CityTile.Park && rng.NextDouble() < 0.15) tiles[i] = CityTile.Tree;

        CityMap map = FromTiles(cityName, size, size, tiles, seed);
        map.FromOpenStreetMap = true;
        return map;
    }

    // Finishes a city from its tiles: sidewalks, colors, districts and kill spots.
    // Used for live OpenStreetMap cities and for the cities baked into the game.
    public static CityMap FromTiles(string cityName, int width, int height, CityTile[] tiles, int seed)
    {
        var rng = new Random(seed);
        var map = new CityMap
        {
            Width = width,
            Height = height,
            Tiles = tiles,
            Pixels = new uint[width * height],
            CityName = cityName,
            FromOpenStreetMap = true
        };
        CityMapGenerator.Palette pal = CityMapGenerator.Biomes[0];
        map.Biome = pal.Name;

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (map.Get(x, y) != CityTile.Grass) continue;
                if (map.IsRoad(x + 1, y) || map.IsRoad(x - 1, y) || map.IsRoad(x, y + 1) || map.IsRoad(x, y - 1))
                    tiles[y * width + x] = CityTile.Sidewalk;
            }

        // Each connected group of building tiles gets its own color, with a darker edge.
        var buildingColor = new uint[width * height];
        var stack = new Stack<int>();
        for (int start = 0; start < tiles.Length; start++)
        {
            if (tiles[start] != CityTile.Building || buildingColor[start] != 0) continue;
            uint color = pal.Buildings[rng.Next(pal.Buildings.Length)] | 0x01000000;
            stack.Push(start);
            buildingColor[start] = color;
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % width, y = i / width;
                foreach (int nIndex in new[] { x > 0 ? i - 1 : -1, x < width - 1 ? i + 1 : -1, y > 0 ? i - width : -1, y < height - 1 ? i + width : -1 })
                {
                    if (nIndex < 0 || tiles[nIndex] != CityTile.Building || buildingColor[nIndex] != 0) continue;
                    buildingColor[nIndex] = color;
                    stack.Push(nIndex);
                }
            }
        }

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                uint c;
                switch (tiles[i])
                {
                    case CityTile.Road: c = pal.Road; break;
                    case CityTile.Sidewalk: c = pal.Sidewalk; break;
                    case CityTile.Water: c = ((x * 7 + y * 13) % 11 == 0) ? CityMapGenerator.Mix(pal.Water, 0xFFFFFF, 0.25) : pal.Water; break;
                    case CityTile.Building:
                        c = buildingColor[i] & 0xFFFFFF;
                        bool edge = map.Get(x - 1, y) != CityTile.Building || map.Get(x, y + 1) != CityTile.Building;
                        if (edge) c = CityMapGenerator.Mix(c, 0x000000, 0.18);
                        break;
                    case CityTile.Park: c = pal.Park; break;
                    case CityTile.Tree: c = pal.Tree; break;
                    default: c = ((x * 31 + y * 17) % 7 == 0) ? CityMapGenerator.Mix(pal.Grass, 0x000000, 0.08) : pal.Grass; break;
                }
                map.Pixels[i] = c;
            }

        CityMapGenerator.SetupDistricts(map, rng, width / 32, height / 32, 32);
        CityMapGenerator.PlaceKillSpots(map, rng);
        return map;
    }

    #region Baked cities

    // A city saved as text: name, size, then one digit per tile (bottom row first).
    public static string Serialize(CityMap map)
    {
        var sb = new StringBuilder();
        sb.Append(map.CityName).Append('\n');
        sb.Append(map.Width).Append(' ').Append(map.Height).Append('\n');
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                CityTile t = map.Tiles[y * map.Width + x];
                if (t == CityTile.Sidewalk) t = CityTile.Grass; // rebuilt on load
                sb.Append((char)('0' + (int)t));
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public static CityMap Deserialize(string text, int seed)
    {
        string[] lines = text.Replace("\r", "").Split('\n');
        if (lines.Length < 3) return null;
        string[] dims = lines[1].Split(' ');
        if (dims.Length < 2 || !int.TryParse(dims[0], out int width) || !int.TryParse(dims[1], out int height)) return null;
        var tiles = new CityTile[width * height];
        for (int y = 0; y < height && y + 2 < lines.Length; y++)
        {
            string row = lines[y + 2];
            for (int x = 0; x < width && x < row.Length; x++)
            {
                int v = row[x] - '0';
                tiles[y * width + x] = v >= 0 && v <= (int)CityTile.Tree ? (CityTile)v : CityTile.Grass;
            }
        }
        return FromTiles(lines[0], width, height, tiles, seed);
    }

    #endregion

    #region Drawing

    // Fills a closed shape (tile centres inside it), using the even-odd rule.
    private static void FillPolygon(CityTile[] tiles, int size, List<(double x, double y)> poly, CityTile tile)
    {
        if (poly.Count < 3) return;
        double minY = double.MaxValue, maxY = double.MinValue;
        foreach (var p in poly) { minY = Math.Min(minY, p.y); maxY = Math.Max(maxY, p.y); }
        int y0 = Math.Max(0, (int)Math.Floor(minY)), y1 = Math.Min(size - 1, (int)Math.Ceiling(maxY));
        var xs = new List<double>();
        for (int y = y0; y <= y1; y++)
        {
            double cy = y + 0.5;
            xs.Clear();
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > cy) == (b.y > cy)) continue;
                xs.Add(a.x + (cy - a.y) / (b.y - a.y) * (b.x - a.x));
            }
            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                int xa = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5)), xb = Math.Min(size - 1, (int)Math.Floor(xs[k + 1] - 0.5));
                for (int x = xa; x <= xb; x++) tiles[y * size + x] = tile;
            }
            // Small buildings narrower than a tile still show up as one tile.
            if (tile == CityTile.Building && xs.Count >= 2 && Math.Floor(xs[0] - 0.5) == Math.Floor(xs[xs.Count - 1] - 0.5))
            {
                int x = (int)Math.Floor((xs[0] + xs[xs.Count - 1]) / 2);
                if (x >= 0 && x < size) tiles[y * size + x] = tile;
            }
        }
    }

    // Fills wide water that has only edge lines: the areas fenced in by those edges that a river runs
    // through, or that lie on the sea side of a coastline (OpenStreetMap keeps the sea on the right).
    // An area full of buildings is land, so it is skipped: that keeps a gap in the edges from
    // flooding the whole city.
    private static void FillOpenWater(CityTile[] tiles, int size, List<List<(double x, double y)>> edges,
        List<List<(double x, double y)>> coastlines, List<(List<(double, double)> line, int width)> rivers,
        List<List<(double, double)>> buildings)
    {
        var fence = new CityTile[size * size];
        foreach (var line in edges) DrawLine(fence, size, line, 1, CityTile.Water);
        var built = new CityTile[size * size];
        foreach (var poly in buildings) FillPolygon(built, size, poly, CityTile.Building);

        var seeds = new List<(double x, double y)>();
        foreach (var (line, _) in rivers) seeds.AddRange(line);
        foreach (var line in coastlines)
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var a = line[i]; var b = line[i + 1];
                double len = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
                if (len < 1e-6) continue;
                // Right of the direction of travel, 1.5 tiles out from the middle of the segment.
                seeds.Add(((a.x + b.x) / 2 + (b.y - a.y) / len * 1.5, (a.y + b.y) / 2 - (b.x - a.x) / len * 1.5));
            }

        var visited = new bool[size * size];
        var region = new List<int>();
        var queue = new Queue<int>();
        foreach (var (sx, sy) in seeds)
        {
            int x0 = (int)Math.Floor(sx), y0 = (int)Math.Floor(sy);
            if (x0 < 0 || y0 < 0 || x0 >= size || y0 >= size) continue;
            int start = y0 * size + x0;
            if (visited[start] || fence[start] == CityTile.Water) continue;

            region.Clear();
            visited[start] = true;
            queue.Enqueue(start);
            int builtCount = 0;
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                region.Add(i);
                if (built[i] == CityTile.Building) builtCount++;
                int x = i % size, y = i / size;
                if (x > 0) Visit(i - 1); if (x < size - 1) Visit(i + 1);
                if (y > 0) Visit(i - size); if (y < size - 1) Visit(i + size);
            }
            if (region.Count < 4 || builtCount > region.Count * 0.03) continue;

            foreach (int i in region)
            {
                tiles[i] = CityTile.Water;
                int x = i % size, y = i / size;
                // The edge line itself is water too.
                if (x > 0 && fence[i - 1] == CityTile.Water) tiles[i - 1] = CityTile.Water;
                if (x < size - 1 && fence[i + 1] == CityTile.Water) tiles[i + 1] = CityTile.Water;
                if (y > 0 && fence[i - size] == CityTile.Water) tiles[i - size] = CityTile.Water;
                if (y < size - 1 && fence[i + size] == CityTile.Water) tiles[i + size] = CityTile.Water;
            }
        }

        void Visit(int n)
        {
            if (visited[n] || fence[n] == CityTile.Water) return;
            visited[n] = true;
            queue.Enqueue(n);
        }
    }

    // Big roads are two tiles wide, streets one. Service roads (parking lots, alleys) are left out
    // so the map is not covered in tarmac.
    private static int RoadWidth(string highway)
    {
        switch (highway)
        {
            case "motorway": case "trunk": case "primary": case "secondary":
                return 2;
            case "service": case null:
                return 0;
            default:
                return 1;
        }
    }

    // Draws a thick line through the points. A square brush keeps roads connected for walking,
    // and a one tile line never steps diagonally, so walkers can always follow it.
    private static void DrawLine(CityTile[] tiles, int size, List<(double x, double y)> line, int width, CityTile tile)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var a = line[i]; var b = line[i + 1];
            double len = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
            int steps = Math.Max(1, (int)Math.Ceiling(len * 3));
            int lastX = int.MinValue, lastY = int.MinValue;
            for (int k = 0; k <= steps; k++)
            {
                double x = a.x + (b.x - a.x) * k / steps, y = a.y + (b.y - a.y) * k / steps;
                int bx = (int)Math.Floor(x - width / 2.0 + 0.5), by = (int)Math.Floor(y - width / 2.0 + 0.5);
                if (lastX != int.MinValue && bx != lastX && by != lastY)
                    SetTile(tiles, size, bx, lastY, tile);
                lastX = bx; lastY = by;
                for (int dy = 0; dy < width; dy++)
                    for (int dx = 0; dx < width; dx++)
                    {
                        int px = bx + dx, py = by + dy;
                        if (px >= 0 && py >= 0 && px < size && py < size) tiles[py * size + px] = tile;
                    }
            }
        }
    }

    private static void SetTile(CityTile[] tiles, int size, int x, int y, CityTile tile)
    {
        if (x >= 0 && y >= 0 && x < size && y < size) tiles[y * size + x] = tile;
    }

    #endregion
}
