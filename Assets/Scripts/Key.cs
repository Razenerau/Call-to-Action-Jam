using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class Key : MonoBehaviour
{
    public TextMeshProUGUI Letter;

    public void OnClick()
    {
        if (!SceneTimer.timerIsRunning) return;

        KeyboardManager.Instance.OnKeyClick(Letter.text);
        
    }
}
