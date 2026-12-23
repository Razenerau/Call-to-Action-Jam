using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

// AI Takeover > Make city tiles: makes the tiles the streets are drawn with, from the same pixel art the game
// paints: Rule Tiles for the ground (grass and water animated, sidewalks with curbs along roads, water with foam
// along the shore), ten building styles (front walls with windows and doors, roofs with edges), the shadows
// buildings cast, and the small things (lamps, benches, trees...). Their pictures are sprite sheets in
// Assets/Tiles/Sprites (one per tile, 8 pixels per meter), the tiles are in Assets/Tiles, and the set that
// says which tile is which is Assets/Resources/Art/City Tiles. The game draws the streets with that set.
//
// To use your own art: repaint a sheet (keep each sprite where it is), or put your own tile in a slot of the
// City Tiles set. Only makes what's missing, so it never undoes your changes; delete a tile (or the set) and use
// the menu again to get it back.
public static class CityTileMaker
{
    private const string TileFolder = "Assets/Tiles";
    private const string SheetFolder = "Assets/Tiles/Sprites";
    private const string SetPath = ArtLibrary.AssetFolder + "/City Tiles.asset";
    private const int Pad = 2;

    private static readonly Vector3Int N = new Vector3Int(0, 1, 0), E = new Vector3Int(1, 0, 0), S = new Vector3Int(0, -1, 0), W = new Vector3Int(-1, 0, 0);
    private const int This = RuleTile.TilingRuleOutput.Neighbor.This, NotThis = RuleTile.TilingRuleOutput.Neighbor.NotThis;
    private const int Road = CityRuleTile.Neighbor.Road, NotRoad = CityRuleTile.Neighbor.NotRoad;

    [MenuItem("AI Takeover/Make city tiles", true)]
    private static bool CanMake() => !Application.isPlaying;

    [MenuItem("AI Takeover/Make city tiles")]
    public static void Make()
    {
        Directory.CreateDirectory(SheetFolder);
        Directory.CreateDirectory(ArtLibrary.AssetFolder);
        var made = new List<string>();

        var set = AssetDatabase.LoadAssetAtPath<CityTileSet>(SetPath);
        bool newSet = set == null;
        if (newSet) set = ScriptableObject.CreateInstance<CityTileSet>();

        set.Grass = set.Grass != null ? set.Grass : Animated(made, "Grass", GrassFrames("Grass", StreetTilePainter.Grass), 1.5f, 2.5f);
        set.Park = set.Park != null ? set.Park : Animated(made, "Park", GrassFrames("Park", StreetTilePainter.Park), 1.5f, 2.5f);
        set.Road = set.Road != null ? set.Road : RandomTile(made, "Road", new[] { StreetTilePainter.RoadTile(0), StreetTilePainter.RoadTile(1), StreetTilePainter.RoadTile(2), StreetTilePainter.RoadTile(3) });
        set.RoadLineH = set.RoadLineH != null ? set.RoadLineH : Plain(made, "Road Line H", StreetTilePainter.RoadLine(true));
        set.RoadLineV = set.RoadLineV != null ? set.RoadLineV : Plain(made, "Road Line V", StreetTilePainter.RoadLine(false));
        set.Sidewalk = set.Sidewalk != null ? set.Sidewalk : Sidewalk(made);
        set.Plaza = set.Plaza != null ? set.Plaza : Plain(made, "Plaza", StreetTilePainter.PlazaTile());
        set.Water = set.Water != null ? set.Water : Water(made);
        set.Sand = set.Sand != null ? set.Sand : RandomTile(made, "Sand", new[] { StreetTilePainter.SandTile(0), StreetTilePainter.SandTile(1), StreetTilePainter.SandTile(2), StreetTilePainter.SandTile(3) });

        int styles = StreetMapBuilder.RoofColors.Length;
        if (set.Buildings == null || set.Buildings.Length != styles)
        {
            var old = set.Buildings ?? new TileBase[0];
            set.Buildings = new TileBase[styles];
            for (int i = 0; i < styles && i < old.Length; i++) set.Buildings[i] = old[i];
        }
        for (int i = 0; i < styles; i++)
            if (set.Buildings[i] == null) set.Buildings[i] = Building(made, i);

        set.ShadowW = set.ShadowW != null ? set.ShadowW : Plain(made, "Shadow W", StreetTilePainter.Shadow(false, true));
        set.ShadowN = set.ShadowN != null ? set.ShadowN : Plain(made, "Shadow N", StreetTilePainter.Shadow(true, false));
        set.ShadowNW = set.ShadowNW != null ? set.ShadowNW : Plain(made, "Shadow NW", StreetTilePainter.Shadow(true, true));

        set.TreeTrunk = set.TreeTrunk != null ? set.TreeTrunk : DecorTile(made, StreetDecorType.Tree);
        set.Lamp = set.Lamp != null ? set.Lamp : DecorTile(made, StreetDecorType.Lamp);
        set.Bench = set.Bench != null ? set.Bench : DecorTile(made, StreetDecorType.Bench);
        set.Hydrant = set.Hydrant != null ? set.Hydrant : DecorTile(made, StreetDecorType.Hydrant);
        set.Bush = set.Bush != null ? set.Bush : DecorTile(made, StreetDecorType.Bush);
        set.Flowers = set.Flowers != null ? set.Flowers : DecorTile(made, StreetDecorType.Flowers);

        if (newSet) AssetDatabase.CreateAsset(set, SetPath);
        else EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        Debug.Log(made.Count == 0
            ? "All the city tiles are there already."
            : $"Made {made.Count} city tiles in {TileFolder} and the set {SetPath}: {string.Join(", ", made)}. The streets are drawn with them from the next city you open.");
    }

    #region Tiles

    private static TileBase Plain(List<string> made, string name, TileSprite picture)
    {
        string path = $"{TileFolder}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<TileBase>(path);
        if (existing != null) return existing;
        Dictionary<string, Sprite> sprites = SaveSheet(name, new List<TileSprite> { picture });
        var tile = ScriptableObject.CreateInstance<Tile>();
        tile.sprite = sprites[picture.Name];
        tile.colliderType = Tile.ColliderType.None;
        AssetDatabase.CreateAsset(tile, path);
        made.Add(name);
        return tile;
    }

    private static TileBase DecorTile(List<string> made, StreetDecorType type)
    {
        TileSprite picture = StreetTilePainter.Decor(type);
        return Plain(made, picture.Name, picture);
    }

    private static CityRuleTile NewRuleTile(string name, out string path)
    {
        path = $"{TileFolder}/{name}.asset";
        if (AssetDatabase.LoadAssetAtPath<TileBase>(path) != null) return null;
        var tile = ScriptableObject.CreateInstance<CityRuleTile>();
        tile.m_DefaultColliderType = Tile.ColliderType.None;
        return tile;
    }

    private static RuleTile.TilingRule Rule(Sprite[] sprites, RuleTile.TilingRuleOutput.OutputSprite output, params (Vector3Int at, int what)[] neighbours)
    {
        var rule = new RuleTile.TilingRule
        {
            m_Sprites = sprites,
            m_Output = output,
            m_ColliderType = Tile.ColliderType.None,
            m_RuleTransform = RuleTile.TilingRuleOutput.Transform.Fixed,
            m_PerlinScale = 0.73f,
            m_NeighborPositions = new List<Vector3Int>(),
            m_Neighbors = new List<int>()
        };
        foreach (var (at, what) in neighbours)
        {
            rule.m_NeighborPositions.Add(at);
            rule.m_Neighbors.Add(what);
        }
        return rule;
    }

    private static TileBase Finish(List<string> made, CityRuleTile tile, string path, string name, Sprite preview)
    {
        tile.m_DefaultSprite = preview;
        for (int i = 0; i < tile.m_TilingRules.Count; i++) tile.m_TilingRules[i].m_Id = i;
        AssetDatabase.CreateAsset(tile, path);
        made.Add(name);
        return tile;
    }

    private static List<TileSprite> GrassFrames(string name, uint color)
    {
        var frames = new List<TileSprite>();
        for (int f = 0; f < StreetTilePainter.Frames; f++) frames.Add(StreetTilePainter.GrassFrame(name, color, 0, f));
        return frames;
    }

    // One rule that plays the frames, each tile at its own speed between these (frames per second).
    private static TileBase Animated(List<string> made, string name, List<TileSprite> frames, float minSpeed, float maxSpeed)
    {
        CityRuleTile tile = NewRuleTile(name, out string path);
        if (tile == null) return AssetDatabase.LoadAssetAtPath<TileBase>(path);
        Dictionary<string, Sprite> sprites = SaveSheet(name, frames);
        var list = frames.ConvertAll(f => sprites[f.Name]).ToArray();
        RuleTile.TilingRule rule = Rule(list, RuleTile.TilingRuleOutput.OutputSprite.Animation);
        rule.m_MinAnimationSpeed = minSpeed;
        rule.m_MaxAnimationSpeed = maxSpeed;
        tile.m_TilingRules.Add(rule);
        return Finish(made, tile, path, name, list[0]);
    }

    // One rule that picks one of the pictures for each tile (it changes smoothly across the street).
    private static TileBase RandomTile(List<string> made, string name, TileSprite[] pictures)
    {
        CityRuleTile tile = NewRuleTile(name, out string path);
        if (tile == null) return AssetDatabase.LoadAssetAtPath<TileBase>(path);
        Dictionary<string, Sprite> sprites = SaveSheet(name, new List<TileSprite>(pictures));
        var list = System.Array.ConvertAll(pictures, p => sprites[p.Name]);
        tile.m_TilingRules.Add(Rule(list, RuleTile.TilingRuleOutput.OutputSprite.Random));
        return Finish(made, tile, path, name, list[0]);
    }

    // A curb on every side that touches a road: one rule for each of the 16 ways.
    private static TileBase Sidewalk(List<string> made)
    {
        CityRuleTile tile = NewRuleTile("Sidewalk", out string path);
        if (tile == null) return AssetDatabase.LoadAssetAtPath<TileBase>(path);
        var pictures = new List<TileSprite>();
        for (int k = 0; k < 16; k++) pictures.Add(StreetTilePainter.SidewalkTile((k & 1) != 0, (k & 2) != 0, (k & 4) != 0, (k & 8) != 0));
        Dictionary<string, Sprite> sprites = SaveSheet("Sidewalk", pictures);
        // The ones with more curbs first doesn't matter here: every rule names all four sides.
        for (int k = 0; k < 16; k++)
            tile.m_TilingRules.Add(Rule(new[] { sprites[pictures[k].Name] }, RuleTile.TilingRuleOutput.OutputSprite.Single,
                (N, (k & 1) != 0 ? Road : NotRoad), (E, (k & 2) != 0 ? Road : NotRoad), (S, (k & 4) != 0 ? Road : NotRoad), (W, (k & 8) != 0 ? Road : NotRoad)));
        return Finish(made, tile, path, "Sidewalk", sprites[pictures[0].Name]);
    }

    // Foam along every side that touches land, waves rolling: 16 rules, each an animation.
    private static TileBase Water(List<string> made)
    {
        CityRuleTile tile = NewRuleTile("Water", out string path);
        if (tile == null) return AssetDatabase.LoadAssetAtPath<TileBase>(path);
        var pictures = new List<TileSprite>();
        for (int k = 0; k < 16; k++)
            for (int f = 0; f < StreetTilePainter.Frames; f++)
                pictures.Add(StreetTilePainter.WaterFrame((k & 1) != 0, (k & 2) != 0, (k & 4) != 0, (k & 8) != 0, f));
        Dictionary<string, Sprite> sprites = SaveSheet("Water", pictures, StreetTilePainter.Frames);
        for (int k = 0; k < 16; k++)
        {
            var frames = new Sprite[StreetTilePainter.Frames];
            for (int f = 0; f < frames.Length; f++) frames[f] = sprites[pictures[k * frames.Length + f].Name];
            RuleTile.TilingRule rule = Rule(frames, RuleTile.TilingRuleOutput.OutputSprite.Animation,
                (N, (k & 1) != 0 ? NotThis : This), (E, (k & 2) != 0 ? NotThis : This), (S, (k & 4) != 0 ? NotThis : This), (W, (k & 8) != 0 ? NotThis : This));
            rule.m_MinAnimationSpeed = 2.5f;
            rule.m_MaxAnimationSpeed = 3.5f;
            tile.m_TilingRules.Add(rule);
        }
        return Finish(made, tile, path, "Water", sprites[pictures[0].Name]);
    }

    // A building style: the front wall is the bottom two rows of the building (the lowest with windows or a
    // door), then a lighter ledge row, then roof; roof and ledge get a dark edge where the building ends.
    private static TileBase Building(List<string> made, int style)
    {
        string name = $"Building {style + 1}";
        CityRuleTile tile = NewRuleTile(name, out string path);
        if (tile == null) return AssetDatabase.LoadAssetAtPath<TileBase>(path);
        var pictures = new List<TileSprite>
        {
            StreetTilePainter.BuildingBase(style, 0), StreetTilePainter.BuildingBase(style, 1), StreetTilePainter.BuildingBase(style, 2),
            StreetTilePainter.BuildingUpper(style)
        };
        for (int k = 0; k < 8; k++) pictures.Add(StreetTilePainter.BuildingRoof(style, true, (k & 1) != 0, (k & 2) != 0, (k & 4) != 0));
        for (int k = 0; k < 8; k++) pictures.Add(StreetTilePainter.BuildingRoof(style, false, (k & 1) != 0, (k & 2) != 0, (k & 4) != 0));
        Dictionary<string, Sprite> sprites = SaveSheet(name, pictures, 4);
        Sprite Get(int i) => sprites[pictures[i].Name];
        Vector3Int S2 = new Vector3Int(0, -2, 0), S3 = new Vector3Int(0, -3, 0);

        // Bottom of the wall: mostly windows, some plain, some doors.
        tile.m_TilingRules.Add(Rule(new[] { Get(0), Get(0), Get(1), Get(0), Get(2) }, RuleTile.TilingRuleOutput.OutputSprite.Random, (S, NotThis)));
        // Upper wall.
        tile.m_TilingRules.Add(Rule(new[] { Get(3) }, RuleTile.TilingRuleOutput.OutputSprite.Single, (S, This), (S2, NotThis)));
        // Ledge and roof, with an edge on each side where the building ends.
        for (int k = 0; k < 8; k++)
            tile.m_TilingRules.Add(Rule(new[] { Get(4 + k) }, RuleTile.TilingRuleOutput.OutputSprite.Single,
                (S, This), (S2, This), (S3, NotThis), (N, (k & 1) != 0 ? NotThis : This), (E, (k & 2) != 0 ? NotThis : This), (W, (k & 4) != 0 ? NotThis : This)));
        for (int k = 0; k < 8; k++)
            tile.m_TilingRules.Add(Rule(new[] { Get(12 + k) }, RuleTile.TilingRuleOutput.OutputSprite.Single,
                (N, (k & 1) != 0 ? NotThis : This), (E, (k & 2) != 0 ? NotThis : This), (W, (k & 4) != 0 ? NotThis : This)));
        return Finish(made, tile, path, name, Get(12));
    }

    #endregion

    #region Sprite sheets

    // Saves the pictures side by side in one PNG (columns across, 2 pixels apart, edges repeated so tiles
    // don't show seams), cuts it into sprites named after the pictures, and returns them by name.
    private static Dictionary<string, Sprite> SaveSheet(string name, List<TileSprite> pictures, int columns = 0)
    {
        string path = $"{SheetFolder}/{name}.png";
        int cellW = 0, cellH = 0;
        foreach (TileSprite p in pictures) { cellW = Mathf.Max(cellW, p.W); cellH = Mathf.Max(cellH, p.H); }
        cellW += Pad * 2;
        cellH += Pad * 2;
        if (columns <= 0) columns = Mathf.Min(pictures.Count, 8);
        int rows = (pictures.Count + columns - 1) / columns;
        int width = columns * cellW, height = rows * cellH;

        if (!File.Exists(path))
        {
            var pixels = new Color32[width * height];
            var metas = new List<SpriteMetaData>();
            for (int i = 0; i < pictures.Count; i++)
            {
                TileSprite p = pictures[i];
                int ox = (i % columns) * cellW + Pad, oy = height - (i / columns + 1) * cellH + Pad;
                for (int y = -Pad; y < p.H + Pad; y++)
                    for (int x = -Pad; x < p.W + Pad; x++)
                    {
                        // Opaque tiles repeat their edge into the gap; see-through ones (small things) don't.
                        int sx = Mathf.Clamp(x, 0, p.W - 1), sy = Mathf.Clamp(y, 0, p.H - 1);
                        bool inside = sx == x && sy == y;
                        uint c = p.Px[sy * p.W + sx];
                        Color32 color = ToColor(c);
                        if (!inside && color.a < 255) continue;
                        pixels[(oy + y) * width + ox + x] = color;
                    }
                metas.Add(new SpriteMetaData
                {
                    name = p.Name,
                    rect = new Rect(ox, oy, p.W, p.H),
                    alignment = (int)SpriteAlignment.Custom,
                    pivot = new Vector2(p.PivotX, p.PivotY)
                });
            }
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);

            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = StreetTilePainter.P;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
#pragma warning disable 618
            importer.spritesheet = metas.ToArray();
#pragma warning restore 618
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteExtrude = 0;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        var byName = new Dictionary<string, Sprite>();
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            if (asset is Sprite sprite) byName[sprite.name] = sprite;
        return byName;
    }

    private static Color32 ToColor(uint c)
    {
        if (c == StreetTilePainter.Clear || c == StreetPainter.ShadeMark) return new Color32(0, 0, 0, 0);
        byte a = (byte)(c >> 24);
        return new Color32((byte)(c >> 16), (byte)(c >> 8), (byte)c, a == 0 ? (byte)255 : a);
    }

    #endregion
}
