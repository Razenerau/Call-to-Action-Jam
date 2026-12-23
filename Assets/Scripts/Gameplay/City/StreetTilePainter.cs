using System;
using System.Collections.Generic;

// One picture of a tile (or of a small thing standing on the street), 8 pixels per meter, bottom row first.
public class TileSprite
{
    public string Name;
    public int W, H;
    public uint[] Px;                       // 0xRRGGBB, or (0xAA << 24 | 0xRRGGBB) for see-through, or Clear
    public float PivotX = 0.5f, PivotY = 0.5f;

    public TileSprite(string name, int w = StreetTilePainter.P, int h = StreetTilePainter.P)
    {
        Name = name;
        W = w;
        H = h;
        Px = new uint[w * h];
        for (int i = 0; i < Px.Length; i++) Px[i] = StreetTilePainter.Clear;
    }

    public void Set(int x, int y, uint c)
    {
        if (x >= 0 && y >= 0 && x < W && y < H) Px[y * W + x] = c;
    }
}

// The pictures of the city's Rule Tiles (AI Takeover > Make city tiles saves them as sprite sheets): the same
// pixel art as StreetPainter, cut into 8x8 tiles, one for each way a tile can touch its neighbours.
// Colors are the ones real cities use. Plain C# with no Unity types.
public static class StreetTilePainter
{
    public const int P = StreetPainter.PixelsPerMeter;
    public const uint Clear = StreetPainter.Clear;
    public const int Frames = 4;              // frames of the water and grass animations

    // Colors of the real cities (the "Temperate" look).
    public const uint Grass = 0x5A8C46, Park = 0x4AA050, Road = 0x46464B, Sidewalk = 0x9A9A9E, Water = 0x5089D2, Sand = 0xE2CE96;
    public static uint Plaza => Mix(Sidewalk, 0xD9C7A0, 0.55);

    private static uint Mix(uint a, uint b, double t) => StreetPainter.Mix(a, b, t);
    private static uint Hash(int x, int y, int s) => StreetPainter.Hash(x, y, s);
    private static uint Alpha(uint rgb, double a) => ((uint)Math.Round(a * 255) << 24) | (rgb & 0xFFFFFF);

    // Sides as a short name: "N E S W" in that order, "-" for none.
    public static string Sides(bool n, bool e, bool s, bool w)
    {
        string k = (n ? "N" : "") + (e ? "E" : "") + (s ? "S" : "") + (w ? "W" : "");
        return k.Length == 0 ? "-" : k;
    }

    #region Ground

    // Grass or park, with blades that sway: frame 0..Frames-1.
    public static TileSprite GrassFrame(string name, uint color, int variant, int frame)
    {
        var t = new TileSprite($"{name} {variant + 1} f{frame + 1}");
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint h = Hash(x + variant * 37, y, 7);
                uint c = color;
                if (h % 17 == 0) c = Mix(c, 0x000000, 0.14);
                else if (h % 23 == 0) c = Mix(c, 0xFFFFFF, 0.12);
                t.Set(x, y, c);
            }
        // A few blades lean left and right as the wind goes by.
        int sway = frame == 1 ? 1 : frame == 3 ? -1 : 0;
        for (int k = 0; k < 3; k++)
        {
            uint h = Hash(variant, k, 21);
            int bx = (int)(h % P), by = (int)((h >> 8) % (P - 2));
            t.Set(bx, by, Mix(color, 0x000000, 0.2));
            t.Set((bx + sway + P) % P, by + 1, Mix(color, 0xFFFFFF, 0.22));
        }
        return t;
    }

    public static TileSprite RoadTile(int variant)
    {
        var t = new TileSprite($"Road {variant + 1}");
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint h = Hash(x + variant * 41, y, 7);
                uint c = Road;
                if (h % 9 == 0) c = Mix(c, 0xFFFFFF, 0.06);
                else if (h % 13 == 0) c = Mix(c, 0x000000, 0.08);
                t.Set(x, y, c);
            }
        return t;
    }

    public static TileSprite RoadLine(bool horizontal)
    {
        TileSprite t = RoadTile(0);
        t.Name = horizontal ? "Road Line H" : "Road Line V";
        for (int i = 0; i < P; i++)
        {
            if (horizontal) { t.Set(i, 3, 0xE8E4D4); t.Set(i, 4, 0xE8E4D4); }
            else { t.Set(3, i, 0xE8E4D4); t.Set(4, i, 0xE8E4D4); }
        }
        return t;
    }

    // Slabs, with a curb on each side that touches a road.
    public static TileSprite SidewalkTile(bool n, bool e, bool s, bool w)
    {
        var t = new TileSprite("Sidewalk " + Sides(n, e, s, w));
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = Sidewalk;
                if (x == 0 || y == 0) c = Mix(c, 0x000000, 0.1);
                else if (Hash(x, y, 19) % 19 == 0) c = Mix(c, 0x000000, 0.05);
                if ((w && x == 0) || (e && x == P - 1) || (s && y == 0) || (n && y == P - 1)) c = Mix(Sidewalk, 0x000000, 0.32);
                t.Set(x, y, c);
            }
        return t;
    }

    public static TileSprite PlazaTile()
    {
        var t = new TileSprite("Plaza");
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = Plaza;
                int offset = (y / 4 % 2) * 4;
                if (y % 4 == 0 || (x + offset) % 8 == 0) c = Mix(c, 0x000000, 0.14);
                else if (Hash(x, y, 11) % 11 == 0) c = Mix(c, 0xFFFFFF, 0.08);
                t.Set(x, y, c);
            }
        return t;
    }

    public static TileSprite SandTile(int variant)
    {
        var t = new TileSprite($"Sand {variant + 1}");
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint h = Hash(x + variant * 29, y, 7);
                uint c = Sand;
                if (h % 13 == 0) c = Mix(c, 0x8A6A3A, 0.25);
                else if (h % 7 == 0) c = Mix(c, 0xFFFFFF, 0.18);
                t.Set(x, y, c);
            }
        return t;
    }

    // Water with waves rolling to the right, and foam along each side that touches land.
    public static TileSprite WaterFrame(bool n, bool e, bool s, bool w, int frame)
    {
        var t = new TileSprite($"Water {Sides(n, e, s, w)} f{frame + 1}");
        int shift = frame * 2;
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = Water;
                int wx = (x - shift + (y >= 4 ? 4 : 0) + 64) % 8;
                if ((y % 4 == 1 && wx < 3) || (y % 4 == 2 && wx >= 2 && wx < 4)) c = Mix(c, 0xFFFFFF, 0.28);
                bool foam = (w && x == 0) || (e && x == P - 1) || (s && y == 0) || (n && y == P - 1);
                // The foam breathes in and out a little.
                bool foam2 = frame % 2 == 1 && ((w && x == 1) || (e && x == P - 2) || (s && y == 1) || (n && y == P - 2)) && Hash(x, y, frame) % 2 == 0;
                if (foam) c = Mix(Water, 0xFFFFFF, 0.55);
                else if (foam2) c = Mix(Water, 0xFFFFFF, 0.35);
                t.Set(x, y, c);
            }
        return t;
    }

    // The shadow a building casts on the ground to its right (w: the building is to the west) and below
    // it (n: the building is to the north).
    public static TileSprite Shadow(bool n, bool w)
    {
        var t = new TileSprite("Shadow " + Sides(n, false, false, w));
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
                if ((w && x < 3) || (n && y >= P - 3)) t.Set(x, y, Alpha(0x000000, 0.22));
        return t;
    }

    #endregion

    #region Buildings

    // The pieces of one building style (roof color): the bottom of the front wall (with windows, without, or a
    // door), the upper wall, the ledge row of the roof just above the wall, and the roof, each with a dark edge
    // on the sides where the building ends.
    public static TileSprite BuildingBase(int style, int variant)
    {
        string[] names = { "Window", "Plain", "Door" };
        var t = new TileSprite($"Building {style + 1} Wall Bottom {names[variant]}");
        uint roof = StreetMapBuilder.RoofColors[style], facade = Mix(roof, 0xF0E8DC, 0.55);
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = facade;
                if (Hash(x, y + variant * 9, 5) % 15 == 0) c = Mix(c, 0x000000, 0.05);
                if (variant == 2)
                {
                    if (x >= 2 && x <= 5 && y <= 6) c = (x == 5 && y == 3) ? 0xE0C060u : 0x5A3A22u;
                }
                else if (variant == 0 && x >= 1 && x <= 6 && y >= 3 && y <= 6)
                    c = (x == 1 || x == 6 || y == 3 || y == 6) ? Mix(facade, 0x000000, 0.35) : 0x4C6E94;
                if (y == 0) c = Mix(facade, 0x000000, 0.4);
                t.Set(x, y, c);
            }
        return t;
    }

    public static TileSprite BuildingUpper(int style)
    {
        var t = new TileSprite($"Building {style + 1} Wall Top");
        uint roof = StreetMapBuilder.RoofColors[style], facade = Mix(roof, 0xF0E8DC, 0.55);
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = facade;
                if (Hash(x, y, 6) % 15 == 0) c = Mix(c, 0x000000, 0.05);
                if (x >= 1 && x <= 6 && y >= 2 && y <= 6)
                {
                    bool frame = x == 1 || x == 6 || y == 2 || y == 6;
                    c = frame ? Mix(facade, 0x000000, 0.35) : (x == 2 && y == 5 ? 0xB8D4EEu : 0x5C7FA8u);
                }
                if (y == P - 1) c = Mix(roof, 0x000000, 0.3);
                t.Set(x, y, c);
            }
        return t;
    }

    // ledge: the first roof row above the wall (lighter at its bottom).
    public static TileSprite BuildingRoof(int style, bool ledge, bool n, bool e, bool w)
    {
        var t = new TileSprite($"Building {style + 1} {(ledge ? "Ledge" : "Roof")} {Sides(n, e, false, w)}");
        uint roof = StreetMapBuilder.RoofColors[style];
        bool flat = style % 3 == 0;
        for (int y = 0; y < P; y++)
            for (int x = 0; x < P; x++)
            {
                uint c = roof;
                if (flat) { if (Hash(x, y, 5 + style) % 7 == 0) c = Mix(c, 0x000000, 0.08); }
                else if (y % 4 == 0) c = Mix(c, 0x000000, 0.1);
                if (ledge && y == 0) c = Mix(roof, 0xFFFFFF, 0.2);
                if ((w && x == 0) || (e && x == P - 1) || (n && y == P - 1)) c = Mix(roof, 0x000000, 0.3);
                t.Set(x, y, c);
            }
        return t;
    }

    #endregion

    #region Small things

    // A small thing on the street, with its middle at the pivot (as StreetPainter draws it around its spot).
    public static TileSprite Decor(StreetDecorType type)
    {
        const int size = 48, c0 = size / 2;
        var t = new TileSprite(type == StreetDecorType.Tree ? "Tree Trunk" : type.ToString(), size, size);
        var d = new StreetDecor { Type = type, X = 0, Y = 0, Seed = 12345 };
        var buffer = new uint[StreetPainter.ChunkPixels * StreetPainter.ChunkPixels];
        // Paint it on a blank chunk, with the shading kept as see-through black.
        for (int i = 0; i < buffer.Length; i++) buffer[i] = Clear;
        StreetPainter.PaintDecorAt(d, buffer, StreetPainter.ChunkPixels / 2, StreetPainter.ChunkPixels / 2);
        int o = StreetPainter.ChunkPixels / 2 - c0;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                uint c = buffer[(y + o) * StreetPainter.ChunkPixels + x + o];
                t.Px[y * size + x] = c == StreetPainter.ShadeMark ? Alpha(0x000000, 0.25) : c;
            }
        t.PivotX = t.PivotY = (c0 + 0.0f) / size;
        return t;
    }

    public static readonly StreetDecorType[] DecorTypes =
        { StreetDecorType.Tree, StreetDecorType.Lamp, StreetDecorType.Bench, StreetDecorType.Hydrant, StreetDecorType.Bush, StreetDecorType.Flowers };

    #endregion
}
