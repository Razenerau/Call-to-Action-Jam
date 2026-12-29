using System.Collections.Generic;
using BreakInfinity;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Protest rounds ("Game Design Idea 2: City view", Ultimate Chicken Horse placing with Nodebuster's short rounds).
// They replace walking around the city: when a protest breaks out, a warning shows over the clicker for a few
// seconds, then the phone screen becomes a small grid of street (Columns x Rows cells) with the protesters,
// cars, lawn mowers, oil trucks, hydrants, trees and benches on it. The player drops pigeons on the grid (tap a cell,
// or drag the pigeon card there); each pigeon is used up and the next one comes back after a few seconds.
// - On a protester: takes that protester.
// - On an empty cell: protesters within Lure Radius walk toward it, and the first one to reach it is taken.
// - On a car: it drives forward, running over protesters, until it hits something.
// - On a lawn mower: the same, but it turns back once after hitting something.
// - On an oil truck: it drives and explodes on impact (3x3), setting off what's around it.
// - On a hydrant: water shoots out to all 4 sides.
// Vehicles that hit other vehicles, trucks or hydrants set them off too, so kills chain; kills close together pay
// more. The battery drains all the time; at 0 (or once everybody is down) the results show what was recovered and
// lost, with CONTINUE back to the clicker. Killed protesters sometimes drop bonuses, picked up by tapping them:
// data multipliers (start after the round), tap to kill and drag humans (start at once). Taking most of a round's
// protesters clears its area, which shows gray on the city map.
// The screen, its texts, the battery, the pigeon card and the results are in the scene (AI Takeover > Place
// script-made objects in the scene puts them at the end of the game's Canvas, as "Protest Round"), so they can be
// moved and restyled. The board itself is laid out anew for each round, with the colors set below.
public class ProtestRound : MonoBehaviour
{
    public static ProtestRound Instance { get; private set; }

    // Rounds take the place of the walkable city (the city map only shows which areas are cleared).
    // True until the round object is there, since the game makes one when the scene has none.
    public static bool ReplacesCity => Instance == null || Instance.ReplaceCityGameplay;

    // A round (or its results) covers the clicker: typing streaks and captchas wait.
    public static bool CoversClicker => Instance != null && Instance._state >= State.Playing;

    // A round is coming (warning), going on, or showing its results.
    // A round, its results, or (with Tap To Start Protest off) the countdown before it. A protest waiting for its
    // panel to be tapped isn't busy: the clicker, captchas and research go on while it steals.
    public static bool Busy => Instance != null && Instance._state != State.Idle && (Instance._state != State.Warning || !Instance.TapToStartProtest);
    // A protest is waiting above the streak for the player to tap it.
    public static bool WaitingForTap => Instance != null && Instance._state == State.Warning && Instance.TapToStartProtest;

    public static int RoundsPlayed => Instance != null ? Instance._roundsPlayed : 0;
    // Rounds that cleared their area in this run (since the game or the last prestige started).
    public static int RoundsWon => Instance != null ? Instance._roundsWon : 0;
    private int _roundsThisRun;

    [Header("Rounds")]
    [Tooltip("Protests are short rounds on a small grid of streets instead of the walkable city. Off: the old city " +
             "gameplay comes back (its code is all still there).")]
    public bool ReplaceCityGameplay = true;
    [Tooltip("Seconds before the very first round, once protests are allowed (Deploy Drones II, or 25 KB mined " +
             "after Deploy Drones I).")]
    public float FirstRoundDelay = 5f;
    [Tooltip("Seconds of game time between two rounds (a random time between the two).")]
    public float MinSecondsBetweenRounds = 45f, MaxSecondsBetweenRounds = 90f;
    [Tooltip("Seconds the warning shows over the clicker before the round opens by itself (only with Tap To Start " +
             "Protest off).")]
    public float WarningSeconds = 3f;

    [Header("Protest panel (tap to start)")]
    [Tooltip("On: a protest doesn't open by itself. Its panel (Protest Warning) shows above the streak with the data it " +
             "is stealing, and the round starts when the player taps it. Off: the old warning that counts down and opens " +
             "the round.")]
    public bool TapToStartProtest = true;
    [Tooltip("Share of the player's data the waiting protest steals per second until its panel is tapped (0.002: " +
             "0.2%, the same as one protester in a round). The protesters carry it into the round, so taking them gets " +
             "it back. It stops while a captcha, the Research tab or an upgrade screen is open.")]
    public float WaitingStealPerSecond = 0.002f;
    [Tooltip("A waiting protest never steals more than this share of the data the player had when it broke out " +
             "(0.25: 25%).")]
    [Range(0f, 1f)] public float WaitingMostStolen = 0.25f;
    [Tooltip("The panel's text: {area} is the area's name, {stolen} the data stolen so far.")]
    [TextArea(2, 4)] public string TapPanelText = "PROTEST IN {area}! -{stolen}\n<size=75%>TAP TO STOP THEM</size>";
    [Tooltip("How much the panel grows and shrinks to ask for a tap (0.04: 4%), and pulses per second.")]
    public float TapPanelPulse = 0.04f, TapPanelPulseSpeed = 1.2f;
    [Tooltip("The first protest: a cursor (Tap Cursor, inside Protest Warning) taps the panel over and over.")]
    public bool TapCursorOnFirstProtest = true;
    public Sprite TapCursorSprite;
    [Tooltip("Seconds of one tap of the cursor, and how far (canvas units) it comes from before tapping.")]
    public float TapCursorSeconds = 1.1f;
    public Vector2 TapCursorFrom = new Vector2(50f, -60f);
    [Tooltip("Seconds of battery: the round ends when it's empty.")]
    public float BatterySeconds = 30f;
    [Tooltip("Seconds of battery each Bigger Battery level (Research tab) adds.")]
    public float SecondsPerBiggerBattery = 5f;
    [Tooltip("Each Deploy Drones level after the first makes the time between protests this much shorter (0.1: 10%, " +
             "so Deploy Drones V: 40% shorter).")]
    [Range(0f, 0.2f)] public float SoonerPerDronesLevel = 0.1f;

    [Header("Help for players who get stuck")]
    [Tooltip("After this many protests in a row that didn't clear their area, the next one comes with backup: the extra " +
             "pigeons and battery below, until an area is cleared again. 0: never.")]
    public int BackupAfterLostRounds = 2;
    [Tooltip("Extra pigeons a round with backup starts with.")]
    public int BackupPigeons = 1;
    [Tooltip("Extra seconds of battery a round with backup has.")]
    public float BackupBatterySeconds = 10f;
    [Tooltip("Each protest lost after the backup came makes the next backup stronger, until an area is cleared: this " +
             "many more pigeons each time, up to Backup Most Pigeons in all...")]
    public int BackupMorePigeonsPerLoss = 1;
    public int BackupMostPigeons = 4;
    [Tooltip("...this many more seconds of battery each time, up to Backup Most Seconds in all...")]
    public float BackupMoreSecondsPerLoss = 5f;
    public float BackupMostSeconds = 30f;
    [Tooltip("...and fewer protesters to take to clear the area: Cleared At Share goes down by this much with the first " +
             "backup and again with each further loss (0.05: 70%, then 65%, 60%...), but never below Backup Lowest Share.")]
    [Range(0f, 0.2f)] public float BackupEasierPerLoss = 0.05f;
    [Range(0.2f, 1f)] public float BackupLowestShare = 0.5f;
    [Tooltip("At the least, each backup step takes this many fewer protesters to clear the area than without backup " +
             "(1: one fewer with the first backup, two with the next...), so rounding never cancels a step.")]
    public int BackupFewerPerLoss = 1;
    [Tooltip("After this many protests lost in a row, a pulsing ring shows a good square for a pigeon: the car, mower, " +
             "truck, hydrant or trash can that would take the most protesters right now (or a protester in the " +
             "thickest crowd). 0: never.")]
    public int GoodSquareAfterLosses = 2;
    public Color GoodSquareColor = new Color(0.35f, 1f, 0.55f, 0.95f);
    [Tooltip("How often the good square is worked out again (seconds).")]
    public float GoodSquareEverySeconds = 0.75f;
    [Tooltip("A dark edge inside and outside the ring that shows where a dragged pigeon will land, so it shows on " +
             "light sidewalks and sand too (alpha 0: none).")]
    public Color HighlightEdgeColor = new Color(0.08f, 0.06f, 0.04f, 0.75f);
    [Tooltip("SEE MAP takes the same shape as CONTINUE (its picture and how it's drawn), and both buttons' texts keep " +
             "this much room from their edges (shrinking to fit).")]
    public bool MatchResultButtons = true;
    public float ResultButtonTextRoom = 28f;
    [Tooltip("A round that didn't clear its area still counts its protesters killed for the Research tab, plus this " +
             "many (so even a bad round brings the next upgrade closer).")]
    public int KillsForTrying = 1;
    [Tooltip("One protester for every this many squares of the board (8: a 5x5 board has 3, an 8x12 board 12). The " +
             "first round (the tutorial) always has 3.")]
    public float TilesPerProtester = 8f;
    [Tooltip("Never fewer protesters than this in a round.")]
    public int FewestProtesters = 3;
    [Tooltip("Never more protesters than this share of the board's free squares.")]
    [Range(0.2f, 1f)] public float MostOfFreeSquares = 0.6f;
    [Tooltip("Chance that the protesters come in more than one group (0.75: 75%). Otherwise they're one crowd.")]
    [Range(0f, 1f)] public float MoreGroupsChance = 0.75f;
    [Tooltip("How many groups when there's more than one (a random number between X and Y).")]
    public Vector2Int Groups = new Vector2Int(2, 3);
    [Tooltip("A SEE MAP button next to CONTINUE on the results: it opens the city map, where cleared areas are gray.")]
    public bool SeeMapButton = true;
    [Tooltip("Share of a round's protesters to take for its area to be cleared (gray on the city map).")]
    [Range(0f, 1f)] public float ClearedAtShare = 0.7f;
    [Tooltip("A won round (Cleared At Share taken) with this much battery left or more (X) adds this share of the " +
             "data recovered (Y). Only the highest one counts: 50% battery +10%, 75% +20%, 90% +50%.")]
    public Vector2[] BatteryBonuses = { new Vector2(0.5f, 0.1f), new Vector2(0.75f, 0.2f), new Vector2(0.9f, 0.5f) };
    [Tooltip("The warning sound plays once when the battery gets this low (0.1: 10%).")]
    [Range(0f, 1f)] public float LowBattery = 0.1f;

    [Header("Board")]
    [Tooltip("Board sizes (columns x rows), from the first rounds on. The board moves to the next size after every " +
             "Wins Per Board Size successful rounds (rounds that cleared their area).")]
    public Vector2Int[] BoardSizes =
    {
        new Vector2Int(5, 5), new Vector2Int(6, 6), new Vector2Int(7, 7), new Vector2Int(8, 8),
        new Vector2Int(8, 9), new Vector2Int(8, 10), new Vector2Int(8, 11), new Vector2Int(8, 12)
    };
    public int WinsPerBoardSize = 3;
    [Tooltip("The battery (top), the hint and the bonus list (bottom) line up with the board's edges at the start of " +
             "each round, so in wide windows they stay next to it. Off: they stay where they are put in the scene.")]
    public bool KeepNextToBoard = true;
    [Tooltip("Roads across the board (left to right), and down it (top to bottom).")]
    public int RoadsAcross = 2, RoadsDown = 1;
    [Tooltip("One way to kill (a car, mower, oil truck, hydrant or trash can) for every this many squares of the board " +
             "(25: one on a 5x5 board, four on 8x12). Only the kinds unlocked in the Research tab come, picked at random.")]
    public float TilesPerKillObject = 25f;
    [Tooltip("Trees and benches on the biggest board (8 x 12): X is the fewest, Y the most. Smaller boards get fewer, " +
             "in proportion to their size.")]
    public Vector2Int Trees = new Vector2Int(2, 4), Benches = new Vector2Int(1, 3);
    [Tooltip("Seconds a moving car, mower or truck takes to cross one cell.")]
    public float VehicleStepSeconds = 0.09f;
    [Tooltip("Squares around an exploding oil truck that are hit, before upgrades (3: a 3x3 square).")]
    public int ExplosionSize = 3;
    [Tooltip("Squares the hydrant's water reaches to each side, before upgrades. It stops at anything in the way.")]
    public int HydrantRange = 2;
    [Tooltip("Toxic gas from a trash can, before upgrades (3: a 3x3 square). Protesters in it are infected.")]
    public int GasSize = 3;
    [Tooltip("Seconds an infected protester lives. When it dies, the protesters next to it are infected too.")]
    public float InfectedSeconds = 1.5f;

    [Header("Pigeons")]
    [Tooltip("Pigeons at the start of a round, before upgrades (Extra Drone in the Research tab adds one each). A pigeon " +
             "put into a car, mower, oil truck, hydrant or trash can is used up and gone until the next protest; on a " +
             "protester or the ground it isn't. When the last one is used up, the round ends once everything it set off " +
             "is over (ALL DRONES WERE DEPLETED).")]
    public int Pigeons = 1;
    [Tooltip("With this many pigeons or more, they all go out before any comes back: once every pigeon left has been " +
             "placed, a cooldown of Pigeon Cooldown Seconds starts (the shade on the pigeon card), and then all of them " +
             "are back. Pigeons used up by an object stay gone. 0 seconds: no cooldown.")]
    public int CooldownFromPigeons = 2;
    [Tooltip("While the Research screen or an upgrade screen (Hack, Automate) is open, the clock to the next protest " +
             "stops and its warning hides; both go on from where they were once the screen closes.")]
    public bool WaitWhileScreensOpen = true;
    public float PigeonCooldownSeconds = 3f;
    [Tooltip("Share of the battery every placement uses, before upgrades (0.15: 15%).")]
    [Range(0f, 1f)] public float PlacementBattery = 0.15f;
    [Tooltip("A pigeon on the ground lures the protesters in this square around it (5: 5x5), before upgrades. " +
             "Nobody dies from it.")]
    public int LureSize = 5;
    [Tooltip("The lure square with Wide Lure (Research tab), or Lure Level 1 below (5: 5x5).")]
    public int WideLureSize = 5;
    // The lure square's size now, and with Wide Lure (the Research tab's text shows them).
    public static int LureSquare => Instance != null ? Instance.LureReachFor(false) * 2 + 1 : 3;
    public static int WideLureSquare => Instance != null ? Instance.LureReachFor(true) * 2 + 1 : 5;
    [Tooltip("Seconds between two steps of a lured protester.")]
    public float LureStepSeconds = 0.3f;
    [Tooltip("Seconds a luring pigeon stays on the ground.")]
    public float LureSeconds = 4f;
    [Tooltip("On: besides luring everyone in Lure Size toward it, a pigeon on an empty square pulls one protester next " +
             "to it straight onto that square: the one above it first, then left, below, right, then the corners (upper " +
             "left, lower left, lower right, upper right). Off: only the lure.")]
    public bool PullOneNeighbor = true;
    [Tooltip("Seconds the pulled protester takes to step onto the pigeon's square.")]
    public float PullSeconds = 0.3f;
    [Tooltip("The very first round is the same small board every time: 3 protesters, and a hand showing how to drag the " +
             "pigeon onto one of them.")]
    public bool FirstRoundTutorial = true;
    [Tooltip("The first round after cars are unlocked (Car Hack) is a small street with a car and 3 protesters in front " +
             "of it, and a hand showing how to drag the pigeon onto the car.")]
    public bool CarTutorial = true;
    [Tooltip("A panel explaining the yellow and red highlights at the start of a round: the car tutorial's round " +
             "(Highlights Help In Car Tutorial on) or the very first round (off).")]
    public bool ExplainHighlights = true;
    public bool HighlightsHelpInCarTutorial = true;

    [Header("Upgrades: extra levels for testing (the Research tab sells them for protesters killed)")]
    [Tooltip("Each level: placements use 1% less battery. Level 11: no battery at all.")]
    [Range(0, 11)] public int BatteryLevel;
    [Tooltip("Each level: one more pigeon a round.")]
    [Range(0, 3)] public int ExtraPigeonLevel;
    [Tooltip("1: unlocked for testing, as if bought in the Research tab (Hydrant Hack, Car Hack...).")]
    [Range(0, 1)] public int HydrantsUnlocked, CarsUnlocked, TrashcansUnlocked, MowersUnlocked, OilTrucksUnlocked;
    [Tooltip("Level 1: pigeons lure in the Wide Lure Size square.")]
    [Range(0, 1)] public int LureLevel;
    [Tooltip("Level 1: oil trucks explode in a 5x5 square.")]
    [Range(0, 1)] public int ExplosionLevel;
    [Tooltip("Each level: the water reaches 1 square farther (3, 4, 5); level 4: to the edge.")]
    [Range(0, 4)] public int HydrantLevel;
    [Tooltip("Level 1: trash can gas in a 5x5 square.")]
    [Range(0, 1)] public int GasLevel;

    [Header("Data")]
    [Tooltip("Share of the player's data each protester steals per second during a round...")]
    public float StealPerSecondEach = 0.002f;
    [Tooltip("...but all of them together never more than this share per second.")]
    public float MostStolenPerSecond = 0.02f;
    [Tooltip("Kills less than this many seconds apart make a chain.")]
    public float ChainSeconds = 1.5f;
    [Tooltip("Each kill of a chain pays this much more than the one before (0.25: +25%).")]
    public float ChainStep = 0.25f;

    [Header("Bonuses dropped by protesters")]
    [Range(0f, 1f)] public float DropChance = 0.2f;
    [Tooltip("A dropped bonus stays on its cell until it's tapped (tapping it doesn't use a pigeon), for this many " +
             "seconds (0: until the round ends). Bonuses not tapped are lost.")]
    public float BonusStaysSeconds = 0f;
    [Tooltip("Data x2 and kill data x3: they start when the round is over (CONTINUE).")]
    public bool DropMultipliers = true;
    [Tooltip("Tap a protester to take it without a pigeon, for a few seconds, from the moment its bonus is tapped.")]
    public bool DropTapToKill = true;
    public float TapToKillSeconds = 5f;
    [Tooltip("Drag protesters to other cells (in front of a car...), for a few seconds, from the moment its bonus is tapped.")]
    public bool DropDragHumans = true;
    public float DragHumansSeconds = 6f;

    [Header("Look of the board")]
    [Tooltip("Space kept clear on each side of the results title (a long one like ALL DRONES WERE DEPLETED shrinks to fit).")]
    public float ResultTitleSideSpace = 60f;
    public Color Grass = new Color(0.33f, 0.6f, 0.3f);
    public Color Sidewalk = new Color(0.68f, 0.68f, 0.66f);
    public Color Road = new Color(0.24f, 0.24f, 0.27f);
    public Color RoadLine = new Color(0.95f, 0.85f, 0.3f, 0.8f);
    public Color TreeColor = new Color(0.12f, 0.38f, 0.16f);
    public Color BenchColor = new Color(0.55f, 0.35f, 0.18f);
    public Color CarColor = new Color(0.2f, 0.45f, 0.95f);
    public Color MowerColor = new Color(0.9f, 0.3f, 0.2f);
    public Color TruckColor = new Color(0.95f, 0.6f, 0.1f);
    public Color HydrantColor = new Color(0.85f, 0.1f, 0.12f);
    public Color TrashcanColor = new Color(0.4f, 0.45f, 0.42f);
    public Color Gas = new Color(0.45f, 0.95f, 0.2f, 0.45f);
    [Tooltip("Dragging a pigeon over a square: this color when the pigeon will be used up...")]
    public Color UsesPigeonColor = new Color(1f, 0.25f, 0.2f, 0.95f);
    [Tooltip("...and this one when it won't (a protester, the ground).")]
    public Color KeepsPigeonColor = new Color(1f, 0.85f, 0.15f, 0.95f);
    [Tooltip("The blood left where a protester is taken (the game's blood splash). Empty: the clicker's blood splash.")]
    public GameObject BloodSplash;
    public Color[] ProtesterColors =
    {
        new Color(0.95f, 0.85f, 0.25f), new Color(0.6f, 0.3f, 0.75f), new Color(0.25f, 0.75f, 0.8f),
        new Color(0.95f, 0.5f, 0.6f), new Color(0.55f, 0.8f, 0.35f)
    };
    public Color Skin = new Color(0.96f, 0.78f, 0.62f);
    public Color Water = new Color(0.45f, 0.8f, 1f, 0.85f);
    public Color Explosion = new Color(1f, 0.55f, 0.1f, 0.9f);
    public Color Blood = new Color(0.65f, 0.02f, 0.05f, 0.85f);
    public Color RecoveredColor = new Color(0.22f, 1f, 0f, 1f);
    public Color LostColor = new Color(1f, 0.3f, 0.25f, 1f);
    [Tooltip("Pixel bits that fly off a protester when it's taken...")]
    public Color KillParticles = new Color(0.85f, 0.05f, 0.08f, 1f);
    [Tooltip("...and when it's poisoned (trash can gas).")]
    public Color PoisonParticles = new Color(0.35f, 1f, 0.2f, 1f);
    [Tooltip("A pigeon dropped on a protester takes them the way the old city view's pigeons did, one at random: its " +
             "head turns into a gun (bang), it lands on their head and flies off with them (helicopter wings), or it " +
             "blinks red and blows up next to them. Off: a quick swoop.")]
    public bool PigeonKillAnimations = true;
    [Tooltip("How fast those play (1: as on the city view, 1.5: half as fast again).")]
    public float PigeonKillSpeed = 1.3f;
    [Tooltip("How many pixel bits fly off each time.")]
    public int ParticleCount = 10;

    [Header("Sounds")]
    public AudioClip ExplosionSound;
    public AudioClip RunOverSound;
    [Tooltip("Plays once when the battery gets to Low Battery (10%) or lower.")]
    public AudioClip BatteryWarningSound;
    public float SoundVolume = 1f;

    [Header("Low battery flash")]
    [Tooltip("The protest screen flashes red with every beep of the Battery Warning Sound, until the sound stops.")]
    public bool RedFlash = true;
    [Tooltip("Color of the flash. Its alpha is how strong it gets (0.35: the board stays easy to see).")]
    public Color RedFlashColor = new Color(1f, 0.05f, 0.05f, 0.35f);
    [Tooltip("Seconds a flash takes to appear, and to fade once its beep is over.")]
    public float RedFlashIn = 0.05f, RedFlashOut = 0.2f;
    [Tooltip("When each beep starts (X) and ends (Y), in seconds into the Battery Warning Sound. Measured from the " +
             "sound by itself when another one is put in, at most 3 a second (faster red flashing can be dangerous for " +
             "players with photosensitive epilepsy).")]
    public Vector2[] WarningBeeps = new Vector2[0];
    [SerializeField, HideInInspector] private AudioClip _beepsFrom;

    [Header("Scene parts (made by AI Takeover > Place script-made objects in the scene)")]
    [SerializeField] private RectTransform _warning;
    [SerializeField] private TextMeshProUGUI _warningText;
    [SerializeField] private Image _tapCursor;
    [SerializeField] private RectTransform _screen;
    [SerializeField] private RectTransform _board;
    [SerializeField] private TextMeshProUGUI _titleText;
    [SerializeField] private TextMeshProUGUI _killsText;
    [SerializeField] private TextMeshProUGUI _stolenText;
    [SerializeField] private Image _batteryFill;
    [SerializeField] private TextMeshProUGUI _batteryText;
    [SerializeField] private TextMeshProUGUI _chainText;
    [SerializeField] private Image _pigeonCard;
    [SerializeField] private Image _respawnShade;
    [SerializeField] private TextMeshProUGUI _pigeonCountText;
    [SerializeField] private TextMeshProUGUI _hintText;
    [SerializeField] private TextMeshProUGUI _bonusText;
    [SerializeField] private RectTransform _results;
    [SerializeField] private TextMeshProUGUI _resultTitle;
    [SerializeField] private TextMeshProUGUI _resultKills;
    [SerializeField] private TextMeshProUGUI _resultRecovered;
    [SerializeField] private TextMeshProUGUI _resultLost;
    [SerializeField] private TextMeshProUGUI _resultMore;
    [SerializeField] private Button _continue;
    [SerializeField] private Button _seeMap;
    [SerializeField] private RectTransform _help;
    [SerializeField] private TextMeshProUGUI _helpKeeps;
    [SerializeField] private TextMeshProUGUI _helpUses;
    [SerializeField] private TextMeshProUGUI _helpBattery;
    [SerializeField] private Button _helpOk;
    [SerializeField] private RectTransform _tutorialHand;
    [SerializeField] private Image _redFlash;
    [SerializeField, HideInInspector] private TMP_FontAsset _font;

#if UNITY_EDITOR
    private void OnValidate()
    {
        // The sounds live in Assets/SFX/Humans/ (Assets/SFX/ in older copies of the project).
        bool changed = SoundManager.FillClip(ref ExplosionSound, "Assets/SFX/Humans/Chained Explosion.mp3");
        changed |= SoundManager.FillClip(ref ExplosionSound, "Assets/SFX/Chained Explosion.mp3");
        changed |= SoundManager.FillClip(ref RunOverSound, "Assets/SFX/Humans/Human Squish.mp3");
        changed |= SoundManager.FillClip(ref RunOverSound, "Assets/SFX/Human Squish.mp3");
        changed |= SoundManager.FillClip(ref BatteryWarningSound, "Assets/SFX/Protest/Warning.mp3");
        if (BloodSplash == null)
        {
            BloodSplash = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PreFabs/Blood.prefab");
            changed |= BloodSplash != null;
        }
        if (TapCursorSprite == null)
        {
            TapCursorSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/windows-cursor-logo-svg-vector.png");
            changed |= TapCursorSprite != null;
        }
        changed |= UpgradeSettings();
        if (changed) SoundManager.MarkChanged(this);
        if (BatteryWarningSound != _beepsFrom) UnityEditor.EditorApplication.delayCall += MeasureBeeps;
    }

    // Finds the beeps in the warning sound: the stretches at least half as loud as its loudest moment.
    private void MeasureBeeps()
    {
        if (this == null || Application.isPlaying || BatteryWarningSound == _beepsFrom) return;
        var beeps = new List<Vector2>();
        AudioClip clip = BatteryWarningSound;
        if (clip != null)
        {
            var data = new float[clip.samples * clip.channels];
            if (!clip.LoadAudioData() || !clip.GetData(data, 0)) return;
            const float step = 0.01f;
            int size = Mathf.Max(1, Mathf.RoundToInt(clip.frequency * step)) * clip.channels;
            var loud = new float[data.Length / size];
            float loudest = 0f;
            for (int i = 0; i < loud.Length; i++)
            {
                float sum = 0f;
                for (int j = 0; j < size; j++) sum += data[i * size + j] * data[i * size + j];
                loud[i] = Mathf.Sqrt(sum / size);
                loudest = Mathf.Max(loudest, loud[i]);
            }
            for (int i = 0; i < loud.Length; i++)
            {
                if (loudest <= 0f || loud[i] < loudest * 0.5f) continue;
                float from = i * step, to = from + step;
                int last = beeps.Count - 1;
                // A short dip is still the same beep, and a new flash waits at least a third of a second.
                if (last >= 0 && (from - beeps[last].y < 0.1f || from - beeps[last].x < 1f / 3f)) beeps[last] = new Vector2(beeps[last].x, to);
                else beeps.Add(new Vector2(from, to));
            }
        }
        WarningBeeps = beeps.ToArray();
        _beepsFrom = clip;
        SoundManager.MarkChanged(this);
    }
#endif

    // Values saved in the scene before the City View tab's numbers (10 s respawn, water reaching 2 squares), and
    // before the rounds got more protesters (so tapping them one by one isn't enough: chains are).
    [SerializeField, HideInInspector] private int _settingsVersion;
    private bool UpgradeSettings()
    {
        if (_settingsVersion >= 5) return false;
        if (_settingsVersion < 1 && HydrantRange == 4) HydrantRange = 2;
        // v4: protesters and ways to kill come from the board's size now (Tiles Per Protester, Tiles Per Kill Object).
        // v5: faster and more forgiving: protests every 45 to 90 seconds instead of 60 to 120, and 70% of the
        // protesters clear an area instead of 80% (only where they still had the old values).
        if (_settingsVersion < 5)
        {
            if (Mathf.Approximately(MinSecondsBetweenRounds, 60f) && Mathf.Approximately(MaxSecondsBetweenRounds, 120f))
            {
                MinSecondsBetweenRounds = 45f;
                MaxSecondsBetweenRounds = 90f;
            }
            if (Mathf.Approximately(ClearedAtShare, 0.8f)) ClearedAtShare = 0.7f;
        }
        _settingsVersion = 5;
        return true;
    }

    // With the upgrades: the level researched (Research tab, paid with protesters killed), or the one set above
    // for testing, whichever is higher.
    private static int Upgrade(int testing, ResearchEffect effect, int most) =>
        Mathf.Clamp(Mathf.Max(testing, ResearchTree.BoughtLevel(effect)), 0, most);
    private int Battery => Upgrade(BatteryLevel, ResearchEffect.ProtestBattery, 11);
    private int PigeonsPerRound => Mathf.Max(1, Pigeons + Upgrade(ExtraPigeonLevel, ResearchEffect.ProtestPigeons, 3));
    // The pigeons the player brings to a protest now (Extra Drone adds one each, backup not counted), and the most
    // they can have. The Automate screen's upgrades that need pigeons go by these.
    public static int PigeonsUnlocked => Instance != null ? Instance.PigeonsPerRound : 1;
    public static int MostPigeons => Instance != null ? Mathf.Max(1, Instance.Pigeons + 3) : 4;
    private bool Unlocked(Kind kind) => kind switch
    {
        Kind.Hydrant => Upgrade(HydrantsUnlocked, ResearchEffect.ProtestHydrants, 1) > 0,
        Kind.Car => Upgrade(CarsUnlocked, ResearchEffect.ProtestCars, 1) > 0,
        Kind.Trashcan => Upgrade(TrashcansUnlocked, ResearchEffect.ProtestTrashcans, 1) > 0,
        Kind.Mower => Upgrade(MowersUnlocked, ResearchEffect.ProtestMowers, 1) > 0,
        Kind.Truck => Upgrade(OilTrucksUnlocked, ResearchEffect.ProtestOilTrucks, 1) > 0,
        _ => true
    };
    private float BatteryPerPlacement => Battery >= 11 ? 0f : Mathf.Max(0f, PlacementBattery - 0.01f * Battery);
    private int LureReach => LureReachFor(Upgrade(LureLevel, ResearchEffect.ProtestLure, 1) > 0);
    private int LureReachFor(bool wide) => Mathf.Max(1, (wide ? Mathf.Max(LureSize, WideLureSize) : LureSize) / 2);
    private int ExplosionReach => Mathf.Max(0, (ExplosionSize + (Upgrade(ExplosionLevel, ResearchEffect.ProtestExplosion, 1) > 0 ? 2 : 0)) / 2);
    private int GasReach => Mathf.Max(0, (GasSize + (Upgrade(GasLevel, ResearchEffect.ProtestGas, 1) > 0 ? 2 : 0)) / 2);
    private int WaterRange
    {
        get
        {
            int level = Upgrade(HydrantLevel, ResearchEffect.ProtestHydrant, 4);
            return level >= 4 ? 0 : Mathf.Max(1, HydrantRange + level);
        }
    }

    private enum State { Idle, Warning, Playing, Ending, Results }
    private enum Ground { Grass, Sidewalk, Road }
    private enum Kind { Tree, Bench, Car, Mower, Truck, Hydrant, Trashcan }

    private class Piece
    {
        public Kind Kind;
        public Vector2Int Cell, Dir;
        public RectTransform Rt;
        public bool Moving, Reversed, Gone;
        public bool Bumped;   // a vehicle drives off from another vehicle's hit only once a round (no ping-pong)
        public Vector2Int Home, Facing;   // where a mower started, and the way it faces (it drives back to Home)
        public float Step;
        public bool IsVehicle => Kind == Kind.Car || Kind == Kind.Mower || Kind == Kind.Truck;
    }

    private class Person
    {
        public Vector2Int Cell;
        public RectTransform Rt;
        public TextMeshProUGUI Mark;
        public BigDouble Stolen;
        public bool Dead;
        public float Joined;
        public bool Infected;
        public float InfectedLeft;
    }

    private class Bonus
    {
        public Vector2Int Cell;
        public RectTransform Rt;
        public int Type;       // 0 data x2, 1 kill data x3 (after the round), 2 tap to kill, 3 drag humans (at once)
        public float Left;
    }

    private class Lure
    {
        public Vector2Int Cell;
        public RectTransform Rt;
        public float Left, Step;
        public readonly List<GameObject> Tiles = new List<GameObject>();
    }

    private static readonly Vector2Int[] Sides = { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };
    // Who a pigeon on an empty square pulls in: above, left, below, right, then the corners counterclockwise.
    private static readonly Vector2Int[] PullOrder =
    {
        new Vector2Int(0, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(1, 0),
        new Vector2Int(-1, 1), new Vector2Int(-1, -1), new Vector2Int(1, -1), new Vector2Int(1, 1),
    };
    private BigDouble _waitStolen, _waitCap;   // stolen by the protest waiting for a tap, and the most it may take
    private bool _cursorHomeSaved;
    private Vector2 _cursorHome;

    private State _state;
    private int Columns = 8, Rows = 12;   // the board now (Board Sizes)
    private float _wait = -1f;          // seconds to the next round (-1: not counting yet)
    private float _warningLeft;
    private int _district = -1;
    private string _districtName = "";
    private float _battery, _roundTime, _endDelay;
    private int _total, _killed;
    private BigDouble _recovered, _stolen;
    private int _pigeonsReady;
    private int _pigeonsOut;     // placed on a protester or the ground, back when the cooldown ends
    private float _cooldown;     // seconds until the pigeons that are out come back
    private int PigeonsFree => Mathf.Max(0, _pigeonsReady - _pigeonsOut);
    private bool UsesCooldown => PigeonCooldownSeconds > 0f && PigeonsPerRound + BackupPigeonsNow >= Mathf.Max(1, CooldownFromPigeons);
    private string NoPigeonHint => _pigeonsReady <= 0 ? "No pigeons left this protest." : "Your pigeons are coming back...";

    // Every pigeon left is out: the cooldown starts, and all of them come back when it ends.
    private void StartCooldownIfAllOut()
    {
        if (!UsesCooldown) { _pigeonsOut = 0; return; }
        if (_pigeonsReady > 0 && _pigeonsOut >= _pigeonsReady && _cooldown <= 0f) _cooldown = PigeonCooldownSeconds;
    }

    private void TickCooldown(float dt)
    {
        if (_cooldown <= 0f) return;
        _cooldown -= dt;
        if (_cooldown > 0f) return;
        _cooldown = 0f;
        _pigeonsOut = 0;
        if (_pigeonCard != null)
        {
            RectTransform card = _pigeonCard.rectTransform;
            DOTween.Complete(card);
            card.DOPunchScale(Vector3.one * 0.15f, 0.3f, 6).SetTarget(card);
        }
    }
    private float _quietFor;          // seconds with no pigeon left and nothing moving (the round then ends)
    private bool _depleted, _lowBatteryWarned;
    private int _chain;
    private float _lastKillAt = -99f;
    private float _tapToKill, _dragHumans;
    private readonly List<BoostType> _afterRound = new List<BoostType>();
    private int _roundsPlayed;
    private bool _savedRead;
    private int _group;

    private Ground[,] _ground;
    private Piece[,] _pieces;
    private Person[,] _people;
    private readonly List<Piece> _allPieces = new List<Piece>();
    private readonly List<Person> _allPeople = new List<Person>();
    private readonly List<Lure> _lures = new List<Lure>();
    private readonly List<Bonus> _bonuses = new List<Bonus>();
    private RectTransform _groundLayer, _marksLayer, _thingsLayer, _peopleLayer, _fxLayer;
    private float _cell;
    private Vector2 _origin;
    private Person _dragged;
    private Vector2Int _draggedFrom;
    private bool _noClick;
    private int _roundsWon;           // rounds that cleared their area (the board grows with them)
    private enum Tutorial { None, Protester, Car }
    private Tutorial _tutorial;
    private Piece _tutorialCar;
    private Person _tutorialPerson;
    private bool _carTutorialDone;
    private bool _helpShowing;
    private RectTransform _ghost;
    private Image _highlight;

    private string _hint = "Drag the pigeon onto a square, or tap one.";

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        UpgradeSettings();
        AddMissingParts();
        Wire();
        if (_warning != null) _warning.gameObject.SetActive(false);
        if (_screen != null) _screen.gameObject.SetActive(false);
        if (_hintText != null && !string.IsNullOrEmpty(_hintText.text)) _hint = _hintText.text;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Wire()
    {
        if (_board != null)
        {
            ProtestPointer board = Pointer(_board.gameObject);
            board.Down = OnBoardDown;
            board.Drag = OnBoardDrag;
            board.Up = OnBoardUp;
            board.Click = OnBoardClick;
        }
        if (_pigeonCard != null)
        {
            ProtestPointer card = Pointer(_pigeonCard.gameObject);
            card.BeginDrag = OnCardBeginDrag;
            card.Drag = OnCardDrag;
            card.EndDrag = OnCardEndDrag;
            card.Click = OnCardClick;
        }
        if (_continue != null)
        {
            _continue.onClick.RemoveListener(Continue);
            _continue.onClick.AddListener(Continue);
        }
        if (_seeMap != null)
        {
            _seeMap.onClick.RemoveListener(SeeMap);
            _seeMap.onClick.AddListener(SeeMap);
        }
        if (_warning != null)
        {
            if (_warning.TryGetComponent(out Image panel)) panel.raycastTarget = true;
            Pointer(_warning.gameObject).Click = _ => OnPanelTap();
        }
        if (_tapCursor != null)
        {
            _tapCursor.raycastTarget = false;
            if (_tapCursor.sprite == null && TapCursorSprite != null) _tapCursor.sprite = TapCursorSprite;
            _tapCursor.gameObject.SetActive(false);
        }
        LookAlikeButtons();
        if (_helpOk != null)
        {
            _helpOk.onClick.RemoveListener(CloseHelp);
            _helpOk.onClick.AddListener(CloseHelp);
        }
    }

    private static ProtestPointer Pointer(GameObject go)
    {
        ProtestPointer p = go.GetComponent<ProtestPointer>();
        if (p == null) p = go.AddComponent<ProtestPointer>();
        return p;
    }

    #region When rounds happen

    private void Update()
    {
        ReadSave();
        PlaceWaitingPigeons();
        float dt = Time.deltaTime;
        switch (_state)
        {
            case State.Idle: TickClock(dt); break;
            case State.Warning: TickWarning(dt); break;
            case State.Playing:
            case State.Ending: TickRound(dt); break;
        }
        TickRedFlash();
    }

    private void ReadSave()
    {
        if (_savedRead) return;
        GameManager game = GameManager.instance;
        if (game == null || !game.ProgressLoaded) return;
        _savedRead = true;
        SaveData saved = SaveGame.Enabled ? SaveGame.Loaded : null;
        if (saved != null)
        {
            _roundsPlayed = Mathf.Max(0, saved.ProtestRounds);
            _roundsWon = Mathf.Max(0, saved.ProtestRoundsWon);
            _roundsThisRun = Mathf.Max(0, saved.ProtestRoundsThisRun);
            _lostInARow = Mathf.Max(0, saved.ProtestLostInARow);
            _carTutorialDone = saved.ProtestCarTutorialDone;
        }
    }

    // For the save.
    public void Capture(SaveData data)
    {
        data.ProtestRounds = _roundsPlayed;
        data.ProtestRoundsWon = _roundsWon;
        data.ProtestRoundsThisRun = _roundsThisRun;
        data.ProtestLostInARow = _lostInARow;
        data.ProtestCarTutorialDone = _carTutorialDone;
    }

    // With rounds there's no city to place pigeons in: the pigeons research gives are placed by themselves (somewhere
    // with people), so they count as active and their income works.
    private float _placeCheck;
    private void PlaceWaitingPigeons()
    {
        if (!ReplaceCityGameplay || !_savedRead) return;
        _placeCheck -= Time.unscaledDeltaTime;
        if (_placeCheck > 0f) return;
        _placeCheck = 1f;
        ResearchTree tree = ResearchTree.Instance;
        CityManager city = CityManager.Instance;
        if (tree == null || city == null || !city.IsReady || city.IsLoading || city.Street == null || city.Model == null) return;
        int left = tree.PigeonsToPlace;
        for (int i = 0; i < left; i++)
        {
            float size = Mathf.Max(1, city.Street.Size);
            var at = new Vector2(Random.Range(0f, size), Random.Range(0f, size));
            for (int tries = 0; tries < 20; tries++)
            {
                int d = city.Street.DistrictAt(at.x, at.y);
                if (d >= 0 && d < city.Model.Districts.Count && city.Model.Districts[d].Population > 0) break;
                at = new Vector2(Random.Range(0f, size), Random.Range(0f, size));
            }
            tree.PlacePigeon(at);
        }
    }

    // The Research screen or an upgrade screen is open.
    private bool ScreenOpen => WaitWhileScreensOpen &&
        ((ResearchScreen.Instance != null && ResearchScreen.Instance.IsOpen) || (GameManager.instance != null && GameManager.instance.UpgradeScreenOpen));

    private void TickClock(float dt)
    {
        if (!ReplaceCityGameplay || !SceneTimer.timerIsRunning || !_savedRead) return;
        if (ScreenOpen) return;
        CityManager city = CityManager.Instance;
        if (city == null || !city.IsReady || city.IsLoading || !city.ProtestsAllowed) return;
        // The very first protest comes quickly; so does the first one in a new city after Takeover.
        if (_wait < 0f) _wait = _roundsPlayed == 0 ? FirstRoundDelay
                              : _roundsThisRun == 0 && GamePrestige.ProtestsFromStartNow ? GamePrestige.Instance.FirstProtestSeconds : NextWait();
        // Stays at 0 while something is in the way (a captcha, a research pick): the round starts right after it.
        _wait = Mathf.Max(0f, _wait - dt);
        if (_wait > 0f || !CanStartNow()) return;
        if (!StartSoon()) _wait = NextWait();   // nobody left to protest here
    }

    private float NextWait() => Random.Range(MinSecondsBetweenRounds, Mathf.Max(MinSecondsBetweenRounds, MaxSecondsBetweenRounds)) * SoonerFactor;

    // Deploy Drones II to V bring protests sooner.
    private float SoonerFactor
    {
        get
        {
            int drones = ResearchTree.Instance != null ? ResearchTree.BoughtLevel(ResearchEffect.DeployDrones) : 1;
            return Mathf.Clamp(1f - SoonerPerDronesLevel * Mathf.Max(0, drones - 1), 0.3f, 1f);
        }
    }

    // Rounds in a row that didn't clear their area (backup comes after Backup After Lost Rounds of them).
    private int _lostInARow;
    private bool Backup => BackupAfterLostRounds > 0 && _lostInARow >= BackupAfterLostRounds;
    // Protests lost since the backup first came (0 with the first backup).
    private int BackupLosses => Backup ? _lostInARow - BackupAfterLostRounds : 0;
    private int BackupPigeonsNow => !Backup ? 0 : Mathf.Max(0, Mathf.Min(Mathf.Max(BackupPigeons, BackupMostPigeons),
                                                                      BackupPigeons + Mathf.Max(0, BackupMorePigeonsPerLoss) * BackupLosses));
    private float BackupSecondsNow => !Backup ? 0f : Mathf.Max(0f, Mathf.Min(Mathf.Max(BackupBatterySeconds, BackupMostSeconds),
                                                                           BackupBatterySeconds + Mathf.Max(0f, BackupMoreSecondsPerLoss) * BackupLosses));
    // Share of the protesters to take to clear the area (less with backup).
    private float ClearShareNow => !Backup ? ClearedAtShare
        : Mathf.Max(Mathf.Min(ClearedAtShare, BackupLowestShare), ClearedAtShare - BackupEasierPerLoss * (BackupLosses + 1));
    private float _clearShare = 0.7f;
    private int _needed;
    private Image _goodSquare;
    private float _goodSquareTimer;

    // Protesters to take to clear this round's area: Cleared At Share of them, and with backup fewer, by the share
    // (Backup Easier Per Loss) or by Backup Fewer Per Loss each step, whichever takes more off; never fewer than
    // Backup Lowest Share, and at least 1.
    private int NeededToClear()
    {
        if (_total <= 0) return 0;
        int plain = Mathf.CeilToInt(_total * ClearedAtShare - 0.0001f);
        if (!Backup) return Mathf.Max(1, plain);
        int byShare = Mathf.CeilToInt(_total * _clearShare - 0.0001f);
        int byCount = plain - Mathf.Max(0, BackupFewerPerLoss) * (BackupLosses + 1);
        int lowest = Mathf.CeilToInt(_total * Mathf.Min(ClearedAtShare, BackupLowestShare) - 0.0001f);
        return Mathf.Max(1, Mathf.Max(lowest, Mathf.Min(byShare, byCount)));
    }

    // The full battery of a round: more with Bigger Battery (Research tab) and with backup.
    private float FullBattery => Mathf.Max(1f, BatterySeconds + SecondsPerBiggerBattery * ResearchTree.BoughtLevel(ResearchEffect.ProtestBatteryTime)
                                              + BackupSecondsNow);
    private float _fullBattery = 30f;

    // Not over a window that asks for something (research pick, captcha, a paused game).
    private static bool CanStartNow()
    {
        if (Time.timeScale <= 0f || ResearchCompleteWindow.Showing) return false;
        if (ResearchScreen.Instance != null && ResearchScreen.Instance.MustChoose) return false;
        if (CaptchaManager.Instance != null && CaptchaManager.Instance.IsOpen) return false;
        return true;
    }

    // A protest breaks out: the warning, then the round. In the busiest area that isn't cleared, unless an area is
    // given. False when a round is already coming or nobody is left to protest.
    public bool StartSoon(int district = -1)
    {
        if (_state != State.Idle || _screen == null || _board == null) return false;
        CityManager city = CityManager.Instance;
        if (city == null || city.Model == null) return false;
        if (district < 0) district = city.Model.PickBusyDistrict();
        if (district < 0 || district >= city.Model.Districts.Count) return false;
        _district = district;
        _districtName = city.Model.Districts[district].Name;
        _warningLeft = Mathf.Max(0f, WarningSeconds);
        _state = State.Warning;
        _waitStolen = 0;
        _waitCap = GameManager.instance != null ? GameManager.instance.CurrentResourceCount * WaitingMostStolen : 0;
        if (_warning != null)
        {
            _warning.gameObject.SetActive(true);
            _warning.SetAsLastSibling();
            DOTween.Kill(_warning);
            _warning.localScale = Vector3.one * 0.6f;
            Tween grow = _warning.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetTarget(_warning);
            // Waiting for a tap: the panel pulses.
            if (TapToStartProtest && TapPanelPulse > 0f && TapPanelPulseSpeed > 0f)
                grow.OnComplete(() => _warning.DOScale(1f + TapPanelPulse, 0.5f / TapPanelPulseSpeed).SetEase(Ease.InOutSine)
                                                .SetLoops(-1, LoopType.Yoyo).SetTarget(_warning));
        }
        ShowTapCursor(TapToStartProtest && TapCursorOnFirstProtest && _roundsPlayed == 0);
        UpdateWarning();
        return true;
    }

    private void TickWarning(float dt)
    {
        // Hidden and stopped while a screen is open, back where it was afterwards.
        bool hide = ScreenOpen;
        if (_warning != null && _warning.gameObject.activeSelf == hide)
        {
            _warning.gameObject.SetActive(!hide);
            if (!hide) _warning.SetAsLastSibling();
        }
        if (hide) return;
        if (TapToStartProtest)
        {
            StealWhileWaiting(dt);
            UpdateWarning();
            return;
        }
        _warningLeft -= dt;
        UpdateWarning();
        if (_warningLeft <= 0f) BeginRound();
    }

    // The protest steals while it waits for a tap (not while a captcha or a screen is up, or the game is paused).
    private void StealWhileWaiting(float dt)
    {
        GameManager game = GameManager.instance;
        if (game == null || WaitingStealPerSecond <= 0f || !SceneTimer.timerIsRunning || !CanStartNow()) return;
        BigDouble take = game.CurrentResourceCount * (WaitingStealPerSecond * dt);
        if (WaitingMostStolen < 1f && _waitStolen + take > _waitCap) take = _waitCap - _waitStolen;
        if (take <= 0) return;
        game.CurrentResourceCount -= take;
        game.RefreshResourceUI();
        _waitStolen += take;
        GameStats.DataStolen(take.ToDouble());
    }

    // The panel was tapped: the round starts (not over a captcha, a research pick or an open screen).
    private void OnPanelTap()
    {
        if (_state != State.Warning || !TapToStartProtest || ScreenOpen || !CanStartNow()) return;
        BeginRound();
    }

    // The first protest: a cursor taps the panel over and over.
    private void ShowTapCursor(bool show)
    {
        if (_tapCursor == null) return;
        RectTransform rt = _tapCursor.rectTransform;
        DOTween.Kill(rt);
        _tapCursor.gameObject.SetActive(show);
        if (!_cursorHomeSaved)
        {
            _cursorHomeSaved = true;
            _cursorHome = rt.anchoredPosition;
        }
        rt.anchoredPosition = _cursorHome;
        rt.localScale = Vector3.one;
        if (!show) return;
        if (_tapCursor.sprite == null && TapCursorSprite != null) _tapCursor.sprite = TapCursorSprite;
        rt.SetAsLastSibling();
        float t = Mathf.Max(0.4f, TapCursorSeconds);
        DOTween.Sequence()
            .AppendCallback(() => { rt.anchoredPosition = _cursorHome + TapCursorFrom; rt.localScale = Vector3.one; })
            .Append(rt.DOAnchorPos(_cursorHome, t * 0.4f).SetEase(Ease.OutQuad))
            .Append(rt.DOScale(0.82f, t * 0.1f))
            .Append(rt.DOScale(1f, t * 0.15f))
            .AppendInterval(t * 0.35f)
            .SetLoops(-1)
            .SetTarget(rt)
            .SetLink(rt.gameObject);
    }

    private void UpdateWarning()
    {
        if (_warningText == null) return;
        if (TapToStartProtest)
        {
            string stolen = Adding.FormatBytes(_waitStolen > 0 ? _waitStolen : 0);
            _warningText.text = (TapPanelText ?? "").Replace("\\n", "\n")
                .Replace("{area}", (_districtName ?? "").ToUpperInvariant()).Replace("{stolen}", stolen);
            return;
        }
        int seconds = Mathf.Max(1, Mathf.CeilToInt(_warningLeft));
        _warningText.text = $"PROTEST IN {_districtName.ToUpperInvariant()}!\n<size=70%>Get your pigeons ready: {seconds}</size>";
    }

    // The developer panel: rounds won so far (the board size follows them).
    public int DevRoundsWon
    {
        get => _roundsWon;
        set { _roundsWon = value; SaveGame.SaveSoon(); }
    }

    // The developer panel: the battery runs out now.
    public void DevEndRound()
    {
        if (_state == State.Playing) _battery = 0f;
    }

    public string DevState => _state switch
    {
        State.Idle => _wait >= 0f ? $"Next in {Mathf.CeilToInt(_wait)} s ({_roundsPlayed} played)" : $"Waiting for protests ({_roundsPlayed} played)",
        State.Warning => TapToStartProtest ? $"Waiting for a tap, {Adding.FormatBytes(_waitStolen)} stolen" : "Warning",
        State.Results => "Results",
        _ => $"{_killed}/{_total} taken, battery {Mathf.CeilToInt(_battery)} s"
    };

    #endregion

    #region The round

    private void BeginRound()
    {
        ShowTapCursor(false);
        if (_warning != null)
        {
            DOTween.Kill(_warning);
            _warning.localScale = Vector3.one;
            _warning.gameObject.SetActive(false);
        }
        CityManager city = CityManager.Instance;
        if (city != null && city.View != null && city.View.IsOpen) city.View.Close();
        if (GameManager.instance != null) GameManager.instance.CloseUpgradeScreens();

        _screen.gameObject.SetActive(true);
        transform.SetAsLastSibling();
        if (_results != null) _results.gameObject.SetActive(false);
        if (_chainText != null) _chainText.alpha = 0f;
        Canvas.ForceUpdateCanvases();

        _roundsThisRun++;
        _fullBattery = FullBattery;
        _battery = _fullBattery;
        _roundTime = 0f;
        _killed = 0;
        _recovered = 0;
        _stolen = 0;
        _chain = 0;
        _lastKillAt = -99f;
        _tapToKill = _dragHumans = 0f;
        _afterRound.Clear();
        _pigeonsReady = PigeonsPerRound + BackupPigeonsNow;
        _pigeonsOut = 0;
        _cooldown = 0f;
        _clearShare = ClearShareNow;
        _quietFor = 0f;
        _depleted = false;
        _lowBatteryWarned = false;
        _dragged = null;
        _group = 1000000 + _roundsPlayed;

        BuildBoard();
        // What the protest stole while it waited: the protesters carry it, and it counts as stolen this round.
        if (_waitStolen > 0)
        {
            int alive = Alive;
            if (alive > 0)
            {
                BigDouble each = _waitStolen * (1.0 / alive);
                foreach (Person p in _allPeople) if (!p.Dead) p.Stolen += each;
            }
            _stolen += _waitStolen;
            _waitStolen = 0;
        }
        _needed = NeededToClear();
        _goodSquareTimer = 0f;
        LayOutNextToBoard();
        foreach (Person p in _allPeople) GameStats.ProtesterJoined(_group);
        GameStats.Event("round_start", _districtName, _total);
        if (_titleText != null) _titleText.text = $"PROTEST IN {_districtName.ToUpperInvariant()}";
        if (_hintText != null) _hintText.text = Backup && _tutorial == Tutorial.None
            ? $"Backup is here: +{BackupPigeonsNow} pigeon{(BackupPigeonsNow == 1 ? "" : "s")}, +{BackupSecondsNow:0} s battery, and only {_needed} of {_total} to take this protest." : _hint;

        _state = State.Playing;
        DOTween.Kill(_screen);
        _screen.localScale = Vector3.one * 0.92f;
        _screen.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetTarget(_screen);
        UpdateHud();
        // The first round: what the highlights mean, then (the tutorial) how to put a pigeon into the car.
        _helpShowing = false;
        if (_help != null) _help.gameObject.SetActive(false);
        bool explain = ExplainHighlights && (HighlightsHelpInCarTutorial ? _tutorial == Tutorial.Car : _roundsPlayed == 0);
        if (explain) ShowHelp();
        else StartTutorialHand();
    }

    private void TickRound(float dt)
    {
        // The round waits while the highlights panel is open.
        if (_helpShowing) return;
        _roundTime += dt;
        if (_state == State.Playing)
        {
            if (!_handShowing) _battery -= dt;   // the battery waits while the tutorial hand shows what to do
            Steal(dt);
            TickCooldown(dt);
            UpdateGoodSquare(dt);
        }
        _tapToKill = Mathf.Max(0f, _tapToKill - dt);
        _dragHumans = Mathf.Max(0f, _dragHumans - dt);
        if (_dragHumans <= 0f && _dragged != null) DropHuman(_draggedFrom);

        for (int i = 0; i < _allPieces.Count; i++)
        {
            Piece p = _allPieces[i];
            if (!p.Moving || p.Gone) continue;
            p.Step -= dt;
            int guard = 0;
            while (p.Moving && !p.Gone && p.Step <= 0f && guard++ < 4)
            {
                p.Step += Mathf.Max(0.02f, VehicleStepSeconds);
                StepVehicle(p);
            }
        }
        TickLures(dt);
        TickInfected(dt);
        TickBonuses(dt);
        UpdateHud();

        if (_state == State.Playing)
        {
            if (Alive == 0)
            {
                _state = State.Ending;
                _endDelay = 0.8f;
            }
            else if (_battery <= 0f)
            {
                _battery = 0f;
                _state = State.Ending;
                _endDelay = 0.6f;
                if (_dragged != null) DropHuman(_draggedFrom);
            }
            else
            {
                // No pigeon left: once everything it set off is over, the round ends.
                _quietFor = _pigeonsReady <= 0 && BoardQuiet ? _quietFor + dt : 0f;
                if (_quietFor >= 0.6f)
                {
                    _depleted = true;
                    _state = State.Ending;
                    _endDelay = 0.3f;
                    if (_dragged != null) DropHuman(_draggedFrom);
                }
            }
            if (!_lowBatteryWarned && _fullBattery > 0f && _battery / _fullBattery <= LowBattery && _state == State.Playing)
            {
                _lowBatteryWarned = true;
                AudioSource warning = SoundManager.PlayFollowed(BatteryWarningSound, SoundVolume, WarningChannel);

                // Start red flashing screen
                StartRedFlash(warning);
            }
        }
        else
        {
            _endDelay -= dt;
            if (_endDelay <= 0f) ShowResults();
        }
    }

    // Nothing still going on that could take someone: no vehicle moving, nobody infected, no luring pigeon, no
    // tap-to-kill or drag bonus running or lying on the board.
    private bool BoardQuiet
    {
        get
        {
            foreach (Piece p in _allPieces) if (p.Moving && !p.Gone) return false;
            foreach (Person p in _allPeople) if (p.Infected && !p.Dead) return false;
            if (_lures.Count > 0 || _tapToKill > 0f || _dragHumans > 0f) return false;
            foreach (Bonus b in _bonuses) if (b.Type >= 2) return false;
            return _roundTime - _lastKillAt > 0.3f;
        }
    }

    private int Alive
    {
        get
        {
            int n = 0;
            foreach (Person p in _allPeople) if (!p.Dead) n++;
            return n;
        }
    }

    // Every protester still standing steals a share of the data each second.
    private void Steal(float dt)
    {
        GameManager game = GameManager.instance;
        int alive = Alive;
        if (game == null || alive == 0 || !SceneTimer.timerIsRunning) return;
        float share = Mathf.Min(StealPerSecondEach, MostStolenPerSecond / alive);
        BigDouble each = game.CurrentResourceCount * (share * dt);
        if (each <= 0) return;
        foreach (Person p in _allPeople) if (!p.Dead) p.Stolen += each;
        BigDouble total = each * alive;
        game.CurrentResourceCount -= total;
        game.RefreshResourceUI();
        _stolen += total;
        GameStats.DataStolen(total.ToDouble());
    }

    private void UpdateHud()
    {
        float charge = _fullBattery > 0f ? Mathf.Clamp01(_battery / _fullBattery) : 0f;
        if (_batteryFill != null)
        {
            _batteryFill.fillAmount = charge;
            _batteryFill.color = charge > 0.5f ? new Color(0.3f, 0.85f, 0.35f) : charge > 0.2f ? new Color(0.95f, 0.8f, 0.2f) : new Color(0.95f, 0.25f, 0.2f);
        }
        if (_batteryText != null) _batteryText.text = $"{Mathf.CeilToInt(charge * 100f)}%";
        if (_killsText != null) _killsText.text = $"{_killed} / {_total} taken";
        if (_stolenText != null) _stolenText.text = _stolen > 0 ? $"Stolen so far: {Adding.FormatBytes(_stolen)}" : "";
        if (_pigeonCountText != null) _pigeonCountText.text = $"x{PigeonsFree}";
        if (_respawnShade != null)
            _respawnShade.fillAmount = _pigeonsReady <= 0 ? 1f
                : PigeonsFree > 0 ? 0f
                : PigeonCooldownSeconds > 0f ? Mathf.Clamp01(_cooldown / PigeonCooldownSeconds) : 0f;
        if (_bonusText != null)
        {
            var text = new System.Text.StringBuilder();
            if (_tapToKill > 0f) text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Boosts.Colors[(int)BoostType.TapToKill])}>TAP TO KILL {Mathf.CeilToInt(_tapToKill)}s</color>\n");
            if (_dragHumans > 0f) text.Append($"<color=#{ColorUtility.ToHtmlStringRGB(Boosts.Colors[(int)BoostType.Speed])}>DRAG HUMANS {Mathf.CeilToInt(_dragHumans)}s</color>\n");
            foreach (BoostType b in _afterRound)
                text.Append($"<size=80%><color=#{ColorUtility.ToHtmlStringRGB(Boosts.Colors[(int)b])}>{Boosts.Names[(int)b]} after</color></size>\n");
            _bonusText.text = text.ToString();
        }
    }

    private const string WarningChannel = "Battery Warning";

    // The red flashing screen: it follows where the warning sound is, so every flash is on a beep. It stops when
    // the sound does (at its end, or with the round).
    private AudioSource _flashWith;

    private void StartRedFlash(AudioSource sound)
    {
        _flashWith = RedFlash ? sound : null;
        if (_redFlash != null) _redFlash.transform.SetAsLastSibling();   // over the board; taps go through it
    }

    private void TickRedFlash()
    {
        if (_state != State.Playing && _state != State.Ending) _flashWith = null;
        if (_redFlash == null) return;
        float strength = _flashWith != null && _flashWith.isPlaying ? FlashAt(_flashWith.time) : 0f;
        if (_redFlash.gameObject.activeSelf != strength > 0f) _redFlash.gameObject.SetActive(strength > 0f);
        if (strength <= 0f) return;
        Color c = RedFlashColor;
        c.a *= strength;
        _redFlash.color = c;
    }

    // How strong the flash is (0 to 1) at this second of the warning sound.
    private float FlashAt(float time)
    {
        float most = 0f;
        foreach (Vector2 beep in WarningBeeps)
        {
            if (time < beep.x || time > beep.y + RedFlashOut) continue;
            float up = RedFlashIn > 0f ? Mathf.Clamp01((time - beep.x) / RedFlashIn) : 1f;
            float down = time <= beep.y || RedFlashOut <= 0f ? 1f : 1f - (time - beep.y) / RedFlashOut;
            most = Mathf.Max(most, up * down);
        }
        return most;
    }

    private void ShowResults()
    {
        _state = State.Results;
        SoundManager.StopChannel(WarningChannel);   // the warning stops with the round
        foreach (Piece p in _allPieces) p.Moving = false;
        foreach (Lure l in _lures) FlyAway(l);
        _lures.Clear();
        if (_dragged != null) DropHuman(_draggedFrom);

        int alive = Alive;
        BigDouble lost = 0;
        foreach (Person p in _allPeople) if (!p.Dead) lost += p.Stolen;
        GameManager game = GameManager.instance;
        BigDouble bonus = 0;
        int needed = _needed > 0 ? _needed : NeededToClear();
        bool cleared = _total > 0 && _killed >= needed;
        // A won round with battery to spare: a share of the data recovered on top (only the highest tier counts).
        float charge = _fullBattery > 0f ? Mathf.Clamp01(_battery / _fullBattery) : 0f;
        float share = 0f, tier = 0f;
        if (cleared && BatteryBonuses != null)
            foreach (Vector2 b in BatteryBonuses)
                if (charge >= b.x - 0.0001f && b.x >= tier) { tier = b.x; share = b.y; }
        if (share > 0f && game != null && _recovered > 0)
        {
            bonus = _recovered * share;
            game.RecoverStolenData(0, bonus);
            _recovered += bonus;
        }
        CityManager city = CityManager.Instance;
        if (cleared && city != null && city.Model != null) city.Model.ClearDistrict(_district);
        if (cleared) _roundsWon++;
        _lostInARow = cleared ? 0 : _lostInARow + 1;
        int forTrying = !cleared && _tutorial == Tutorial.None ? Mathf.Max(0, KillsForTrying) : 0;
        for (int i = 0; i < forTrying; i++) if (ResearchTree.Instance != null) ResearchTree.Instance.AddKill();
        EndTutorialHand();

        _roundsPlayed++;
        _wait = NextWait();
        GameStats.ProtestOver(_group);
        GameStats.Event("round_end", $"{_killed}/{_total}", _recovered.ToDouble(), lost.ToDouble());
        SaveGame.SaveSoon();

        if (_results == null)
        {
            Continue();
            return;
        }
        if (_resultTitle != null)
        {
            _resultTitle.text = alive == 0 ? "ALL CLEAR!" : _depleted ? "ALL DRONES WERE DEPLETED" : "BATTERY DEAD";
            Vector4 m = _resultTitle.margin;
            _resultTitle.margin = new Vector4(Mathf.Max(m.x, ResultTitleSideSpace), m.y, Mathf.Max(m.z, ResultTitleSideSpace), m.w);
            // It may shrink enough to keep that space (scenes made earlier stopped it at 36).
            _resultTitle.enableAutoSizing = true;
            _resultTitle.fontSizeMin = Mathf.Min(_resultTitle.fontSizeMin, 20f);
        }
        if (_resultKills != null) _resultKills.text = $"Taken: {_killed} of {_total} protesters";
        if (_resultRecovered != null) _resultRecovered.text = $"Data recovered: +{Adding.FormatBytes(_recovered)}";
        if (_resultLost != null)
        {
            _resultLost.text = lost > 0 ? $"Data lost: -{Adding.FormatBytes(lost)}" : "No data lost";
            _resultLost.color = lost > 0 ? LostColor : RecoveredColor;
        }
        if (_resultMore != null)
        {
            var more = new System.Text.StringBuilder();
            if (bonus > 0) more.Append($"{Mathf.RoundToInt(tier * 100f)}% battery left: +{Mathf.RoundToInt(share * 100f)}% data ({Adding.FormatBytes(bonus)}, in data recovered)\n");
            more.Append(cleared ? $"{_districtName} is cleared!\n" : $"Take {needed} to clear {_districtName}.\n");
            if (forTrying > 0) more.Append($"+{forTrying} kill{(forTrying == 1 ? "" : "s")} for trying.\n");
            if (!cleared && BackupAfterLostRounds > 0 && _lostInARow >= BackupAfterLostRounds)
                more.Append($"Backup comes with the next protest: +{BackupPigeonsNow} pigeon{(BackupPigeonsNow == 1 ? "" : "s")}, +{BackupSecondsNow:0} s battery and fewer to take.\n");
            foreach (BoostType b in _afterRound) more.Append($"{Boosts.Names[(int)b]} for {Boosts.Durations[(int)b]:0} s starts now.\n");
            ResearchTree tree = ResearchTree.Instance;
            if (tree != null && tree.Unlocked && _killed > 0)
                more.Append($"Research: {tree.KillsToSpend} protesters killed to spend on upgrades.\n");
            _resultMore.text = more.ToString().TrimEnd('\n');
        }
        if (_seeMap != null) _seeMap.gameObject.SetActive(SeeMapButton && CityManager.Instance != null && CityManager.Instance.CityAvailable);
        _results.gameObject.SetActive(true);
        _results.SetAsLastSibling();
        DOTween.Kill(_results);
        _results.localScale = Vector3.one * 0.7f;
        _results.DOScale(1f, 0.35f).SetEase(Ease.OutBack).SetTarget(_results);
    }

    // SEE MAP drawn like CONTINUE (same picture and image type, its own color), and both labels clear of the edges.
    private void LookAlikeButtons()
    {
        if (!MatchResultButtons) return;
        Image cont = _continue != null ? _continue.targetGraphic as Image ?? _continue.GetComponent<Image>() : null;
        Image map = _seeMap != null ? _seeMap.targetGraphic as Image ?? _seeMap.GetComponent<Image>() : null;
        if (cont != null && map != null)
        {
            map.sprite = cont.sprite;
            map.type = cont.type;
            map.pixelsPerUnitMultiplier = cont.pixelsPerUnitMultiplier;
            map.preserveAspect = cont.preserveAspect;
            var m = (RectTransform)map.transform;
            var c = (RectTransform)cont.transform;
            m.sizeDelta = new Vector2(m.sizeDelta.x, c.sizeDelta.y);
        }
        foreach (Button b in new[] { _continue, _seeMap })
        {
            if (b == null) continue;
            TextMeshProUGUI label = b.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label == null) continue;
            label.margin = new Vector4(ResultButtonTextRoom, label.margin.y, ResultButtonTextRoom, label.margin.w);
            label.enableWordWrapping = false;
            if (!label.enableAutoSizing)
            {
                label.fontSizeMax = label.fontSize;
                label.fontSizeMin = Mathf.Min(18f, label.fontSize);
                label.enableAutoSizing = true;
            }
        }
    }

    // SEE MAP: back to the clicker, with the city map open on top (gray areas are cleared).
    public void SeeMap()
    {
        if (_state != State.Results) return;
        Continue();
        CityManager city = CityManager.Instance;
        if (city != null) city.OpenCity();
    }

    // CONTINUE: back to the clicker. The multipliers dropped during the round start now.
    public void Continue()
    {
        if (_state != State.Results) return;
        foreach (BoostType b in _afterRound) Boosts.Activate(b);
        _afterRound.Clear();
        if (_results != null) _results.gameObject.SetActive(false);
        _screen.gameObject.SetActive(false);
        ClearBoard();
        _state = State.Idle;
    }

    #endregion

    #region The board

    private void ClearBoard()
    {
        foreach (RectTransform layer in new[] { _groundLayer, _marksLayer, _thingsLayer, _peopleLayer, _fxLayer })
            if (layer != null) Destroy(layer.gameObject);
        _groundLayer = _marksLayer = _thingsLayer = _peopleLayer = _fxLayer = null;
        _allPieces.Clear();
        _allPeople.Clear();
        _lures.Clear();
        _bonuses.Clear();
        _highlight = null;
        _goodSquare = null;
        _tutorialCar = null;
        _tutorialPerson = null;
        _helpShowing = false;
        if (_help != null) _help.gameObject.SetActive(false);
        _handShowing = false;
        if (_tutorialHand != null)
        {
            DOTween.Kill(_tutorialHand);
            _tutorialHand.gameObject.SetActive(false);
        }
        if (_ghost != null) Destroy(_ghost.gameObject);
        _ghost = null;
        _dragged = null;
    }

    private RectTransform NewLayer(string name)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(_board, false);
        Stretch(rt);
        return rt;
    }

    private bool Inside(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < Columns && c.y < Rows;

    private Vector2 Pos(Vector2Int c) => _origin + new Vector2((c.x + 0.5f) * _cell, (c.y + 0.5f) * _cell);

    private Vector2Int CellAt(Vector2 local) =>
        new Vector2Int(Mathf.FloorToInt((local.x - _origin.x) / _cell), Mathf.FloorToInt((local.y - _origin.y) / _cell));

    private bool LocalPoint(PointerEventData data, out Vector2 local) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(_board, data.position, data.pressEventCamera, out local);

    // The board size now: bigger after every few successful rounds.
    private Vector2Int BoardSize
    {
        get
        {
            if (BoardSizes == null || BoardSizes.Length == 0) return new Vector2Int(8, 12);
            int i = Mathf.Clamp(WinsPerBoardSize > 0 ? _roundsWon / WinsPerBoardSize : 0, 0, BoardSizes.Length - 1);
            return new Vector2Int(Mathf.Max(3, BoardSizes[i].x), Mathf.Max(3, BoardSizes[i].y));
        }
    }

    private void BuildBoard()
    {
        ClearBoard();
        _tutorial = FirstRoundTutorial && _roundsPlayed == 0 ? Tutorial.Protester
                  : CarTutorial && !_carTutorialDone && Unlocked(Kind.Car) ? Tutorial.Car : Tutorial.None;
        Vector2Int size = _tutorial != Tutorial.None ? new Vector2Int(5, 5) : BoardSize;
        Columns = size.x;
        Rows = size.y;
        Rect r = _board.rect;
        _cell = Mathf.Floor(Mathf.Min(r.width / Columns, r.height / Rows));
        if (_cell < 8f) _cell = 8f;
        _origin = new Vector2(-Columns * _cell * 0.5f, -Rows * _cell * 0.5f) + r.center;

        _groundLayer = NewLayer("Ground");
        _marksLayer = NewLayer("Marks");
        _thingsLayer = NewLayer("Things");
        _peopleLayer = NewLayer("Protesters");
        _fxLayer = NewLayer("Effects");

        _ground = new Ground[Columns, Rows];
        _pieces = new Piece[Columns, Rows];
        _people = new Person[Columns, Rows];

        // Roads across (never next to each other), and down; sidewalks along them.
        var across = new List<int>();
        var down = new List<int>();
        if (_tutorial != Tutorial.None) across.Add(Rows / 2);
        else
        {
            var rows = new List<int>();
            for (int y = 1; y < Rows - 1; y++) rows.Add(y);
            Shuffle(rows);
            foreach (int y in rows)
            {
                if (across.Count >= RoadsAcross) break;
                if (across.Exists(a => Mathf.Abs(a - y) < 3)) continue;
                across.Add(y);
            }
            var cols = new List<int>();
            for (int x = 1; x < Columns - 1; x++) cols.Add(x);
            Shuffle(cols);
            foreach (int x in cols)
            {
                if (down.Count >= RoadsDown) break;
                if (down.Exists(a => Mathf.Abs(a - x) < 3)) continue;
                down.Add(x);
            }
        }
        foreach (int y in across) for (int x = 0; x < Columns; x++) _ground[x, y] = Ground.Road;
        foreach (int x in down) for (int y = 0; y < Rows; y++) _ground[x, y] = Ground.Road;
        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
            {
                if (_ground[x, y] != Ground.Grass) continue;
                foreach (Vector2Int s in Sides)
                {
                    Vector2Int n = new Vector2Int(x, y) + s;
                    if (Inside(n) && _ground[n.x, n.y] == Ground.Road) { _ground[x, y] = Ground.Sidewalk; break; }
                }
            }

        // The ground.
        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
            {
                var c = new Vector2Int(x, y);
                Ground g = _ground[x, y];
                Color color = g == Ground.Road ? Road : g == Ground.Sidewalk ? Sidewalk : Grass;
                if (g == Ground.Grass && (x + y) % 2 == 0) color = PlaceholderShapes.Shade(color, 0.93f);
                PlaceholderShapes.AddImage(_groundLayer, "Cell", PlaceholderShapes.Square, color, Vector2.one * (_cell + 1f), Pos(c));
                if (g != Ground.Road) continue;
                bool isAcross = across.Contains(y), isDown = down.Contains(x);
                if (isAcross && isDown) continue;
                Vector2 dash = isAcross ? new Vector2(_cell * 0.4f, _cell * 0.07f) : new Vector2(_cell * 0.07f, _cell * 0.4f);
                PlaceholderShapes.AddImage(_groundLayer, "Line", PlaceholderShapes.Square, RoadLine, dash, Pos(c));
            }

        _total = 0;
        if (_tutorial == Tutorial.Protester)
        {
            // The first round: 3 protesters on the sidewalk, and the hand shows how to drop the pigeon on one.
            int y = Mathf.Min(Rows - 1, Rows / 2 + 1);
            for (int x = 0; x < Columns && _total < 3; x += 2)
            {
                AddPerson(new Vector2Int(x, y));
                _total++;
            }
            _tutorialPerson = _people[Mathf.Min(2, Columns - 1), y];
            AddHighlight();
            return;
        }
        if (_tutorial == Tutorial.Car)
        {
            // Cars just unlocked: a car on the road with 3 protesters right in front of it.
            _carTutorialDone = true;
            int y = Rows / 2;
            _tutorialCar = AddPiece(Kind.Car, new Vector2Int(0, y), Vector2Int.right);
            for (int x = Columns - 3; x < Columns; x++)
            {
                AddPerson(new Vector2Int(x, y));
                _total++;
            }
            AddHighlight();
            return;
        }

        // The ways to kill: one for every Tiles Per Kill Object squares, of the kinds unlocked in the Research tab.
        int cells = Columns * Rows;
        float share = Mathf.Clamp01(cells / 96f);
        int Scaled(Vector2Int range) => Mathf.RoundToInt(Count(range) * share);
        var kinds = new List<Kind>();
        foreach (Kind k in new[] { Kind.Hydrant, Kind.Car, Kind.Trashcan, Kind.Mower, Kind.Truck })
            if (Unlocked(k)) kinds.Add(k);
        int ways = kinds.Count == 0 || TilesPerKillObject <= 0f ? 0 : Mathf.Max(1, Mathf.RoundToInt(cells / TilesPerKillObject));
        var picked = new List<Kind>();
        for (int i = 0; i < ways; i++)
        {
            // Every unlocked kind once before any comes twice.
            if (i % kinds.Count == 0) Shuffle(kinds);
            picked.Add(kinds[i % kinds.Count]);
        }

        // Each where it belongs (see Place Kind). A kind with no spot left on this board (a small board's few roads or grass) gives way to another unlocked
        // kind, so the board still gets its ways to kill.
        foreach (Kind kind in picked)
        {
            if (PlaceKind(kind, across, down)) continue;
            Shuffle(kinds);
            foreach (Kind other in kinds)
                if (other != kind && PlaceKind(other, across, down)) break;
        }
        int trees = Scaled(Trees);
        for (int i = 0; i < trees; i++) AddOn(Kind.Tree, g => g == Ground.Grass, false);
        int benches = Scaled(Benches);
        for (int i = 0; i < benches; i++) AddOn(Kind.Bench, g => g != Ground.Road, false);

        // The protesters: one for every Tiles Per Protester squares, in one crowd or (most of the time) a few groups
        // apart from each other, each around a spot on a road or sidewalk.
        int people = Mathf.Max(FewestProtesters, Mathf.RoundToInt(cells / Mathf.Max(1f, TilesPerProtester)));
        int free = 0;
        for (int x = 0; x < Columns; x++) for (int y = 0; y < Rows; y++) if (_pieces[x, y] == null) free++;
        int room = Mathf.FloorToInt(free * Mathf.Clamp(MostOfFreeSquares, 0.2f, 1f));
        people = Mathf.Clamp(people, 1, Mathf.Max(1, room));
        int groups = Random.value < MoreGroupsChance ? Random.Range(Mathf.Max(2, Groups.x), Mathf.Max(2, Groups.x, Groups.y) + 1) : 1;
        groups = Mathf.Clamp(groups, 1, people);
        var centers = new List<Vector2Int>();
        for (int g = 0; g < groups; g++)
        {
            // The spot farthest from the groups so far, out of a few random tries.
            Vector2Int best = new Vector2Int(Columns / 2, Rows / 2);
            float bestScore = -1f;
            for (int tries = 0; tries < 40; tries++)
            {
                var c = new Vector2Int(Random.Range(0, Columns), Random.Range(0, Rows));
                if (_pieces[c.x, c.y] != null) continue;
                float score = _ground[c.x, c.y] == Ground.Grass ? 0f : 2f;
                float nearest = 99f;
                foreach (Vector2Int o in centers) nearest = Mathf.Min(nearest, Mathf.Abs(o.x - c.x) + Mathf.Abs(o.y - c.y));
                score += centers.Count == 0 ? Random.value : nearest + Random.value;
                if (score > bestScore) { bestScore = score; best = c; }
            }
            centers.Add(best);
        }
        for (int g = 0; g < groups; g++)
        {
            int inGroup = people / groups + (g < people % groups ? 1 : 0);
            var spots = new List<(float, Vector2Int)>();
            for (int x = 0; x < Columns; x++)
                for (int y = 0; y < Rows; y++)
                {
                    if (_pieces[x, y] != null || _people[x, y] != null) continue;
                    float d = Mathf.Abs(x - centers[g].x) + Mathf.Abs(y - centers[g].y) + Random.Range(0f, 1.5f);
                    spots.Add((d, new Vector2Int(x, y)));
                }
            spots.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            for (int i = 0; i < spots.Count && i < inGroup; i++)
            {
                AddPerson(spots[i].Item2);
                _total++;
            }
        }
        AddHighlight();
    }

    private void AddHighlight()
    {
        _highlight = PlaceholderShapes.AddImage(_fxLayer, "Drop Spot", PlaceholderShapes.Ring, new Color(1f, 1f, 1f, 0.9f), Vector2.one * _cell, Vector2.zero);
        _highlight.raycastTarget = false;
        // Dark edges just outside and just inside the ring (the ring is the outer tenth of its size).
        if (HighlightEdgeColor.a > 0f)
            foreach (float size in new[] { 1.2f, 0.8f })
            {
                Image edge = PlaceholderShapes.AddImage(_highlight.rectTransform, "Edge", PlaceholderShapes.Ring, HighlightEdgeColor, Vector2.one * _cell * size, Vector2.zero);
                edge.raycastTarget = false;
            }
        _highlight.gameObject.SetActive(false);
    }

    // The good square for players who keep losing: a pulsing ring on it, moved as the round goes on.
    private void UpdateGoodSquare(float dt)
    {
        bool want = GoodSquareAfterLosses > 0 && _lostInARow >= GoodSquareAfterLosses && PigeonsFree > 0
                    && _tutorial == Tutorial.None && !_handShowing;
        if (!want)
        {
            if (_goodSquare != null && _goodSquare.gameObject.activeSelf) _goodSquare.gameObject.SetActive(false);
            return;
        }
        _goodSquareTimer -= dt;
        if (_goodSquareTimer > 0f) return;
        _goodSquareTimer = Mathf.Max(0.1f, GoodSquareEverySeconds);
        Vector2Int? best = GoodSquare();
        if (_goodSquare == null && _fxLayer != null)
        {
            _goodSquare = PlaceholderShapes.AddImage(_fxLayer, "Good Square", PlaceholderShapes.Ring, GoodSquareColor, Vector2.one * _cell * 1.05f, Vector2.zero);
            _goodSquare.raycastTarget = false;
            if (HighlightEdgeColor.a > 0f)
            {
                Image edge = PlaceholderShapes.AddImage(_goodSquare.rectTransform, "Edge", PlaceholderShapes.Ring, HighlightEdgeColor, Vector2.one * _cell * 1.25f, Vector2.zero);
                edge.raycastTarget = false;
            }
            _goodSquare.rectTransform.DOScale(1.15f, 0.4f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetLink(_goodSquare.gameObject);
        }
        if (_goodSquare == null) return;
        _goodSquare.gameObject.SetActive(best.HasValue);
        if (!best.HasValue) return;
        _goodSquare.color = GoodSquareColor;
        _goodSquare.rectTransform.anchoredPosition = Pos(best.Value);
        _goodSquare.rectTransform.SetAsLastSibling();
    }

    // The object that would take the most protesters now (counted along a vehicle's way, a hydrant's jets, or in the
    // gas cloud), else the protester with the most others around them.
    private Vector2Int? GoodSquare()
    {
        Vector2Int? best = null;
        int bestCount = 1;
        foreach (Piece p in _allPieces)
        {
            if (p == null || p.Gone || p.Moving || UsesPigeon(p.Cell) != true) continue;
            int count = 0;
            switch (p.Kind)
            {
                case Kind.Car:
                case Kind.Mower:
                case Kind.Truck:
                    for (Vector2Int c = p.Cell + p.Dir; Inside(c); c += p.Dir)
                    {
                        if (_pieces[c.x, c.y] != null && _pieces[c.x, c.y] != p) break;
                        if (_people[c.x, c.y] != null) count++;
                    }
                    break;
                case Kind.Hydrant:
                    foreach (Vector2Int side in Sides)
                    {
                        int length = 0;
                        for (Vector2Int c = p.Cell + side; Inside(c) && _pieces[c.x, c.y] == null; c += side)
                        {
                            if (WaterRange > 0 && length >= WaterRange) break;
                            length++;
                            if (_people[c.x, c.y] != null) count++;
                        }
                    }
                    break;
                case Kind.Trashcan:
                    for (int dx = -GasReach; dx <= GasReach; dx++)
                        for (int dy = -GasReach; dy <= GasReach; dy++)
                        {
                            var c = p.Cell + new Vector2Int(dx, dy);
                            if (Inside(c) && _people[c.x, c.y] != null) count++;
                        }
                    break;
            }
            if (count > bestCount) { bestCount = count; best = p.Cell; }
        }
        if (best.HasValue) return best;
        int most = -1;
        foreach (Person person in _allPeople)
        {
            if (person == null || person.Dead) continue;
            int near = 0;
            foreach (Person other in _allPeople)
                if (other != null && !other.Dead && other != person && Steps(other.Cell, person.Cell) <= 2) near++;
            if (near > most) { most = near; best = person.Cell; }
        }
        return best;
    }

    private static int Count(Vector2Int range) => Random.Range(Mathf.Max(0, range.x), Mathf.Max(range.x, range.y) + 1);

    private static void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // Cars and oil trucks on the roads, facing the longer way along them (not on a crossing); mowers on the grass;
    // hydrants and trash cans on the sidewalks. False when there's no free spot for it.
    private bool PlaceKind(Kind kind, ICollection<int> across, ICollection<int> down)
    {
        if (kind == Kind.Car || kind == Kind.Truck)
        {
            var spots = new List<Vector2Int>();
            for (int x = 0; x < Columns; x++)
                for (int y = 0; y < Rows; y++)
                {
                    if (_ground[x, y] != Ground.Road || _pieces[x, y] != null) continue;
                    if (across.Contains(y) && down.Contains(x)) continue;
                    spots.Add(new Vector2Int(x, y));
                }
            if (spots.Count == 0) return false;
            Vector2Int c = spots[Random.Range(0, spots.Count)];
            Vector2Int dir = across.Contains(c.y) ? (c.x < Columns / 2 ? Vector2Int.right : Vector2Int.left)
                                                  : (c.y < Rows / 2 ? Vector2Int.up : Vector2Int.down);
            AddPiece(kind, c, dir);
            return true;
        }
        // Small boards often have no grass with room to drive: then the mower goes on a sidewalk, or on any free
        // square at last, so a board with only mowers unlocked still gets one.
        if (kind == Kind.Mower)
            return AddOn(Kind.Mower, g => g == Ground.Grass, true) || AddOn(Kind.Mower, g => g == Ground.Sidewalk, true) ||
                   AddOn(Kind.Mower, g => g != Ground.Road, false) || AddOn(Kind.Mower, g => true, false);
        return AddOn(kind, g => g == Ground.Sidewalk, false);
    }

    // On a free square of the right ground, picked at random out of all of them. False when none fits.
    private bool AddOn(Kind kind, System.Func<Ground, bool> where, bool needsRoom)
    {
        var spots = new List<Vector2Int>();
        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
                if (where(_ground[x, y]) && _pieces[x, y] == null) spots.Add(new Vector2Int(x, y));
        Shuffle(spots);
        foreach (Vector2Int c in spots)
        {
            Vector2Int dir = Sides[Random.Range(0, Sides.Length)];
            if (needsRoom)
            {
                // A mower faces the way with the most free cells ahead.
                int best = -1;
                foreach (Vector2Int s in Sides)
                {
                    int room = 0;
                    for (Vector2Int n = c + s; Inside(n) && _pieces[n.x, n.y] == null; n += s) room++;
                    if (room > best) { best = room; dir = s; }
                }
                if (best < 2) continue;
            }
            AddPiece(kind, c, dir);
            return true;
        }
        return false;
    }

    private Piece AddPiece(Kind kind, Vector2Int c, Vector2Int dir)
    {
        var p = new Piece { Kind = kind, Cell = c, Dir = dir, Home = c, Facing = dir };
        p.Rt = PlaceholderShapes.AddEmpty(_thingsLayer, kind.ToString(), Pos(c));
        p.Rt.sizeDelta = Vector2.one * _cell;
        float s = _cell;
        switch (kind)
        {
            case Kind.Tree:
                Img(p.Rt, "Crown", PlaceholderShapes.Circle, TreeColor, s * 0.86f, s * 0.86f, 0f, 0f);
                Img(p.Rt, "Top", PlaceholderShapes.Circle, PlaceholderShapes.Shade(TreeColor, 1.35f), s * 0.48f, s * 0.48f, -s * 0.08f, s * 0.08f);
                break;
            case Kind.Bench:
                Img(p.Rt, "Seat", PlaceholderShapes.Square, BenchColor, s * 0.84f, s * 0.3f, 0f, 0f);
                Img(p.Rt, "Back", PlaceholderShapes.Square, PlaceholderShapes.Shade(BenchColor, 0.7f), s * 0.84f, s * 0.1f, 0f, s * 0.2f);
                break;
            case Kind.Hydrant:
                Img(p.Rt, "Body", PlaceholderShapes.Circle, HydrantColor, s * 0.52f, s * 0.52f, 0f, 0f);
                Img(p.Rt, "Cap", PlaceholderShapes.Circle, PlaceholderShapes.Shade(HydrantColor, 0.7f), s * 0.26f, s * 0.26f, 0f, 0f);
                Img(p.Rt, "Nozzle L", PlaceholderShapes.Square, PlaceholderShapes.Shade(HydrantColor, 0.8f), s * 0.16f, s * 0.14f, -s * 0.3f, 0f);
                Img(p.Rt, "Nozzle R", PlaceholderShapes.Square, PlaceholderShapes.Shade(HydrantColor, 0.8f), s * 0.16f, s * 0.14f, s * 0.3f, 0f);
                break;
            case Kind.Trashcan:
                Img(p.Rt, "Can", PlaceholderShapes.RoundedSquare, TrashcanColor, s * 0.56f, s * 0.56f, 0f, 0f);
                Img(p.Rt, "Lid", PlaceholderShapes.Circle, PlaceholderShapes.Shade(TrashcanColor, 1.3f), s * 0.44f, s * 0.44f, 0f, 0f);
                Img(p.Rt, "Handle", PlaceholderShapes.Square, PlaceholderShapes.Shade(TrashcanColor, 0.7f), s * 0.2f, s * 0.07f, 0f, 0f);
                Img(p.Rt, "Fumes", PlaceholderShapes.Circle, new Color(Gas.r, Gas.g, Gas.b, 0.6f), s * 0.14f, s * 0.14f, s * 0.2f, s * 0.24f);
                break;
            case Kind.Car:
                Img(p.Rt, "Body", PlaceholderShapes.RoundedSquare, CarColor, s * 0.9f, s * 0.6f, 0f, 0f);
                Img(p.Rt, "Windshield", PlaceholderShapes.Square, new Color(0.75f, 0.9f, 1f), s * 0.14f, s * 0.46f, s * 0.18f, 0f);
                Img(p.Rt, "Roof", PlaceholderShapes.Square, PlaceholderShapes.Shade(CarColor, 0.8f), s * 0.3f, s * 0.46f, -s * 0.06f, 0f);
                Arrow(p.Rt, s);
                break;
            case Kind.Mower:
                Img(p.Rt, "Handle", PlaceholderShapes.Square, new Color(0.3f, 0.3f, 0.3f), s * 0.36f, s * 0.08f, -s * 0.36f, 0f);
                Img(p.Rt, "Body", PlaceholderShapes.RoundedSquare, MowerColor, s * 0.6f, s * 0.6f, s * 0.08f, 0f);
                Img(p.Rt, "Blade", PlaceholderShapes.Circle, new Color(0.2f, 0.2f, 0.2f), s * 0.36f, s * 0.36f, s * 0.08f, 0f);
                Arrow(p.Rt, s);
                break;
            case Kind.Truck:
                Img(p.Rt, "Tank", PlaceholderShapes.RoundedSquare, TruckColor, s * 0.68f, s * 0.7f, -s * 0.12f, 0f);
                Img(p.Rt, "Cab", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.22f), s * 0.24f, s * 0.62f, s * 0.34f, 0f);
                TextMeshProUGUI oil = MakeText(p.Rt, "Oil", "OIL", s * 0.24f, TextAlignmentOptions.Center);
                OneLine(oil, 6f);
                oil.rectTransform.sizeDelta = new Vector2(s * 0.7f, s * 0.4f);
                oil.rectTransform.anchoredPosition = new Vector2(-s * 0.12f, 0f);
                oil.color = new Color(0.25f, 0.1f, 0f);
                oil.fontStyle = FontStyles.Bold;
                Arrow(p.Rt, s);
                break;
        }
        Face(p);
        _pieces[c.x, c.y] = p;
        _allPieces.Add(p);
        return p;
    }

    private static void Arrow(RectTransform parent, float s)
    {
        Image a = PlaceholderShapes.AddImage(parent, "Arrow", PlaceholderShapes.Triangle, new Color(1f, 1f, 1f, 0.75f), new Vector2(s * 0.16f, s * 0.2f), new Vector2(s * 0.53f, 0f));
        a.raycastTarget = false;
    }

    private static Image Img(RectTransform parent, string name, Sprite sprite, Color color, float w, float h, float x, float y) =>
        PlaceholderShapes.AddImage(parent, name, sprite, color, new Vector2(w, h), new Vector2(x, y));

    private static void Face(Piece p)
    {
        if (p.Kind == Kind.Tree || p.Kind == Kind.Bench || p.Kind == Kind.Hydrant || p.Kind == Kind.Trashcan) return;
        p.Rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(p.Dir.y, p.Dir.x) * Mathf.Rad2Deg);
        // Upside-down text on a truck driving left: turn it the right way up.
        Transform oil = p.Rt.Find("Oil");
        if (oil != null) oil.localEulerAngles = new Vector3(0f, 0f, p.Dir.x < 0 ? 180f : 0f);
    }

    private void AddPerson(Vector2Int c)
    {
        float s = _cell;
        var p = new Person { Cell = c, Joined = _roundTime, Stolen = 0 };
        Color shirt = ProtesterColors != null && ProtesterColors.Length > 0 ? ProtesterColors[Random.Range(0, ProtesterColors.Length)] : Color.yellow;
        p.Rt = PlaceholderShapes.AddEmpty(_peopleLayer, "Protester", Pos(c));
        p.Rt.sizeDelta = Vector2.one * s;
        Img(p.Rt, "Body", PlaceholderShapes.Circle, shirt, s * 0.6f, s * 0.5f, 0f, -s * 0.06f);
        Img(p.Rt, "Head", PlaceholderShapes.Circle, Skin, s * 0.32f, s * 0.32f, 0f, s * 0.08f);
        // A sign held up.
        Img(p.Rt, "Stick", PlaceholderShapes.Square, new Color(0.45f, 0.3f, 0.15f), s * 0.05f, s * 0.3f, s * 0.26f, s * 0.12f);
        Img(p.Rt, "Sign", PlaceholderShapes.Square, Color.white, s * 0.3f, s * 0.2f, s * 0.26f, s * 0.3f);
        p.Mark = MakeText(p.Rt, "Mark", "!", s * 0.42f, TextAlignmentOptions.Center);
        p.Mark.rectTransform.sizeDelta = new Vector2(s * 0.4f, s * 0.4f);
        p.Mark.rectTransform.anchoredPosition = new Vector2(-s * 0.2f, s * 0.36f);
        p.Mark.color = new Color(1f, 0.2f, 0.15f);
        p.Mark.fontStyle = FontStyles.Bold;
        p.Mark.rectTransform.DOAnchorPosY(s * 0.44f, 0.35f + Random.Range(0f, 0.15f)).SetLoops(-1, LoopType.Yoyo).SetLink(p.Mark.gameObject);
        _people[c.x, c.y] = p;
        _allPeople.Add(p);
    }

    #endregion

    #region What pigeons, vehicles, hydrants and explosions do

    // What a pigeon would do on a square: null when it can't land there, true when it would be used up (a car, a
    // mower, an oil truck, a hydrant, a trash can), false when it comes right back (a protester, the ground).
    private bool? UsesPigeon(Vector2Int c)
    {
        if (!Inside(c)) return null;
        Piece piece = _pieces[c.x, c.y];
        if (_people[c.x, c.y] != null) return false;
        if (piece == null) return _lures.Exists(l => l.Cell == c) ? (bool?)null : false;
        if (piece.Kind == Kind.Tree || piece.Kind == Kind.Bench || piece.Moving) return null;
        return true;
    }

    // A pigeon dropped on a square. False when it can't land there (or none is ready). Every placement uses some
    // battery; only the ones on objects use the pigeon up.
    private bool PlacePigeon(Vector2Int c)
    {
        if (_state != State.Playing || _helpShowing || !Inside(c)) return false;
        if (PigeonsFree <= 0)
        {
            Hint(NoPigeonHint);
            return false;
        }
        bool? usesUp = UsesPigeon(c);
        if (usesUp == null)
        {
            Piece blocked = _pieces[c.x, c.y];
            if (blocked != null && !blocked.Moving) Hint("A pigeon can't do anything there.");
            return false;
        }
        Piece piece = _pieces[c.x, c.y];
        Person person = _people[c.x, c.y];
        FlashHighlight(c, usesUp.Value);
        _battery -= _fullBattery * BatteryPerPlacement;
        if (usesUp.Value)
        {
            _pigeonsReady--;   // gone until the next protest
        }
        else if (UsesCooldown) _pigeonsOut++;   // back when the cooldown ends
        StartCooldownIfAllOut();
        if (person != null)
        {
            if (!PigeonKillAnimations) Swoop(c);
            Kill(person, PigeonKillAnimations);
            if (_tutorial == Tutorial.Protester) EndTutorialHand();
        }
        else if (piece != null)
        {
            Swoop(c);
            SetOff(piece);
            if (piece == _tutorialCar) EndTutorialHand();
        }
        else
        {
            StartLure(c);
            if (PullOneNeighbor) PullNeighbor(c);
        }
        return true;
    }

    // A pigeon swoops down on a square and flies off.
    private void Swoop(Vector2Int c)
    {
        RectTransform bird = PlaceholderShapes.BuildPigeon(_fxLayer, "Pigeon", _cell * 0.6f, Pos(c) + new Vector2(-_cell * 0.6f, _cell * 0.9f));
        bird.DOAnchorPos(Pos(c), 0.15f).SetEase(Ease.InQuad).SetLink(bird.gameObject);
        bird.DOAnchorPos(Pos(c) + new Vector2(_cell * 1.2f, _cell * 1.4f), 0.35f).SetDelay(0.2f).SetEase(Ease.InQuad).SetLink(bird.gameObject)
            .OnComplete(() => Destroy(bird.gameObject));
    }

    // A pigeon on the ground: the squares around it light up, and the protesters on them walk toward it.
    private void StartLure(Vector2Int c)
    {
        RectTransform bird = PlaceholderShapes.BuildPigeon(_fxLayer, "Luring Pigeon", _cell * 0.6f, Pos(c) + new Vector2(0f, _cell * 0.8f));
        bird.DOAnchorPos(Pos(c), 0.15f).SetEase(Ease.OutQuad).SetLink(bird.gameObject);
        bird.DOScale(1.12f, 0.25f).SetLoops(-1, LoopType.Yoyo).SetDelay(0.15f).SetLink(bird.gameObject);
        var lure = new Lure { Cell = c, Rt = bird, Left = Mathf.Max(0.5f, LureSeconds), Step = 0f };
        int reach = LureReach;
        Color tint = new Color(KeepsPigeonColor.r, KeepsPigeonColor.g, KeepsPigeonColor.b, 0.22f);
        for (int dx = -reach; dx <= reach; dx++)
            for (int dy = -reach; dy <= reach; dy++)
            {
                var t = c + new Vector2Int(dx, dy);
                if (!Inside(t)) continue;
                Image tile = PlaceholderShapes.AddImage(_marksLayer, "Lure Area", PlaceholderShapes.Square, tint, Vector2.one * (_cell - 4f), Pos(t));
                tile.raycastTarget = false;
                lure.Tiles.Add(tile.gameObject);
            }
        _lures.Add(lure);
    }

    // A luring pigeon on an empty square: one protester next to it (above, left, below, right, then the corners)
    // also steps straight onto its square.
    private void PullNeighbor(Vector2Int c)
    {
        Person pulled = null;
        foreach (Vector2Int s in PullOrder)
        {
            Vector2Int n = c + s;
            if (!Inside(n)) continue;
            Person p = _people[n.x, n.y];
            if (p != null && !p.Dead && p != _dragged) { pulled = p; break; }
        }
        if (pulled == null) return;
        int group = _group;
        float seconds = Mathf.Max(0.05f, PullSeconds);
        DOVirtual.DelayedCall(0.12f, () =>
        {
            if (_group != group || _state != State.Playing || pulled.Dead || pulled == _dragged) return;
            if (_people[c.x, c.y] != null || _pieces[c.x, c.y] != null) return;
            MovePerson(pulled, c, seconds);
        });
    }

    private void FlyAway(Lure l)
    {
        foreach (GameObject tile in l.Tiles) if (tile != null) Destroy(tile);
        l.Tiles.Clear();
        if (l.Rt == null) return;
        RectTransform bird = l.Rt;
        DOTween.Kill(bird);
        bird.DOAnchorPos(bird.anchoredPosition + new Vector2(_cell, _cell * 1.5f), 0.35f).SetEase(Ease.InQuad).SetLink(bird.gameObject)
            .OnComplete(() => Destroy(bird.gameObject));
    }

    // Protesters in a luring pigeon's square walk toward it, one step at a time, until they're next to it.
    // Nobody dies from it: it's for walking them into the way of a car, the water, the gas...
    private void TickLures(float dt)
    {
        int reach = LureReach;
        for (int i = _lures.Count - 1; i >= 0; i--)
        {
            Lure l = _lures[i];
            l.Left -= dt;
            l.Step -= dt;
            if (l.Step <= 0f && _state == State.Playing)
            {
                l.Step += Mathf.Max(0.05f, LureStepSeconds);
                var coming = new List<Person>();
                foreach (Person p in _allPeople)
                    if (!p.Dead && p != _dragged && Mathf.Abs(p.Cell.x - l.Cell.x) <= reach && Mathf.Abs(p.Cell.y - l.Cell.y) <= reach)
                        coming.Add(p);
                coming.Sort((a, b) => Steps(a.Cell, l.Cell).CompareTo(Steps(b.Cell, l.Cell)));
                foreach (Person p in coming) StepToward(p, l.Cell);
            }
            if (l.Left <= 0f)
            {
                _lures.RemoveAt(i);
                FlyAway(l);
            }
        }
    }

    private static int Steps(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    private Person NextTo(Vector2Int c)
    {
        foreach (Vector2Int s in Sides)
        {
            Vector2Int n = c + s;
            if (Inside(n) && _people[n.x, n.y] != null && !_people[n.x, n.y].Dead) return _people[n.x, n.y];
        }
        return null;
    }

    private bool Free(Vector2Int c) => Inside(c) && _pieces[c.x, c.y] == null && _people[c.x, c.y] == null && !_lures.Exists(l => l.Cell == c);

    private void StepToward(Person p, Vector2Int target)
    {
        int now = Steps(p.Cell, target);
        var options = new List<Vector2Int>();
        foreach (Vector2Int s in Sides)
        {
            Vector2Int n = p.Cell + s;
            if (Steps(n, target) < now && Free(n)) options.Add(n);
        }
        if (options.Count == 0) return;
        MovePerson(p, options[Random.Range(0, options.Count)], Mathf.Max(0.05f, LureStepSeconds * 0.8f));
    }

    private void MovePerson(Person p, Vector2Int to, float seconds)
    {
        if (_people[p.Cell.x, p.Cell.y] == p) _people[p.Cell.x, p.Cell.y] = null;
        p.Cell = to;
        _people[to.x, to.y] = p;
        DOTween.Kill(p.Rt);
        p.Rt.DOAnchorPos(Pos(to), seconds).SetEase(Ease.OutQuad).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
    }

    // A pigeon (or a hit) sets something off.
    private void SetOff(Piece p)
    {
        if (p == null || p.Gone) return;
        switch (p.Kind)
        {
            case Kind.Car:
            case Kind.Mower:
            case Kind.Truck:
                if (p.Moving) return;
                p.Moving = true;
                p.Reversed = false;
                p.Home = p.Cell;
                p.Facing = p.Dir;
                p.Step = Mathf.Max(0.02f, VehicleStepSeconds) * 0.5f;
                DOTween.Kill(p.Rt);
                p.Rt.localScale = Vector3.one;   // a punch cut short would leave it bigger
                p.Rt.anchoredPosition = Pos(p.Cell);
                p.Rt.DOPunchScale(Vector3.one * 0.12f, 0.2f, 6).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
                break;
            case Kind.Hydrant:
                Spray(p);
                break;
            case Kind.Trashcan:
                ReleaseGas(p);
                break;
            default:
                DOTween.Kill(p.Rt);
                p.Rt.localScale = Vector3.one;
                p.Rt.anchoredPosition = Pos(p.Cell);
                p.Rt.DOShakeAnchorPos(0.25f, _cell * 0.08f).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
                break;
        }
    }

    private void StepVehicle(Piece p)
    {
        Vector2Int next = p.Cell + p.Dir;
        if (!Inside(next))
        {
            Impact(p, null);
            return;
        }
        Piece hit = _pieces[next.x, next.y];
        if (hit != null)
        {
            Impact(p, hit);
            return;
        }
        Person person = _people[next.x, next.y];
        if (person != null)
        {
            if (p.Kind == Kind.Truck)
            {
                Kill(person);
                Explode(p);
                return;
            }
            if (RunOverSound != null) SoundManager.PlayClip(RunOverSound, SoundVolume * 0.7f, Random.Range(0.9f, 1.1f));
            Kill(person);
        }
        _pieces[p.Cell.x, p.Cell.y] = null;
        p.Cell = next;
        _pieces[next.x, next.y] = p;
        DOTween.Kill(p.Rt);
        p.Rt.localScale = Vector3.one;
        p.Rt.DOAnchorPos(Pos(next), Mathf.Max(0.02f, VehicleStepSeconds)).SetEase(Ease.Linear).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
        // A mower driving back stops where it started.
        if (p.Kind == Kind.Mower && p.Reversed && p.Cell == p.Home)
        {
            p.Moving = false;
            p.Dir = p.Facing;
        }
    }

    // A moving vehicle hits the edge of the board (hit is null) or something on it.
    private void Impact(Piece p, Piece hit)
    {
        if (p.Kind == Kind.Truck)
        {
            Explode(p);
            return;
        }
        if (p.Kind == Kind.Mower && !p.Reversed && p.Cell != p.Home)
        {
            // A mower drives backwards to where it started (still facing the same way).
            p.Reversed = true;
            p.Dir = -p.Facing;
        }
        else
        {
            p.Moving = false;
            p.Dir = p.Facing;
        }
        DOTween.Kill(p.Rt);
        p.Rt.localScale = Vector3.one;
        p.Rt.anchoredPosition = Pos(p.Cell);
        p.Rt.DOShakeAnchorPos(0.2f, _cell * 0.06f).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
        if (hit == null) return;
        if (hit.Kind == Kind.Truck) Explode(hit);
        else if (hit.IsVehicle)
        {
            // Two vehicles facing each other would set each other off forever: a hit starts a vehicle only once.
            if (hit.Bumped || hit.Moving) return;
            hit.Bumped = true;
            SetOff(hit);
        }
        else SetOff(hit);
    }

    // An oil truck explodes: everyone around it is taken, and what's around it goes off.
    private void Explode(Piece truck)
    {
        if (truck.Gone) return;
        truck.Gone = true;
        truck.Moving = false;
        if (_pieces[truck.Cell.x, truck.Cell.y] == truck) _pieces[truck.Cell.x, truck.Cell.y] = null;
        DOTween.Kill(truck.Rt);
        Destroy(truck.Rt.gameObject);
        if (ExplosionSound != null) SoundManager.PlayClip(ExplosionSound, SoundVolume);

        int r = ExplosionReach;
        float size = (2 * r + 1) * _cell;
        Image blast = PlaceholderShapes.AddImage(_fxLayer, "Explosion", PlaceholderShapes.Circle, Explosion, Vector2.one * size * 1.1f, Pos(truck.Cell));
        blast.rectTransform.localScale = Vector3.one * 0.3f;
        blast.rectTransform.DOScale(1f, 0.25f).SetEase(Ease.OutQuad).SetLink(blast.gameObject);
        blast.DOFade(0f, 0.45f).SetDelay(0.15f).SetLink(blast.gameObject).OnComplete(() => Destroy(blast.gameObject));
        Image scorch = PlaceholderShapes.AddImage(_marksLayer, "Scorch", PlaceholderShapes.PixelCircle, new Color(0.1f, 0.08f, 0.06f, 0.55f), Vector2.one * _cell * 1.4f, Pos(truck.Cell));
        scorch.raycastTarget = false;
        if (_board != null)
        {
            DOTween.Complete(_board);
            _board.DOShakeAnchorPos(0.3f, 12f).SetTarget(_board);
        }

        var setOff = new List<Piece>();
        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                Vector2Int c = truck.Cell + new Vector2Int(dx, dy);
                if (!Inside(c)) continue;
                if (_people[c.x, c.y] != null) Kill(_people[c.x, c.y]);
                if (_pieces[c.x, c.y] != null) setOff.Add(_pieces[c.x, c.y]);
            }
        foreach (Piece p in setOff)
        {
            if (p.Kind == Kind.Truck) Explode(p);
            else SetOff(p);
        }
    }

    // Water shoots out to all 4 sides of a hydrant, until something is in the way.
    private void Spray(Piece hydrant)
    {
        DOTween.Kill(hydrant.Rt);
        hydrant.Rt.localScale = Vector3.one;
        hydrant.Rt.anchoredPosition = Pos(hydrant.Cell);
        hydrant.Rt.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6).SetTarget(hydrant.Rt).SetLink(hydrant.Rt.gameObject);
        foreach (Vector2Int s in Sides)
        {
            int length = 0;
            for (Vector2Int c = hydrant.Cell + s; Inside(c) && _pieces[c.x, c.y] == null; c += s)
            {
                int range = WaterRange;
                if (range > 0 && length >= range) break;
                length++;
                if (_people[c.x, c.y] != null) Kill(_people[c.x, c.y]);
            }
            if (length == 0) continue;
            float along = length * _cell;
            Vector2 mid = Pos(hydrant.Cell) + (Vector2)s * (_cell * 0.3f + along * 0.5f);
            Vector2 size = s.x != 0 ? new Vector2(along + _cell * 0.2f, _cell * 0.36f) : new Vector2(_cell * 0.36f, along + _cell * 0.2f);
            Image jet = PlaceholderShapes.AddImage(_fxLayer, "Water", PlaceholderShapes.RoundedSquare, Water, size, mid);
            jet.rectTransform.localScale = s.x != 0 ? new Vector3(0.1f, 1f, 1f) : new Vector3(1f, 0.1f, 1f);
            jet.rectTransform.DOScale(1f, 0.15f).SetLink(jet.gameObject);
            jet.DOFade(0f, 0.4f).SetDelay(0.35f).SetLink(jet.gameObject).OnComplete(() => Destroy(jet.gameObject));
        }
    }

    // A trash can lets out toxic gas: the protesters in it are infected and die a moment later, and each one that
    // dies infected passes it on to the protesters next to it.
    private void ReleaseGas(Piece can)
    {
        DOTween.Kill(can.Rt);
        can.Rt.localScale = Vector3.one;
        can.Rt.anchoredPosition = Pos(can.Cell);
        can.Rt.DOPunchScale(Vector3.one * 0.2f, 0.3f, 6).SetTarget(can.Rt).SetLink(can.Rt.gameObject);
        int r = GasReach;
        Image cloud = PlaceholderShapes.AddImage(_fxLayer, "Gas", PlaceholderShapes.Circle, Gas, Vector2.one * (2 * r + 1) * _cell * 1.05f, Pos(can.Cell));
        cloud.rectTransform.localScale = Vector3.one * 0.2f;
        cloud.rectTransform.DOScale(1f, 0.4f).SetEase(Ease.OutQuad).SetLink(cloud.gameObject);
        cloud.DOFade(0f, 0.8f).SetDelay(0.6f).SetLink(cloud.gameObject).OnComplete(() => Destroy(cloud.gameObject));
        for (int dx = -r; dx <= r; dx++)
            for (int dy = -r; dy <= r; dy++)
            {
                Vector2Int c = can.Cell + new Vector2Int(dx, dy);
                if (Inside(c)) Infect(_people[c.x, c.y]);
            }
    }

    private void Infect(Person p)
    {
        if (p == null || p.Dead || p.Infected) return;
        p.Infected = true;
        p.InfectedLeft = Mathf.Max(0.1f, InfectedSeconds);
        foreach (Image img in p.Rt.GetComponentsInChildren<Image>())
            img.color = Color.Lerp(img.color, new Color(Gas.r, Gas.g, Gas.b, 1f), 0.6f);
        if (p.Mark != null) p.Mark.color = new Color(Gas.r, Gas.g, Gas.b, 1f);
        SpawnPixels(Pos(p.Cell), PoisonParticles);
    }

    // The infected die when their time is up.
    private void TickInfected(float dt)
    {
        for (int i = 0; i < _allPeople.Count; i++)
        {
            Person p = _allPeople[i];
            if (!p.Infected || p.Dead) continue;
            p.InfectedLeft -= dt;
            if (p.InfectedLeft <= 0f) Kill(p);
        }
    }

    // A protester is taken: the data it stole comes back with the kill bonus, more for each kill of a chain.
    private void Kill(Person p, bool byPigeon = false)
    {
        if (p == null || p.Dead) return;
        p.Dead = true;
        if (_people[p.Cell.x, p.Cell.y] == p) _people[p.Cell.x, p.Cell.y] = null;
        if (_dragged == p) _dragged = null;
        _killed++;
        if (ResearchTree.Instance != null) ResearchTree.Instance.AddKill();   // the Research tab spends these
        // Infected protesters die Infected Seconds after the one before them: a chain of infection stays one chain
        // even when that's as long as Chain Seconds.
        float window = p.Infected ? Mathf.Max(ChainSeconds, InfectedSeconds) + 0.25f : ChainSeconds;
        _chain = _roundTime - _lastKillAt <= window ? _chain + 1 : 1;
        _lastKillAt = _roundTime;
        double chainBonus = 1.0 + ChainStep * (_chain - 1);
        BigDouble reward = EnemyController.Instance != null ? EnemyController.Instance.RewardKill(p.Stolen, chainBonus) : 0;
        _recovered += reward;
        Vector2 at = Pos(p.Cell);
        if (reward > 0) FloatText(at, "+" + Adding.FormatBytes(reward), RecoveredColor, _cell * 0.3f);
        if (_chain >= 2) ShowChain(chainBonus);

        GameStats.ProtesterKilled(_group, _roundTime - p.Joined, p.Stolen.ToDouble());
        CityManager city = CityManager.Instance;
        if (city != null && city.Model != null) city.Model.KillProtester(_district);
        else GameStats.Killed(true);
        RectTransform body = p.Rt;
        DOTween.Kill(body);
        if (byPigeon && _fxLayer != null) PigeonTakes(body, at);
        else
        {
            SoundManager.PlaySound(SoundType.DEATH);
            SpawnBlood(at);
            SpawnPixels(at, KillParticles);
            body.DOScale(0f, 0.25f).SetEase(Ease.InBack).SetLink(body.gameObject).OnComplete(() => Destroy(body.gameObject));
        }

        Drop(p.Cell);

        // An infected protester passes it on to the ones next to it.
        if (p.Infected)
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    Vector2Int c = p.Cell + new Vector2Int(dx, dy);
                    if (Inside(c)) Infect(_people[c.x, c.y]);
                }
    }

    // The old city view's pigeon kills (KillZone), on the board: the protester is already counted as taken, this is
    // only how it looks. Death sound, blood and pixels come at the moment of death.
    private void PigeonTakes(RectTransform body, Vector2 at)
    {
        float u = _cell;
        int variant = Random.Range(0, 3);
        float dir = at.x > 0f ? -1f : 1f;   // the pigeon comes from the side nearer the middle of the board
        Vector2 side = at + new Vector2(-dir * u * 0.75f, 0f);
        RectTransform bird = PlaceholderShapes.BuildPigeon(_fxLayer, "Killer Pigeon", u * 0.6f, at + new Vector2(-dir * u * 1.4f, u * 1.6f));
        bird.localScale = new Vector3(dir, 1f, 1f);   // facing the protester
        foreach (Graphic g in bird.GetComponentsInChildren<Graphic>()) g.raycastTarget = false;
        if (!body.TryGetComponent(out CanvasGroup bodyGroup)) bodyGroup = body.gameObject.AddComponent<CanvasGroup>();
        CanvasGroup birdGroup = bird.gameObject.AddComponent<CanvasGroup>();
        void Die(bool blood, Vector2 where, params Color[] bits)
        {
            SoundManager.PlaySound(SoundType.DEATH);
            if (blood) SpawnBlood(where);
            foreach (Color c in bits) SpawnPixels(where, c);
        }
        void Gone()
        {
            if (bird != null) Destroy(bird.gameObject);
            if (body != null) Destroy(body.gameObject);
        }
        Sequence seq = DOTween.Sequence().SetLink(bird.gameObject);
        seq.timeScale = Mathf.Max(0.1f, PigeonKillSpeed);
        if (variant == 0)
        {
            // Bang: it hops next to them, its head turns into a gun, and they fall over.
            Image gun = PlaceholderShapes.AddImage(bird, "Gun", PlaceholderShapes.Square, new Color(0.15f, 0.15f, 0.15f), new Vector2(u * 0.24f, u * 0.08f), new Vector2(u * 0.36f, u * 0.2f));
            gun.rectTransform.localScale = Vector3.zero;
            seq.Append(bird.DOJumpAnchorPos(side, u * 0.3f, 2, 0.35f))
               .Append(gun.rectTransform.DOScale(1f, 0.12f))
               .AppendCallback(() => Die(true, at, KillParticles))
               .Append(bird.DOPunchAnchorPos(new Vector2(-dir * u * 0.1f, 0f), 0.2f))
               .Join(body.DOLocalRotate(new Vector3(0f, 0f, -dir * 90f), 0.25f))
               .Join(bodyGroup.DOFade(0f, 0.45f))
               .AppendInterval(0.1f)
               .AppendCallback(() => { if (gun != null) Destroy(gun.gameObject); })
               .Append(bird.DOJumpAnchorPos(side + new Vector2(-dir * u * 1.2f, u * 1.4f), u * 0.3f, 1, 0.35f))
               .Join(birdGroup.DOFade(0f, 0.35f));
        }
        else if (variant == 1)
        {
            // Carry: it lands on their head, its wings go helicopter, and it flies off with them.
            Image rotor = PlaceholderShapes.AddImage(bird, "Rotor", PlaceholderShapes.Square, new Color(0.3f, 0.3f, 0.35f), new Vector2(u * 0.75f, u * 0.07f), new Vector2(0f, u * 0.32f));
            rotor.rectTransform.DORotate(new Vector3(0f, 0f, 360f), 0.15f, RotateMode.FastBeyond360).SetLoops(-1, LoopType.Restart).SetEase(Ease.Linear).SetLink(rotor.gameObject);
            rotor.rectTransform.localScale = Vector3.zero;
            seq.Append(bird.DOJumpAnchorPos(at + new Vector2(0f, u * 0.5f), u * 0.35f, 1, 0.35f))
               .Append(rotor.rectTransform.DOScale(1f, 0.1f))
               .AppendInterval(0.15f)
               .AppendCallback(() => Die(false, at))
               .Append(bird.DOAnchorPosY(at.y + u * 0.5f + u * 5f, 0.8f).SetEase(Ease.InQuad))
               .Join(body.DOAnchorPosY(body.anchoredPosition.y + u * 5f, 0.8f).SetEase(Ease.InQuad))
               .Join(bodyGroup.DOFade(0f, 0.8f))
               .Join(birdGroup.DOFade(0f, 0.8f));
        }
        else
        {
            // Detonate: it hops next to them, blinks red, and blows up.
            Image glow = PlaceholderShapes.AddImage(bird, "Glow", PlaceholderShapes.Circle, new Color(1f, 0.2f, 0.1f, 0f), Vector2.one * u * 0.65f, Vector2.zero);
            glow.raycastTarget = false;
            Vector2 middle = (side + at) * 0.5f;
            seq.Append(bird.DOJumpAnchorPos(side, u * 0.3f, 2, 0.35f))
               .Append(glow.DOFade(0.8f, 0.12f).SetLoops(6, LoopType.Yoyo))
               .AppendCallback(() =>
               {
                   Die(true, middle, new Color(0.55f, 0.58f, 0.62f), new Color(0.35f, 0.6f, 0.45f), KillParticles);
                   birdGroup.alpha = 0f;
                   if (bodyGroup != null) bodyGroup.alpha = 0f;
               })
               .AppendInterval(0.3f);
        }
        seq.OnComplete(Gone);
    }

    // Square pixel bits that burst out of a square and fade (red when a protester is taken, green when poisoned).
    private void SpawnPixels(Vector2 at, Color color)
    {
        if (_fxLayer == null || ParticleCount <= 0) return;
        for (int i = 0; i < ParticleCount; i++)
        {
            float size = _cell * Random.Range(0.07f, 0.13f);
            Image bit = PlaceholderShapes.AddImage(_fxLayer, "Pixel", PlaceholderShapes.Square,
                PlaceholderShapes.Shade(color, Random.Range(0.8f, 1.15f)), Vector2.one * size, at);
            bit.raycastTarget = false;
            Vector2 dir = Random.insideUnitCircle.normalized;
            Vector2 to = at + dir * _cell * Random.Range(0.35f, 0.8f) + Vector2.down * _cell * 0.15f;
            float time = Random.Range(0.35f, 0.6f);
            bit.rectTransform.DOAnchorPos(to, time).SetEase(Ease.OutQuad).SetLink(bit.gameObject);
            bit.DOFade(0f, time * 0.6f).SetDelay(time * 0.4f).SetLink(bit.gameObject).OnComplete(() => Destroy(bit.gameObject));
        }
    }

    // The game's blood splash (the same one as on the clicker), or a red blot when there is none.
    private void SpawnBlood(Vector2 at)
    {
        GameObject prefab = BloodSplash != null ? BloodSplash : EnemyController.Instance != null ? EnemyController.Instance.BloodSplashPrefab : null;
        RectTransform rt = null;
        if (prefab != null)
        {
            GameObject splash = Instantiate(prefab, _marksLayer, false);
            rt = splash.transform as RectTransform;
            if (rt == null) Destroy(splash);
            else foreach (Graphic g in splash.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
        }
        if (rt == null) rt = PlaceholderShapes.AddImage(_marksLayer, "Blood", PlaceholderShapes.PixelCircle, Blood, Vector2.one, at).rectTransform;
        rt.name = "Blood";
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = Vector2.one * _cell * 0.9f;
        rt.anchoredPosition = at;
        rt.localEulerAngles = new Vector3(0f, 0f, Random.Range(0f, 360f));
        rt.localScale = Vector3.one * 0.3f;
        rt.DOScale(1f, 0.2f).SetEase(Ease.OutQuad).SetLink(rt.gameObject);
    }

    private void ShowChain(double bonus)
    {
        if (_chainText == null) return;
        _chainText.text = $"CHAIN x{_chain}\n<size=55%>+{(bonus - 1.0) * 100.0:0}% data</size>";
        RectTransform rt = _chainText.rectTransform;
        DOTween.Kill(rt);
        DOTween.Kill(_chainText);
        rt.localScale = Vector3.one * 0.6f;
        _chainText.alpha = 1f;
        rt.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetTarget(rt);
        _chainText.DOFade(0f, 0.4f).SetDelay(ChainSeconds).SetTarget(_chainText);
    }

    // Sometimes a bonus drops where a protester fell. It stays there until it's tapped.
    private void Drop(Vector2Int cell)
    {
        if (Random.value >= DropChance) return;
        var options = new List<int>();
        if (DropMultipliers) { options.Add(0); options.Add(1); }
        if (DropTapToKill) options.Add(2);
        if (DropDragHumans) options.Add(3);
        if (options.Count == 0) return;
        int type = options[Random.Range(0, options.Count)];
        if (_bonuses.Exists(b => b.Cell == cell)) return;
        BonusLook(type, out string icon, out _, out Color color);
        float s = _cell;
        RectTransform rt = PlaceholderShapes.AddEmpty(_fxLayer, "Bonus", Pos(cell));
        rt.sizeDelta = Vector2.one * s;
        Img(rt, "Glow", PlaceholderShapes.Circle, new Color(color.r, color.g, color.b, 0.35f), s * 0.95f, s * 0.95f, 0f, 0f);
        Img(rt, "Coin", PlaceholderShapes.Circle, color, s * 0.66f, s * 0.66f, 0f, 0f);
        Img(rt, "Inside", PlaceholderShapes.Circle, PlaceholderShapes.Shade(color, 0.6f), s * 0.52f, s * 0.52f, 0f, 0f);
        TextMeshProUGUI t = MakeText(rt, "Icon", icon, s * 0.22f, TextAlignmentOptions.Center);
        t.rectTransform.sizeDelta = new Vector2(s * 0.6f, s * 0.4f);
        t.fontStyle = FontStyles.Bold;
        t.enableWordWrapping = false;
        rt.localScale = Vector3.zero;
        rt.DOScale(1f, 0.25f).SetEase(Ease.OutBack).SetLink(rt.gameObject)
            .OnComplete(() => rt.DOScale(1.12f, 0.4f).SetLoops(-1, LoopType.Yoyo).SetLink(rt.gameObject));
        _bonuses.Add(new Bonus { Cell = cell, Rt = rt, Type = type, Left = BonusStaysSeconds > 0f ? BonusStaysSeconds : float.MaxValue });
    }

    private static void BonusLook(int type, out string icon, out string label, out Color color)
    {
        switch (type)
        {
            case 0:
                icon = Boosts.Icons[(int)BoostType.DataMultiplier];
                label = $"{Boosts.Names[(int)BoostType.DataMultiplier]}\n<size=70%>after the protest</size>";
                color = Boosts.Colors[(int)BoostType.DataMultiplier];
                break;
            case 1:
                icon = Boosts.Icons[(int)BoostType.KillMultiplier];
                label = $"{Boosts.Names[(int)BoostType.KillMultiplier]}\n<size=70%>after the protest</size>";
                color = Boosts.Colors[(int)BoostType.KillMultiplier];
                break;
            case 2:
                icon = Boosts.Icons[(int)BoostType.TapToKill];
                label = "TAP TO KILL!\n<size=70%>tap protesters</size>";
                color = Boosts.Colors[(int)BoostType.TapToKill];
                break;
            default:
                icon = "DRAG";
                label = "DRAG HUMANS!\n<size=70%>move them around</size>";
                color = Boosts.Colors[(int)BoostType.Speed];
                break;
        }
    }

    // Bonuses that stay only a while fade out.
    private void TickBonuses(float dt)
    {
        for (int i = _bonuses.Count - 1; i >= 0; i--)
        {
            Bonus b = _bonuses[i];
            if (b.Left == float.MaxValue) continue;
            b.Left -= dt;
            if (b.Left > 0f) continue;
            _bonuses.RemoveAt(i);
            RectTransform rt = b.Rt;
            DOTween.Kill(rt);
            rt.DOScale(0f, 0.2f).SetLink(rt.gameObject).OnComplete(() => Destroy(rt.gameObject));
        }
    }

    // A bonus is tapped: it's picked up (no pigeon used).
    private void Collect(Bonus b)
    {
        _bonuses.Remove(b);
        BonusLook(b.Type, out _, out string label, out Color color);
        switch (b.Type)
        {
            case 0: _afterRound.Add(BoostType.DataMultiplier); break;
            case 1: _afterRound.Add(BoostType.KillMultiplier); break;
            case 2: _tapToKill += Mathf.Max(0f, TapToKillSeconds); break;
            default: _dragHumans += Mathf.Max(0f, DragHumansSeconds); break;
        }
        GameStats.Bonus("round " + label.Split('\n')[0].ToLowerInvariant(), 0);
        FloatText(Pos(b.Cell) + new Vector2(0f, _cell * 0.4f), label, color, _cell * 0.32f, 1.4f);
        RectTransform rt = b.Rt;
        DOTween.Kill(rt);
        rt.DOScale(1.6f, 0.2f).SetLink(rt.gameObject);
        foreach (Image img in rt.GetComponentsInChildren<Image>()) img.DOFade(0f, 0.2f).SetLink(rt.gameObject);
        DOVirtual.DelayedCall(0.22f, () => { if (rt != null) Destroy(rt.gameObject); }).SetLink(rt.gameObject);
    }

    private void FloatText(Vector2 at, string text, Color color, float size, float seconds = 0.9f)
    {
        if (_fxLayer == null) return;
        TextMeshProUGUI t = MakeText(_fxLayer, "Float", text, Mathf.Max(18f, size), TextAlignmentOptions.Center);
        t.rectTransform.sizeDelta = new Vector2(_cell * 4f, _cell * 1.2f);
        t.rectTransform.anchoredPosition = at;
        t.color = color;
        t.fontStyle = FontStyles.Bold;
        t.outlineWidth = 0.2f;
        t.outlineColor = Color.black;
        t.rectTransform.DOAnchorPosY(at.y + _cell * 0.9f, seconds).SetEase(Ease.OutQuad).SetLink(t.gameObject);
        t.DOFade(0f, seconds * 0.5f).SetDelay(seconds * 0.5f).SetLink(t.gameObject).OnComplete(() => Destroy(t.gameObject));
    }

    private void Hint(string message)
    {
        if (_hintText == null) return;
        _hintText.text = message;
        DOTween.Kill(_hintText.rectTransform);
        _hintText.rectTransform.localScale = Vector3.one;
        _hintText.rectTransform.DOPunchScale(Vector3.one * 0.08f, 0.25f, 6).SetTarget(_hintText.rectTransform);
        CancelInvoke(nameof(ResetHint));
        Invoke(nameof(ResetHint), 2.5f);
    }

    private void ResetHint()
    {
        if (_hintText != null) _hintText.text = _handShowing ? TutorialHint : _hint;
    }

    #endregion

    #region The first round: highlights panel and tutorial hand

    private string TutorialHint => _tutorial == Tutorial.Car ? "Drag the pigeon onto the car!" // It drives into everyone in front of it."
                                                             : "Drag the pigeon from the bottom onto a protester!";
    private bool _handShowing;

    private void ShowHelp()
    {
        if (_help == null) return;
        _helpShowing = true;
        int battery = Mathf.RoundToInt(BatteryPerPlacement * 100f);
        if (_helpKeeps != null)
            _helpKeeps.text = PullOneNeighbor
                ? "<b>Yellow:</b> reuse the drone after a cooldown. Placing drone on the ground lures the protesters " +
                  "around it and pulls one next to it onto its square."
                : "<b>Yellow:</b> reuse the drone after a cooldown. Placing drone on the ground lures " +
                  "the protesters around it.";
        if (_helpUses != null)
            _helpUses.text = "<b>Red:</b> the drone is used up until the next protest."; // Put it into a car, lawn mower, oil " +
                             //"truck, hydrant or trash can (unlocked in the Research tab) to set it off.";
        if (_helpBattery != null)
            _helpBattery.text = battery > 0 ? $"Every pigeon you place uses {battery}% of the battery." : "Placing pigeons doesn't use the battery.";
        _help.gameObject.SetActive(true);
        _help.SetAsLastSibling();
        DOTween.Kill(_help);
        _help.localScale = Vector3.one * 0.7f;
        _help.DOScale(1f, 0.3f).SetEase(Ease.OutBack).SetTarget(_help);
    }

    private void CloseHelp()
    {
        _helpShowing = false;
        if (_help != null) _help.gameObject.SetActive(false);
        StartTutorialHand();
    }

    // A pigeon moving from the card to a protester (the first round) or the car (the car tutorial), over and over,
    // until a pigeon is put there.
    private void StartTutorialHand()
    {
        if (_tutorialHand == null || _pigeonCard == null) return;
        Vector2Int target;
        if (_tutorial == Tutorial.Car && _tutorialCar != null && !_tutorialCar.Moving) target = _tutorialCar.Cell;
        else if (_tutorial == Tutorial.Protester && _tutorialPerson != null && !_tutorialPerson.Dead) target = _tutorialPerson.Cell;
        else return;
        _handShowing = true;
        ResetHint();
        Vector2 from = _screen.InverseTransformPoint(_pigeonCard.rectTransform.position);
        Vector2 to = _screen.InverseTransformPoint(_board.TransformPoint(Pos(target)));
        _tutorialHand.gameObject.SetActive(true);
        _tutorialHand.SetAsLastSibling();
        DOTween.Kill(_tutorialHand);
        _tutorialHand.anchoredPosition = from;
        _tutorialHand.localScale = Vector3.one;
        DOTween.Sequence()
            .AppendCallback(() => { _tutorialHand.anchoredPosition = from; _tutorialHand.localScale = Vector3.one; })
            .AppendInterval(0.3f)
            .Append(_tutorialHand.DOAnchorPos(to, 1.1f).SetEase(Ease.InOutQuad))
            .Append(_tutorialHand.DOScale(0.8f, 0.15f))
            .AppendInterval(0.5f)
            .SetLoops(-1)
            .SetTarget(_tutorialHand);
    }

    private void EndTutorialHand()
    {
        if (!_handShowing) return;
        _handShowing = false;
        if (_tutorialHand != null)
        {
            DOTween.Kill(_tutorialHand);
            _tutorialHand.gameObject.SetActive(false);
        }
        ResetHint();
    }

    // The highlights panel and the tutorial hand, made in a Protest Round put in the scene before they existed
    // (AI Takeover > Place script-made objects in the scene adds them too). True when anything was made.
    public bool AddMissingParts()
    {
        if (_screen == null) return false;
        bool made = false;
        if (_help == null)
        {
            made = true;
            Image help = PlaceholderShapes.AddImage(_screen, "Highlights Help", PlaceholderShapes.RoundedSquare, new Color(0.12f, 0.13f, 0.17f, 1f), new Vector2(920f, 1040f), Vector2.zero);
            help.raycastTarget = true;
            _help = help.rectTransform;
            TextMeshProUGUI title = MakeText(_help, "Title", "WHERE TO PUT PIGEONS", 52f, TextAlignmentOptions.Center);
            OneLine(title, 28f);
            Place(title.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 420f), new Vector2(860f, 90f));
            title.fontStyle = FontStyles.Bold;

            // The illustration: a yellow square with a protester, a red one with a car.
            float s = 170f;
            RectTransform keeps = HelpSquare(_help, "Yellow Square", new Vector2(-300f, 200f), s, KeepsPigeonColor);
            Img(keeps, "Body", PlaceholderShapes.Circle, ProtesterColors != null && ProtesterColors.Length > 0 ? ProtesterColors[0] : Color.yellow, s * 0.6f, s * 0.5f, 0f, -s * 0.06f);
            Img(keeps, "Head", PlaceholderShapes.Circle, Skin, s * 0.32f, s * 0.32f, 0f, s * 0.08f);
            RectTransform uses = HelpSquare(_help, "Red Square", new Vector2(-300f, -60f), s, UsesPigeonColor);
            Img(uses, "Car", PlaceholderShapes.RoundedSquare, CarColor, s * 0.86f, s * 0.58f, 0f, 0f);
            Img(uses, "Windshield", PlaceholderShapes.Square, new Color(0.75f, 0.9f, 1f), s * 0.14f, s * 0.44f, s * 0.18f, 0f);

            _helpKeeps = MakeText(_help, "Yellow Text", "", 30f, TextAlignmentOptions.Left);
            Place(_helpKeeps.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(110f, 200f), new Vector2(600f, 220f));
            _helpUses = MakeText(_help, "Red Text", "", 30f, TextAlignmentOptions.Left);
            Place(_helpUses.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(110f, -60f), new Vector2(600f, 240f));
            _helpBattery = MakeText(_help, "Battery Text", "", 32f, TextAlignmentOptions.Center);
            Place(_helpBattery.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -250f), new Vector2(860f, 100f));
            _helpBattery.color = new Color(0.55f, 0.9f, 0.55f);

            Image ok = PlaceholderShapes.AddImage(_help, "Got It", PlaceholderShapes.RoundedSquare, new Color(0.2f, 0.65f, 0.3f), new Vector2(460f, 130f), new Vector2(0f, -400f));
            ok.raycastTarget = true;
            _helpOk = ok.gameObject.AddComponent<Button>();
            TextMeshProUGUI label = MakeText(ok.rectTransform, "Text", "GOT IT", 48f, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.fontStyle = FontStyles.Bold;
            _help.gameObject.SetActive(false);
        }
        if (_seeMap == null && _results != null)
        {
            made = true;
            // SEE MAP on the left of the results' bottom row, CONTINUE (made narrower) on the right.
            Image map = PlaceholderShapes.AddImage(_results, "See Map", PlaceholderShapes.RoundedSquare, new Color(0.2f, 0.45f, 0.85f), new Vector2(330f, 140f), new Vector2(-215f, -390f));
            map.raycastTarget = true;
            _seeMap = map.gameObject.AddComponent<Button>();
            TextMeshProUGUI label = MakeText(map.rectTransform, "Text", "SEE MAP", 46f, TextAlignmentOptions.Center);
            Stretch(label.rectTransform);
            label.fontStyle = FontStyles.Bold;
            if (_continue != null)
            {
                var rt = (RectTransform)_continue.transform;
                rt.sizeDelta = new Vector2(430f, rt.sizeDelta.y);
                rt.anchoredPosition = new Vector2(170f, rt.anchoredPosition.y);
            }
        }
        if (_tutorialHand == null)
        {
            made = true;
            _tutorialHand = PlaceholderShapes.AddEmpty(_screen, "Tutorial Hand", Vector2.zero);
            _tutorialHand.sizeDelta = new Vector2(140f, 140f);
            Image ring = PlaceholderShapes.AddImage(_tutorialHand, "Ring", PlaceholderShapes.Ring, new Color(1f, 1f, 1f, 0.9f), new Vector2(140f, 140f), Vector2.zero);
            ring.raycastTarget = false;
            PlaceholderShapes.BuildPigeon(_tutorialHand, "Pigeon", 90f, Vector2.zero);
            foreach (Graphic g in _tutorialHand.GetComponentsInChildren<Graphic>(true)) g.raycastTarget = false;
            _tutorialHand.gameObject.SetActive(false);
        }
        if (_redFlash == null)
        {
            made = true;
            // The low battery flash: over the whole protest screen, off until the battery gets low.
            _redFlash = PlaceholderShapes.AddImage(_screen, "Red Flash", PlaceholderShapes.Square, RedFlashColor, Vector2.zero, Vector2.zero);
            _redFlash.raycastTarget = false;
            Stretch(_redFlash.rectTransform);
            _redFlash.gameObject.SetActive(false);
        }
        if (_tapCursor == null && _warning != null)
        {
            made = true;
            // The first protest's cursor: its fingertip (the pivot) on the panel's lower right.
            _tapCursor = PlaceholderShapes.AddImage(_warning, "Tap Cursor", TapCursorSprite != null ? TapCursorSprite : PlaceholderShapes.Circle,
                Color.white, new Vector2(130f, 130f), Vector2.zero);
            _tapCursor.raycastTarget = false;
            _tapCursor.preserveAspect = true;
            RectTransform rt = _tapCursor.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.41f, 0.91f);
            rt.anchoredPosition = new Vector2(250f, -15f);
            _tapCursor.gameObject.SetActive(false);
        }
        made |= FixLooks();
        return made;
    }

    // Fixes to how the screen looks, for a Protest Round saved in the scene before them: round corners that don't
    // stretch, and texts that shrink to fit on one line instead of wrapping. True when anything changed.
    [SerializeField, HideInInspector] private int _lookVersion;
    private const int LookVersion = 4;
    private bool FixLooks()
    {
        if (_lookVersion >= LookVersion) return false;
        if (_lookVersion < 1) FixLooks1();
        if (_lookVersion < 2) FixLooks2();
        if (_lookVersion < 3 && _titleText != null) _titleText.fontSizeMin = Mathf.Min(_titleText.fontSizeMin, 16f);   // long area names
        if (_lookVersion < 4) PlaceWarningAboveStreak();
        _lookVersion = LookVersion;
        return true;
    }

    // The protest panel waits for a tap now: a smaller panel just above the streak panel (Canvas > Streak).
    private void PlaceWarningAboveStreak()
    {
        if (_warning == null) return;
        KeyboardManager keys = KeyboardManager.Instance != null ? KeyboardManager.Instance : FindObjectOfType<KeyboardManager>(true);
        var streak = keys != null && keys.StreakText != null ? keys.StreakText.rectTransform.parent as RectTransform : null;
        // The streak panel's top edge, measured from the top of the screen (both are top-anchored on the full canvas).
        float top = -370f;
        if (streak != null && streak.anchorMin.y > 0.999f && streak.anchorMax.y > 0.999f)
            top = streak.anchoredPosition.y + streak.sizeDelta.y * (1f - streak.pivot.y);
        _warning.anchorMin = _warning.anchorMax = new Vector2(0.5f, 1f);
        _warning.pivot = new Vector2(0.5f, 0f);
        _warning.sizeDelta = new Vector2(760f, 116f);
        _warning.anchoredPosition = new Vector2(0f, top + 8f);
        if (_warningText != null)
        {
            _warningText.margin = new Vector4(28f, 8f, 28f, 8f);
            _warningText.fontSizeMin = Mathf.Min(_warningText.fontSizeMin, 18f);
        }
    }

    private void FixLooks1()
    {
        foreach (RectTransform part in new[] { _warning, _screen })
        {
            if (part == null) continue;
            foreach (Image image in part.GetComponentsInChildren<Image>(true))
                if (image.type == Image.Type.Simple && image.sprite != null && image.sprite.border != Vector4.zero)
                {
                    image.type = Image.Type.Sliced;
                    image.pixelsPerUnitMultiplier = 1f;
                }
        }
        if (_titleText != null)
        {
            OneLine(_titleText, 16f);
            _titleText.rectTransform.sizeDelta = new Vector2(Mathf.Max(580f, _titleText.rectTransform.sizeDelta.x), 70f);
            if (_titleText.rectTransform.anchoredPosition.y > -50f)
                _titleText.rectTransform.anchoredPosition = new Vector2(_titleText.rectTransform.anchoredPosition.x, -50f);
        }
        OneLine(_killsText, 20f);
        OneLine(_stolenText, 16f);
        OneLine(_resultTitle, 24f);   // small enough for ALL DRONES WERE DEPLETED with its side space
        OneLine(_resultKills, 22f);
        OneLine(_resultRecovered, 20f);
        OneLine(_resultLost, 20f);
        if (_warningText != null)
        {
            // Two lines (the area, then the countdown) that shrink to stay inside the red shape.
            _warningText.enableWordWrapping = true;
            _warningText.fontSizeMax = _warningText.fontSize;
            _warningText.fontSizeMin = 22f;
            _warningText.enableAutoSizing = true;
            _warningText.margin = new Vector4(36f, 14f, 36f, 14f);
        }
    }

    // After the first Unity test: the board starts lower (room for a wide battery bar), the title keeps clear of
    // the MENU button, the help and results windows hide the board, and the hint loses its old text.
    private void FixLooks2()
    {
        if (_board != null && _board.offsetMax.y > -BoardTop)
            _board.offsetMax = new Vector2(_board.offsetMax.x, -BoardTop);
        if (_titleText != null)
            _titleText.rectTransform.sizeDelta = new Vector2(Mathf.Min(TitleWidth, _titleText.rectTransform.sizeDelta.x), _titleText.rectTransform.sizeDelta.y);
        foreach (RectTransform window in new[] { _help, _results })
        {
            Image image = window != null ? window.GetComponent<Image>() : null;
            if (image != null) image.color = new Color(image.color.r, image.color.g, image.color.b, 1f);
        }
        if (_help != null && _help.Find("Title") is RectTransform helpTitle) OneLine(helpTitle.GetComponent<TextMeshProUGUI>(), 28f);
        if (_hintText != null && _hintText.text == "Tap a spot on the street, or drag the pigeon there.") _hintText.text = _hint;
    }

    // Where the board starts below the top of the screen, and how wide the round's title can be.
    private const float BoardTop = 270f, TitleWidth = 520f;

    // One line that shrinks to fit its box (down to `smallest`) instead of wrapping.
    private static void OneLine(TextMeshProUGUI text, float smallest)
    {
        if (text == null) return;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.fontSizeMax = Mathf.Max(text.fontSize, text.fontSizeMax > 0f && text.enableAutoSizing ? text.fontSizeMax : 0f);
        text.fontSizeMin = Mathf.Min(smallest, text.fontSizeMax);
        text.enableAutoSizing = true;
    }

    // In wide windows the board is narrower than the screen: the battery, hint and bonus list move in to its edges.
    private void LayOutNextToBoard()
    {
        if (!KeepNextToBoard || _screen == null || _cell <= 0f) return;
        float half = Columns * _cell * 0.5f;
        float card = _pigeonCard != null ? _pigeonCard.rectTransform.sizeDelta.x * 0.5f : 110f;
        // Only a small corner battery moves (a wide battery bar across the top stays where it is).
        if (_batteryFill != null && _batteryFill.rectTransform.parent is RectTransform battery &&
            battery.rect.width < _screen.rect.width * 0.4f)
        {
            float y = battery.anchoredPosition.y;
            battery.anchorMin = battery.anchorMax = new Vector2(0.5f, 1f);
            battery.anchoredPosition = new Vector2(Mathf.Max(0f, half - battery.sizeDelta.x * 0.5f - 6f), y);
        }
        float side = Mathf.Clamp(half - card - 16f, 200f, 360f);
        foreach ((TextMeshProUGUI text, float sign) in new[] { (_hintText, -1f), (_bonusText, 1f) })
        {
            if (text == null) continue;
            RectTransform rt = text.rectTransform;
            float y = rt.anchoredPosition.y;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(side, rt.sizeDelta.y);
            rt.anchoredPosition = new Vector2(sign * (half - side * 0.5f), y);
        }
    }

    private static RectTransform HelpSquare(RectTransform parent, string name, Vector2 at, float s, Color ring)
    {
        Image cell = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, new Color(0.68f, 0.68f, 0.66f), new Vector2(s, s), at);
        Image edge = PlaceholderShapes.AddImage(cell.rectTransform, "Highlight", PlaceholderShapes.Ring, ring, new Vector2(s * 1.08f, s * 1.08f), Vector2.zero);
        edge.raycastTarget = false;
        return cell.rectTransform;
    }

    #endregion

    #region Taps and drags

    private void OnBoardDown(PointerEventData data)
    {
        _noClick = false;
        if (_state != State.Playing || _dragHumans <= 0f || !LocalPoint(data, out Vector2 local)) return;
        Vector2Int c = CellAt(local);
        if (!Inside(c) || _people[c.x, c.y] == null) return;
        // Drag Humans: pick the protester up.
        _dragged = _people[c.x, c.y];
        _people[c.x, c.y] = null;
        _draggedFrom = c;
        _noClick = true;
        DOTween.Kill(_dragged.Rt);
        _dragged.Rt.SetAsLastSibling();
        _dragged.Rt.localScale = Vector3.one * 1.2f;
    }

    private void OnBoardDrag(PointerEventData data)
    {
        if (_dragged == null || !LocalPoint(data, out Vector2 local)) return;
        _dragged.Rt.anchoredPosition = local;
        ShowHighlight(CellAt(local), Free(CellAt(local)) ? new Color(1f, 1f, 1f, 0.9f) : new Color(0.5f, 0.5f, 0.5f, 0.7f));
    }

    private void OnBoardUp(PointerEventData data)
    {
        if (_dragged == null) return;
        // Picked up and let go without moving: that's a tap (a pigeon, or TAP TO KILL), with the protester put back.
        if (!data.dragging)
        {
            Vector2Int from = _draggedFrom;
            DropHuman(from);
            TapCell(from);
            return;
        }
        Vector2Int to = LocalPoint(data, out Vector2 local) ? CellAt(local) : _draggedFrom;
        DropHuman(to);
    }

    private void DropHuman(Vector2Int to)
    {
        Person p = _dragged;
        _dragged = null;
        if (_highlight != null) _highlight.gameObject.SetActive(false);
        if (p == null || p.Dead) return;
        p.Rt.localScale = Vector3.one;
        if (!Free(to)) to = Free(_draggedFrom) ? _draggedFrom : NearestFree(_draggedFrom);
        if (_people[p.Cell.x, p.Cell.y] == p) _people[p.Cell.x, p.Cell.y] = null;
        p.Cell = to;
        _people[to.x, to.y] = p;
        DOTween.Kill(p.Rt);
        p.Rt.DOAnchorPos(Pos(to), 0.1f).SetTarget(p.Rt).SetLink(p.Rt.gameObject);
    }

    private Vector2Int NearestFree(Vector2Int from)
    {
        Vector2Int best = from;
        int bestSteps = int.MaxValue;
        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
            {
                var c = new Vector2Int(x, y);
                int s = Steps(c, from);
                if (s < bestSteps && Free(c)) { best = c; bestSteps = s; }
            }
        return best;
    }

    private void OnBoardClick(PointerEventData data)
    {
        if (data.dragging || _noClick || _state != State.Playing || !LocalPoint(data, out Vector2 local)) return;
        TapCell(CellAt(local));
    }

    // A tap on the board: a bonus is collected, TAP TO KILL takes the protester, anything else places a pigeon.
    private void TapCell(Vector2Int c)
    {
        if (_state != State.Playing || !Inside(c)) return;
        Bonus bonus = _bonuses.Find(b => b.Cell == c);
        if (bonus != null)
        {
            Collect(bonus);
            return;
        }
        if (_tapToKill > 0f && _people[c.x, c.y] != null)
        {
            Kill(_people[c.x, c.y]);
            return;
        }
        PlacePigeon(c);
    }

    private void OnCardClick(PointerEventData data)
    {
        if (data.dragging) return;
        Hint(PigeonsFree > 0 ? _hint : NoPigeonHint);
    }

    private void OnCardBeginDrag(PointerEventData data)
    {
        if (_state != State.Playing) return;
        if (PigeonsFree <= 0)
        {
            Hint(NoPigeonHint);
            return;
        }
        if (_ghost != null) Destroy(_ghost.gameObject);
        _ghost = PlaceholderShapes.BuildPigeon(_screen, "Dragged Pigeon", Mathf.Max(60f, _cell * 0.7f), Vector2.zero);
        OnCardDrag(data);
    }

    private void OnCardDrag(PointerEventData data)
    {
        if (_ghost == null) return;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_screen, data.position, data.pressEventCamera, out Vector2 onScreen))
            _ghost.anchoredPosition = onScreen + new Vector2(0f, _cell * 0.5f);
        if (LocalPoint(data, out Vector2 local)) ShowHighlight(CellAt(local), PigeonColor(CellAt(local)));
    }

    private void OnCardEndDrag(PointerEventData data)
    {
        if (_ghost == null) return;
        Destroy(_ghost.gameObject);
        _ghost = null;
        if (_highlight != null) _highlight.gameObject.SetActive(false);
        if (LocalPoint(data, out Vector2 local)) PlacePigeon(CellAt(local));
    }

    // Red where the pigeon would be used up, yellow where it comes right back, gray where it can't go.
    private Color PigeonColor(Vector2Int c)
    {
        bool? uses = UsesPigeon(c);
        return uses == null ? new Color(0.5f, 0.5f, 0.5f, 0.7f) : uses.Value ? UsesPigeonColor : KeepsPigeonColor;
    }

    private void ShowHighlight(Vector2Int c, Color color)
    {
        if (_highlight == null) return;
        bool show = Inside(c);
        _highlight.gameObject.SetActive(show);
        if (!show) return;
        DOTween.Kill(_highlight);
        foreach (Transform edge in _highlight.transform)
            if (edge.TryGetComponent(out Image e)) { DOTween.Kill(e); e.color = HighlightEdgeColor; }
        _highlight.rectTransform.anchoredPosition = Pos(c);
        _highlight.color = color;
        _highlight.rectTransform.SetAsLastSibling();
    }

    // A tap: the square flashes in its color.
    private void FlashHighlight(Vector2Int c, bool usesPigeon)
    {
        if (_highlight == null) return;
        ShowHighlight(c, usesPigeon ? UsesPigeonColor : KeepsPigeonColor);
        foreach (Transform edge in _highlight.transform)
            if (edge.TryGetComponent(out Image e))
            {
                DOTween.Kill(e);
                e.color = HighlightEdgeColor;
                e.DOFade(0f, 0.5f).SetDelay(0.2f).SetTarget(e);
            }
        _highlight.DOFade(0f, 0.5f).SetDelay(0.2f).SetTarget(_highlight)
            .OnComplete(() => { if (_highlight != null) _highlight.gameObject.SetActive(false); });
    }

    #endregion

    #region Making the screen

    // Made when the game starts if the scene doesn't have one (AI Takeover > Place script-made objects in the
    // scene puts one in, to edit).
    public static ProtestRound Create(Canvas gameCanvas)
    {
        ProtestRound existing = FindObjectOfType<ProtestRound>(true);
        if (existing != null) return existing;
        var go = new GameObject("Protest Round (runtime)", typeof(RectTransform));
        go.transform.SetParent(RuntimeObjects.Root, false);
        var round = go.AddComponent<ProtestRound>();
        round.MakeCanvas(gameCanvas, overlay: true);
        round.Build(gameCanvas);
        round.Wire();
        return round;
    }

    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<ProtestRound>(true) != null) return false;
        var go = new GameObject("Protest Round", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var round = go.AddComponent<ProtestRound>();
        round.MakeCanvas(gameCanvas, overlay: false);
        round.Build(gameCanvas);
        return true;
    }

    private void MakeCanvas(Canvas gameCanvas, bool overlay)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        if (overlay)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            CanvasScaler gameScaler = gameCanvas != null ? gameCanvas.GetComponent<CanvasScaler>() : null;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = gameScaler != null ? gameScaler.referenceResolution : new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = gameScaler != null ? gameScaler.matchWidthOrHeight : 0.5f;
            scaler.screenMatchMode = gameScaler != null ? gameScaler.screenMatchMode : CanvasScaler.ScreenMatchMode.Expand;
        }
        canvas.overrideSorting = true;
        canvas.sortingOrder = 1500;   // over the game, under the research window and the MENU
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private void Build(Canvas gameCanvas)
    {
        TextMeshProUGUI any = gameCanvas != null ? gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true) : null;
        _font = any != null ? any.font : null;
        var root = (RectTransform)transform;

        // The warning over the clicker.
        Image warning = PlaceholderShapes.AddImage(root, "Protest Warning", PlaceholderShapes.RoundedSquare, new Color(0.75f, 0.08f, 0.08f, 0.95f), new Vector2(940f, 200f), Vector2.zero);
        _warning = warning.rectTransform;
        Place(_warning, new Vector2(0.5f, 1f), new Vector2(0f, -300f), new Vector2(940f, 200f));
        _warningText = MakeText(_warning, "Text", "PROTEST!", 48f, TextAlignmentOptions.Center);
        Stretch(_warningText.rectTransform);
        _warningText.fontStyle = FontStyles.Bold;

        // The round: the whole phone screen.
        Image screen = PlaceholderShapes.AddImage(root, "Round Screen", PlaceholderShapes.Square, new Color(0.07f, 0.08f, 0.1f, 1f), Vector2.zero, Vector2.zero);
        screen.raycastTarget = true;
        _screen = screen.rectTransform;
        Stretch(_screen);

        _titleText = MakeText(_screen, "Title", "PROTEST", 46f, TextAlignmentOptions.Center);
        Place(_titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(TitleWidth, 70f));
        _titleText.fontStyle = FontStyles.Bold;
        _killsText = MakeText(_screen, "Taken", "0 / 0 taken", 36f, TextAlignmentOptions.Center);
        Place(_killsText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -112f), new Vector2(600f, 50f));
        _stolenText = MakeText(_screen, "Stolen", "", 28f, TextAlignmentOptions.Center);
        Place(_stolenText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -164f), new Vector2(700f, 44f));
        _stolenText.color = LostColor;

        // The battery, top right.
        Image battery = PlaceholderShapes.AddImage(_screen, "Battery", PlaceholderShapes.RoundedSquare, new Color(0.92f, 0.92f, 0.92f), new Vector2(190f, 84f), Vector2.zero);
        Place(battery.rectTransform, new Vector2(1f, 1f), new Vector2(-140f, -72f), new Vector2(190f, 84f));
        Image tip = PlaceholderShapes.AddImage(battery.rectTransform, "Tip", PlaceholderShapes.Square, new Color(0.92f, 0.92f, 0.92f), new Vector2(14f, 34f), new Vector2(101f, 0f));
        tip.raycastTarget = false;
        Image inside = PlaceholderShapes.AddImage(battery.rectTransform, "Inside", PlaceholderShapes.Square, new Color(0.12f, 0.12f, 0.12f), new Vector2(176f, 70f), Vector2.zero);
        inside.raycastTarget = false;
        _batteryFill = PlaceholderShapes.AddImage(battery.rectTransform, "Charge", PlaceholderShapes.Square, new Color(0.3f, 0.85f, 0.35f), new Vector2(170f, 64f), Vector2.zero);
        _batteryFill.type = Image.Type.Filled;
        _batteryFill.fillMethod = Image.FillMethod.Horizontal;
        _batteryFill.fillOrigin = 0;
        _batteryText = MakeText(battery.rectTransform, "Percent", "100%", 38f, TextAlignmentOptions.Center);
        Stretch(_batteryText.rectTransform);
        _batteryText.fontStyle = FontStyles.Bold;
        _batteryText.outlineWidth = 0.25f;
        _batteryText.outlineColor = Color.black;

        // The board: the cells are laid out in it for each round.
        Image board = PlaceholderShapes.AddImage(_screen, "Board", PlaceholderShapes.Square, new Color(0f, 0f, 0f, 0.35f), Vector2.zero, Vector2.zero);
        board.raycastTarget = true;
        _board = board.rectTransform;
        _board.anchorMin = Vector2.zero;
        _board.anchorMax = Vector2.one;
        _board.offsetMin = new Vector2(24f, 290f);
        _board.offsetMax = new Vector2(-24f, -BoardTop);

        _chainText = MakeText(_screen, "Chain", "", 80f, TextAlignmentOptions.Center);
        Place(_chainText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(900f, 200f));
        _chainText.color = new Color(1f, 0.85f, 0.2f);
        _chainText.fontStyle = FontStyles.Bold;
        _chainText.outlineWidth = 0.25f;
        _chainText.outlineColor = Color.black;
        _chainText.alpha = 0f;

        // The pigeon card at the bottom: drag it onto the board (or tap a cell).
        _pigeonCard = PlaceholderShapes.AddImage(_screen, "Pigeon Card", PlaceholderShapes.RoundedSquare, new Color(0.95f, 0.93f, 0.85f), new Vector2(220f, 220f), Vector2.zero);
        _pigeonCard.raycastTarget = true;
        Place(_pigeonCard.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(220f, 220f));
        PlaceholderShapes.BuildPigeon(_pigeonCard.rectTransform, "Pigeon", 130f, new Vector2(-6f, 6f));
        _respawnShade = PlaceholderShapes.AddImage(_pigeonCard.rectTransform, "Respawn", PlaceholderShapes.RoundedSquare, new Color(0f, 0f, 0f, 0.65f), new Vector2(220f, 220f), Vector2.zero);
        _respawnShade.type = Image.Type.Filled;
        _respawnShade.fillMethod = Image.FillMethod.Radial360;
        _respawnShade.fillOrigin = (int)Image.Origin360.Top;
        _respawnShade.fillClockwise = false;
        _respawnShade.fillAmount = 0f;
        _pigeonCountText = MakeText(_pigeonCard.rectTransform, "Count", "x1", 38f, TextAlignmentOptions.BottomRight);
        Stretch(_pigeonCountText.rectTransform);
        _pigeonCountText.rectTransform.offsetMin = new Vector2(10f, 8f);
        _pigeonCountText.rectTransform.offsetMax = new Vector2(-14f, -10f);
        _pigeonCountText.color = new Color(0.15f, 0.15f, 0.15f);
        _pigeonCountText.fontStyle = FontStyles.Bold;

        _hintText = MakeText(_screen, "Hint", _hint, 28f, TextAlignmentOptions.Left);
        Place(_hintText.rectTransform, new Vector2(0f, 0f), new Vector2(200f, 150f), new Vector2(360f, 220f));
        _bonusText = MakeText(_screen, "Bonuses", "", 30f, TextAlignmentOptions.Right);
        Place(_bonusText.rectTransform, new Vector2(1f, 0f), new Vector2(-200f, 150f), new Vector2(360f, 220f));

        // The results.
        Image results = PlaceholderShapes.AddImage(_screen, "Results", PlaceholderShapes.RoundedSquare, new Color(0.12f, 0.13f, 0.17f, 1f), new Vector2(920f, 1060f), Vector2.zero);
        results.raycastTarget = true;
        _results = results.rectTransform;
        _resultTitle = MakeText(_results, "Title", "ALL CLEAR!", 72f, TextAlignmentOptions.Center);
        Place(_resultTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 400f), new Vector2(840f, 110f));
        _resultTitle.fontStyle = FontStyles.Bold;
        _resultKills = MakeText(_results, "Taken", "", 42f, TextAlignmentOptions.Center);
        Place(_resultKills.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 270f), new Vector2(840f, 70f));
        _resultRecovered = MakeText(_results, "Recovered", "", 40f, TextAlignmentOptions.Center);
        Place(_resultRecovered.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 170f), new Vector2(840f, 64f));
        _resultRecovered.color = RecoveredColor;
        _resultLost = MakeText(_results, "Lost", "", 40f, TextAlignmentOptions.Center);
        Place(_resultLost.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 95f), new Vector2(840f, 64f));
        _resultLost.color = LostColor;
        _resultMore = MakeText(_results, "More", "", 30f, TextAlignmentOptions.Center);
        Place(_resultMore.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(840f, 260f));
        Image button = PlaceholderShapes.AddImage(_results, "Continue", PlaceholderShapes.RoundedSquare, new Color(0.2f, 0.65f, 0.3f), new Vector2(560f, 140f), new Vector2(0f, -390f));
        button.raycastTarget = true;
        _continue = button.gameObject.AddComponent<Button>();
        TextMeshProUGUI label = MakeText(button.rectTransform, "Text", "CONTINUE", 50f, TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
        label.fontStyle = FontStyles.Bold;

        _results.gameObject.SetActive(false);
        AddMissingParts();
        _warning.gameObject.SetActive(false);
        _screen.gameObject.SetActive(false);
    }

    private static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;
        rt.anchoredPosition = position;
    }

    private TextMeshProUGUI MakeText(RectTransform parent, string name, string text, float size, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var t = go.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = _font != null ? _font : _hintText != null ? _hintText.font : null;
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.enableWordWrapping = true;
        return t;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    #endregion
}
