using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Turns real streets from OpenStreetMap into the game's pixel city: roads, buildings, water and parks
// around a point, squashed into the same tile grid and districts as the made-up cities.
// Map data © OpenStreetMap contributors, available under the Open Database License (ODbL)
// (the New York neighborhoods were baked from Overture Maps, which is built from OpenStreetMap):
// the game must show that credit wherever these maps appear.
// Plain C# with no Unity types, so it can be tested outside the editor.
public static class OsmCityBuilder
{
    public const int MapTiles = 96;          // the area downloaded: 1440 m (shrunk in the game, see WorldScale)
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
        return "[out:json][timeout:90];(" +
               $"way[\"highway\"~\"^(motorway|trunk|primary|secondary|tertiary|unclassified|residential|living_street|pedestrian|motorway_link|trunk_link|primary_link|secondary_link|tertiary_link)$\"]({bbox});" +
               $"way[\"building\"]({bbox});" +
               $"way[\"natural\"=\"water\"]({bbox});" +
               $"way[\"waterway\"~\"^(river|canal)$\"]({bbox});" +
               $"way[\"leisure\"~\"^(park|garden|pitch)$\"]({bbox});" +
               $"way[\"landuse\"~\"^(grass|forest|meadow|recreation_ground|village_green)$\"]({bbox});" +
               ");out tags geom;" + WaterEdgeQueryPart(bbox) + RelationQueryPart(bbox);
    }

    // Big buildings with courtyards (town halls, palaces, museums) and some parks are made of several
    // outlines in OpenStreetMap. This asks for those, with the outline of each part.
    public static string RelationQuery(double lat, double lon)
    {
        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        string bbox = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6},{2:F6},{3:F6}", s, w, n, e);
        return "[out:json][timeout:90];" + RelationQueryPart(bbox);
    }

    private static string RelationQueryPart(string bbox) =>
        $"(relation[\"building\"]({bbox});relation[\"leisure\"~\"^(park|garden)$\"]({bbox}););out body geom;";

    // Wide rivers, bays and the sea are not single shapes in OpenStreetMap: rivers are made of many
    // bank lines, and the sea is only a coastline. This asks for those lines so the water can be filled in.
    public static string WaterEdgeQuery(double lat, double lon)
    {
        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        string bbox = string.Format(CultureInfo.InvariantCulture, "{0:F6},{1:F6},{2:F6},{3:F6}", s, w, n, e);
        return "[out:json][timeout:90];" + WaterEdgeQueryPart(bbox);
    }

    private static string WaterEdgeQueryPart(string bbox) =>
        $"(relation[\"natural\"=\"water\"]({bbox});relation[\"waterway\"=\"riverbank\"]({bbox});)->.lakes;" +
        $"(way(r.lakes)({bbox});way[\"natural\"=\"coastline\"]({bbox}););out tags geom;";

    // Builds the city from an Overpass API answer. Returns null if the answer has nothing usable.
    public static CityMap Build(string overpassJson, double lat, double lon, string cityName, int seed)
    {
        OsmGeometry geometry = Parse(overpassJson, lat, lon, cityName);
        return geometry == null ? null : BuildFromGeometry(geometry, seed);
    }

    // Reads the Overpass API answer into shapes in meters. Returns null if it has no streets or buildings.
    public static OsmGeometry Parse(string overpassJson, double lat, double lon, string cityName)
    {
        if (!(MiniJson.Parse(overpassJson) is Dictionary<string, object> root)) return null;
        if (!root.TryGetValue("elements", out object elementsObj) || !(elementsObj is List<object> elements)) return null;

        BoundingBox(lat, lon, out double s, out double w, out double n, out double e);
        double size = MapTiles * MetersPerTile;
        var g = new OsmGeometry { Name = cityName, SizeMeters = size };
        bool anyStreets = false;

        foreach (object o in elements)
        {
            if (!(o is Dictionary<string, object> el)) continue;
            var tags = el.TryGetValue("tags", out object t) ? t as Dictionary<string, object> : null;

            // A building or park made of several outlines: keep each outer outline (courtyards get filled in).
            if (el.TryGetValue("members", out object membersObj) && membersObj is List<object> members)
            {
                if (tags == null) continue;
                OsmShapeKind kind = tags.ContainsKey("building") ? OsmShapeKind.Building : OsmShapeKind.Park;
                foreach (object mo in members)
                {
                    if (!(mo is Dictionary<string, object> member)) continue;
                    if (!member.TryGetValue("role", out object role) || (role as string) != "outer") continue;
                    if (!member.TryGetValue("geometry", out object mg) || !(mg is List<object> memberGeom)) continue;
                    var outline = ToMeters(memberGeom, s, w, n, e, size);
                    if (outline.Count < 3) continue;
                    g.Shapes.Add(new OsmShape { Kind = kind, Points = outline });
                    if (kind == OsmShapeKind.Building) anyStreets = true;
                }
                continue;
            }

            if (!el.TryGetValue("geometry", out object geomObj) || !(geomObj is List<object> geom)) continue;
            var points = ToMeters(geom, s, w, n, e, size);
            if (points.Count < 2) continue;

            var shape = new OsmShape { Points = points };
            if (tags == null || tags.Count == 0)
            {
                // Lines with no tags are the edges of a lake or river shape.
                shape.Kind = OsmShapeKind.WaterEdge;
            }
            else if (tags.TryGetValue("natural", out object nat) && (nat as string) == "coastline")
            {
                shape.Kind = OsmShapeKind.Coastline;
            }
            else if (tags.TryGetValue("highway", out object hw))
            {
                string highway = hw as string;
                float width = RoadMeters(highway);
                if (width <= 0) continue;
                shape.Kind = highway == "pedestrian" ? OsmShapeKind.Footway : OsmShapeKind.Road;
                shape.Width = width;
                anyStreets = true;
            }
            else if (tags.ContainsKey("building"))
            {
                shape.Kind = OsmShapeKind.Building;
                anyStreets = true;
            }
            else if (tags.TryGetValue("waterway", out object ww))
            {
                bool river = (ww as string) == "river";
                shape.Kind = river ? OsmShapeKind.River : OsmShapeKind.Canal;
                shape.Width = river ? 30 : 12;
            }
            else if (nat as string == "water") shape.Kind = OsmShapeKind.Water;
            else shape.Kind = OsmShapeKind.Park;
            g.Shapes.Add(shape);
        }

        if (!anyStreets) return null;

        // Keep only what is on the map (plus a small margin).
        var clipped = new List<OsmShape>(g.Shapes.Count);
        foreach (OsmShape shape in g.Shapes)
        {
            if (shape.IsLine)
            {
                foreach (var part in OsmGeometry.ClipLine(shape.Points, -40, size + 40))
                    clipped.Add(new OsmShape { Kind = shape.Kind, Width = shape.Width, Points = part });
            }
            else
            {
                var poly = OsmGeometry.ClipPolygon(shape.Points, -40, size + 40);
                if (poly.Count >= 3) clipped.Add(new OsmShape { Kind = shape.Kind, Points = poly });
            }
        }
        g.Shapes.Clear();
        g.Shapes.AddRange(clipped);
        return g;
    }

    private static List<(double, double)> ToMeters(List<object> geom, double s, double w, double n, double e, double size)
    {
        var points = new List<(double, double)>(geom.Count);
        foreach (object p in geom)
        {
            if (!(p is Dictionary<string, object> pt)) continue;
            if (!(pt.TryGetValue("lat", out object la) && la is double plat)) continue;
            if (!(pt.TryGetValue("lon", out object lo) && lo is double plon)) continue;
            points.Add(((plon - w) / (e - w) * size, (plat - s) / (n - s) * size));
        }
        return points;
    }

    // The overview map (15 m per tile) for real streets.
    public static CityMap BuildFromGeometry(OsmGeometry geometry, int seed)
    {
        // The game world is a shrunken copy of the real one: narrower streets and blocks closer together.
        if (WorldScale != 1.0 && geometry.Scale == 1.0) geometry = geometry.Scaled(WorldScale);
        int size = Math.Max(CityMapGenerator.DistrictTiles, (int)Math.Round(geometry.SizeMeters / MetersPerTile));
        var tiles = new CityTile[size * size];
        Rasterize(geometry, tiles, null, size, MetersPerTile, streetLevel: false);

        // Trees dotted around the parks.
        var rng = new Random(seed);
        for (int i = 0; i < tiles.Length; i++)
            if (tiles[i] == CityTile.Park && rng.NextDouble() < 0.15) tiles[i] = CityTile.Tree;

        CityMap map = FromTiles(geometry.Name, size, size, tiles, seed);
        map.FromOpenStreetMap = true;
        map.Geometry = geometry;
        return map;
    }

    // Draws the shapes into a tile grid of `size` x `size` tiles of `metersPerTile` each.
    // On the overview map roads are one or two tiles wide; at street level they get their real width,
    // pedestrian streets become paving (Sidewalk) and every building gets its own number in buildingIds.
    public static void Rasterize(OsmGeometry g, CityTile[] tiles, int[] buildingIds, int size, double metersPerTile, bool streetLevel)
    {
        var parks = new List<List<(double, double)>>();
        var waterAreas = new List<List<(double, double)>>();
        var rivers = new List<(List<(double, double)>, int)>();
        var buildings = new List<List<(double, double)>>();
        var roads = new List<(List<(double, double)>, int, CityTile)>();
        var waterEdges = new List<List<(double, double)>>();
        var coastlines = new List<List<(double, double)>>();

        foreach (OsmShape shape in g.Shapes)
        {
            var pts = new List<(double, double)>(shape.Points.Count);
            foreach (var (x, y) in shape.Points) pts.Add((x / metersPerTile, y / metersPerTile));
            int width = Math.Max(1, (int)Math.Round(shape.Width / metersPerTile));
            switch (shape.Kind)
            {
                case OsmShapeKind.Road:
                    roads.Add((pts, streetLevel ? (int)Math.Round(Math.Max(MinStreetMeters, width * StreetNarrowing)) : (shape.Width >= 12 ? 2 : 1), CityTile.Road));
                    break;
                case OsmShapeKind.Footway:
                    roads.Add((pts, streetLevel ? width : 1, streetLevel ? CityTile.Sidewalk : CityTile.Road));
                    break;
                case OsmShapeKind.River:
                    rivers.Add((pts, streetLevel ? width : 6));
                    break;
                case OsmShapeKind.Canal:
                    rivers.Add((pts, streetLevel ? width : 3));
                    break;
                case OsmShapeKind.WaterEdge: waterEdges.Add(pts); break;
                case OsmShapeKind.Coastline: coastlines.Add(pts); waterEdges.Add(pts); break;
                case OsmShapeKind.Building: buildings.Add(pts); break;
                case OsmShapeKind.Park: parks.Add(pts); break;
                case OsmShapeKind.Water: waterAreas.Add(pts); break;
            }
        }

        // Drawn from the bottom layer up: parks, water, buildings, then roads on top (bridges included).
        foreach (var poly in parks) FillPolygon(tiles, size, poly, CityTile.Park);
        if (waterEdges.Count > 0)
            FillOpenWater(tiles, size, waterEdges, coastlines, rivers, buildings, streetLevel ? 3.0 : 1.5);
        foreach (var poly in waterAreas) FillPolygon(tiles, size, poly, CityTile.Water);
        foreach (var (line, width) in rivers) DrawLine(tiles, size, line, width, CityTile.Water);
        for (int b = 0; b < buildings.Count; b++)
            FillPolygon(tiles, size, buildings[b], CityTile.Building, buildingIds, b + 1);
        // Paving first, so a road crossing a square stays a road.
        foreach (var (line, width, tile) in roads) if (tile != CityTile.Road) DrawLine(tiles, size, line, width, tile);
        foreach (var (line, width, tile) in roads) if (tile == CityTile.Road) DrawLine(tiles, size, line, width, tile);
        if (buildingIds != null)
            for (int i = 0; i < tiles.Length; i++)
                if (tiles[i] != CityTile.Building) buildingIds[i] = 0;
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

        CityMapGenerator.SetupDistricts(map, rng, width / CityMapGenerator.DistrictTiles, height / CityMapGenerator.DistrictTiles, CityMapGenerator.DistrictTiles);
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
    private static void FillPolygon(CityTile[] tiles, int size, List<(double x, double y)> poly, CityTile tile,
        int[] ids = null, int id = 0)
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
                for (int x = xa; x <= xb; x++)
                {
                    tiles[y * size + x] = tile;
                    if (ids != null) ids[y * size + x] = id;
                }
            }
            // Small buildings narrower than a tile still show up as one tile.
            if (tile == CityTile.Building && xs.Count >= 2 && Math.Floor(xs[0] - 0.5) == Math.Floor(xs[xs.Count - 1] - 0.5))
            {
                int x = (int)Math.Floor((xs[0] + xs[xs.Count - 1]) / 2);
                if (x >= 0 && x < size)
                {
                    tiles[y * size + x] = tile;
                    if (ids != null) ids[y * size + x] = id;
                }
            }
        }
    }

    // Fills wide water that has only edge lines: the areas fenced in by those edges that a river runs
    // through, or that lie on the sea side of a coastline (OpenStreetMap keeps the sea on the right).
    // An area full of buildings is land, so it is skipped: that keeps a gap in the edges from
    // flooding the whole city.
    private static void FillOpenWater(CityTile[] tiles, int size, List<List<(double x, double y)>> edges,
        List<List<(double x, double y)>> coastlines, List<(List<(double, double)> line, int width)> rivers,
        List<List<(double, double)>> buildings, double seedOffset)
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
                // Right of the direction of travel, a little out from the middle of the segment.
                seeds.Add(((a.x + b.x) / 2 + (b.y - a.y) / len * seedOffset, (a.y + b.y) / 2 - (b.x - a.x) / len * seedOffset));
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

    // How wide each kind of street is, in meters. Service roads (parking lots, alleys) are left out
    // so the map is not covered in tarmac.
    // Real cities are shrunk to this size for the game (1440 m of city become 960 m, 4 x 4 districts),
    // so streets are narrower and everything is closer together. Roads keep at least MinStreetMeters.
    public static double WorldScale = 2.0 / 3.0;
    public static float StreetNarrowing = 1f;
    public static float MinStreetMeters = 4f;

    private static float RoadMeters(string highway)
    {
        switch (highway)
        {
            case "motorway": return 18;
            case "trunk": return 16;
            case "primary": return 14;
            case "secondary": return 12;
            case "tertiary": return 10;
            case "living_street": return 6;
            case "pedestrian": return 6;
            case "service": case null: return 0;
            default: return 8; // residential, unclassified and the links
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
