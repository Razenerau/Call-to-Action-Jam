using System;

// Draws the street view as placeholder pixel art, one chunk at a time: 8 pixels per meter,
// buildings seen from the front-top with a wall of windows and doors, sidewalks with slabs and curbs,
// lane lines, waves, brick squares, and the small things (lamps, benches, parked cars...).
// Plain C# with no Unity types: pixels are 0xRRGGBB, bottom row first (like a Unity texture).
public static class StreetPainter
{
    public const int PixelsPerMeter = 8;
    public const int ChunkPixels = StreetMap.ChunkSize * PixelsPerMeter;

    private static readonly uint[] CarColors =
    {
        0xC0392B, 0x2E86C1, 0xF1C40F, 0xECF0F1, 0x2C3E50, 0x27AE60, 0x8E44AD, 0x95A5A6, 0xE67E22
    };

    // Fills `pixels` (ChunkPixels x ChunkPixels) with chunk (cx, cy). With skipCars the parked cars are
    // left out (the street view draws them as objects you can tap, see PaintCarSprite).
    public static void PaintChunk(StreetMap m, int cx, int cy, uint[] pixels, bool skipCars = false)
    {
        int x0 = cx * StreetMap.ChunkSize, y0 = cy * StreetMap.ChunkSize;
        for (int ty = 0; ty < StreetMap.ChunkSize; ty++)
            for (int tx = 0; tx < StreetMap.ChunkSize; tx++)
                PaintTile(m, x0 + tx, y0 + ty, pixels, tx * PixelsPerMeter, ty * PixelsPerMeter);

        // Things from this chunk and its neighbours, so the ones on a border are not cut in half.
        int gx0 = x0 * PixelsPerMeter, gy0 = y0 * PixelsPerMeter;
        for (int ny = cy - 1; ny <= cy + 1; ny++)
            for (int nx = cx - 1; nx <= cx + 1; nx++)
            {
                if (nx < 0 || ny < 0 || nx >= m.Chunks || ny >= m.Chunks) continue;
                var list = m.DecorInChunk[m.ChunkIndex(nx, ny)];
                if (list == null) continue;
                foreach (int i in list)
                    if (!skipCars || m.Decor[i].Type != StreetDecorType.Car) PaintDecor(m.Decor[i], pixels, gx0, gy0);
            }
    }

    #region Ground

    private static void PaintTile(StreetMap m, int x, int y, uint[] px, int ox, int oy)
    {
        StreetTile t = m.Get(x, y);
        StreetPalette pal = m.Palette;
        int P = PixelsPerMeter;

        if (t == StreetTile.Building)
        {
            PaintBuilding(m, x, y, px, ox, oy);
            return;
        }

        bool roadL = StreetMap.IsRoad(m.Get(x - 1, y)), roadR = StreetMap.IsRoad(m.Get(x + 1, y));
        bool roadD = StreetMap.IsRoad(m.Get(x, y - 1)), roadU = StreetMap.IsRoad(m.Get(x, y + 1));
        bool landL = m.Get(x - 1, y) != StreetTile.Water, landR = m.Get(x + 1, y) != StreetTile.Water;
        bool landD = m.Get(x, y - 1) != StreetTile.Water, landU = m.Get(x, y + 1) != StreetTile.Water;
        // Buildings cast a short shadow to the right and down.
        bool shadeL = m.Get(x - 1, y) == StreetTile.Building, shadeU = m.Get(x, y + 1) == StreetTile.Building;

        for (int py = 0; py < P; py++)
            for (int pxl = 0; pxl < P; pxl++)
            {
                int gx = x * P + pxl, gy = y * P + py;
                uint h = Hash(gx, gy, 7);
                uint c;
                switch (t)
                {
                    case StreetTile.Grass:
                    case StreetTile.Park:
                        c = t == StreetTile.Grass ? pal.Grass : pal.Park;
                        if (h % 17 == 0) c = Mix(c, 0x000000, 0.14);
                        else if (h % 23 == 0) c = Mix(c, 0xFFFFFF, 0.12);
                        break;
                    case StreetTile.Road:
                    case StreetTile.MarkH:
                    case StreetTile.MarkV:
                        c = pal.Road;
                        if (h % 9 == 0) c = Mix(c, 0xFFFFFF, 0.06);
                        else if (h % 13 == 0) c = Mix(c, 0x000000, 0.08);
                        if (t == StreetTile.MarkH && (py == 3 || py == 4)) c = 0xE8E4D4;
                        if (t == StreetTile.MarkV && (pxl == 3 || pxl == 4)) c = 0xE8E4D4;
                        break;
                    case StreetTile.Sidewalk:
                        c = pal.Sidewalk;
                        if (gx % 8 == 0 || gy % 8 == 0) c = Mix(c, 0x000000, 0.1);
                        else if (h % 19 == 0) c = Mix(c, 0x000000, 0.05);
                        if ((roadL && pxl == 0) || (roadR && pxl == P - 1) || (roadD && py == 0) || (roadU && py == P - 1))
                            c = Mix(pal.Sidewalk, 0x000000, 0.32);
                        break;
                    case StreetTile.Plaza:
                    {
                        c = pal.Plaza;
                        int row = gy / 4;
                        int offset = (row % 2) * 4;
                        if (gy % 4 == 0 || (gx + offset) % 8 == 0) c = Mix(c, 0x000000, 0.14);
                        else if (h % 11 == 0) c = Mix(c, 0xFFFFFF, 0.08);
                        break;
                    }
                    case StreetTile.Water:
                    {
                        c = pal.Water;
                        int band = gy / 6;
                        int wx = (gx + band * 5 + (int)(Hash(band, 0, 3) % 7)) % 14;
                        if ((gy % 6 == 0 && wx < 3) || (gy % 6 == 1 && wx >= 2 && wx < 4)) c = Mix(c, 0xFFFFFF, 0.28);
                        if ((!landL || pxl > 0) && (!landR || pxl < P - 1) && (!landD || py > 0) && (!landU || py < P - 1)) { }
                        else c = Mix(pal.Water, 0xFFFFFF, 0.55);
                        break;
                    }
                    case StreetTile.Sand:
                        c = pal.Sand;
                        if (h % 13 == 0) c = Mix(c, 0x8A6A3A, 0.25);       // pebbles
                        else if (h % 7 == 0) c = Mix(c, 0xFFFFFF, 0.18);   // shine
                        break;
                    default:
                        c = pal.Grass;
                        break;
                }
                if (t != StreetTile.Water && ((shadeL && pxl < 3) || (shadeU && py >= P - 3)))
                    c = Mix(c, 0x000000, 0.22);
                px[(oy + py) * ChunkPixels + ox + pxl] = c;
            }
    }

    private static void PaintBuilding(StreetMap m, int x, int y, uint[] px, int ox, int oy)
    {
        int P = PixelsPerMeter;
        int id = m.Id(x, y);
        uint roof = id < m.BuildingColor.Count ? m.BuildingColor[id] : 0xA0A0A8;

        // How tall this column of the building is, to decide where the front wall is.
        int down = 0, up = 0;
        while (down < 3 && m.Id(x, y - down - 1) == id) down++;
        while (up < 3 && m.Id(x, y + up + 1) == id) up++;
        int column = Math.Min(4, up + down + 1);
        int wallHeight = column >= 4 ? 3 : Math.Max(1, column - 1);
        bool wall = down < wallHeight && FrontRun(m, x, y - down, id) >= 4;
        int wallRow = down;  // 0 at the bottom of the wall

        bool sameL = m.Id(x - 1, y) == id, sameR = m.Id(x + 1, y) == id, sameU = m.Id(x, y + 1) == id;
        uint facade = Mix(roof, 0xF0E8DC, 0.55);
        uint hid = Hash(id, 0, 11);
        bool flatRoof = hid % 3 == 0;

        for (int py = 0; py < P; py++)
            for (int pxl = 0; pxl < P; pxl++)
            {
                int gx = x * P + pxl, gy = y * P + py;
                uint h = Hash(gx, gy, 5);
                uint c;
                if (wall)
                {
                    c = facade;
                    if (h % 15 == 0) c = Mix(c, 0x000000, 0.05);
                    bool windowColumn = (x + (int)(hid % 2)) % 2 == 0;
                    bool door = wallRow == 0 && sameL && sameR && Hash(x, id, 3) % 6 == 0;
                    if (door)
                    {
                        if (pxl >= 2 && pxl <= 5 && py <= 6) c = (pxl == 5 && py == 3) ? 0xE0C060u : 0x5A3A22u;
                    }
                    else if (windowColumn && (wallRow > 0 || wallHeight == 1))
                    {
                        if (pxl >= 1 && pxl <= 6 && py >= 2 && py <= 6)
                        {
                            bool frame = pxl == 1 || pxl == 6 || py == 2 || py == 6;
                            c = frame ? Mix(facade, 0x000000, 0.35) : (pxl == 2 && py == 5 ? 0xB8D4EEu : 0x5C7FA8u);
                        }
                    }
                    else if (windowColumn && wallRow == 0)
                    {
                        if (pxl >= 1 && pxl <= 6 && py >= 3 && py <= 6)
                            c = (pxl == 1 || pxl == 6 || py == 3 || py == 6) ? Mix(facade, 0x000000, 0.35) : 0x4C6E94;
                    }
                    if (wallRow == 0 && py == 0) c = Mix(facade, 0x000000, 0.4);           // base
                    if (wallRow == wallHeight - 1 && py == P - 1) c = Mix(roof, 0x000000, 0.3); // roof edge
                    if (!sameL && pxl == 0) c = Mix(c, 0x000000, 0.3);
                    if (!sameR && pxl == P - 1) c = Mix(c, 0x000000, 0.3);
                }
                else
                {
                    c = roof;
                    if (flatRoof) { if (h % 7 == 0) c = Mix(c, 0x000000, 0.08); }
                    else if (gy % 4 == 0) c = Mix(c, 0x000000, 0.1);
                    // Vents and skylights break up big roofs.
                    if (sameL && sameR && sameU && down >= wallHeight + 1 && x % 6 == 2 && y % 5 == 3 && Hash(x, y, id) % 3 == 0)
                    {
                        if (pxl >= 1 && pxl <= 6 && py >= 2 && py <= 6) c = Mix(roof, 0xFFFFFF, 0.35);
                        if (pxl >= 1 && pxl <= 6 && py == 1) c = Mix(roof, 0x000000, 0.35);
                        if (pxl == 3 && py == 4) c = Mix(roof, 0x000000, 0.25);
                    }
                    if (down == wallHeight && py == 0) c = Mix(roof, 0xFFFFFF, 0.2);          // ledge above the wall
                    if ((!sameL && pxl == 0) || (!sameR && pxl == P - 1) || (!sameU && py == P - 1) || (down == 0 && py == 0))
                        c = Mix(roof, 0x000000, 0.3);
                }
                px[(oy + py) * ChunkPixels + ox + pxl] = c;
            }
    }

    // How long the stretch of front edge is that (x, baseY) sits on. Short steps of a slanted wall
    // are drawn as roof only, so diagonal buildings don't get a comb of tiny walls.
    private static int FrontRun(StreetMap m, int x, int baseY, int id)
    {
        bool Front(int xx) => m.Id(xx, baseY) == id && m.Id(xx, baseY - 1) != id;
        if (!Front(x)) return 0;
        int run = 1;
        for (int k = 1; k < 4 && Front(x - k); k++) run++;
        for (int k = 1; k < 4 && Front(x + k); k++) run++;
        return run;
    }

    #endregion

    #region Small things

    // A small thing on its own, its middle at pixel (cx, cy) of a ChunkPixels-square picture (for the city's
    // tiles). Shading that falls on nothing is left as ShadeMark.
    public const uint ShadeMark = 0x02000000;
    public static void PaintDecorAt(StreetDecor d, uint[] px, int cx, int cy)
    {
        d.X = cx / (float)PixelsPerMeter;
        d.Y = cy / (float)PixelsPerMeter;
        PaintDecor(d, px, 0, 0);
    }

    private static void PaintDecor(StreetDecor d, uint[] px, int gx0, int gy0)
    {
        int P = PixelsPerMeter;
        int cx = (int)Math.Round(d.X * P), cy = (int)Math.Round(d.Y * P);
        switch (d.Type)
        {
            case StreetDecorType.Tree:
                // The crown is drawn above the people; on the ground only its shadow and trunk.
                Shade(px, gx0, gy0, cx + 3, cy - 4, 15, 0.28);
                Rect(px, gx0, gy0, cx - 2, cy - 4, 4, 6, 0x6B4A2E);
                break;
            case StreetDecorType.Lamp:
                Shade(px, gx0, gy0, cx + 2, cy - 2, 3, 0.25);
                Rect(px, gx0, gy0, cx - 1, cy - 1, 3, 3, 0x30333A);
                Rect(px, gx0, gy0, cx, cy, 1, 1, 0xF5E6A0);
                Rect(px, gx0, gy0, cx - 1, cy + 2, 3, 6, 0x30333A);
                Rect(px, gx0, gy0, cx - 2, cy + 8, 5, 3, 0xF5E6A0);
                break;
            case StreetDecorType.Bench:
                Shade(px, gx0, gy0, cx + 1, cy - 2, 10, 0.18);
                for (int k = 0; k < 3; k++)
                    Rect(px, gx0, gy0, cx - 11, cy - 3 + k * 2, 22, 1, k % 2 == 0 ? 0x8B5A2B : 0x6B4220u);
                Rect(px, gx0, gy0, cx - 11, cy - 4, 2, 7, 0x3A3A3A);
                Rect(px, gx0, gy0, cx + 9, cy - 4, 2, 7, 0x3A3A3A);
                break;
            case StreetDecorType.Hydrant:
                Circle(px, gx0, gy0, cx, cy, 3, 0xA02020);
                Circle(px, gx0, gy0, cx, cy, 2, 0xD93A2E);
                Rect(px, gx0, gy0, cx - 1, cy + 1, 1, 1, 0xF5A08C);
                break;
            case StreetDecorType.Car:
                PaintCar(d, px, gx0, gy0, cx, cy);
                break;
            case StreetDecorType.Bush:
                Circle(px, gx0, gy0, cx, cy, 6, 0x2F6A2C);
                Circle(px, gx0, gy0, cx - 1, cy + 1, 4, 0x3E8A3A);
                Rect(px, gx0, gy0, cx - 2, cy + 3, 2, 1, 0x6FB868);
                break;
            case StreetDecorType.Flowers:
            {
                uint[] colors = { 0xF4D03F, 0xE74C3C, 0xF5F5F5, 0xAF7AC5, 0xF0A0C0 };
                uint seed = (uint)d.Seed;
                for (int k = 0; k < 9; k++)
                {
                    uint h = Hash(d.Seed, k, 1);
                    int fx = cx + (int)(h % 15) - 7, fy = cy + (int)((h >> 8) % 15) - 7;
                    Rect(px, gx0, gy0, fx, fy, 2, 2, colors[(seed + (uint)k) % (uint)colors.Length]);
                }
                break;
            }
        }
    }

    public const int CarSpritePixels = 40;   // 5 m square, the car in the middle
    public const uint Clear = 0x01000000;    // pixels left see-through

    // One parked car on its own: CarSpritePixels square, Clear around it, the car lying as it does on the street.
    public static void PaintCarSprite(StreetDecor d, uint[] sprite)
    {
        var buffer = new uint[ChunkPixels * ChunkPixels];
        for (int i = 0; i < buffer.Length; i++) buffer[i] = Clear;
        int cx = ChunkPixels / 2, cy = ChunkPixels / 2;
        PaintCar(d, buffer, 0, 0, cx, cy);
        int o = ChunkPixels / 2 - CarSpritePixels / 2;
        for (int y = 0; y < CarSpritePixels; y++)
            for (int x = 0; x < CarSpritePixels; x++)
                sprite[y * CarSpritePixels + x] = buffer[(y + o) * ChunkPixels + x + o];
    }

    public static uint CarColor(StreetDecor d) => CarColors[(uint)d.Seed % (uint)CarColors.Length];

    // How bright the paint layer of a car is drawn (white roof, this for the body), so a tint can color it.
    public const float CarPaintShade = 0.87f;

    // A car on its own, facing right, in two layers to tint separately: the paint (in greys, white roof) and
    // the details (wheels, windows, headlights). Both width x height, Clear where there's nothing.
    public static void PaintCarLayers(out uint[] paint, out uint[] details, out int width, out int height)
    {
        const int w = 14, h = 34;
        width = h;
        height = w + 2;
        paint = new uint[width * height];
        details = new uint[width * height];
        for (int i = 0; i < paint.Length; i++) paint[i] = details[i] = Clear;
        uint body = Grey(CarPaintShade), dark = Grey(CarPaintShade * 0.65f), roof = 0xFFFFFF, glass = 0x2B3A4A;
        for (int ly = -h / 2; ly < h / 2; ly++)
            for (int xx = -w / 2 - 1; xx < w / 2 + 1; xx++)
            {
                uint? p = null, d = null;
                bool inBody = xx >= -w / 2 && xx < w / 2;
                bool wheel = (xx == -w / 2 - 1 || xx == w / 2) && ((ly >= -13 && ly <= -9) || (ly >= 8 && ly <= 12));
                if (wheel) d = 0x111111;
                else if (inBody)
                {
                    bool edge = xx == -w / 2 || xx == w / 2 - 1 || ly == -h / 2 || ly == h / 2 - 1;
                    if (edge) p = dark;
                    else if (ly >= 6 && ly <= 10 && xx > -w / 2 + 1 && xx < w / 2 - 2) d = glass;       // windshield
                    else if (ly >= -11 && ly <= -8 && xx > -w / 2 + 1 && xx < w / 2 - 2) d = glass;     // rear window
                    else if (ly > -8 && ly < 6) p = roof;
                    else p = body;
                    if (ly == h / 2 - 2 && (xx == -w / 2 + 2 || xx == w / 2 - 3)) { d = 0xFFF3B0; p = null; } // headlights
                }
                int i = (xx + w / 2 + 1) * width + (ly + h / 2);
                if (p != null) paint[i] = p.Value;
                if (d != null) details[i] = d.Value;
            }
    }

    private static uint Grey(float k)
    {
        uint v = (uint)Math.Max(0, Math.Min(255, (int)Math.Round(k * 255.0)));
        return (v << 16) | (v << 8) | v;
    }

    // Which way a parked car faces (its headlights), as a direction on the map.
    public static (int x, int y) CarForward(StreetDecor d)
    {
        bool flip = ((uint)d.Seed >> 4) % 2 == 0;
        int f = flip ? -1 : 1;
        return d.Vertical ? (0, f) : (f, 0);
    }

    private static void PaintCar(StreetDecor d, uint[] px, int gx0, int gy0, int cx, int cy)
    {
        uint body = CarColor(d);
        uint dark = Mix(body, 0x000000, 0.35), glass = 0x2B3A4A, roof = Mix(body, 0xFFFFFF, 0.15);
        bool flip = ((uint)d.Seed >> 4) % 2 == 0;  // which way it faces
        // Drawn up-down, then turned if the car lies left-right.
        int w = 14, h = 34;
        for (int yy = -h / 2 - 1; yy < h / 2 + 1; yy++)
            for (int xx = -w / 2 - 1; xx < w / 2 + 1; xx++)
            {
                int ly = flip ? -yy - 1 : yy;
                uint? c = null;
                bool inBody = xx >= -w / 2 && xx < w / 2 && yy >= -h / 2 && yy < h / 2;
                bool wheel = (xx == -w / 2 - 1 || xx == w / 2) && ((ly >= -13 && ly <= -9) || (ly >= 8 && ly <= 12));
                if (wheel) c = 0x111111;
                else if (inBody)
                {
                    bool edge = xx == -w / 2 || xx == w / 2 - 1 || yy == -h / 2 || yy == h / 2 - 1;
                    if (edge) c = dark;
                    else if (ly >= 6 && ly <= 10 && xx > -w / 2 + 1 && xx < w / 2 - 2) c = glass;       // windshield
                    else if (ly >= -11 && ly <= -8 && xx > -w / 2 + 1 && xx < w / 2 - 2) c = glass;     // rear window
                    else if (ly > -8 && ly < 6) c = roof;
                    else c = body;
                    if (ly == h / 2 - 2 && (xx == -w / 2 + 2 || xx == w / 2 - 3)) c = 0xFFF3B0;          // headlights
                }
                if (c == null) continue;
                int gx = d.Vertical ? cx + xx : cx + yy;
                int gy = d.Vertical ? cy + yy : cy + xx;
                Set(px, gx0, gy0, gx, gy, c.Value);
            }
    }

    #endregion

    #region Pixel helpers

    private static void Set(uint[] px, int gx0, int gy0, int gx, int gy, uint c)
    {
        int lx = gx - gx0, ly = gy - gy0;
        if (lx < 0 || ly < 0 || lx >= ChunkPixels || ly >= ChunkPixels) return;
        px[ly * ChunkPixels + lx] = c;
    }

    private static void Rect(uint[] px, int gx0, int gy0, int x, int y, int w, int h, uint c)
    {
        for (int yy = y; yy < y + h; yy++)
            for (int xx = x; xx < x + w; xx++)
                Set(px, gx0, gy0, xx, yy, c);
    }

    private static void Circle(uint[] px, int gx0, int gy0, int cx, int cy, int r, uint c)
    {
        for (int yy = -r; yy <= r; yy++)
            for (int xx = -r; xx <= r; xx++)
                if (xx * xx + yy * yy <= r * r + r) Set(px, gx0, gy0, cx + xx, cy + yy, c);
    }

    private static void Shade(uint[] px, int gx0, int gy0, int cx, int cy, int r, double amount)
    {
        for (int yy = -r; yy <= r; yy++)
            for (int xx = -r; xx <= r; xx++)
            {
                if (xx * xx + yy * yy > r * r + r) continue;
                int lx = cx + xx - gx0, ly = cy + yy - gy0;
                if (lx < 0 || ly < 0 || lx >= ChunkPixels || ly >= ChunkPixels) continue;
                int i = ly * ChunkPixels + lx;
                px[i] = px[i] == Clear || px[i] == ShadeMark ? ShadeMark : Mix(px[i], 0x000000, amount);
            }
    }

    public static uint Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 982451653);
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    public static uint Mix(uint a, uint b, double t) => CityMapGenerator.Mix(a, b, t);

    #endregion
}
