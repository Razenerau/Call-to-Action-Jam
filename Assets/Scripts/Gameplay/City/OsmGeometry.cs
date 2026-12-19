using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// What one OpenStreetMap shape is in the game.
public enum OsmShapeKind : byte
{
    Road,       // line, Width in meters
    Footway,    // pedestrian street or square edge: line, drawn as paving
    River,      // line, Width in meters
    Canal,      // line, Width in meters
    WaterEdge,  // line: one edge of a lake or wide river shape
    Coastline,  // line: land on the left, sea on the right
    Building,   // closed shape
    Park,       // closed shape
    Water       // closed shape
}

public class OsmShape
{
    public OsmShapeKind Kind;
    public float Width;                          // lines only, meters
    public List<(double x, double y)> Points;    // meters from the south-west corner, x east, y north

    public bool IsLine => Kind <= OsmShapeKind.Coastline;
}

// The real streets of one city, kept as shapes in meters so they can be drawn at any zoom:
// the overview map (15 m per tile) and the street view (1 m per tile) both come from this.
// Map data © OpenStreetMap contributors, ODbL.
// Plain C# with no Unity types, so it can be tested outside the editor.
public class OsmGeometry
{
    public const string Header = "OSMGEO 1";

    public string Name;
    public double SizeMeters;
    public double Scale = 1;   // 1 = real size; less when shrunk for the game (see Scaled)
    public readonly List<OsmShape> Shapes = new List<OsmShape>();

    // The same city shrunk by factor (streets, buildings and the distances between them).
    public OsmGeometry Scaled(double factor)
    {
        var g = new OsmGeometry { Name = Name, SizeMeters = SizeMeters * factor, Scale = Scale * factor };
        foreach (OsmShape shape in Shapes)
        {
            var copy = new OsmShape { Kind = shape.Kind, Width = (float)(shape.Width * factor), Points = new List<(double x, double y)>(shape.Points.Count) };
            foreach (var (x, y) in shape.Points) copy.Points.Add((x * factor, y * factor));
            g.Shapes.Add(copy);
        }
        return g;
    }

    // Saved as text: a header, the city name, the size, then one shape per line:
    // a kind letter, the width (lines), then x,y points in decimeters.
    private const string Letters = "RFVCEKBPW";

    public string Serialize(double simplifyMeters = 0.4)
    {
        var sb = new StringBuilder();
        sb.Append(Header).Append('\n');
        sb.Append(Name).Append('\n');
        sb.Append(((int)Math.Round(SizeMeters)).ToString(CultureInfo.InvariantCulture)).Append('\n');
        foreach (OsmShape shape in Shapes)
        {
            List<(double x, double y)> pts = Simplify(shape.Points, simplifyMeters, !shape.IsLine);
            if (pts.Count < 2) continue;
            sb.Append(Letters[(int)shape.Kind]);
            if (shape.IsLine) sb.Append(((int)Math.Round(shape.Width)).ToString(CultureInfo.InvariantCulture));
            foreach (var (x, y) in pts)
            {
                sb.Append(' ');
                sb.Append(((int)Math.Round(x * 10)).ToString(CultureInfo.InvariantCulture));
                sb.Append(',');
                sb.Append(((int)Math.Round(y * 10)).ToString(CultureInfo.InvariantCulture));
            }
            sb.Append('\n');
        }
        return sb.ToString();
    }

    public static bool LooksLikeGeometry(string text) => text != null && text.StartsWith(Header, StringComparison.Ordinal);

    public static OsmGeometry Deserialize(string text)
    {
        if (!LooksLikeGeometry(text)) return null;
        string[] lines = text.Replace("\r", "").Split('\n');
        if (lines.Length < 3) return null;
        var g = new OsmGeometry { Name = lines[1] };
        if (!double.TryParse(lines[2], NumberStyles.Float, CultureInfo.InvariantCulture, out g.SizeMeters)) return null;
        for (int i = 3; i < lines.Length; i++)
        {
            string line = lines[i];
            if (line.Length < 3) continue;
            int kind = Letters.IndexOf(line[0]);
            if (kind < 0) continue;
            string[] parts = line.Substring(1).Split(' ');
            var shape = new OsmShape { Kind = (OsmShapeKind)kind, Points = new List<(double, double)>(parts.Length) };
            int start = 0;
            if (shape.IsLine)
            {
                float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out shape.Width);
                start = 1;
            }
            for (int p = start; p < parts.Length; p++)
            {
                int comma = parts[p].IndexOf(',');
                if (comma < 0) continue;
                if (!int.TryParse(parts[p].Substring(0, comma), NumberStyles.Integer, CultureInfo.InvariantCulture, out int x)) continue;
                if (!int.TryParse(parts[p].Substring(comma + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int y)) continue;
                shape.Points.Add((x / 10.0, y / 10.0));
            }
            if (shape.Points.Count >= 2) g.Shapes.Add(shape);
        }
        return g;
    }

    // Drops points that are within `tolerance` meters of the straight line between their neighbours.
    public static List<(double x, double y)> Simplify(List<(double x, double y)> pts, double tolerance, bool closed)
    {
        if (pts.Count <= 3 || tolerance <= 0) return pts;
        var keep = new bool[pts.Count];
        keep[0] = keep[pts.Count - 1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, pts.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            double best = -1; int index = -1;
            for (int i = a + 1; i < b; i++)
            {
                double d = DistanceToSegment(pts[i], pts[a], pts[b]);
                if (d > best) { best = d; index = i; }
            }
            if (index >= 0 && best > tolerance)
            {
                keep[index] = true;
                stack.Push((a, index));
                stack.Push((index, b));
            }
        }
        var result = new List<(double, double)>();
        for (int i = 0; i < pts.Count; i++) if (keep[i]) result.Add(pts[i]);
        // A closed shape needs at least a triangle.
        if (closed && result.Count < 4) return pts;
        return result;
    }

    // Cuts a closed shape to the square [lo, hi] x [lo, hi] (Sutherland-Hodgman), so huge parks and lakes
    // that reach far outside the map don't bloat it.
    public static List<(double x, double y)> ClipPolygon(List<(double x, double y)> pts, double lo, double hi)
    {
        var poly = pts;
        for (int edge = 0; edge < 4 && poly.Count > 0; edge++)
        {
            var output = new List<(double x, double y)>(poly.Count + 4);
            for (int i = 0; i < poly.Count; i++)
            {
                var cur = poly[i];
                var prev = poly[(i + poly.Count - 1) % poly.Count];
                bool curIn = Inside(cur, edge, lo, hi), prevIn = Inside(prev, edge, lo, hi);
                if (curIn)
                {
                    if (!prevIn) output.Add(Cross(prev, cur, edge, lo, hi));
                    output.Add(cur);
                }
                else if (prevIn) output.Add(Cross(prev, cur, edge, lo, hi));
            }
            poly = output;
        }
        return poly;
    }

    private static bool Inside((double x, double y) p, int edge, double lo, double hi) =>
        edge == 0 ? p.x >= lo : edge == 1 ? p.x <= hi : edge == 2 ? p.y >= lo : p.y <= hi;

    private static (double x, double y) Cross((double x, double y) a, (double x, double y) b, int edge, double lo, double hi)
    {
        double k = edge < 2 ? ((edge == 0 ? lo : hi) - a.x) / (b.x - a.x) : ((edge == 2 ? lo : hi) - a.y) / (b.y - a.y);
        return (a.x + (b.x - a.x) * k, a.y + (b.y - a.y) * k);
    }

    // Splits a line into the stretches that come near the square [lo, hi] x [lo, hi].
    public static List<List<(double x, double y)>> ClipLine(List<(double x, double y)> pts, double lo, double hi)
    {
        var parts = new List<List<(double x, double y)>>();
        List<(double x, double y)> current = null;
        for (int i = 0; i + 1 < pts.Count; i++)
        {
            var a = pts[i]; var b = pts[i + 1];
            bool near = !(Math.Max(a.x, b.x) < lo || Math.Min(a.x, b.x) > hi || Math.Max(a.y, b.y) < lo || Math.Min(a.y, b.y) > hi);
            if (near)
            {
                if (current == null) { current = new List<(double x, double y)> { a }; parts.Add(current); }
                current.Add(b);
            }
            else current = null;
        }
        return parts;
    }

    private static double DistanceToSegment((double x, double y) p, (double x, double y) a, (double x, double y) b)
    {
        double dx = b.x - a.x, dy = b.y - a.y;
        double len2 = dx * dx + dy * dy;
        double t = len2 < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / len2));
        double ex = a.x + t * dx - p.x, ey = a.y + t * dy - p.y;
        return Math.Sqrt(ex * ex + ey * ey);
    }
}
