using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;
using BreakInfinity; // Used for smooth animations (tweens)

public class KeyboardManager : MonoBehaviour
{
    public static KeyboardManager Instance;
    public TextMeshProUGUI ScreenLetter;
    public string[] Letters;
    public List<GameObject> KeyList;
    public string TargetLetter;
    [SerializeField] private GameObject KeyFrame;
    private int _keyHintIndex = 0;

    public Image Frame;
    public Image Window;

    public Color correctColor;
    public Color wrongColor;
    public Color defaultColor;

    [Header("Floating text")]
    public GameObject floatingTextPrefab;
    public GameObject FloatingTextObject;

    private void Awake()
    {
        // Enforce the Singleton pattern so there is only ever one GameManager
        if (Instance == null)
        {
            Instance = this;
        }
    }

    private void Start()
    {
        ChooseLetter(14);
    }

    public void OnKeyClick(string Letter)
    {
        if (Letter == TargetLetter)
        {
            OnCorrectClicked();
            StartCoroutine(CorrectLetter());
            SoundManager.PlaySound(SoundType.CORRECT);
        }
        else
        {
            StartCoroutine(WrongLetter());
            SoundManager.PlaySound(SoundType.WRONG);
        }

        ChooseLetter();
    }

    private void ChooseLetter()
    {
        int rand = Random.Range(0, Letters.Length);
        TargetLetter = Letters[rand];

        UpdateUI(rand);
    }

    private void ChooseLetter(int letterNum)
    {
        TargetLetter = Letters[letterNum];
        ScreenLetter.text = TargetLetter;
    }

    private void UpdateUI(int index)
    {
        ScreenLetter.text = TargetLetter;

        SpawnDataGainedText(GameManager.instance.ResourcePerClickUpgrade, KeyFrame.transform);

        if (_keyHintIndex < 10)
        {
            _keyHintIndex++;
        }
        else KeyFrame.gameObject.SetActive(false);

        KeyFrame.transform.position = KeyList[index].transform.position;
            
        
        
    }

    private IEnumerator CorrectLetter()
    {
        Frame.color = correctColor;
        yield return new WaitForSeconds(0.25f);
        Frame.color = defaultColor;
    }
    private IEnumerator WrongLetter()
    {
        Frame.color = wrongColor;
        yield return new WaitForSeconds(0.5f);
        Frame.color = defaultColor;
    }

    public void OnCorrectClicked()
    {


        GameManager.instance.IncreaseCount();
        GameObject resourceObject = Frame.gameObject;

        // DOTween animations: Scale up slightly on click, then shrink back to normal size
        resourceObject.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(ResourceScaleBack);
        //Window.transform.DOBlendableScaleBy(new Vector3(0.05f, 0.05f, 0.05f), 0.05f).OnComplete(ResourceScaleBack);
    }

    // Helper method to reset resource size after click animation
    private void ResourceScaleBack()
    {
        GameObject resourceObject = Frame.gameObject;
        resourceObject.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
        //Window.transform.DOBlendableScaleBy(new Vector3(-0.05f, -0.05f, -0.05f), 0.05f);
    }

    public void SpawnDataGainedText(BigDouble dataGained, Transform location)
    {
        if (floatingTextPrefab == null || location == null) return;

        // Instantiate the prefab at the target location's position and rotation
        GameObject spawnedObj = Instantiate(floatingTextPrefab, location.position, Quaternion.identity);

        spawnedObj.transform.SetParent(FloatingTextObject.transform);

        // Setup the floating text data
        FloatingText floatingText = spawnedObj.GetComponent<FloatingText>();
        if (floatingText != null)
        {
            floatingText.Setup(dataGained, Color.green, "+");
        }
    }
}
