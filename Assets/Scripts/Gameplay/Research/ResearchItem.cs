using BreakInfinity;
using UnityEngine;

// What a research item does when it's done. Level is which step of that kind it is (Typing Streak III = 3).
public enum ResearchEffect
{
    None,
    TypingStreak,    // each level allows one more streak tier (MAX = all 6)
    LongerStreak,    // each level makes the streak timer last longer; the last one adds the streak freeze
    DeployDrones,    // I: pigeons and protests begin, Automate opens; II to V: more pigeons, protests come sooner
    Synthesis,       // old walkable city only: which power-ups killed humans can drop (no longer in the tree)
    CloudComputing,  // how long the game keeps mining while it's closed
    Takeover,        // old walkable city only: tap cars, detonate gravestones (no longer in the tree)
    // Protest round upgrades (bought with protesters killed). Level is the upgrade's level.
    ProtestBattery,  // each level: placements use 1% less battery; level 11: none
    ProtestRespawn,  // no longer used (pigeons used up stay gone for the protest): Extra Drone replaced it
    ProtestLure,     // pigeons on the ground lure in a 7x7 square
    ProtestExplosion,// oil trucks explode in a 5x5 square
    ProtestHydrant,  // water reaches 1 square farther each level; level 4: to the edge
    ProtestGas,      // trash can gas in a 5x5 square
    ProtestPigeons,    // each level: one more pigeon a round (Extra Drone)
    ProtestHydrants,   // hydrants come in protest rounds (Hydrant Hack)
    ProtestCars,       // cars come in protest rounds (Car Hack)
    ProtestTrashcans,  // trash cans come in protest rounds (Trash Can Hack)
    ProtestMowers,     // lawn mowers come in protest rounds (Mower Hack)
    ProtestOilTrucks,  // oil trucks come in protest rounds (Oil Truck Hack)
    ProtestBatteryTime, // each level: 5 more seconds of battery in protest rounds (Bigger Battery, paid with data)
    GameTakeover,      // the end of the game: the ending screen, then the next prestige in the next city (GamePrestige)
}

public enum DataUnit { Bytes, KB, MB, GB, TB, PB, EB }

// One box of the research tree (see "Research Tree" in the planner doc). Made by AI Takeover > Make research
// tree in Assets/Research/Items; change any of them in the Inspector. Nothing is spent on research: once the
// player picks an item, the data they mine from then on fills its bar until it reaches Data Needed.
// Items Paid With Kills are different: they're researched at once, by spending protesters killed in protest rounds.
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

    [Header("Or paid with protesters killed")]
    [Tooltip("On: researched at once by spending this many protesters killed in protest rounds (no data to mine, " +
             "and it doesn't take the place of the research being mined).")]
    public bool PaidWithKills;
    public int KillsNeeded = 10;

    [Header("Tree")]
    [Tooltip("All of these have to be done before it can be researched. Empty: it's one of the first items.")]
    public ResearchItem[] Prerequisites = new ResearchItem[0];
    [Tooltip("Its chain (Make research tree picks the box's picture by it). Where the box is drawn is its place in the scene.")]
    public int Branch;
    [Tooltip("The ring (chapter) of the tree it sits on. Boxes with the same ring name are joined by a circle, with the " +
             "ring's name and how many of them are done in its middle. Empty: not on a ring.")]
    public string Ring;

    [Header("Effect")]
    public ResearchEffect Effect;
    [Tooltip("Which step of its kind it is (Typing Streak III = 3).")]
    public int Level = 1;
    [Tooltip("Pigeons it gives by itself (the Deploy Drones items).")]
    public int Pigeons;
    [Tooltip("Its share of the bonus pigeons, shown in the small box next to it. The game splits 3 pigeons per " +
             "populated district (minus the ones Deploy Drones gives) over all items by this weight. 0: no bonus.")]
    public float BonusPigeonWeight;

    // Which version of AI Takeover > Make research tree last brought it up to date (it changes items it made before
    // only once per version, so what's changed in the Inspector afterwards stays).
    [SerializeField, HideInInspector] public int MakerVersion;

    // Saved by this name, so keep it when renaming the title.
    public string Id => name;

    // The text shown in the game: for Wide Lure, any "7x7 square instead of 5x5" shows the real lure sizes
    // (Protest Round > Wide Lure Size and Lure Size).
    public string ShownDescription
    {
        get
        {
            if (Effect != ResearchEffect.ProtestLure || string.IsNullOrEmpty(Description)) return Description;
            return System.Text.RegularExpressions.Regex.Replace(Description, @"\d+x\d+ square instead of \d+x\d+",
                $"{ProtestRound.WideLureSquare}x{ProtestRound.WideLureSquare} square instead of {ProtestRound.LureSquare}x{ProtestRound.LureSquare}");
        }
    }

    public BigDouble DataNeeded => (BigDouble)DataAmount * BigDouble.Pow(1024, (long)Unit);
}
