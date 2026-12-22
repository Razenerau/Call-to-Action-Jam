// The main campaign: the AI takes over New York City one neighborhood at a time.
// Each borough is a handful of real neighborhoods. Clearing every neighborhood of a borough opens the
// next borough, and clearing all five boroughs wins the game.
public class CampaignBorough
{
    public string Name;
    public CityChoice[] Neighborhoods;
}

public static class NycCampaign
{
    public static readonly CampaignBorough[] Boroughs =
    {
        Borough("Brooklyn",
            Hood("Coney Island", 40.5753, -73.9800, "nyc-coney-island"),
            Hood("Brighton Beach", 40.5780, -73.9590, "nyc-brighton-beach"),
            Hood("Bay Ridge", 40.6290, -74.0280, "nyc-bay-ridge"),
            Hood("Park Slope", 40.6720, -73.9800, "nyc-park-slope"),
            Hood("Williamsburg", 40.7130, -73.9590, "nyc-williamsburg")),
        Borough("Queens",
            Hood("Long Island City", 40.7460, -73.9480, "nyc-long-island-city"),
            Hood("Astoria", 40.7660, -73.9200, "nyc-astoria"),
            Hood("Jackson Heights", 40.7560, -73.8850, "nyc-jackson-heights"),
            Hood("Flushing", 40.7590, -73.8300, "nyc-flushing"),
            Hood("Rockaway Beach", 40.5850, -73.8150, "nyc-rockaway-beach")),
        Borough("Manhattan",
            Hood("Lower Manhattan", 40.7075, -74.0080, "nyc-lower-manhattan"),
            Hood("Greenwich Village", 40.7330, -74.0000, "nyc-greenwich-village"),
            Hood("Midtown", 40.7549, -73.9840, "new-york"),
            Hood("Upper West Side", 40.7870, -73.9750, "nyc-upper-west-side"),
            Hood("Harlem", 40.8100, -73.9450, "nyc-harlem")),
        Borough("The Bronx",
            Hood("Mott Haven", 40.8090, -73.9230, "nyc-mott-haven"),
            Hood("Concourse", 40.8280, -73.9220, "nyc-concourse"),
            Hood("Parkchester", 40.8370, -73.8600, "nyc-parkchester"),
            Hood("Fordham", 40.8610, -73.8900, "nyc-fordham"),
            Hood("City Island", 40.8470, -73.7860, "nyc-city-island")),
        Borough("Staten Island",
            Hood("St. George", 40.6430, -74.0760, "nyc-st-george"),
            Hood("Stapleton", 40.6270, -74.0770, "nyc-stapleton"),
            Hood("New Dorp", 40.5730, -74.1170, "nyc-new-dorp"),
            Hood("Great Kills", 40.5540, -74.1510, "nyc-great-kills"),
            Hood("Tottenville", 40.5120, -74.2440, "nyc-tottenville")),
    };

    public static int StageCount
    {
        get { int n = 0; foreach (var b in Boroughs) n += b.Neighborhoods.Length; return n; }
    }

    // Stage index counts neighborhoods from the start of the campaign (0 = Coney Island).
    public static CityChoice Stage(int index, out CampaignBorough borough, out int inBorough)
    {
        borough = null; inBorough = 0;
        foreach (var b in Boroughs)
        {
            if (index < b.Neighborhoods.Length) { borough = b; inBorough = index; return b.Neighborhoods[index]; }
            index -= b.Neighborhoods.Length;
        }
        return null;
    }

    public static bool IsLastInBorough(int index)
    {
        Stage(index, out var b, out int i);
        return b != null && i == b.Neighborhoods.Length - 1;
    }

    private static CampaignBorough Borough(string name, params CityChoice[] hoods)
    {
        foreach (var h in hoods) h.Label = $"{h.CityName}, {name}";
        return new CampaignBorough { Name = name, Neighborhoods = hoods };
    }

    private static CityChoice Hood(string name, double lat, double lon, string file) =>
        new CityChoice { CityName = name, Lat = lat, Lon = lon, BakedFile = file };
}
