using System;
using System.Collections.Generic;

// Who is alive where (see "NPC: Districts and population" and "NPC: Ghost towns" in the planner doc).
// Each district has a fixed number of humans and unlocks once the total data mined passes its threshold.
// Humans that are killed never come back, so a district with nobody left becomes a ghost town.
// The clicker's NPCs are humans borrowed from unlocked districts: killing one there counts here too.
// Plain C# with no Unity types, so it can be tested outside the editor.
public class CityDistrict
{
    public string Name;
    public double UnlockAt;     // total data mined needed
    public int Population;      // humans at the start
    public int Alive;
    public int OnClicker;       // alive humans currently out on the clicker screen
    public bool Unlocked;

    // Emptied by the player. An area where nobody ever lived (water, a park with no streets) is never one, so it's
    // not gray and never says "cleared".
    public bool IsGhostTown => Unlocked && Population > 0 && Alive == 0;
    // Alive humans that are walking around the city (not out on the clicker).
    public int InCity => Math.Max(0, Alive - OnClicker);
}

public class CityModel
{
    public readonly List<CityDistrict> Districts = new List<CityDistrict>();
    public string CityName;

    public event Action<int> DistrictUnlocked;
    public event Action<int> DistrictEmptied;
    public event Action Changed;

    private readonly Random _rng;

    // unlockOrder: district indexes in the order they unlock; thresholds and populations follow that order.
    public CityModel(string cityName, IList<string> districtNames, IList<int> unlockOrder,
        IList<double> thresholds, IList<int> populations, int seed)
    {
        CityName = cityName;
        _rng = new Random(seed);
        for (int i = 0; i < districtNames.Count; i++)
            Districts.Add(new CityDistrict { Name = districtNames[i] });

        for (int order = 0; order < unlockOrder.Count; order++)
        {
            CityDistrict d = Districts[unlockOrder[order]];
            d.UnlockAt = thresholds[Math.Min(order, thresholds.Count - 1)];
            d.Population = populations[Math.Min(order, populations.Count - 1)];
            d.Alive = d.Population;
        }
    }

    public int TotalAlive
    {
        get { int n = 0; foreach (CityDistrict d in Districts) n += d.Alive; return n; }
    }

    public bool AllUnlocked => Districts.TrueForAll(d => d.Unlocked);
    // The whole city is empty: time to move to the next city.
    public bool NoHumansLeft => AllUnlocked && TotalAlive == 0;

    // Unlocks every district whose threshold is reached. Returns how many were unlocked now.
    // Unlocks districts whose cost has been mined, cheapest first, at most maxCount of them in one go.
    // `allowed`: districts that may open (with the research tree: the ones with a pigeon in them).
    public int UpdateUnlocks(double totalDataMined, int maxCount = int.MaxValue, Func<int, bool> allowed = null)
    {
        int count = 0;
        while (count < maxCount)
        {
            int next = -1;
            for (int i = 0; i < Districts.Count; i++)
            {
                CityDistrict d = Districts[i];
                if (d.Unlocked || totalDataMined < d.UnlockAt) continue;
                if (allowed != null && !allowed(i)) continue;
                if (next < 0 || d.UnlockAt < Districts[next].UnlockAt) next = i;
            }
            if (next < 0) break;
            Districts[next].Unlocked = true;
            count++;
            DistrictUnlocked?.Invoke(next);
        }
        if (count > 0) Changed?.Invoke();
        return count;
    }

    // The first area moves to where the first pigeon went: `to` opens in place of `from` and takes over its cost
    // and population, and `from` closes again with the cost and population `to` had (its dead stay dead).
    public void MoveFirstArea(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Districts.Count || to >= Districts.Count) return;
        CityDistrict a = Districts[from], b = Districts[to];
        int killed = Math.Max(0, a.Population - a.Alive);
        (a.UnlockAt, b.UnlockAt) = (b.UnlockAt, a.UnlockAt);
        (a.Population, b.Population) = (b.Population, a.Population);
        b.Alive = b.Population;
        a.Alive = Math.Max(a.OnClicker, a.Population - killed);
        a.Unlocked = false;
        b.Unlocked = true;
        DistrictUnlocked?.Invoke(to);
        Changed?.Invoke();
    }

    public int UnlockedCount
    {
        get
        {
            int n = 0;
            foreach (CityDistrict d in Districts) if (d.Unlocked) n++;
            return n;
        }
    }

    // An unlocked district with humans walking around, picked at random (busier districts more often),
    // or -1 when there is none. Nobody is taken out yet.
    public int PickBusyDistrict()
    {
        int total = 0;
        foreach (CityDistrict d in Districts) if (d.Unlocked) total += d.InCity;
        if (total == 0) return -1;
        int pick = _rng.Next(total);
        for (int i = 0; i < Districts.Count; i++)
        {
            CityDistrict d = Districts[i];
            if (!d.Unlocked) continue;
            if (pick < d.InCity) return i;
            pick -= d.InCity;
        }
        return -1;
    }

    // Picks an unlocked district with humans walking around and sends one of them to the clicker.
    // Returns the district, or -1 when nobody is available (dead or locked districts don't spawn).
    public int TakeHumanForClicker()
    {
        int total = 0;
        foreach (CityDistrict d in Districts) if (d.Unlocked) total += d.InCity;
        if (total == 0) return -1;

        int pick = _rng.Next(total);
        for (int i = 0; i < Districts.Count; i++)
        {
            CityDistrict d = Districts[i];
            if (!d.Unlocked) continue;
            if (pick < d.InCity)
            {
                d.OnClicker++;
                Changed?.Invoke();
                return i;
            }
            pick -= d.InCity;
        }
        return -1;
    }

    // Sends one human of this district out to protest. False if it's locked or nobody is walking around there.
    public bool TakeHumanFrom(int district)
    {
        if (district < 0 || district >= Districts.Count) return false;
        CityDistrict d = Districts[district];
        if (!d.Unlocked || d.InCity <= 0) return false;
        d.OnClicker++;
        Changed?.Invoke();
        return true;
    }

    // A human from this district died, on the clicker or in the city.
    public void Kill(int district, bool wasOnClicker)
    {
        if (district < 0 || district >= Districts.Count) return;
        CityDistrict d = Districts[district];
        if (d.Alive <= 0)
        {
            // Its area was cleared by a protest round while this human was out on the clicker: still a kill.
            GameStats.Killed(wasOnClicker);
            if (wasOnClicker && d.OnClicker > 0) d.OnClicker--;
            return;
        }
        d.Alive--;
        GameStats.Killed(wasOnClicker);
        if (wasOnClicker && d.OnClicker > 0) d.OnClicker--;
        Changed?.Invoke();
        if (d.Alive == 0) DistrictEmptied?.Invoke(district);
    }

    // A protester of a protest round (ProtestRound) was taken: one human fewer in its area.
    public void KillProtester(int district)
    {
        GameStats.Killed(true);
        if (district < 0 || district >= Districts.Count) return;
        CityDistrict d = Districts[district];
        if (d.Alive <= d.OnClicker) return;   // nobody left there but the humans out on the clicker
        d.Alive--;
        Changed?.Invoke();
        if (d.Alive == 0) DistrictEmptied?.Invoke(district);
    }

    // A protest round took most of its protesters: the area is cleared (gray on the city map, no more rounds there).
    public void ClearDistrict(int district)
    {
        if (district < 0 || district >= Districts.Count) return;
        CityDistrict d = Districts[district];
        if (d.Alive == 0) return;
        d.Alive = 0;
        d.OnClicker = 0;
        Changed?.Invoke();
        DistrictEmptied?.Invoke(district);
    }
}
