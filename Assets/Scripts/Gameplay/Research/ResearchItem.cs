using BreakInfinity;
using UnityEngine;

// What a research item does when it's done. Level is which step of that kind it is (Typing Streak III = 3).
public enum ResearchEffect
{
    None,
    TypingStreak,    // each level allows one more streak tier (MAX = all 6)
    LongerStreak,    // each level makes the streak timer last longer; the last one adds the streak freeze
    DeployDrones,    // opens the city and gives pigeons to place
    Synthesis,       // which power-ups killed humans can drop
    CloudComputing,  // how long the game keeps mining while it's closed
    Takeover         // tap cars, detonate gravestones, pick up several humans
}

public enum DataUnit { Bytes, KB, MB, GB, TB, PB, EB }

// One box of the research tree (see "Research Tree" in the planner doc). Made by AI Takeover > Make research
// tree in Assets/Research/Items; change any of them in the Inspector. Nothing is spent on research: once the
// player picks an item, the data they mine from then on fills its bar until it reaches Data Needed.
[CreateAssetMenu(menuName = "AI Takeover/Research Item", fileName = "Research Item")]
public class ResearchItem : ScriptableObject
{
    [Tooltip("The name in the box's header.")]
    public string Title;
    [TextArea(2, 6)]
    [Tooltip("What it does, shown when the box is tapped.")]
    public string Description;
    [Tooltip("The picture in the middle of the box.")]
    public Sprite Illustration;

    [Header("Data to mine after it's chosen")]
    public float DataAmount = 1f;
    public DataUnit Unit = DataUnit.MB;

    [Header("Tree")]
    [Tooltip("All of these have to be done before it can be researched. Empty: it's one of the first items.")]
    public ResearchItem[] Prerequisites = new ResearchItem[0];
    [Tooltip("The column it's drawn in (0 = left).")]
    public int Branch;

    [Header("Effect")]
    public ResearchEffect Effect;
    [Tooltip("Which step of its kind it is (Typing Streak III = 3).")]
    public int Level = 1;
    [Tooltip("Pigeons it gives by itself (the Deploy Drones items).")]
    public int Pigeons;
    [Tooltip("Its share of the bonus pigeons, shown in the small box next to it. The game splits 3 pigeons per " +
             "populated district (minus the ones Deploy Drones gives) over all items by this weight. 0: no bonus.")]
    public float BonusPigeonWeight;

    // Saved by this name, so keep it when renaming the title.
    public string Id => name;

    public BigDouble DataNeeded => (BigDouble)DataAmount * BigDouble.Pow(1024, (long)Unit);
}
