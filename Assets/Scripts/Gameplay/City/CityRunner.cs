using UnityEngine;

// Keeps the city going no matter which screen is showing. EnemyController and CityManager sit on the
// "Enemies" object under MainGame, which the upgrade menus switch off, and a switched-off object gets no
// Update calls. That paused protests, stealing and district unlocks whenever a menu was open.
// CityManager makes this object at the top of the scene by itself; it runs the protest clock, the
// stealing, the unlocks, the city view, and the city's timed routines (loading, falling gravestones).
public class CityRunner : MonoBehaviour
{
    public static bool Running { get; private set; }

    public CityManager City;

    private void OnEnable() => Running = true;
    private void OnDisable() => Running = false;

    private void Update()
    {
        if (City != null) City.Tick();
        if (EnemyController.Instance != null) EnemyController.Instance.Tick(Time.deltaTime);
    }

    private void FixedUpdate()
    {
        if (EnemyController.Instance != null) EnemyController.Instance.FixedTick(Time.fixedDeltaTime);
    }
}
