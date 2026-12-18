using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneTimer : MonoBehaviour
{
    [Header("Timer Settings")]
    [SerializeField] private float timeRemaining = 60f; // 1 minute in seconds
    [SerializeField] private GameObject EndScreen;

    [Header("UI Reference (Optional)")]
    [SerializeField] private TextMeshProUGUI timerText; // Assign a TextMeshPro UI element in Inspector
    public TextMeshProUGUI CountdownText;

    public static bool timerIsRunning = false;

    private void Start()
    {
        

        StartCoroutine(PrepareForStart());
    }

    private IEnumerator PrepareForStart()
    {
        
        yield return new WaitForEndOfFrame();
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
        if (!timerIsRunning) return;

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
