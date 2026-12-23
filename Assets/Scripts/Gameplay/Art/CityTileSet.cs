using UnityEngine;
using UnityEngine.Tilemaps;

// The tiles the city's streets are drawn with (Assets/Resources/Art/City Tiles). Each slot takes any tile:
// a Rule Tile, an Animated Tile or a plain Tile. To use your own art, put your own tile in a slot, or open the
// tile that's there and change its sprites. AI Takeover > Make city tiles makes this set and the placeholder
// tiles in Assets/Tiles. An empty slot is left blank. Without this set the streets are painted as before.
[CreateAssetMenu(menuName = "AI Takeover/City Tiles")]
public class CityTileSet : ScriptableObject
{
    [Header("Ground")]
    public TileBase Grass;
    public TileBase Park;
    public TileBase Road;
    [Tooltip("Road with a lane line running left-right.")]
    public TileBase RoadLineH;
    [Tooltip("Road with a lane line running up-down.")]
    public TileBase RoadLineV;
    public TileBase Sidewalk;
    [Tooltip("Squares, pedestrian streets and alleys.")]
    public TileBase Plaza;
    public TileBase Water;
    [Tooltip("Beaches along the water.")]
    public TileBase Sand;

    [Header("Buildings")]
    [Tooltip("One building style per roof color the city uses (10). Buildings get the style of their color; " +
             "if there are fewer styles, they're shared out.")]
    public TileBase[] Buildings = new TileBase[0];

    [Header("Shadows the buildings cast (drawn over the ground)")]
    [Tooltip("The building is to the left.")]
    public TileBase ShadowW;
    [Tooltip("The building is above.")]
    public TileBase ShadowN;
    [Tooltip("Buildings to the left and above.")]
    public TileBase ShadowNW;

    [Header("Small things (drawn centered on their spot)")]
    public TileBase TreeTrunk;
    public TileBase Lamp;
    public TileBase Bench;
    public TileBase Hydrant;
    public TileBase Bush;
    public TileBase Flowers;

    public const string ResourcePath = "Art/City Tiles";

    private static CityTileSet _loaded;
    private static bool _looked;

    public static CityTileSet Load()
    {
        if (!_looked)
        {
            _looked = true;
            _loaded = Resources.Load<CityTileSet>(ResourcePath);
        }
        return _loaded;
    }

    public TileBase Ground(StreetTile t)
    {
        switch (t)
        {
            case StreetTile.Grass: return Grass;
            case StreetTile.Park: return Park != null ? Park : Grass;
            case StreetTile.Road: return Road;
            case StreetTile.MarkH: return RoadLineH != null ? RoadLineH : Road;
            case StreetTile.MarkV: return RoadLineV != null ? RoadLineV : Road;
            case StreetTile.Sidewalk: return Sidewalk;
            case StreetTile.Plaza: return Plaza != null ? Plaza : Sidewalk;
            case StreetTile.Water: return Water;
            case StreetTile.Sand: return Sand;
            default: return null;
        }
    }

    // The style of a building with this roof color.
    public TileBase Building(uint roofColor)
    {
        if (Buildings == null || Buildings.Length == 0) return null;
        int best = 0;
        int bestDistance = int.MaxValue;
        for (int i = 0; i < StreetMapBuilder.RoofColors.Length; i++)
        {
            uint c = StreetMapBuilder.RoofColors[i];
            int dr = (int)((c >> 16) & 255) - (int)((roofColor >> 16) & 255);
            int dg = (int)((c >> 8) & 255) - (int)((roofColor >> 8) & 255);
            int db = (int)(c & 255) - (int)(roofColor & 255);
            int d = dr * dr + dg * dg + db * db;
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return Buildings[best % Buildings.Length];
    }

    public TileBase Decor(StreetDecorType type)
    {
        switch (type)
        {
            case StreetDecorType.Tree: return TreeTrunk;
            case StreetDecorType.Lamp: return Lamp;
            case StreetDecorType.Bench: return Bench;
            case StreetDecorType.Hydrant: return Hydrant;
            case StreetDecorType.Bush: return Bush;
            case StreetDecorType.Flowers: return Flowers;
            default: return null;
        }
    }

    public bool IsRoad(TileBase tile) => tile != null && (tile == Road || tile == RoadLineH || tile == RoadLineV);
}
