using System.Collections;
using TMPro;
using UnityEngine;

// Runs the 3-2-1 countdown at the start of the Main scene and then starts gameplay.
// The old 1-minute time limit is off by default (see "Remove Timer" in the planner doc):
// the game now keeps going until the player takes over the world.
public class SceneTimer : MonoBehaviour
{
    [Header("Timer Settings")]
    [Tooltip("Turn on to bring back the old jam rule where the game ends after a time limit.")]
    [SerializeField] private bool hasTimeLimit = false;
    [SerializeField] private float timeRemaining = 60f; // only used when hasTimeLimit is on
    [SerializeField] private GameObject EndScreen;

    [Header("UI Reference (Optional)")]
    [SerializeField] private TextMeshProUGUI timerText; // Assign a TextMeshPro UI element in Inspector
    public TextMeshProUGUI CountdownText;
    [Tooltip("No 3, 2, 1 when the game carries on from a saved game.")]
    [SerializeField] private bool skipCountdownWhenContinuing = true;

    // True once the start countdown has finished and the player can play.
    // (Name kept so the existing scripts and scene don't need rewiring.)
    public static bool timerIsRunning = false;

    private void Awake()
    {
        // Static fields survive scene reloads, so reset it whenever Main loads again.
        timerIsRunning = false;

        if (!hasTimeLimit) HideTimerDisplay();
    }

    private void Start()
    {
        StartCoroutine(PrepareForStart());
    }

    private IEnumerator PrepareForStart()
    {
        yield return new WaitForEndOfFrame();
        // Wait for the player to pick a city (see CityManager).
        while (CityManager.Instance != null && !CityManager.Instance.IsReady) yield return null;
        if (skipCountdownWhenContinuing && SaveGame.Enabled && SaveGame.Loaded != null)
        {
            timerIsRunning = true;
            yield break;
        }
        string temp = CountdownText.text;
        CountdownText.text = "3";
        yield return new WaitForSeconds(1);
        CountdownText.text = "2";
        yield return new WaitForSeconds(1);
        CountdownText.text = "1";
        yield return new WaitForSeconds(1);

        CountdownText.text = temp;

        timerIsRunning = true;
    }

    private void Update()
    {
        if (!timerIsRunning || !hasTimeLimit) return;

        if (timeRemaining > 0)
        {
            timeRemaining -= Time.deltaTime;
            UpdateTimerDisplay(timeRemaining);
        }
        else
        {
            timeRemaining = 0;
            timerIsRunning = false;
            LoadNextScene();
        }
    }

    private void HideTimerDisplay()
    {
        if (timerText == null) return;

        // The countdown text sits inside a "Timer" panel in the Main scene; hide the whole panel.
        Transform parent = timerText.transform.parent;
        if (parent != null && parent.name == "Timer") parent.gameObject.SetActive(false);
        else timerText.gameObject.SetActive(false);
    }

    private void UpdateTimerDisplay(float currentTime)
    {
        if (timerText == null) return;

        if (timeRemaining <= 10)
        {
            timerText.color = Color.red;
        }

        // Formats the time into MM:SS format
        float minutes = Mathf.FloorToInt(currentTime / 60);
        float seconds = Mathf.FloorToInt(currentTime % 60);

        timerText.text = string.Format("{0:00}:{1:00}", minutes, seconds);
    }

    private void LoadNextScene()
    {
        EndScreen.SetActive(true);
    }
}
