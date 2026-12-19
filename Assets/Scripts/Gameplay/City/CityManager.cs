using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

// Runs the city (see "NPC: Districts and population", "NPC: City view screen" and "NPC: Ghost towns"
// in the planner doc). At the start the player picks a city: one of 10 popular real cities, one of
// 3 fictional ones, or any city they type. Real streets come from OpenStreetMap: baked into the game
// for the popular cities when available, otherwise downloaded. If that fails, a made-up city with the
// same name is used. Then districts unlock as the total data mined grows, humans are lent to the
// clicker screen, and once nobody is left the player moves on to a new city.
// EnemyController adds this by itself when the scene doesn't have one. Add it to a scene object
// yourself to tune the numbers below in the Inspector.
public class CityManager : MonoBehaviour
{
    public static CityManager Instance { get; private set; }

    [Tooltip("Show the city picker at the start. Off: a made-up city is used straight away.")]
    public bool AskForCity = true;

    [Tooltip("Total data mined needed for each district, in unlock order. The first is the starting district.")]
    public double[] UnlockThresholds = { 0, 500, 5e3, 5e4, 5e5, 5e6, 5e7, 5e8, 5e9 };

    [Tooltip("Humans living in each district, in unlock order.")]
    public int[] Populations = { 8, 10, 12, 14, 16, 18, 20, 22, 24 };

    [Header("OpenStreetMap")]
    public string GeocodeUrl = "https://nominatim.openstreetmap.org/search";
    [Tooltip("Public OpenStreetMap servers, tried in order until one answers. The main one is often busy.")]
    public string[] OverpassUrls =
    {
        "https://overpass-api.de/api/interpreter",
        "https://overpass.kumi.systems/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
    };
    [Tooltip("Seconds to wait for each server before trying the next one (and in the end a made-up city).")]
    public int DownloadTimeout = 30;

    public CityMap Map { get; private set; }
    public CityModel Model { get; private set; }
    public StreetMap Street { get; private set; }   // the zoomed-in streets you walk around in
    public CityView View { get; private set; }
    public bool IsReady => Model != null;
    public bool IsOpen => View != null && View.IsOpen;
    public int CityNumber { get; private set; }

    private CityPicker _picker;
    private bool _loading;
    private bool _initialized;

    public static CityManager Ensure(GameObject host)
    {
        if (Instance != null) return Instance;
        CityManager manager = FindObjectOfType<CityManager>();
        if (manager == null) manager = host.AddComponent<CityManager>();
        manager.Init();
        return manager;
    }

    private void Awake() => Init();

    private void Init()
    {
        if (_initialized) return;
        _initialized = true;
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        View = CityView.Create(this);

        if (!AskForCity || View == null)
        {
            SetCity(CityMapGenerator.Generate(Random.Range(1, int.MaxValue)));
            return;
        }

        Canvas canvas = View.Canvas;
        _picker = CityPicker.Create(canvas, View.Font);
        _picker.Chosen += choice => { if (!_loading) StartCoroutine(Load(choice)); };
    }

    private void Update()
    {
        if (Model == null) return;
        Model.UpdateUnlocks(TotalDataMined());
        if (View != null && Model.NoHumansLeft && !_loading && (_picker == null || !_picker.gameObject.activeSelf))
            View.ShowNoHumansLeft();
    }

    // Called from the "Move to the next city?" prompt. For now this keeps your data;
    // the prestige reset and development points come with the end game and prestige task.
    public void MoveToNextCity()
    {
        if (_picker != null) _picker.ShowChoices("Choose your next city");
        else SetCity(CityMapGenerator.Generate(Random.Range(1, int.MaxValue)));
    }

    #region Loading a city

    private IEnumerator Load(CityChoice choice)
    {
        _loading = true;
        int seed = Random.Range(1, int.MaxValue);
        CityMap map = null;
        string note = null;

        if (choice.Fictional)
        {
            map = CityMapGenerator.Generate(seed, choice.Theme, choice.CityName);
        }
        else
        {
            // 1. Streets baked into the game.
            if (!string.IsNullOrEmpty(choice.BakedFile))
            {
                var baked = Resources.Load<TextAsset>("Cities/" + choice.BakedFile);
                if (baked != null)
                {
                    map = OsmGeometry.LooksLikeGeometry(baked.text)
                        ? OsmCityBuilder.BuildFromGeometry(OsmGeometry.Deserialize(baked.text), seed)
                        : OsmCityBuilder.Deserialize(baked.text, seed);
                }
            }

            // 2. Download them.
            if (map == null)
            {
                double lat = choice.Lat, lon = choice.Lon;
                bool found = string.IsNullOrEmpty(choice.Query);
                if (!found)
                {
                    _picker.ShowStatus($"Finding {choice.CityName}...");
                    yield return Geocode(choice.Query, (la, lo) => { lat = la; lon = lo; found = true; });
                }

                if (found)
                {
                    _picker.ShowStatus($"Downloading the streets of {choice.CityName}\nfrom OpenStreetMap...");
                    string json = null;
                    yield return DownloadStreets(lat, lon, result => json = result);
                    if (json != null) map = OsmCityBuilder.Build(json, lat, lon, choice.CityName, seed);
                }

                if (map == null)
                {
                    note = found
                        ? $"Couldn't download the streets of {choice.CityName}, so this is a made-up {choice.CityName}."
                        : $"Couldn't find {choice.CityName} on the map, so this is a made-up {choice.CityName}.";
                }
            }

            // 3. A made-up city with that name.
            if (map == null) map = CityMapGenerator.Generate(seed, CityTheme.Modern, choice.CityName);
        }

        if (note != null)
        {
            _picker.ShowStatus(note);
            yield return new WaitForSeconds(2.5f);
        }

        _picker.ShowStatus($"Building the streets of {map.CityName}...");
        yield return null;
        yield return null;
        _picker.Hide();
        SetCity(map);
        _loading = false;
    }

    private IEnumerator Geocode(string query, System.Action<double, double> found)
    {
        string url = $"{GeocodeUrl}?format=json&limit=1&q={UnityWebRequest.EscapeURL(query)}";
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = DownloadTimeout;
#if !UNITY_WEBGL || UNITY_EDITOR
            // OpenStreetMap's search asks apps to say who they are (browsers send the page address instead).
            request.SetRequestHeader("User-Agent", "AITakeoverGame/0.1 (Unity)");
#endif
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success) yield break;

            if (MiniJson.Parse(request.downloadHandler.text) is List<object> results && results.Count > 0 &&
                results[0] is Dictionary<string, object> first &&
                first.TryGetValue("lat", out object la) && first.TryGetValue("lon", out object lo) &&
                double.TryParse(la as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double lat) &&
                double.TryParse(lo as string, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double lon))
            {
                found(lat, lon);
            }
        }
    }

    private IEnumerator DownloadStreets(double lat, double lon, System.Action<string> done)
    {
        string query = OsmCityBuilder.OverpassQuery(lat, lon);
        foreach (string url in OverpassUrls)
        {
            if (string.IsNullOrEmpty(url)) continue;
            var form = new WWWForm();
            form.AddField("data", query);
            using (UnityWebRequest request = UnityWebRequest.Post(url, form))
            {
                request.timeout = DownloadTimeout;
                yield return request.SendWebRequest();
                // A busy server can answer "OK" with an error page instead of map data, so check for JSON.
                string text = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.text : null;
                if (text != null && text.TrimStart().StartsWith("{"))
                {
                    done(text);
                    yield break;
                }
                Debug.LogWarning($"City: OpenStreetMap download from {url} failed: {(text != null ? "server sent an error page" : request.error)}");
            }
        }
    }

    private void SetCity(CityMap map)
    {
        CityNumber++;
        Map = map;
        Street = StreetMapBuilder.Build(map, Random.Range(1, int.MaxValue));
        var names = new List<string>();
        foreach (CityDistrictInfo d in map.Districts) names.Add(d.Name);

        Model = new CityModel(map.CityName, names, UnlockOrder(map), UnlockThresholds, Populations, Random.Range(1, int.MaxValue));
        Model.UpdateUnlocks(TotalDataMined()); // the starting district, quietly
        Model.DistrictUnlocked += OnDistrictUnlocked;

        if (View != null) View.BuildCity();
    }

    #endregion

    // The starting district first, then the ones closest to it.
    private static List<int> UnlockOrder(CityMap map)
    {
        var order = new List<int>();
        for (int i = 0; i < map.Districts.Count; i++) order.Add(i);
        CityRect start = map.Districts[map.StartDistrict].Area;
        order.Sort((a, b) =>
        {
            int da = Distance(map.Districts[a].Area, start), db = Distance(map.Districts[b].Area, start);
            return da != db ? da.CompareTo(db) : a.CompareTo(b);
        });
        return order;
    }

    private static int Distance(CityRect a, CityRect b) => Mathf.Abs(a.X - b.X) / Mathf.Max(1, a.W) + Mathf.Abs(a.Y - b.Y) / Mathf.Max(1, a.H);

    private static double TotalDataMined() =>
        GameManager.instance != null ? GameManager.instance.TotalResourceCount.ToDouble() : 0.0;

    private void OnDistrictUnlocked(int district)
    {
        if (View != null) View.ShowToast($"New district unlocked: {Model.Districts[district].Name}");
    }
}
