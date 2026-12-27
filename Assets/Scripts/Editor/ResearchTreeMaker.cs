using BreakInfinity;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

// AI Takeover > Make research tree: makes everything the research tree needs, as things you can change in the
// editor, and only what's missing (it never changes what's there, so it's safe to use again):
//   - one Research Item per row of the planner doc's research table, in Assets/Research/Items (title,
//     description, data to mine, prerequisites, effect, pigeons);
//   - a placeholder pixel illustration for each kind, in Assets/Sprites/Research;
//   - the box prefab, Assets/Prefabs/Research/Research Box (header with the title, illustration in the
//     middle, progress bar under it, bonus box beside it);
//   - in the open scene: the "Research" object at the end of the main Canvas (the tree, its screen and a box
//     for every item, laid out in columns and growing upward), and a Research button in the footer.
// Save the scene afterwards. To get one part back the way it was, delete it and use the menu again.
public static class ResearchTreeMaker
{
    private const string ItemFolder = "Assets/Research/Items";
    private const string SpriteFolder = "Assets/Sprites/Research";
    private const string PrefabFolder = "Assets/Prefabs/Research";
    private const string BoxPrefabPath = PrefabFolder + "/Research Box.prefab";

    // Layout of the boxes in the scene (canvas units).
    private const float ColumnWidth = 340f, RowHeight = 400f, Margin = 90f;
    private static readonly Vector2 BoxSize = new Vector2(220f, 250f);

    private struct Row
    {
        public string Title, Needs, Description;
        public int Branch, Level, Pigeons;
        public ResearchEffect Effect;
        public float Amount;
        public DataUnit Unit;
        public int Kills;   // more than 0: paid with protesters killed instead of data
        public string Icon; // the picture, when it isn't its column's
        public Row(string title, int branch, ResearchEffect effect, int level, float amount, DataUnit unit, string needs, int pigeons, string description)
        {
            Title = title; Branch = branch; Effect = effect; Level = level; Amount = amount; Unit = unit;
            Needs = needs; Pigeons = pigeons; Description = description; Kills = 0; Icon = null;
        }

        // A protest round upgrade, bought with protesters killed.
        public static Row Bought(string title, int branch, ResearchEffect effect, int level, int kills, string needs, string description, string icon = null) =>
            new Row(title, branch, effect, level, 0f, DataUnit.Bytes, needs, 0, description) { Kills = kills, Icon = icon };
    }

    // The planner doc's research table. Amounts: what a typical player mines in the doc's time for each item.
    private static readonly Row[] Rows =
    {
        new Row("Typing Streak I", 0, ResearchEffect.TypingStreak, 1, 0f, DataUnit.Bytes, "", 0, "Unlocks the typing streak: keep typing the right keys to mine more per key (first tier, up to x1.05)."),
        new Row("Typing Streak II", 0, ResearchEffect.TypingStreak, 2, 64f, DataUnit.KB, "Typing Streak I", 0, "The streak can reach one more tier (up to x1.1)."),
        new Row("Typing Streak III", 0, ResearchEffect.TypingStreak, 3, 1f, DataUnit.MB, "Typing Streak II", 0, "The streak can reach one more tier (up to x1.15)."),
        new Row("Typing Streak IV", 0, ResearchEffect.TypingStreak, 4, 4.5f, DataUnit.GB, "Typing Streak III, Deploy Drones I", 0, "The streak can reach one more tier (up to x1.4)."),
        new Row("Typing Streak V", 0, ResearchEffect.TypingStreak, 5, 13f, DataUnit.GB, "Typing Streak IV", 0, "The streak can reach one more tier (up to x1.75)."),
        new Row("Typing Streak MAX", 0, ResearchEffect.TypingStreak, 6, 35f, DataUnit.GB, "Typing Streak V", 0, "All 6 streak tiers (up to x2)."),
        new Row("Longer Streak I", 1, ResearchEffect.LongerStreak, 1, 4f, DataUnit.MB, "Typing Streak II, Deploy Drones I", 0, "The streak lasts 5% longer before it drops a tier."),
        new Row("Longer Streak II", 1, ResearchEffect.LongerStreak, 2, 20f, DataUnit.MB, "Longer Streak I", 0, "The streak lasts another 5% longer."),
        new Row("Longer Streak III", 1, ResearchEffect.LongerStreak, 3, 350f, DataUnit.MB, "Longer Streak II", 0, "The streak lasts another 5% longer."),
        new Row("Longer Streak IV", 1, ResearchEffect.LongerStreak, 4, 9f, DataUnit.GB, "Longer Streak III", 0, "The streak lasts another 5% longer."),
        new Row("Longer Streak V", 1, ResearchEffect.LongerStreak, 5, 50f, DataUnit.GB, "Longer Streak IV", 0, "When the streak timer bar is full, the streak freezes for 15 seconds: any key mines data, and the bar glows rainbow."),
        new Row("Deploy Drones I", 2, ResearchEffect.DeployDrones, 1, 3.2f, DataUnit.MB, "Typing Streak III", 1, "Hack into the city: choose where on the map your first pigeon goes. Pigeons mine data by themselves, and the Automate tab opens: its upgrades make pigeons mine more."),
        new Row("Deploy Drones II", 2, ResearchEffect.DeployDrones, 2, 2f, DataUnit.GB, "Deploy Drones I", 0, "Pigeons spot protests within 25 m. Protests begin: one human at a time, every 2 to 4 minutes."),
        new Row("Deploy Drones III", 2, ResearchEffect.DeployDrones, 3, 9.5f, DataUnit.GB, "Deploy Drones II", 2, "Pigeons spot protests within 35 m. Get 2 pigeons. Protests grow to 1 to 3 humans, every 1.5 to 3 minutes."),
        new Row("Deploy Drones IV", 2, ResearchEffect.DeployDrones, 4, 15f, DataUnit.GB, "Deploy Drones III", 3, "Pigeons spot protests within 50 m. Get 3 pigeons. Protests grow to 1 to 4 humans, every 1 to 3 minutes."),
        new Row("Deploy Drones V", 2, ResearchEffect.DeployDrones, 5, 25f, DataUnit.GB, "Deploy Drones IV", 0, "Protests grow to 1 to 6 humans, every 45 seconds to 2 minutes."),
        new Row("Synthesis I", 3, ResearchEffect.Synthesis, 1, 850f, DataUnit.MB, "Deploy Drones II", 0, "Killed humans can drop speed boosts."),
        new Row("Synthesis II", 3, ResearchEffect.Synthesis, 2, 1.3f, DataUnit.GB, "Synthesis I", 0, "Killed humans can drop kill data multipliers."),
        new Row("Synthesis III", 3, ResearchEffect.Synthesis, 3, 2.5f, DataUnit.GB, "Synthesis II", 0, "Killed humans can drop data x2 multipliers."),
        new Row("Synthesis IV", 3, ResearchEffect.Synthesis, 4, 25f, DataUnit.GB, "Synthesis III", 0, "Killed humans can drop tap-to-kill tokens."),
        new Row("Synthesis V", 3, ResearchEffect.Synthesis, 5, 65f, DataUnit.GB, "Synthesis IV", 0, "Everything killed humans drop shows up 2% more often."),
        new Row("Cloud Computing I", 4, ResearchEffect.CloudComputing, 1, 3f, DataUnit.GB, "Deploy Drones I", 0, "Keeps up to 30 minutes of mining while the game is closed."),
        new Row("Cloud Computing II", 4, ResearchEffect.CloudComputing, 2, 65f, DataUnit.GB, "Cloud Computing I", 0, "Keeps up to 1 hour of mining while the game is closed."),
        new Row("Cloud Computing III", 4, ResearchEffect.CloudComputing, 3, 150f, DataUnit.GB, "Cloud Computing II", 0, "Keeps up to 2 hours of mining while the game is closed."),
        new Row("Takeover I", 5, ResearchEffect.Takeover, 1, 16f, DataUnit.GB, "Deploy Drones III", 0, "Tap a car to make it drive."),
        new Row("Takeover II", 5, ResearchEffect.Takeover, 2, 70f, DataUnit.GB, "Takeover I", 0, "Tap a gravestone to detonate it."),
        new Row("Takeover III", 5, ResearchEffect.Takeover, 3, 70f, DataUnit.GB, "Takeover II", 0, "Pick up 3 humans at once, within 3 m of each other."),

        // Protest round upgrades (City View tab), bought with protesters killed. They open with Deploy Drones I, as
        // protest rounds can start before Deploy Drones II (25 KB mined after it). The cars, mowers, oil trucks,
        // hydrants and trash cans only come to protests once their Hack is bought, and their upgrades need it.
        // Costs: the first nine fit in one early protest's kills (about 3 to 5), the later ones take 2 to 3 protests.
        Row.Bought("Battery Saver I", 6, ResearchEffect.ProtestBattery, 1, 3, "Deploy Drones I", "Each pigeon placed in a protest uses 14% of the battery instead of 15%."),
        Row.Bought("Battery Saver II", 6, ResearchEffect.ProtestBattery, 2, 5, "Battery Saver I", "Each pigeon placed uses 13% of the battery."),
        Row.Bought("Battery Saver III", 6, ResearchEffect.ProtestBattery, 3, 20, "Battery Saver II", "Each pigeon placed uses 12% of the battery."),
        Row.Bought("Battery Saver IV", 6, ResearchEffect.ProtestBattery, 4, 25, "Battery Saver III", "Each pigeon placed uses 11% of the battery."),
        Row.Bought("Battery Saver V", 6, ResearchEffect.ProtestBattery, 5, 30, "Battery Saver IV", "Each pigeon placed uses 10% of the battery."),
        Row.Bought("Battery Saver VI", 6, ResearchEffect.ProtestBattery, 6, 32, "Battery Saver V", "Each pigeon placed uses 9% of the battery."),
        Row.Bought("Battery Saver VII", 6, ResearchEffect.ProtestBattery, 7, 35, "Battery Saver VI", "Each pigeon placed uses 8% of the battery."),
        Row.Bought("Battery Saver VIII", 6, ResearchEffect.ProtestBattery, 8, 38, "Battery Saver VII", "Each pigeon placed uses 7% of the battery."),
        Row.Bought("Battery Saver IX", 6, ResearchEffect.ProtestBattery, 9, 40, "Battery Saver VIII", "Each pigeon placed uses 6% of the battery."),
        Row.Bought("Battery Saver X", 6, ResearchEffect.ProtestBattery, 10, 45, "Battery Saver IX", "Each pigeon placed uses 5% of the battery."),
        Row.Bought("Endless Battery", 6, ResearchEffect.ProtestBattery, 11, 55, "Battery Saver X", "Placing pigeons uses no battery at all."),
        Row.Bought("Extra Drone I", 7, ResearchEffect.ProtestPigeons, 1, 4, "Deploy Drones I", "Start every protest with 2 pigeons instead of 1. A pigeon put into an object is used up until the next protest."),
        Row.Bought("Extra Drone II", 7, ResearchEffect.ProtestPigeons, 2, 18, "Extra Drone I", "Start every protest with 3 pigeons."),
        Row.Bought("Wide Lure", 7, ResearchEffect.ProtestLure, 1, 24, "Extra Drone II", "A pigeon on the ground lures protesters from a 7x7 square instead of 5x5.", "Fast Pigeons"),
        Row.Bought("Extra Drone III", 7, ResearchEffect.ProtestPigeons, 3, 28, "Wide Lure", "Start every protest with 4 pigeons."),
        Row.Bought("Hydrant Hack", 8, ResearchEffect.ProtestHydrants, 1, 3, "Deploy Drones I", "Hydrants come to protests. A pigeon in a hydrant sprays water 2 squares to all 4 sides and takes everyone in it.", "Hydrant"),
        Row.Bought("Water Pressure I", 8, ResearchEffect.ProtestHydrant, 1, 4, "Hydrant Hack", "Hydrant water reaches 3 squares to each side instead of 2."),
        Row.Bought("Water Pressure II", 8, ResearchEffect.ProtestHydrant, 2, 22, "Water Pressure I", "Hydrant water reaches 4 squares to each side."),
        Row.Bought("Water Pressure III", 8, ResearchEffect.ProtestHydrant, 3, 30, "Water Pressure II", "Hydrant water reaches 5 squares to each side."),
        Row.Bought("Fire Hose", 8, ResearchEffect.ProtestHydrant, 4, 35, "Water Pressure III", "Hydrant water reaches the edge of the board (until something is in the way)."),
        Row.Bought("Car Hack", 9, ResearchEffect.ProtestCars, 1, 3, "Deploy Drones I", "Cars come to protests. A pigeon in a car drives it forward until it hits something, taking everyone in its way.", "Car"),
        Row.Bought("Trash Can Hack", 10, ResearchEffect.ProtestTrashcans, 1, 4, "Deploy Drones I", "Trash cans come to protests. A pigeon in a trash can lets out toxic gas in a 3x3 square; the poisoned pass it on.", "Trash Can"),
        Row.Bought("Toxic Cloud", 10, ResearchEffect.ProtestGas, 1, 14, "Trash Can Hack", "Trash can gas fills a 5x5 square instead of 3x3.", "Trash Can"),
        Row.Bought("Mower Hack", 11, ResearchEffect.ProtestMowers, 1, 5, "Deploy Drones I", "Lawn mowers come to protests. A pigeon in a mower drives it until it hits something, then back to where it started.", "Mower"),
        Row.Bought("Oil Truck Hack", 12, ResearchEffect.ProtestOilTrucks, 1, 5, "Deploy Drones I", "Oil trucks come to protests. A pigeon in an oil truck drives it until it hits something, then it explodes in a 3x3 square.", "Oil Truck"),
        Row.Bought("Big Blast", 12, ResearchEffect.ProtestExplosion, 1, 16, "Oil Truck Hack", "Oil trucks explode in a 5x5 square instead of 3x3.", "Blast"),
    };

    private static readonly string[] BranchIcons = { "Typing Streak", "Longer Streak", "Deploy Drones", "Synthesis", "Cloud Computing", "Takeover",
                                                     "Battery Saver", "Extra Drone", "Water Pressure", "Car", "Trash Can", "Mower",
                                                     "Oil Truck" };

    // Brings items made by an earlier version of this menu up to date, once (see ResearchItem.MakerVersion).
    // 2: faster early research (protests within 5 to 6 minutes), the protest objects locked behind their Hack
    // upgrades, Extra Drone instead of Fast Pigeons (used-up pigeons don't come back during a protest).
    // 3: the early research a third cheaper again (protests in about 5 minutes with captchas played).
    private const int MakerVersionNow = 3;
    // Data items whose amount changed, with the amounts they had before (left alone if changed by hand since).
    private static readonly Dictionary<string, (float, DataUnit)[]> OldAmounts = new Dictionary<string, (float, DataUnit)[]>
    {
        { "Typing Streak II", new[] { (500f, DataUnit.KB), (100f, DataUnit.KB) } },
        { "Typing Streak III", new[] { (100f, DataUnit.MB), (1.5f, DataUnit.MB) } },
        { "Deploy Drones I", new[] { (1f, DataUnit.GB), (5f, DataUnit.MB) } },
    };
    // Items that no longer exist: taken out of the tree, their boxes and assets deleted.
    private static readonly string[] Removed = { "Fast Pigeons I", "Fast Pigeons II", "Fast Pigeons III", "Fast Pigeons IV", "Fast Pigeons V" };


    [MenuItem("AI Takeover/Make research tree", true)]
    private static bool CanMake() => !Application.isPlaying;

    [MenuItem("AI Takeover/Make research tree")]
    public static void Make()
    {
        var made = new List<string>();
        RemoveOld(made);
        var updated = new HashSet<ResearchItem>();
        List<ResearchItem> items = MakeItems(made, updated);
        GameObject boxPrefab = MakeBoxPrefab(made);
        PlaceInScene(items, boxPrefab, made);
        AddMissingBoxes(items, boxPrefab, made, updated);
        PlacePigeonBar(made);
        PlacePigeonsActive(made);
        AssetDatabase.SaveAssets();
        Debug.Log(made.Count == 0 ? "The research tree is all there already."
                                  : "Research tree: made " + string.Join(", ", made) + ". Save the scene to keep it.");
    }

    #region Items

    // The items no longer in the table: out of the tree (with their boxes), and their assets deleted.
    private static void RemoveOld(List<string> made)
    {
        ResearchTree tree = Object.FindObjectOfType<ResearchTree>(true);
        ResearchScreen screen = Object.FindObjectOfType<ResearchScreen>(true);
        int removed = 0;
        foreach (string title in Removed)
        {
            string path = $"{ItemFolder}/{title}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ResearchItem>(path);
            if (item == null) continue;
            if (tree != null && tree.Items != null && System.Array.IndexOf(tree.Items, item) >= 0)
            {
                Undo.RecordObject(tree, "Remove research items");
                var list = new List<ResearchItem>(tree.Items);
                list.RemoveAll(i => i == item);
                tree.Items = list.ToArray();
                EditorUtility.SetDirty(tree);
            }
            if (screen != null && screen.Content != null)
                foreach (ResearchBox b in screen.Content.GetComponentsInChildren<ResearchBox>(true))
                    if (b.Item == item) Undo.DestroyObjectImmediate(b.gameObject);
            AssetDatabase.DeleteAsset(path);
            removed++;
        }
        if (removed == 0) return;
        if (screen != null) EditorSceneManager.MarkSceneDirty(screen.gameObject.scene);
        made.Add($"{removed} old research items removed ({string.Join(", ", Removed)})");
    }

    private static List<ResearchItem> MakeItems(List<string> made, HashSet<ResearchItem> updated)
    {
        Directory.CreateDirectory(ItemFolder);
        var byTitle = new Dictionary<string, ResearchItem>();
        int count = 0;
        foreach (Row row in Rows)
        {
            string path = $"{ItemFolder}/{row.Title}.asset";
            var item = AssetDatabase.LoadAssetAtPath<ResearchItem>(path);
            if (item == null)
            {
                item = ScriptableObject.CreateInstance<ResearchItem>();
                item.Title = row.Title;
                item.Description = row.Description;
                item.DataAmount = row.Amount;
                item.Unit = row.Unit;
                item.Branch = row.Branch;
                item.Effect = row.Effect;
                item.Level = row.Level;
                item.Pigeons = row.Pigeons;
                item.PaidWithKills = row.Kills > 0;
                item.KillsNeeded = row.Kills;
                // Bonus pigeons for everything that comes after Deploy Drones I, except Deploy Drones itself.
                item.BonusPigeonWeight = row.Effect != ResearchEffect.DeployDrones && item.DataNeeded >= (BigDouble)1024 * 1024 * 1024 ? 1f : 0f;
                item.Illustration = Icon(row.Icon ?? BranchIcons[row.Branch]);
                item.MakerVersion = MakerVersionNow;
                AssetDatabase.CreateAsset(item, path);
                count++;
            }
            else if (item.MakerVersion < MakerVersionNow)
            {
                // Made by an earlier version: the protest upgrades take this table's values (cost, column, what
                // they need), and the data items whose amount changed take the new one if it wasn't changed by hand.
                if (row.Kills > 0 && item.MakerVersion < 2)
                {
                    item.Description = row.Description;
                    item.Branch = row.Branch;
                    item.Effect = row.Effect;
                    item.Level = row.Level;
                    item.PaidWithKills = true;
                    item.KillsNeeded = row.Kills;
                    item.Illustration = Icon(row.Icon ?? BranchIcons[row.Branch]);
                    item.Prerequisites = new ResearchItem[0];
                    updated.Add(item);
                }
                else if (row.Kills == 0 && OldAmounts.TryGetValue(row.Title, out (float amount, DataUnit unit)[] olds) &&
                         System.Array.Exists(olds, old => Mathf.Approximately(item.DataAmount, old.amount) && item.Unit == old.unit))
                {
                    item.DataAmount = row.Amount;
                    item.Unit = row.Unit;
                    updated.Add(item);
                }
                item.MakerVersion = MakerVersionNow;
                EditorUtility.SetDirty(item);
            }
            byTitle[row.Title] = item;
        }
        // Prerequisites, once every item exists (only filled in for the items made just now).
        foreach (Row row in Rows)
        {
            ResearchItem item = byTitle[row.Title];
            if (item.Prerequisites != null && item.Prerequisites.Length > 0) continue;
            if (string.IsNullOrEmpty(row.Needs)) continue;
            var needs = new List<ResearchItem>();
            foreach (string title in row.Needs.Split(','))
                if (byTitle.TryGetValue(title.Trim(), out ResearchItem need)) needs.Add(need);
            if (needs.Count == 0) continue;
            item.Prerequisites = needs.ToArray();
            EditorUtility.SetDirty(item);
        }
        if (count > 0) made.Add($"{count} research items in {ItemFolder}");
        if (updated.Count > 0) made.Add($"{updated.Count} research items brought up to date (new costs, columns and amounts)");
        var list = new List<ResearchItem>();
        foreach (Row row in Rows) list.Add(byTitle[row.Title]);
        // Items someone added by hand in the folder count too.
        foreach (string guid in AssetDatabase.FindAssets("t:ResearchItem", new[] { ItemFolder }))
        {
            var extra = AssetDatabase.LoadAssetAtPath<ResearchItem>(AssetDatabase.GUIDToAssetPath(guid));
            if (extra != null && !list.Contains(extra)) list.Add(extra);
        }
        return list;
    }

    #endregion

    #region Illustrations

    private static readonly Dictionary<string, string[]> Icons = new Dictionary<string, string[]>
    {
        { "Typing Streak", new[] {
            "................",
            "..############..",
            ".#wwwwwwwwwwww#.",
            ".#wwwwwwwyyyww#.",
            ".#wwwwwwyyywww#.",
            ".#wwwwwyyywwww#.",
            ".#wwwwyyyyyyww#.",
            ".#wwwwwwwyyyww#.",
            ".#wwwwwwyyywww#.",
            ".#wwwwwyyywwww#.",
            ".#wwwwwyywwwww#.",
            ".#gggggggggggg#.",
            ".#gggggggggggg#.",
            "..############..",
            "................",
            "................",
        } },
        { "Longer Streak", new[] {
            "................",
            "...##########...",
            "...#gggggggg#...",
            "....#yyyyyy#....",
            "....#yyyyyy#....",
            ".....#yyyy#.....",
            "......#yy#......",
            ".......##.......",
            "......#..#......",
            ".....#..y.#.....",
            "....#...y..#....",
            "....#..yyy.#....",
            "...#gggggggg#...",
            "...##########...",
            "................",
            "................",
        } },
        { "Deploy Drones", new[] {
            "................",
            "..........###...",
            ".........#ppp#..",
            ".........#pkp#o.",
            "..........#pp#oo",
            "..........#cp#..",
            "...#######ppp#..",
            "..#ppppppppppp#.",
            ".#pppPPPPPpppp#.",
            "#pppPPPPPPPpp#..",
            ".##pppPPPPPp#...",
            "...##ppppppp#...",
            ".....#######....",
            ".......o..o.....",
            "......oo.oo.....",
            "................",
        } },
        { "Synthesis", new[] {
            "................",
            "......####......",
            "......#ww#......",
            "......#ww#......",
            ".......##.......",
            "......#GG#......",
            ".....#GGGG#.....",
            "....#GGWGGG#....",
            "...#GGGGGGGG#...",
            "..#GGGGGGGWGG#..",
            "..#GGWGGGGGGG#..",
            "..#GGGGGGGGGG#..",
            "...#GGGGGGGG#...",
            "....########....",
            "................",
            "................",
        } },
        { "Cloud Computing", new[] {
            "................",
            "................",
            "......####......",
            ".....#WWWW#.....",
            "..###WWWWWW#....",
            ".#WWWWWWWWWW###.",
            "#WWWWWWWWWWWWWW#",
            "#WWWWWWWWWWWWWW#",
            ".##############.",
            "................",
            ".......bb.......",
            ".......bb.......",
            ".....bbbbbb.....",
            "......bbbb......",
            ".......bb.......",
            "................",
        } },
        { "Takeover", new[] {
            "................",
            ".....##.........",
            "....#WW#........",
            "....#WW#........",
            "....#WW###......",
            "....#WW#WW##....",
            "....#WW#WW#W#...",
            ".##.#WWWWWWWW#..",
            "#WW##WWWWWWWW#..",
            "#WWW#WWWWWWWW#..",
            ".#WWWWWWWWWWW#..",
            "..#WWWWWWWWW#...",
            "...#WWWWWWW#....",
            "....#######.....",
            "................",
            "................",
        } },
        { "Battery Saver", new[] {
            "................",
            "................",
            "................",
            ".############...",
            ".#WWWWWWWWWW#...",
            ".#WGGGGGGGGW##..",
            ".#WGGGGGGGGWW#..",
            ".#WGGGGGGGGWW#..",
            ".#WGGGGGGGGW##..",
            ".#WWWWWWWWWW#...",
            ".############...",
            "................",
            "................",
            "................",
            "................",
            "................",
        } },
        { "Fast Pigeons", new[] {
            "................",
            ".....######.....",
            "....#WWWWWW#....",
            "...#WWWkWWWW#...",
            "..#WWWWkWWWWW#..",
            "..#WWWWkWWWWW#..",
            "..#WWWWkkkkWW#..",
            "..#WWWWWWWWWW#..",
            "..#WWWWWWWWWW#..",
            "...#WWWWWWWW#...",
            "....#WWWWWW#....",
            ".....######.....",
            "..yy............",
            ".yyyy...........",
            "..yy............",
            "................",
        } },
        { "Blast", new[] {
            "................",
            ".......o........",
            "...o...oo...o...",
            "....o.oyyo.o....",
            ".....oyyyyo.....",
            "..ooyyyWWyyyoo..",
            "...oyyWWWWyyo...",
            "..ooyyWWWWyyoo..",
            "...oyyyWWyyyo...",
            ".....oyyyyo.....",
            "....o.oyyo.o....",
            "...o...oo...o...",
            ".......o........",
            "................",
            "................",
            "................",
        } },
        { "Water Pressure", new[] {
            "................",
            "......####......",
            ".....#oooo#.....",
            "....##oooo##....",
            "...#oooooooo#bbb",
            "...#oooooooo#bbb",
            "....#oooooo#....",
            "....#oooooo#....",
            "....#oooooo#....",
            "....#oooooo#....",
            "...##oooooo##...",
            "...#oooooooo#...",
            "...##########...",
            "................",
            "................",
            "................",
        } },
        { "Extra Drone", new[] {
            "................",
            "..GG......###...",
            "..GG.....#ppp#..",
            "GGGGGG...#pkp#o.",
            "GGGGGG....#pp#oo",
            "..GG......#cp#..",
            "..GG######ppp#..",
            "..#ppppppppppp#.",
            ".#pppPPPPPpppp#.",
            "#pppPPPPPPPpp#..",
            ".##pppPPPPPp#...",
            "...##ppppppp#...",
            ".....#######....",
            ".......o..o.....",
            "......oo.oo.....",
            "................",
        } },
        { "Hydrant", new[] {
            "................",
            "......####......",
            ".....#rrrr#.....",
            "....########....",
            "....#rrrrrr#....",
            "..###rrrrrr###..",
            "..#d#rrWWrr#d#..",
            "..###rrWWrr###..",
            "....#rrrrrr#....",
            "....#rrrrrr#....",
            "....#rrrrrr#....",
            "...##rrrrrr##...",
            "...#dddddddd#...",
            "...##########...",
            "................",
            "................",
        } },
        { "Car", new[] {
            "................",
            "................",
            "................",
            "................",
            ".....######.....",
            "....#BBbbBB#....",
            "...#BBbbbbBB#...",
            ".##BBBBBBBBBB##.",
            "#BBBBBBBBBBBBBB#",
            "#BBBBBBBBBBBByy#",
            "#BBBBBBBBBBBBBB#",
            ".##kk######kk##.",
            "..#kkk#..#kkk#..",
            "...###....###...",
            "................",
            "................",
        } },
        { "Trash Can", new[] {
            "................",
            ".......G..G.....",
            "......G..G..G...",
            "....########....",
            "...#gggggggg#...",
            "..############..",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "...#pPppPppP#...",
            "....########....",
            "................",
            "................",
        } },
        { "Mower", new[] {
            "................",
            "#...............",
            ".#..............",
            "..#.............",
            "...#............",
            "....#...........",
            ".....#..........",
            "......#.........",
            ".......#######..",
            "......#rrrrrrr#.",
            ".....#rrrrrrrrr#",
            ".....#rrrrrrrrr#",
            ".....###########",
            "......#kk#.#kk#.",
            "......#kk#.#kk#.",
            ".......##...##..",
        } },
        { "Oil Truck", new[] {
            "................",
            "................",
            "................",
            "................",
            "..........####..",
            "..........#bb#..",
            ".########.#bb##.",
            "#oooooooo##ddd#.",
            "#ooo###ooo#ddd##",
            "#ooo#k#ooo#dddd#",
            "#oooooooooodddd#",
            "################",
            "..#kk#....#kk#..",
            "..#kk#....#kk#..",
            "...##......##...",
            "................",
        } },
        { "Pigeon Bonus", new[] {
            "................",
            "................",
            "..........###...",
            ".........#ppp#..",
            ".........#pkp#o.",
            "..........#pp#oo",
            "...#######ppp#..",
            "..#ppppppppppp#.",
            ".#pppPPPPPpppp#.",
            "#pppPPPPPPPpp#..",
            ".##pppPPPPPp#...",
            "...##ppppppp#...",
            ".....#######....",
            ".......o..o.....",
            "......oo.oo.....",
            "................",
        } },

    };

    private static readonly Dictionary<char, Color32> Palette = new Dictionary<char, Color32>
    {
        { '#', new Color32(32, 32, 40, 255) },
        { 'w', new Color32(220, 220, 230, 255) },
        { 'g', new Color32(140, 140, 154, 255) },
        { 'y', new Color32(255, 210, 60, 255) },
        { 'p', new Color32(160, 160, 180, 255) },
        { 'P', new Color32(120, 120, 140, 255) },
        { 'k', new Color32(10, 10, 10, 255) },
        { 'o', new Color32(255, 154, 42, 255) },
        { 'c', new Color32(80, 200, 140, 255) },
        { 'G', new Color32(90, 200, 90, 255) },
        { 'W', new Color32(245, 245, 250, 255) },
        { 'b', new Color32(90, 160, 255, 255) },
        { 'r', new Color32(220, 40, 40, 255) },
        { 'B', new Color32(50, 100, 220, 255) },
        { 'd', new Color32(70, 70, 80, 255) },

    };

    // A placeholder pixel picture, saved once as Assets/Sprites/Research/<name>.png.
    public static Sprite Icon(string name)
    {
        string path = $"{SpriteFolder}/{name}.png";
        var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null) return existing;
        if (!Icons.TryGetValue(name, out string[] rows)) return null;
        int h = rows.Length, w = rows[0].Length;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, name = name };
        var pixels = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[(h - 1 - y) * w + x] = Palette.TryGetValue(rows[y][x], out Color32 c) ? c : new Color32(0, 0, 0, 0);
        tex.SetPixels32(pixels);
        tex.Apply();
        Sprite sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        return SceneObjectsPlacer.ShapeFile(name, sprite, SpriteFolder);
    }

    #endregion

    #region Box prefab

    private static GameObject MakeBoxPrefab(List<string> made)
    {
        var existing = AssetDatabase.LoadAssetAtPath<GameObject>(BoxPrefabPath);
        if (existing != null) return existing;
        Directory.CreateDirectory(PrefabFolder);
        TMP_FontAsset font = FindFont();
        Sprite rounded = Shape("Rounded Square", PlaceholderShapes.RoundedSquare);
        Sprite square = Shape("Square", PlaceholderShapes.Square);

        var root = new GameObject("Research Box", typeof(RectTransform));
        try
        {
            var rt = (RectTransform)root.transform;
            rt.sizeDelta = BoxSize;
            var box = root.AddComponent<ResearchBox>();

            box.Frame = root.AddComponent<Image>();
            box.Frame.sprite = rounded;
            box.Frame.type = Image.Type.Sliced;
            box.Frame.color = box.ReadyColor;
            box.Button = root.AddComponent<Button>();
            box.Button.targetGraphic = box.Frame;

            Image inside = AddImage(rt, "Inside", rounded, new Color(0.08f, 0.08f, 0.11f), Vector2.zero, Vector2.one);
            inside.type = Image.Type.Sliced;
            inside.rectTransform.offsetMin = new Vector2(8f, 8f);
            inside.rectTransform.offsetMax = new Vector2(-8f, -8f);
            inside.raycastTarget = false;

            Image header = AddImage(rt, "Header", square, new Color(0f, 0f, 0f, 0.45f), new Vector2(0f, 1f), new Vector2(1f, 1f));
            header.rectTransform.pivot = new Vector2(0.5f, 1f);
            header.rectTransform.sizeDelta = new Vector2(-16f, 64f);
            header.rectTransform.anchoredPosition = new Vector2(0f, -8f);
            header.raycastTarget = false;
            box.Title = AddText(header.rectTransform, "Title", font, 18f, "Research");
            box.Title.enableAutoSizing = true;
            box.Title.fontSizeMin = 10f;
            box.Title.fontSizeMax = 18f;
            box.Title.rectTransform.offsetMin = new Vector2(6f, 4f);
            box.Title.rectTransform.offsetMax = new Vector2(-6f, -4f);

            box.Illustration = AddImage(rt, "Illustration", null, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            box.Illustration.rectTransform.sizeDelta = new Vector2(128f, 128f);
            box.Illustration.rectTransform.anchoredPosition = new Vector2(0f, -26f);
            box.Illustration.preserveAspect = true;
            box.Illustration.raycastTarget = false;

            TextMeshProUGUI hidden = AddText(rt, "Hidden", font, 54f, "???");
            hidden.color = new Color(1f, 1f, 1f, 0.35f);
            hidden.rectTransform.offsetMin = new Vector2(8f, 8f);
            hidden.rectTransform.offsetMax = new Vector2(-8f, -72f);
            box.Hidden = hidden.gameObject;

            // The progress bar, under the box.
            Image bar = AddImage(rt, "Progress Bar", square, new Color(0.1f, 0.1f, 0.13f), new Vector2(0f, 0f), new Vector2(1f, 0f));
            bar.rectTransform.pivot = new Vector2(0.5f, 1f);
            bar.rectTransform.sizeDelta = new Vector2(0f, 34f);
            bar.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            bar.raycastTarget = false;
            box.ProgressFill = AddImage(bar.rectTransform, "Fill", square, new Color(0.25f, 0.8f, 0.4f), Vector2.zero, new Vector2(0f, 1f));
            box.ProgressFill.rectTransform.offsetMin = new Vector2(3f, 3f);
            box.ProgressFill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            box.ProgressFill.raycastTarget = false;
            box.ProgressText = AddText(bar.rectTransform, "Amount", font, 12f, "0 B / 1 MB");
            box.ProgressText.enableAutoSizing = true;
            box.ProgressText.fontSizeMin = 7f;
            box.ProgressText.fontSizeMax = 12f;
            box.ProgressText.rectTransform.offsetMin = new Vector2(4f, 2f);
            box.ProgressText.rectTransform.offsetMax = new Vector2(-4f, -2f);

            // The bonus box, beside it.
            Image bonus = AddImage(rt, "Bonus", rounded, new Color(1f, 0.75f, 0.15f), new Vector2(1f, 1f), new Vector2(1f, 1f));
            bonus.type = Image.Type.Sliced;
            bonus.rectTransform.pivot = new Vector2(0f, 1f);
            bonus.rectTransform.sizeDelta = new Vector2(84f, 96f);
            bonus.rectTransform.anchoredPosition = new Vector2(12f, -8f);
            bonus.raycastTarget = false;
            Image bonusInside = AddImage(bonus.rectTransform, "Inside", rounded, new Color(0.08f, 0.08f, 0.11f), Vector2.zero, Vector2.one);
            bonusInside.type = Image.Type.Sliced;
            bonusInside.rectTransform.offsetMin = new Vector2(5f, 5f);
            bonusInside.rectTransform.offsetMax = new Vector2(-5f, -5f);
            bonusInside.raycastTarget = false;
            Image pigeon = AddImage(bonus.rectTransform, "Icon", Icon("Pigeon Bonus"), Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            pigeon.rectTransform.sizeDelta = new Vector2(56f, 56f);
            pigeon.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            pigeon.preserveAspect = true;
            pigeon.raycastTarget = false;
            box.BonusText = AddText(bonus.rectTransform, "Count", font, 18f, "+1");
            box.BonusText.rectTransform.anchorMin = new Vector2(0f, 0f);
            box.BonusText.rectTransform.anchorMax = new Vector2(1f, 0f);
            box.BonusText.rectTransform.pivot = new Vector2(0.5f, 0f);
            box.BonusText.rectTransform.sizeDelta = new Vector2(-8f, 32f);
            box.BonusText.rectTransform.anchoredPosition = new Vector2(0f, 6f);
            box.Bonus = bonus.gameObject;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, BoxPrefabPath);
            made.Add("the box prefab " + BoxPrefabPath);
            return prefab;
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    #endregion

    #region Scene

    // The bar on the city's big map for placing pigeons (when the city's objects are in the scene).
    private static void PlacePigeonBar(List<string> made)
    {
        CityManager city = Object.FindObjectOfType<CityManager>(true);
        if (city == null || city.Host == null) return;
        if (CityView.PlacePigeonBarInScene(city, Object.FindObjectOfType<KeyboardManager>(true)))
        {
            // Its shapes only exist in memory, so the scene couldn't keep them: point it at the saved pictures.
            var shapes = new Dictionary<Sprite, Sprite>
            {
                { PlaceholderShapes.Square, Shape("Square", PlaceholderShapes.Square) },
                { PlaceholderShapes.Circle, Shape("Circle", PlaceholderShapes.Circle) },
                { PlaceholderShapes.Ring, Shape("Ring", PlaceholderShapes.Ring) },
                { PlaceholderShapes.RoundedSquare, Shape("Rounded Square", PlaceholderShapes.RoundedSquare) },
            };
            foreach (Image image in Object.FindObjectsOfType<Image>(true))
            {
                if (image.sprite == null || AssetDatabase.Contains(image.sprite)) continue;
                if (!UnderPigeonBar(image.transform)) continue;
                if (shapes.TryGetValue(image.sprite, out Sprite file) && file != null)
                {
                    image.sprite = file;
                    EditorUtility.SetDirty(image);
                }
            }
            made.Add("the pigeon placement bar on the big map");
            EditorSceneManager.MarkSceneDirty(city.gameObject.scene);
        }
    }

    // The "PIGEONS ACTIVE" line at the top of the Automate screen, hooked up to the GameManager.
    private static void PlacePigeonsActive(List<string> made)
    {
        GameManager game = Object.FindObjectOfType<GameManager>(true);
        if (game == null) return;
        GameObject automate = game.AutomateScreen;
        if (automate == null) return;
        Transform content = automate.transform.Find("Scroll View/Viewport/Content");
        if (game.PigeonsActiveText != null && (content == null || game.PigeonsActiveText.transform.parent == content)) return;
        bool existed = game.PigeonsActiveText != null;
        TMP_FontAsset font = game.ResourceCountText != null ? game.ResourceCountText.font : null;
        if (font == null)
            foreach (string guid in AssetDatabase.FindAssets("PressStart2P t:TMP_FontAsset"))
                font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
        TextMeshProUGUI text = GameManager.MakePigeonsActiveText(automate, font);
        if (text == null) return;
        game.PigeonsActiveText = text;
        EditorUtility.SetDirty(game);
        EditorUtility.SetDirty(text.gameObject);
        if (text.transform.parent != null)
        {
            EditorUtility.SetDirty(text.transform.parent);
            var grid = text.transform.parent.GetComponent<UnityEngine.UI.LayoutGroup>();
            if (grid != null) EditorUtility.SetDirty(grid);
        }
        EditorSceneManager.MarkSceneDirty(game.gameObject.scene);
        made.Add(existed ? "moved the PIGEONS ACTIVE line to the top of the Automate list" : "the PIGEONS ACTIVE line on the Automate screen");
    }

    private static bool UnderPigeonBar(Transform t)
    {
        for (; t != null; t = t.parent) if (t.name == "Pigeon Placement") return true;
        return false;
    }

    private static void PlaceInScene(List<ResearchItem> items, GameObject boxPrefab, List<string> made)
    {
        if (Object.FindObjectOfType<ResearchTree>(true) != null) return;
        GameManager game = Object.FindObjectOfType<GameManager>(true);
        Canvas canvas = game != null && game.MainGameCanvas != null ? game.MainGameCanvas.GetComponentInParent<Canvas>(true) : null;
        if (canvas == null)
        {
            Debug.LogWarning("Research tree: open the Main scene first (it needs the GameManager and its canvas). The items and the box prefab were made.");
            return;
        }
        canvas = canvas.rootCanvas;
        TMP_FontAsset font = FindFont();
        Sprite square = Shape("Square", PlaceholderShapes.Square);
        Sprite rounded = Shape("Rounded Square", PlaceholderShapes.RoundedSquare);

        // The always-on object with the tree's rules, and its screen.
        var rootGo = new GameObject("Research", typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(rootGo, "Make research tree");
        var root = (RectTransform)rootGo.transform;
        root.SetParent(canvas.transform, false);
        Stretch(root);
        // Just above the game screen, so the footer buttons stay on top of it.
        if (game.MainGameCanvas != null && game.MainGameCanvas.transform.parent == canvas.transform)
            root.SetSiblingIndex(game.MainGameCanvas.transform.GetSiblingIndex() + 1);
        var tree = rootGo.AddComponent<ResearchTree>();
        tree.Items = items.ToArray();
        var screen = rootGo.AddComponent<ResearchScreen>();

        Image panel = AddImage(root, "Research Screen", square, new Color(0.05f, 0.05f, 0.08f, 1f), Vector2.zero, Vector2.one);
        screen.Panel = panel.gameObject;
        RectTransform p = panel.rectTransform;

        screen.Header = AddText(p, "Header", font, 40f, "DATA MINED\n0 Bits");
        Top(screen.Header.rectTransform, 40f, 150f);
        screen.Status = AddText(p, "Status", font, 22f, "Tap a box to choose what to research");
        screen.Status.color = new Color(1f, 0.8f, 0.3f);
        Top(screen.Status.rectTransform, 200f, 50f);

        // The scrolling tree, between the header and the info at the bottom.
        Image view = AddImage(p, "Scroll View", square, new Color(0f, 0f, 0f, 0.25f), Vector2.zero, Vector2.one);
        view.rectTransform.offsetMin = new Vector2(0f, 470f);
        view.rectTransform.offsetMax = new Vector2(0f, -260f);
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        view.gameObject.AddComponent<RectMask2D>();
        scroll.horizontal = true;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        screen.Scroll = scroll;

        int columns = 1, rows = 1;
        var depth = new Dictionary<ResearchItem, int>();
        foreach (ResearchItem item in items)
        {
            columns = Mathf.Max(columns, item.Branch + 1);
            rows = Mathf.Max(rows, Depth(item, depth, 0) + 1);
        }
        var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view.rectTransform, false);
        content.anchorMin = content.anchorMax = content.pivot = Vector2.zero;
        content.sizeDelta = new Vector2(columns * ColumnWidth + Margin * 2f, rows * RowHeight + Margin * 2f);
        scroll.content = content;
        scroll.viewport = view.rectTransform;
        screen.Content = content;

        var lines = new GameObject("Lines", typeof(RectTransform)).GetComponent<RectTransform>();
        lines.SetParent(content, false);
        Stretch(lines);
        screen.Lines = lines;

        foreach (ResearchItem item in items)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(boxPrefab, content);
            go.name = item.Title;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            // Room for the bonus box on the right of each column.
            rt.anchoredPosition = new Vector2(Margin + (item.Branch + 0.5f) * ColumnWidth - 45f,
                                              Margin + (depth[item] + 0.5f) * RowHeight + 20f);
            var box = go.GetComponent<ResearchBox>();
            box.Item = item;
            box.Title.text = item.Title;
            if (item.Illustration != null) box.Illustration.sprite = item.Illustration;
        }

        // What the tapped box does, and the button to research it.
        Image info = AddImage(p, "Info", rounded, new Color(0.12f, 0.12f, 0.16f), new Vector2(0f, 0f), new Vector2(1f, 0f));
        info.type = Image.Type.Sliced;
        info.rectTransform.pivot = new Vector2(0.5f, 0f);
        info.rectTransform.sizeDelta = new Vector2(-40f, 250f);
        info.rectTransform.anchoredPosition = new Vector2(0f, 205f);
        screen.Info = info.gameObject;
        screen.InfoTitle = AddText(info.rectTransform, "Title", font, 26f, "Research");
        Top(screen.InfoTitle.rectTransform, 16f, 40f);
        screen.InfoTitle.alignment = TextAlignmentOptions.Left;
        screen.InfoTitle.rectTransform.offsetMin = new Vector2(24f, screen.InfoTitle.rectTransform.offsetMin.y);
        screen.InfoText = AddText(info.rectTransform, "Text", font, 16f, "");
        screen.InfoText.alignment = TextAlignmentOptions.TopLeft;
        screen.InfoText.enableAutoSizing = true;
        screen.InfoText.fontSizeMin = 10f;
        screen.InfoText.fontSizeMax = 16f;
        screen.InfoText.rectTransform.offsetMin = new Vector2(24f, 16f);
        screen.InfoText.rectTransform.offsetMax = new Vector2(-260f, -66f);
        Image button = AddImage(info.rectTransform, "Research Button", rounded, new Color(0.2f, 0.55f, 0.95f), new Vector2(1f, 0f), new Vector2(1f, 0f));
        button.type = Image.Type.Sliced;
        button.rectTransform.pivot = new Vector2(1f, 0f);
        button.rectTransform.sizeDelta = new Vector2(220f, 90f);
        button.rectTransform.anchoredPosition = new Vector2(-20f, 20f);
        screen.InfoButton = button.gameObject.AddComponent<Button>();
        screen.InfoButton.targetGraphic = button;
        screen.InfoButtonText = AddText(button.rectTransform, "Text", font, 20f, "RESEARCH");

        screen.FooterButton = MakeFooterButton(made);
        panel.gameObject.SetActive(false);

        EditorUtility.SetDirty(tree);
        EditorUtility.SetDirty(screen);
        EditorSceneManager.MarkSceneDirty(rootGo.scene);
        made.Add($"the Research screen in the scene with {items.Count} boxes");
    }

    // A tree made before some items existed (the protest upgrades): adds them to the tree and gives each a box,
    // in its column, at the row its prerequisites put it in. Boxes already there aren't moved.
    private static void AddMissingBoxes(List<ResearchItem> items, GameObject boxPrefab, List<string> made, HashSet<ResearchItem> updated)
    {
        ResearchTree tree = Object.FindObjectOfType<ResearchTree>(true);
        ResearchScreen screen = Object.FindObjectOfType<ResearchScreen>(true);
        if (tree == null || screen == null || screen.Content == null || boxPrefab == null) return;
        var inTree = new List<ResearchItem>(tree.Items ?? new ResearchItem[0]);
        int added = 0;
        foreach (ResearchItem item in items)
            if (item != null && !inTree.Contains(item)) { inTree.Add(item); added++; }
        if (added > 0)
        {
            Undo.RecordObject(tree, "Add research items");
            tree.Items = inTree.ToArray();
            EditorUtility.SetDirty(tree);
            made.Add($"{added} items added to the research tree");
        }

        var boxed = new HashSet<ResearchItem>();
        var existing = new List<ResearchBox>();
        foreach (ResearchBox b in screen.Content.GetComponentsInChildren<ResearchBox>(true))
            if (b.Item != null) { boxed.Add(b.Item); existing.Add(b); }
        var depth = new Dictionary<ResearchItem, int>();
        int columns = 1, rows = 1, boxes = 0;
        foreach (ResearchItem item in inTree)
        {
            if (item == null) continue;
            columns = Mathf.Max(columns, item.Branch + 1);
            rows = Mathf.Max(rows, Depth(item, depth, 0) + 1);
        }
        foreach (ResearchItem item in inTree)
        {
            if (item == null || boxed.Contains(item)) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(boxPrefab, screen.Content);
            Undo.RegisterCreatedObjectUndo(go, "Add research boxes");
            go.name = item.Title;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(Margin + (item.Branch + 0.5f) * ColumnWidth - 45f,
                                              Margin + (depth[item] + 0.5f) * RowHeight + 20f);
            var box = go.GetComponent<ResearchBox>();
            box.Item = item;
            box.Title.text = item.Title;
            if (item.Illustration != null) box.Illustration.sprite = item.Illustration;
            boxes++;
        }
        // Boxes of the items just brought up to date go to their new column and row.
        int moved = 0;
        foreach (ResearchBox b in existing)
        {
            if (!updated.Contains(b.Item) || !depth.ContainsKey(b.Item)) continue;
            var rt = (RectTransform)b.transform;
            Undo.RecordObject(rt, "Move research boxes");
            rt.anchoredPosition = new Vector2(Margin + (b.Item.Branch + 0.5f) * ColumnWidth - 45f,
                                              Margin + (depth[b.Item] + 0.5f) * RowHeight + 20f);
            if (b.Illustration != null && b.Item.Illustration != null)
            {
                Undo.RecordObject(b.Illustration, "Move research boxes");
                b.Illustration.sprite = b.Item.Illustration;
            }
            moved++;
        }
        if (moved > 0) made.Add($"{moved} research boxes moved to their new place");
        if (boxes == 0 && moved == 0) return;
        Vector2 size = new Vector2(columns * ColumnWidth + Margin * 2f, rows * RowHeight + Margin * 2f);
        Undo.RecordObject(screen.Content, "Add research boxes");
        screen.Content.sizeDelta = Vector2.Max(screen.Content.sizeDelta, size);
        EditorSceneManager.MarkSceneDirty(screen.gameObject.scene);
        made.Add($"{boxes} research boxes (protest upgrades are in the columns on the right)");
    }

    private static int Depth(ResearchItem item, Dictionary<ResearchItem, int> known, int guard)
    {
        if (known.TryGetValue(item, out int d)) return d;
        d = 0;
        if (guard < 50 && item.Prerequisites != null)
            foreach (ResearchItem p in item.Prerequisites)
                if (p != null) d = Mathf.Max(d, Depth(p, known, guard + 1) + 1);
        known[item] = d;
        return d;
    }

    // A copy of the Hack button, called Research, next to the other footer buttons. When four don't fit side
    // by side, they're spread evenly and made a little smaller.
    private static Button MakeFooterButton(List<string> made)
    {
        RectTransform hack = Find("CodeUpgradeScreenButton");
        if (hack == null)
        {
            Debug.LogWarning("Research tree: no CodeUpgradeScreenButton to copy, so there's no Research button. Put a button in the Research Screen's Footer Button slot.");
            return null;
        }
        RectTransform existing = Find("ResearchScreenButton");
        if (existing != null) return existing.GetComponent<Button>();
        GameObject copy = Object.Instantiate(hack.gameObject, hack.parent, false);
        Undo.RegisterCreatedObjectUndo(copy, "Make research tree");
        copy.name = "ResearchScreenButton";
        var animator = copy.GetComponent<Animator>();
        if (animator != null) Object.DestroyImmediate(animator);
        var button = copy.GetComponent<Button>();
        if (button == null) button = copy.AddComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        TextMeshProUGUI label = copy.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label != null) label.text = "Research";

        var row = new List<RectTransform>();
        foreach (Transform child in hack.parent)
            if (child is RectTransform rt && rt.GetComponent<Button>() != null && child.name.Trim().EndsWith("ScreenButton") &&
                Mathf.Abs(rt.anchoredPosition.y - hack.anchoredPosition.y) < 1f && child.gameObject != copy)
                row.Add(rt);
        row.Sort((a, b) => a.anchoredPosition.x.CompareTo(b.anchoredPosition.x));
        row.Add((RectTransform)copy.transform);
        var canvas = hack.GetComponentInParent<Canvas>().rootCanvas;
        float width = ((RectTransform)canvas.transform).rect.width;
        float slot = width / row.Count;
        float buttonWidth = hack.rect.width * Mathf.Abs(hack.localScale.x);
        float scale = buttonWidth > slot - 16f ? (slot - 16f) / buttonWidth : 1f;
        for (int i = 0; i < row.Count; i++)
        {
            Undo.RecordObject(row[i], "Make research tree");
            Vector3 s = row[i].localScale;
            if (scale < 1f) row[i].localScale = new Vector3(s.x * scale, s.y * scale, s.z);
            Vector2 at = row[i].anchoredPosition;
            // The parent may sit anywhere: place the buttons evenly across the screen in the canvas's terms.
            Vector3 world = canvas.transform.TransformPoint(new Vector3(-width * 0.5f + slot * (i + 0.5f), 0f, 0f));
            Vector3 local = row[i].parent.InverseTransformPoint(world);
            row[i].anchoredPosition = new Vector2(local.x - (row[i].anchorMin.x - 0.5f) * ((RectTransform)row[i].parent).rect.width, at.y);
            EditorUtility.SetDirty(row[i]);
        }
        made.Add("a Research button in the footer");
        return button;
    }

    private static RectTransform Find(string name)
    {
        foreach (RectTransform rt in Object.FindObjectsOfType<RectTransform>(true))
            if (rt.name.Trim() == name && rt.gameObject.scene.IsValid()) return rt;
        return null;
    }

    #endregion

    #region Helpers

    private static Sprite Shape(string name, Sprite shape) => SceneObjectsPlacer.ShapeFile(name, shape);

    private static Image AddImage(RectTransform parent, string name, Sprite sprite, Color color, Vector2 anchorMin, Vector2 anchorMax)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        return image;
    }

    private static TextMeshProUGUI AddText(RectTransform parent, string name, TMP_FontAsset font, float size, string text)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Stretch(rt);
        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Center;
        t.color = Color.white;
        t.raycastTarget = false;
        t.text = text;
        return t;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    // Across the top, `top` units down, `height` tall.
    private static void Top(RectTransform rt, float top, float height)
    {
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(1f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.sizeDelta = new Vector2(-40f, height);
        rt.anchoredPosition = new Vector2(0f, -top);
    }

    private static TMP_FontAsset FindFont()
    {
        foreach (string guid in AssetDatabase.FindAssets("PressStart2P t:TMP_FontAsset"))
        {
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (font != null) return font;
        }
        return TMP_Settings.defaultFontAsset;
    }

    #endregion
}
