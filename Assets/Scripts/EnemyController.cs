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

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        ReductionRate = 0;
    }
    public void SpawnEnemy()
    {
        if (!SceneTimer.timerIsRunning) return;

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

        Debug.Log($"Array: {inactiveEnemies} of size: {inactiveEnemies.Count}");

        int randSprite = Random.Range(0, EnemySprites.Count);
        int randText = Random.Range(0, EnemyTexts.Count);

        inactiveEnemies[rand].GetComponentInChildren<Image>().sprite = EnemySprites[randSprite];
        inactiveEnemies[rand].GetComponentInChildren<TextMeshProUGUI>().text = EnemyTexts[randText];
        inactiveEnemies[rand].gameObject.SetActive(true);
        inactiveEnemies[rand].transform.SetParent(ActiveEnemies);
    }

    public void OnEnemyKilled(GameObject killedEnemy)
    {
        killedEnemy.transform.SetParent(InactiveEnemies);
        killedEnemy.SetActive(false);

        SoundManager.PlaySound(SoundType.DEATH);

        StartCoroutine(BloodSplash(killedEnemy.transform.position));
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        EachEnemyRate = GameManager.instance.CurrentResourceCount * 0.02f;
        ReductionRate = EachEnemyRate * ActiveEnemies.childCount / 50;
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
            GameObject ft = Instantiate(FloatingTextPreFab, enemy.position, Quaternion.identity);
            ft.transform.SetParent(FloatingTextParent.transform);
            ft.GetComponent<FloatingText>().Setup(EachEnemyRate, Color.red, "-");
        }
    }
}
