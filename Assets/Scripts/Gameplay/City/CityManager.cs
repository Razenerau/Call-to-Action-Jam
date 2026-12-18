using System.Collections.Generic;
using UnityEngine;

// Runs the city (see "NPC: Districts and population", "NPC: City view screen" and "NPC: Ghost towns"
// in the planner doc): makes a city, unlocks districts as the total data mined grows, lends humans
// to the clicker screen, and moves on to a new city once nobody is left.
// EnemyController adds this by itself when the scene doesn't have one. Add it to a scene object
// yourself to tune the numbers below in the Inspector.
public class CityManager : MonoBehaviour
{
    public static CityManager Instance { get; private set; }

    [Tooltip("0 makes a different city every game. Any other number always makes the same city.")]
    public int Seed = 0;

    [Tooltip("Total data mined needed for each district, in unlock order. The first is the starting district.")]
    public double[] UnlockThresholds = { 0, 500, 5e3, 5e4, 5e5, 5e6, 5e7, 5e8, 5e9 };

    [Tooltip("Humans living in each district, in unlock order.")]
    public int[] Populations = { 8, 10, 12, 14, 16, 18, 20, 22, 24 };

    public CityMap Map { get; private set; }
    public CityModel Model { get; private set; }
    public CityView View { get; private set; }
    public bool IsOpen => View != null && View.IsOpen;
    public int CityNumber { get; private set; } = 1;

    private int _seed;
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
        NewCity(Seed != 0 ? Seed : Random.Range(1, int.MaxValue));
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        View = CityView.Create(this);
    }

    private void NewCity(int seed)
    {
        _seed = seed;
        Map = CityMapGenerator.Generate(seed);

        var names = new List<string>();
        foreach (CityDistrictInfo d in Map.Districts) names.Add(d.Name);

        Model = new CityModel(Map.CityName, names, UnlockOrder(Map), UnlockThresholds, Populations, seed);
        Model.UpdateUnlocks(TotalDataMined()); // the starting district, quietly
        Model.DistrictUnlocked += OnDistrictUnlocked;
    }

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

    private void Update()
    {
        Model.UpdateUnlocks(TotalDataMined());
        if (View != null && Model.NoHumansLeft) View.ShowNoHumansLeft();
    }

    private void OnDistrictUnlocked(int district)
    {
        if (View != null) View.ShowToast($"New district unlocked: {Model.Districts[district].Name}");
    }

    // Called from the "Move to the next city?" prompt. For now this makes a new city and keeps your data;
    // the prestige reset and development points come with the end game and prestige task.
    public void MoveToNextCity()
    {
        CityNumber++;
        NewCity(unchecked(_seed * 31 + 17));
        if (View != null) View.BuildCity();
    }
}
