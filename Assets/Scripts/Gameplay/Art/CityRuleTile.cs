using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

// A Rule Tile of the city that can also ask whether a neighbour is a road (sidewalks draw a curb on each side
// that touches one). Works like any Rule Tile otherwise; you can use plain Rule Tiles in the City Tiles set too.
[CreateAssetMenu(menuName = "AI Takeover/City Rule Tile")]
public class CityRuleTile : RuleTile<CityRuleTile.Neighbor>
{
    public class Neighbor : RuleTile.TilingRule.Neighbor
    {
        public const int Road = 3;
        public const int NotRoad = 4;
    }

    // The road tiles of the city on screen (filled in from the City Tiles set).
    public static readonly HashSet<TileBase> Roads = new HashSet<TileBase>();

    public override bool RuleMatch(int neighbor, TileBase other)
    {
        switch (neighbor)
        {
            case Neighbor.Road: return other != null && Roads.Contains(other);
            case Neighbor.NotRoad: return other == null || !Roads.Contains(other);
        }
        return base.RuleMatch(neighbor, other);
    }
}
