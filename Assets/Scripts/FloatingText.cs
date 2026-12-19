using BreakInfinity;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class FloatingText : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI textMesh;
    [SerializeField] private float moveSpeed = 1.5f;
    [SerializeField] private float fadeDuration = 1.0f;

    private Color initialColor;
    private float timer = 0f;

    // Call this immediately after instantiating to setup text and values
    public void Setup(BigDouble dataLost, Color color, string prefix)
    {
        if (textMesh == null)
            textMesh = GetComponent<TextMeshProUGUI>();

        // Displays loss with a minus sign (Format string can be adjusted based on your BigDouble library)
        textMesh.text = prefix + Adding.FormatBytes(dataLost);
        initialColor = color;
    }

    private void Update()
    {
        // 1. Move upwards
        transform.position += Vector3.up * moveSpeed * Time.deltaTime;

        // 2. Fade out over time
        timer += Time.deltaTime;
        float alpha = Mathf.Lerp(1f, 0f, timer / fadeDuration);
        textMesh.color = new Color(initialColor.r, initialColor.g, initialColor.b, alpha);

        // 3. Destroy object once fully transparent
        if (timer >= fadeDuration)
        {
            Destroy(gameObject);
        }
    }
}
