using System;
using System.Collections.Generic;

// Paints the minimap and the big map from the street map, 2 meters per pixel.
// Districts you've unlocked are drawn in full. Locked ones aren't shown: only faint outlines of their
// streets and buildings, fading out with distance from the unlocked area, so you can tell more city is out there.
// Plain C# with no Unity types, so it can be tested and previewed outside the editor.
public class MapImage
{
    public int Size;          // pixels per side
    public uint[] Color;      // 0xRRGGBB per pixel, as if everything were unlocked
    public byte[] Kind;       // what's there: ground, road, building or water (for outlines)
    public short[] District;  // district per pixel, -1 outside
}

public static class MapPainter
{
    public const int MetersPerPixel = 2;
    public static float FadeMeters = 260f;       // locked outlines fade out over this distance
    public const uint Background = 0x15171D;
    private const uint OutlineColor = 0x8E97AB;

    private const byte Ground = 0, Road = 1, Building = 2, Water = 3;

    // The map's colors (0xRRGGBB). Each city after Takeover can have its own (GamePrestige's palettes).
    public static uint RoadColor = 0x55585F, SidewalkColor = 0xC9C5BB, PlazaColor = 0xD4C6A6, WaterColor = 0x4A86D0,
                       ParkColor = 0x5E9E4C, SandColor = 0xE2CE96, GroundColor = 0x80B066, BuildingTint = 0xB9AE9C;

    // Back to the first city's colors.
    public static void UseFirstColors()
    {
        RoadColor = 0x55585F; SidewalkColor = 0xC9C5BB; PlazaColor = 0xD4C6A6; WaterColor = 0x4A86D0;
        ParkColor = 0x5E9E4C; SandColor = 0xE2CE96; GroundColor = 0x80B066; BuildingTint = 0xB9AE9C;
    }

    public static MapImage Paint(StreetMap s)
    {
        int n = s.Size / MetersPerPixel;
        var img = new MapImage { Size = n, Color = new uint[n * n], Kind = new byte[n * n], District = new short[n * n] };
        for (int py = 0; py < n; py++)
            for (int px = 0; px < n; px++)
            {
                int x = px * MetersPerPixel + 1, y = py * MetersPerPixel + 1, i = py * n + px;
                StreetTile t = s.Get(x, y);
                uint c;
                byte kind;
                switch (t)
                {
                    case StreetTile.Road:
                    case StreetTile.MarkH:
                    case StreetTile.MarkV: c = RoadColor; kind = Road; break;
                    case StreetTile.Sidewalk: c = SidewalkColor; kind = Ground; break;
                    case StreetTile.Plaza: c = PlazaColor; kind = Ground; break;
                    case StreetTile.Water: c = WaterColor; kind = Water; break;
                    case StreetTile.Park: c = ParkColor; kind = Ground; break;
                    case StreetTile.Sand: c = SandColor; kind = Ground; break;
                    case StreetTile.Building:
                        c = CityMapGenerator.Mix(s.BuildingColor[Math.Min(s.Id(x, y), s.BuildingColor.Count - 1)], BuildingTint, 0.55);
                        kind = Building;
                        break;
                    default: c = GroundColor; kind = Ground; break;
                }
                img.Color[i] = c;
                img.Kind[i] = kind;
                img.District[i] = (short)s.DistrictAt(x, y);
            }

        // Darker edges around buildings so blocks read clearly.
        var edged = (uint[])img.Color.Clone();
        for (int py = 0; py < n; py++)
            for (int px = 0; px < n; px++)
            {
                int i = py * n + px;
                if (img.Kind[i] == Building && IsEdge(img, px, py)) edged[i] = CityMapGenerator.Mix(img.Color[i], 0x000000, 0.35);
            }
        img.Color = edged;
        return img;
    }

    private static bool IsEdge(MapImage img, int px, int py)
    {
        int n = img.Size;
        byte k = img.Kind[py * n + px];
        return (px > 0 && img.Kind[py * n + px - 1] != k) || (px < n - 1 && img.Kind[py * n + px + 1] != k) ||
               (py > 0 && img.Kind[(py - 1) * n + px] != k) || (py < n - 1 && img.Kind[(py + 1) * n + px] != k);
    }

    // The same color in gray (emptied districts are all gray), a little darker.
    public static uint Gray(uint c)
    {
        double lum = 0.3 * ((c >> 16) & 0xFF) + 0.59 * ((c >> 8) & 0xFF) + 0.11 * (c & 0xFF);
        uint g = (uint)Math.Min(255.0, lum * 0.85);
        return (c & 0xFF000000u) | (g << 16) | (g << 8) | g;
    }

    // Draws the map as the player knows it into output (0xAARRGGBB per pixel).
    // unlocked/ghost: per district. Emptied districts (ghost towns) are drawn in gray.
    public static void Compose(MapImage img, StreetMap s, IList<bool> unlocked, IList<bool> ghost, uint[] output)
    {
        int n = img.Size;
        var districts = s.Overview.Districts;
        var open = new List<(float x0, float y0, float x1, float y1)>();
        for (int d = 0; d < districts.Count && d < unlocked.Count; d++)
        {
            if (!unlocked[d]) continue;
            CityRect a = districts[d].Area;
            float k = StreetMap.MetersPerMapTile;
            open.Add((a.X * k, a.Y * k, (a.X + a.W) * k, (a.Y + a.H) * k));
        }

        // How far each 8 x 8 pixel block is from the unlocked area, in meters.
        const int block = 8;
        int nb = (n + block - 1) / block;
        var fade = new float[nb * nb];
        for (int by = 0; by < nb; by++)
            for (int bx = 0; bx < nb; bx++)
            {
                float mx = (bx * block + block * 0.5f) * MetersPerPixel, my = (by * block + block * 0.5f) * MetersPerPixel;
                float best = float.MaxValue;
                foreach (var r in open)
                {
                    float dx = Math.Max(0f, Math.Max(r.x0 - mx, mx - r.x1));
                    float dy = Math.Max(0f, Math.Max(r.y0 - my, my - r.y1));
                    best = Math.Min(best, (float)Math.Sqrt(dx * dx + dy * dy));
                }
                // Nothing open yet (before the first pigeon): every street shows faintly, to pick a spot.
                fade[by * nb + bx] = open.Count == 0 ? 1.35f : Math.Max(0f, 1f - best / FadeMeters);
            }

        for (int py = 0; py < n; py++)
            for (int px = 0; px < n; px++)
            {
                int i = py * n + px;
                int d = img.District[i];
                bool known = d >= 0 && d < unlocked.Count && unlocked[d];
                uint c;
                if (px == 0 || py == 0 || px == n - 1 || py == n - 1) c = Background;
                else if (known)
                {
                    c = img.Color[i];
                    if (d < ghost.Count && ghost[d]) c = Gray(c);
                    // A light line where the unlocked area ends.
                    if (Neighbor(img, px, py, unlocked) ) c = CityMapGenerator.Mix(c, 0xFFFFFF, 0.45);
                }
                else
                {
                    float f = fade[(py / block) * nb + px / block];
                    c = Background;
                    if (f > 0f && img.Kind[i] != Ground && IsEdge(img, px, py))
                        c = CityMapGenerator.Mix(Background, OutlineColor, 0.65 * f);
                }
                output[i] = 0xFF000000u | c;
            }
    }

    // True on the edge of the unlocked area (next to a locked or outside pixel).
    private static bool Neighbor(MapImage img, int px, int py, IList<bool> unlocked)
    {
        int n = img.Size;
        bool Locked(int x, int y)
        {
            int d = img.District[y * n + x];
            return d < 0 || d >= unlocked.Count || !unlocked[d];
        }
        return Locked(px - 1, py) || Locked(px + 1, py) || Locked(px, py - 1) || Locked(px, py + 1);
    }
}
