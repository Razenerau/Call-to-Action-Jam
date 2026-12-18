// The cities on the start screen: 10 popular real cities, 3 fictional ones from public domain legends,
// and "Other", where the player types any city name and its streets are downloaded from OpenStreetMap.
public class CityChoice
{
    public string Label;        // what the button says
    public string CityName;     // name shown in the game
    public double Lat, Lon;     // middle of the map, for real cities
    public string BakedFile;    // Resources/Cities/<file>.txt, if the streets are baked into the game
    public bool Fictional;
    public CityTheme Theme;
    public string Query;        // typed by the player ("Other")

    public bool IsReal => !Fictional;
}

public static class CityPresets
{
    public static readonly CityChoice[] Popular =
    {
        Real("New York", "USA", 40.7549, -73.9840, "new-york"),
        Real("London", "UK", 51.5080, -0.1281, "london"),
        Real("Paris", "France", 48.8566, 2.3522, "paris"),
        Real("Tokyo", "Japan", 35.6812, 139.7671, "tokyo"),
        Real("Dubai", "UAE", 25.1972, 55.2744, "dubai"),
        Real("Singapore", "Singapore", 1.2834, 103.8510, "singapore"),
        Real("Istanbul", "Turkey", 41.0086, 28.9802, "istanbul"),
        Real("Bangkok", "Thailand", 13.7465, 100.5348, "bangkok"),
        Real("Rome", "Italy", 41.8986, 12.4769, "rome"),
        Real("Barcelona", "Spain", 41.3874, 2.1686, "barcelona"),
    };

    // Legendary cities that nobody owns, so they're free to use.
    public static readonly CityChoice[] Fictional =
    {
        new CityChoice { Label = "Atlantis", CityName = "Atlantis", Fictional = true, Theme = CityTheme.Atlantis },
        new CityChoice { Label = "Camelot", CityName = "Camelot", Fictional = true, Theme = CityTheme.Camelot },
        new CityChoice { Label = "El Dorado", CityName = "El Dorado", Fictional = true, Theme = CityTheme.ElDorado },
    };

    private static CityChoice Real(string city, string country, double lat, double lon, string file) =>
        new CityChoice { Label = $"{city}, {country}", CityName = city, Lat = lat, Lon = lon, BakedFile = file };

    public static CityChoice Typed(string query)
    {
        string name = query.Trim();
        if (name.Length > 0) name = char.ToUpperInvariant(name[0]) + name.Substring(1);
        return new CityChoice { Label = name, CityName = name, Query = query.Trim() };
    }
}
