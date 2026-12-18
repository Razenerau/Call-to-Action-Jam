using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class EnemyController : MonoBehaviour
{
    public List<GameObject> EnemyList;
    public Transform ActiveEnemies;
    public Transform InactiveEnemies;
    public Transform Blood;
    public static EnemyController Instance;
    public BigDouble ReductionRate;
    public BigDouble EachEnemyRate;
    public GameObject BloodSplashPrefab;
    public int SpawnRate = 6;
    public List<Sprite> EnemySprites;
    public List<string> EnemyTexts;

    //floating text
    public GameObject FloatingTextPreFab;
    public GameObject FloatingTextParent;

    [Header("Killing NPCs")]
    [Tooltip("Killing an NPC gives back the data it stole times this. Special events can raise it.")]
    public float KillRefundMultiplier = 1.1f;
    [Tooltip("Off by default: NPCs are killed by drag and drop. Rare events can turn tap-to-kill on.")]
    [SerializeField] private bool _clickToKillEnabled = false;
    public Color RefundTextColor = new Color(0.22f, 1f, 0f, 1f);

    [Header("Kill zones (ways to kill)")]
    [Tooltip("When the scene has no KillZone objects, these placeholder ones are created at startup (positions in canvas units from the screen centre).")]
    public bool CreateDefaultKillZones = true;
    public List<KillZoneSpawn> DefaultKillZones = new List<KillZoneSpawn>
    {
        new KillZoneSpawn(KillZoneType.Pigeon, new Vector2(-430f, -10f)),
        new KillZoneSpawn(KillZoneType.Pigeon, new Vector2(250f, 665f)),
        new KillZoneSpawn(KillZoneType.TrashCan, new Vector2(440f, 150f)),
    };

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        ReductionRate = 0;
        SetupNpcs();

        // The city: NPCs on this screen are humans from its unlocked districts.
        CityManager.Ensure(gameObject);
    }

    private void Start()
    {
        if (CreateDefaultKillZones && FindObjectsOfType<KillZone>().Length == 0)
        {
            // Put the zones just above the blood layer so NPCs are drawn on top of them.
            RectTransform container = PlaceholderShapes.AddEmpty(transform, "Kill Zones", Vector2.zero);
            if (Blood != null && Blood.parent == transform) container.SetSiblingIndex(Blood.GetSiblingIndex() + 1);
            foreach (KillZoneSpawn spawn in DefaultKillZones)
            {
                KillZone.Create(container, spawn.Type, spawn.Position);
            }
        }
    }

    // Adds drag-and-drop killing to every NPC and turns off the old tap-to-kill button.
    private void SetupNpcs()
    {
        List<Transform> npcs = new List<Transform>();
        foreach (GameObject enemy in EnemyList) if (enemy != null) npcs.Add(enemy.transform);
        foreach (Transform child in ActiveEnemies) if (!npcs.Contains(child)) npcs.Add(child);
        foreach (Transform child in InactiveEnemies) if (!npcs.Contains(child)) npcs.Add(child);

        foreach (Transform npc in npcs)
        {
            NpcDragKill drag = npc.GetComponent<NpcDragKill>();
            if (drag == null) drag = npc.gameObject.AddComponent<NpcDragKill>();
            drag.Init();
            drag.ResetForSpawn();
        }

        SetClickToKill(_clickToKillEnabled);
    }

    public bool ClickToKillEnabled => _clickToKillEnabled;

    // For future special events: lets the player kill NPCs with a single tap again.
    public void SetClickToKill(bool enabled)
    {
        _clickToKillEnabled = enabled;
        foreach (Transform parent in new[] { ActiveEnemies, InactiveEnemies })
        {
            foreach (Transform npc in parent)
            {
                Button button = npc.GetComponent<Button>();
                if (button != null) button.enabled = enabled;
            }
        }
    }
    public void SpawnEnemy()
    {
        if (!SceneTimer.timerIsRunning) return;
        CityManager city = CityManager.Instance;
        if (city != null && (city.IsOpen || !city.IsReady)) return;

        if (Random.Range(0, 101) >= SpawnRate)
        {
            if (SpawnRate > 15) SpawnRate = Random.Range(4, 8);
            else if (4 <= Random.Range(0, 101)) SpawnRate++;
            return;
        }

        if (InactiveEnemies.childCount == 0) return;

        int rand = Random.Range(0, InactiveEnemies.childCount);

        List<GameObject> inactiveEnemies = new List<GameObject> ();

        foreach (Transform child in InactiveEnemies)
        {
            inactiveEnemies.Add(child.gameObject);
        }

        // Borrow a human from an unlocked district. Nobody left there means nobody shows up.
        int district = -1;
        if (city != null)
        {
            district = city.Model.TakeHumanForClicker();
            if (district < 0) return;
        }

        int randSprite = Random.Range(0, EnemySprites.Count);
        int randText = Random.Range(0, EnemyTexts.Count);

        inactiveEnemies[rand].GetComponentInChildren<Image>().sprite = EnemySprites[randSprite];
        inactiveEnemies[rand].GetComponentInChildren<TextMeshProUGUI>().text = EnemyTexts[randText];
        NpcDragKill drag = inactiveEnemies[rand].GetComponent<NpcDragKill>();
        if (drag != null)
        {
            drag.ResetForSpawn();
            drag.District = district;
        }

        Button button = inactiveEnemies[rand].GetComponent<Button>();
        if (button != null) button.enabled = _clickToKillEnabled;

        inactiveEnemies[rand].gameObject.SetActive(true);
        inactiveEnemies[rand].transform.SetParent(ActiveEnemies);
    }

    // Kept with this exact signature: the NPC buttons in the Main scene call it from the Inspector.
    public void OnEnemyKilled(GameObject killedEnemy)
    {
        OnEnemyKilled(killedEnemy, false);
    }

    // effectsPlayed is true when the kill animation already played the death sound (and blood, if any)
    // at the moment of death, see PlayDeathEffects.
    public void OnEnemyKilled(GameObject killedEnemy, bool effectsPlayed)
    {
        Vector3 killPosition = killedEnemy.transform.position;

        // Give back what this NPC stole, with the kill bonus.
        NpcDragKill drag = killedEnemy.GetComponent<NpcDragKill>();
        if (drag != null)
        {
            BigDouble stolen = drag.Stolen;
            BigDouble refund = stolen * KillRefundMultiplier;
            if (refund > 0)
            {
                GameManager.instance.RecoverStolenData(stolen, refund);
                SpawnFloatingText(killPosition, refund, RefundTextColor, "+");
            }
            // It was one of the city's humans: one fewer in its district.
            if (drag.District >= 0 && CityManager.Instance != null) CityManager.Instance.Model.Kill(drag.District, true);
            drag.District = -1;
            drag.ResetForPool();
        }

        killedEnemy.transform.SetParent(InactiveEnemies);
        killedEnemy.SetActive(false);

        if (!effectsPlayed) PlayDeathEffects(killPosition, true);
    }

    // The death sound, plus a blood splash for kills that leave blood. Kill animations call this
    // right at the moment of death (the shot, the explosion, the car hit, the lid closing...).
    public void PlayDeathEffects(Vector3 worldPosition, bool blood)
    {
        SoundManager.PlaySound(SoundType.DEATH);
        if (blood) SpawnBlood(worldPosition);
    }

    // Spawns a blood splash at a world position, e.g. right when a gun fires or a car hits.
    public void SpawnBlood(Vector3 worldPosition)
    {
        if (BloodSplashPrefab == null || Blood == null) return;
        StartCoroutine(BloodSplash(worldPosition));
    }

    // NPCs on screen steal 2% of the player's data per second each (NPCs being held don't steal).
    void FixedUpdate()
    {
        // While the city view is open the clicker is paused.
        if (CityManager.Instance != null && CityManager.Instance.IsOpen)
        {
            ReductionRate = 0;
            return;
        }

        EachEnemyRate = GameManager.instance.CurrentResourceCount * 0.02f;
        BigDouble stolenPerEnemy = EachEnemyRate * Time.fixedDeltaTime;

        int stealing = 0;
        foreach (Transform enemy in ActiveEnemies)
        {
            NpcDragKill drag = enemy.GetComponent<NpcDragKill>();
            if (drag != null)
            {
                if (drag.IsHeld || drag.IsDying) continue;
                drag.AddStolen(stolenPerEnemy);
            }
            stealing++;
        }

        ReductionRate = stolenPerEnemy * stealing;
        GameManager.instance.CurrentResourceCount -= ReductionRate;
    }

    private IEnumerator BloodSplash(Vector3 pos)
    {
        GameObject bs = Instantiate(BloodSplashPrefab, pos, Quaternion.identity);
        bs.transform.position = pos;
        bs.transform.SetParent(Blood.transform);
        yield return new WaitForSeconds(2);
        Destroy(bs);
    }

    public void DataLostParticles()
    {
        foreach(Transform enemy in ActiveEnemies)
        {
            NpcDragKill drag = enemy.GetComponent<NpcDragKill>();
            if (drag != null && (drag.IsHeld || drag.IsDying)) continue;
            SpawnFloatingText(enemy.position, EachEnemyRate, Color.red, "-");
        }
    }

    private void SpawnFloatingText(Vector3 position, BigDouble amount, Color color, string prefix)
    {
        if (FloatingTextPreFab == null || FloatingTextParent == null) return;
        GameObject ft = Instantiate(FloatingTextPreFab, position, Quaternion.identity);
        ft.transform.SetParent(FloatingTextParent.transform);
        ft.GetComponent<FloatingText>().Setup(amount, color, prefix);
    }
}
