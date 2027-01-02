using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The research tree screen, opened with the Research button in the footer (see "Research Tree" in the planner
// doc). The header shows the total data mined. The tree grows upward like a battle pass: the first items are
// at the bottom. Its chapters are rings: the boxes with the same Ring (on the research items) are joined by a
// circle, with the ring's name and how many are done in the middle; data research on the left, protest upgrades
// (paid with kills) on the right. Tapping a box shows what it does at the bottom of the screen, with a button to research it.
// Made in the scene by AI Takeover > Make research tree; everything here can be changed in the Inspector.
public class ResearchScreen : MonoBehaviour
{
    public static ResearchScreen Instance { get; private set; }

    [Header("Parts")]
    [Tooltip("The screen itself (switched on while it's open).")]
    public GameObject Panel;
    public TextMeshProUGUI Header;
    [Tooltip("What's being researched now.")]
    public TextMeshProUGUI Status;
    public ScrollRect Scroll;
    [Tooltip("Holds the boxes (and the lines between them).")]
    public RectTransform Content;
    [Tooltip("The lines between boxes are made here when the game starts, from where the boxes are.")]
    public RectTransform Lines;

    [Header("Info at the bottom")]
    public GameObject Info;
    public TextMeshProUGUI InfoTitle;
    public TextMeshProUGUI InfoText;
    public Button InfoButton;
    public TextMeshProUGUI InfoButtonText;

    [Header("Footer button")]
    [Tooltip("The Research button in the footer. Hidden until the tree opens (Phishing level 3).")]
    public Button FooterButton;
    [Tooltip("It grows and shrinks, like Hack and Automate, while nothing is being researched and something could be.")]
    public bool PulseWhenIdle = true;

    [Tooltip("The Research screen opens by itself, at the first item, when research unlocks in a new game.")]
    public bool OpenWhenUnlocked = true;

    [Header("Lines between boxes")]
    public float LineWidth = 8f;
    public Color LineColor = new Color(1f, 1f, 1f, 0.18f);
    public Color LineDoneColor = new Color(0.25f, 0.8f, 0.4f, 0.9f);

    [Header("Rings (the tree's chapters)")]
    [Tooltip("Join the boxes of each ring (Ring on the research items) with a circle, with its name and progress in " +
             "the middle. A piece of the circle turns green when the boxes at both its ends are done.")]
    public bool DrawRings = true;
    [Tooltip("Short straight pieces a whole circle is drawn with (more: rounder).")]
    public int RingSegments = 72;
    public float RingLabelSize = 34f;
    public Color RingLabelColor = new Color(1f, 1f, 1f, 0.8f);
    public Color RingDoneLabelColor = new Color(0.35f, 0.95f, 0.5f, 1f);
    [Tooltip("Under a ring's name once all its boxes are done.")]
    public string RingCompleteText = "COMPLETE";
    [Tooltip("Width of a ring's name, as a share of the ring's width (small enough to stay clear of the boxes).")]
    public float RingLabelWidth = 0.75f;

    [Header("Room for the footer")]
    [Tooltip("On tall phones the footer buttons sit higher up: the info at the bottom (and the tree above it) moves up " +
             "so they never cover the RESEARCH button or the text.")]
    public bool KeepAboveFooter = true;
    [Tooltip("Space between the top of the footer buttons and the info.")]
    public float FooterGap = 16f;

    public bool IsOpen => Panel != null && Panel.activeSelf;

    [Header("Sounds")]
    public AudioClip ResearchSelectedSound;
    public float ResearchSelectedVolume = 1f;
    [Tooltip("Shown while the tree can't be closed (after a research is complete) until the next item is chosen.")]
    public string ChooseNextText = "Choose your next research";

    // After a research is complete: the tree stays open until the next item is chosen.
    private bool _mustChoose;
    private System.Action _onChosen;
    public bool MustChoose => _mustChoose;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (SoundManager.FillClip(ref ResearchSelectedSound, "Assets/SFX/Research/Research Selected.mp3")) SoundManager.MarkChanged(this);
    }
#endif

    private readonly List<ResearchBox> _boxes = new List<ResearchBox>();
    private readonly List<(Image line, ResearchItem from, ResearchItem to)> _lines = new List<(Image, ResearchItem, ResearchItem)>();
    private class RingLabel { public string Name; public TextMeshProUGUI Text; public List<ResearchItem> Items; public bool Done; public bool Seen; }
    private readonly List<RingLabel> _rings = new List<RingLabel>();
    private ResearchBox _selected;
    private Vector3 _footerScale;
    private bool _footerPulsing;

    private void Awake()
    {
        Instance = this;
        if (Panel != null) Panel.SetActive(false);
        if (Content != null) _boxes.AddRange(Content.GetComponentsInChildren<ResearchBox>(true));
        foreach (ResearchBox box in _boxes)
        {
            ResearchBox b = box;
            if (b.Button != null) b.Button.onClick.AddListener(() => Select(b));
        }
        if (FooterButton != null) FooterButton.onClick.AddListener(Toggle);
        if (InfoButton != null) InfoButton.onClick.AddListener(ResearchSelected);
        if (Info != null) Info.SetActive(false);
    }

    private void Start()
    {
        BuildLines();
        if (FooterButton != null) FooterButtonLook.On(FooterButton);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    #region Opening and closing

    // Where the info and the tree were put in the scene, before moving up for the footer.
    private bool _placesRead;
    private float _infoY, _scrollBottom;
    private Vector2 _lastScreen;

    // The info at the bottom (and the tree's bottom edge) move up when the footer buttons reach into them.
    private void FitAboveFooter()
    {
        if (!KeepAboveFooter || Info == null || FooterButton == null) return;
        var info = Info.transform as RectTransform;
        var view = Scroll != null ? Scroll.transform as RectTransform : null;
        if (info == null || info.parent == null) return;
        if (!_placesRead)
        {
            _placesRead = true;
            _infoY = info.anchoredPosition.y;
            _scrollBottom = view != null ? view.offsetMin.y : 0f;
        }
        _lastScreen = new Vector2(Screen.width, Screen.height);
        Canvas.ForceUpdateCanvases();
        var parent = (RectTransform)info.parent;
        // The top of the footer buttons (the Research button and the ones next to it), in the info's parent.
        float top = float.MinValue;
        Transform row = FooterButton.transform.parent;
        var corners = new Vector3[4];
        for (int i = 0; row != null && i < row.childCount; i++)
        {
            var b = row.GetChild(i) as RectTransform;
            if (b == null || !b.gameObject.activeInHierarchy || b.GetComponent<Button>() == null) continue;
            b.GetWorldCorners(corners);
            top = Mathf.Max(top, parent.InverseTransformPoint(corners[1]).y);
        }
        if (top == float.MinValue) return;
        // The info's bottom edge, measured from the bottom of its parent.
        float footerTop = top - parent.rect.yMin;
        float lift = Mathf.Max(0f, footerTop + FooterGap - (_infoY - info.pivot.y * info.rect.height));
        info.anchoredPosition = new Vector2(info.anchoredPosition.x, _infoY + lift);
        if (view != null) view.offsetMin = new Vector2(view.offsetMin.x, _scrollBottom + lift);
    }

    public void Toggle()
    {
        if (IsOpen) Close(); else Open();
    }

    public void Open()
    {
        ResearchTree tree = ResearchTree.Instance;
        if (Panel == null || tree == null || !tree.Unlocked || !SceneTimer.timerIsRunning) return;
        GameManager game = GameManager.instance;
        if (game != null)
        {
            game.CloseUpgradeScreens();
            if (game.MainGameCanvas != null) game.MainGameCanvas.SetActive(false);
        }
        if (CityManager.Instance != null && CityManager.Instance.IsOpen) CityManager.Instance.View.Close();
        Panel.SetActive(true);
        FitAboveFooter();
        Refresh();
        // Start where the player is up to: a protest upgrade that can be bought now, else the research being
        // mined, else the lowest one that can be chosen (the bottom of the tree in a new game).
        if (Scroll != null)
        {
            Scroll.verticalNormalizedPosition = 0f;
            Scroll.horizontalNormalizedPosition = 0f;
            ResearchBox to = CheapestToBuy(tree);
            if (to == null && tree.Active != null) to = BoxOf(tree.Active);
            if (to == null) to = LowestToMine(tree);
            if (to != null) ScrollTo(to);
        }
    }

    // Research just unlocked (a new game): open at the first item that can be researched, selected.
    private void OpenAtFirst(ResearchTree tree)
    {
        Open();
        if (!IsOpen) return;
        ResearchBox first = null;
        foreach (ResearchBox box in _boxes)
            if (box.Item != null && !box.Item.PaidWithKills && tree.CanResearch(box.Item)) { first = box; break; }
        if (first != null) ScrollTo(first);
    }

    // Not over a captcha, a protest round or the research-done window.
    private static bool CanOpenByItself()
    {
        if (!SceneTimer.timerIsRunning || Time.timeScale <= 0f || ResearchCompleteWindow.Showing) return false;
        if (CaptchaManager.Instance != null && CaptchaManager.Instance.IsOpen) return false;
        return !ProtestRound.Busy;
    }

    private ResearchBox BoxOf(ResearchItem item)
    {
        foreach (ResearchBox box in _boxes) if (box.Item == item) return box;
        return null;
    }

    // The data research that can be chosen now nearest the bottom of the tree (where the player is up to).
    private ResearchBox LowestToMine(ResearchTree tree)
    {
        ResearchBox best = null;
        foreach (ResearchBox box in _boxes)
            if (box.Item != null && !box.Item.PaidWithKills && tree.CanMine(box.Item) &&
                (best == null || box.transform.position.y < best.transform.position.y))
                best = box;
        return best;
    }

    private ResearchBox CheapestToBuy(ResearchTree tree)
    {
        ResearchBox best = null;
        foreach (ResearchBox box in _boxes)
            if (box.Item != null && tree.CanBuyWithKills(box.Item) && (best == null || box.Item.KillsNeeded < best.Item.KillsNeeded))
                best = box;
        return best;
    }

    // Scrolls the tree so the box is in the middle of the view.
    private void ScrollTo(ResearchBox box)
    {
        if (Scroll == null || Content == null || box == null) return;
        Canvas.ForceUpdateCanvases();
        RectTransform view = Scroll.viewport != null ? Scroll.viewport : (RectTransform)Scroll.transform;
        Vector2 at = (Vector2)Content.InverseTransformPoint(box.transform.position) - Content.rect.min;
        Vector2 room = Content.rect.size - view.rect.size;
        if (room.x > 0f) Scroll.horizontalNormalizedPosition = Mathf.Clamp01((at.x - view.rect.width * 0.5f) / room.x);
        if (room.y > 0f) Scroll.verticalNormalizedPosition = Mathf.Clamp01((at.y - view.rect.height * 0.5f) / room.y);
        Select(box);
    }

    // Opens the tree, which can't be closed until an item is chosen; then `chosen` runs.
    public void OpenToChoose(System.Action chosen)
    {
        _mustChoose = true;
        _onChosen = chosen;
        Open();
        if (!IsOpen) ChoiceMade();
    }

    private void ChoiceMade()
    {
        _mustChoose = false;
        System.Action done = _onChosen;
        _onChosen = null;
        done?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        if (_mustChoose)
        {
            if (ResearchCompleteWindow.SomethingToResearch())
            {
                if (Status != null) Status.text = ChooseNextText;
                return;
            }
            ChoiceMade();
        }
        Panel.SetActive(false);
        GameManager game = GameManager.instance;
        if (game != null && game.MainGameCanvas != null && !game.UpgradeScreenOpen) game.MainGameCanvas.SetActive(true);
    }

    // Another screen opened (Hack, Automate or the city): just get out of the way.
    // The clicker screen comes back unless an upgrade screen is taking its place.
    public void Hide() => Close();

    #endregion

    private void Update()
    {
        ResearchTree tree = ResearchTree.Instance;
        UpdateFooterButton(tree);
        if (IsOpen && _lastScreen != new Vector2(Screen.width, Screen.height)) FitAboveFooter();
        if (tree != null && tree.JustUnlocked && OpenWhenUnlocked && CanOpenByItself())
        {
            tree.JustUnlocked = false;
            OpenAtFirst(tree);
        }
        if (!IsOpen || tree == null) return;
        GameManager game = GameManager.instance;
        if (_mustChoose)
        {
            if (tree.Active != null || !ResearchCompleteWindow.SomethingToResearch()) ChoiceMade();
            else
            {
                // No leaving for another screen before choosing: it's closed again and the tree stays.
                if (game != null && game.UpgradeScreenOpen)
                {
                    game.CloseUpgradeScreens();
                    if (game.MainGameCanvas != null) game.MainGameCanvas.SetActive(false);
                }
                if (CityManager.Instance != null && CityManager.Instance.IsOpen) CityManager.Instance.View.Close();
                Refresh();
                if (Status != null) Status.text = ChooseNextText;
                return;
            }
        }
        if ((game != null && game.UpgradeScreenOpen) || (CityManager.Instance != null && CityManager.Instance.IsOpen))
        {
            Hide();
            return;
        }
        Refresh();
    }

    private void UpdateFooterButton(ResearchTree tree)
    {
        if (FooterButton == null) return;
        bool show = tree != null && tree.Unlocked;
        if (FooterButton.gameObject.activeSelf != show) FooterButton.gameObject.SetActive(show);
        if (!show) return;
        FooterButtonLook.On(FooterButton).SetReturning(IsOpen);
        bool idle = false;
        if (PulseWhenIdle && !IsOpen)
            foreach (ResearchItem item in tree.Items)
                if ((tree.Active == null && tree.CanMine(item)) || tree.CanBuyWithKills(item)) { idle = true; break; }
        if (GameManager.instance != null)
            GameManager.instance.PulseButton((RectTransform)FooterButton.transform, idle, ref _footerScale, ref _footerPulsing);
    }

    private void Refresh()
    {
        ResearchTree tree = ResearchTree.Instance;
        GameManager game = GameManager.instance;
        if (Header != null && game != null)
        {
            Header.text = $"DATA MINED\n{Adding.FormatBytesTitleShort(game.TotalResourceCount)}";
            if (HasKillItems(tree)) Header.text += $"\n<size=55%><voffset=-0.35em>{tree.KillsToSpend} protesters killed to spend</voffset></size>";
        }
        if (Status != null)
            Status.text = tree.Active != null
                ? $"Researching {tree.Active.Title}: {Mathf.FloorToInt(tree.Fraction(tree.Active) * 100f)}%"
                : "Tap a box to choose what to research";
        foreach (ResearchBox box in _boxes) box.Refresh(tree);
        foreach (var (line, from, to) in _lines)
            if (line != null) line.color = tree.IsDone(from) && tree.IsDone(to) ? LineDoneColor : LineColor;
        RefreshRings(tree);
        if (_selected != null) ShowInfo(_selected);
    }

    // Any item bought with kills that the player can see.
    private static bool HasKillItems(ResearchTree tree)
    {
        if (tree.KillsEarned > 0) return true;
        foreach (ResearchItem item in tree.Items)
            if (item != null && item.PaidWithKills && tree.IsRevealed(item)) return true;
        return false;
    }

    #region Info and choosing

    private void Select(ResearchBox box)
    {
        _selected = box;
        ShowInfo(box);
    }

    private void ShowInfo(ResearchBox box)
    {
        ResearchTree tree = ResearchTree.Instance;
        if (Info == null || tree == null || box == null || box.Item == null) return;
        ResearchItem item = box.Item;
        bool revealed = tree.IsDone(item) || tree.IsRevealed(item);
        Info.SetActive(true);
        if (InfoTitle != null) InfoTitle.text = revealed ? item.Title : box.HiddenTitle;
        if (InfoText != null)
        {
            string needs = "";
            if (!tree.PrerequisitesDone(item))
            {
                var names = new List<string>();
                foreach (ResearchItem p in item.Prerequisites)
                    if (p != null && !tree.IsDone(p)) names.Add(tree.IsRevealed(p) ? p.Title : box.HiddenTitle);
                needs = "\nNeeds: " + string.Join(", ", names);
            }
            int pigeons = item.Pigeons + tree.BonusPigeons(item);
            string bonus = pigeons > 0 && revealed ? $"\nBonus: {pigeons} pigeon{(pigeons == 1 ? "" : "s")}" : "";
            string data = !revealed ? "" : item.PaidWithKills
                ? $"\nCosts {item.KillsNeeded} protesters killed (you have {tree.KillsToSpend})"
                : $"\nData to mine: {Adding.FormatBytesShort(item.DataNeeded, false)}";
            InfoText.text = (revealed ? item.ShownDescription : "Research what comes before it to find out.") + data + bonus + needs;
        }
        if (InfoButton != null && item.Effect == ResearchEffect.GameTakeover && tree.IsDone(item))
        {
            // The game is won: the button opens the ending screen again (the next prestige starts from there).
            InfoButton.interactable = GamePrestige.Instance != null;
            if (InfoButtonText != null) InfoButtonText.text = GamePrestige.Instance != null ? GamePrestige.Instance.ReopenButtonText : "DONE";
        }
        else if (InfoButton != null)
        {
            bool can = tree.CanResearch(item) && tree.Active != item;
            bool afford = tree.CanAfford(item);
            InfoButton.interactable = can && afford;
            if (InfoButtonText != null)
                InfoButtonText.text = tree.IsDone(item) ? "DONE" : tree.Active == item ? "RESEARCHING" : !can ? "LOCKED" :
                    !afford ? $"{item.KillsNeeded - tree.KillsToSpend} MORE KILLS" : "RESEARCH";
        }
    }

    private void ResearchSelected()
    {
        ResearchTree tree = ResearchTree.Instance;
        if (_selected == null || tree == null) return;
        if (_selected.Item != null && _selected.Item.Effect == ResearchEffect.GameTakeover && tree.IsDone(_selected.Item))
        {
            if (GamePrestige.Instance != null) GamePrestige.Instance.ShowEnding();
            return;
        }
        bool can = tree.CanResearch(_selected.Item) && tree.Active != _selected.Item && tree.CanAfford(_selected.Item);
        tree.Choose(_selected.Item);
        if (can) SoundManager.PlayClip(ResearchSelectedSound, ResearchSelectedVolume, 1f, "Research");
        Refresh();
    }

    #endregion

    #region Lines

    // A line from each box to the boxes of its prerequisites, drawn behind the boxes, and the rings: a circle
    // through the boxes of each ring (the pieces between two boxes next to each other on it take the place of a
    // straight line between them).
    public void BuildLines()
    {
        if (Lines == null) return;
        for (int i = Lines.childCount - 1; i >= 0; i--) Destroy(Lines.GetChild(i).gameObject);
        _lines.Clear();
        _rings.Clear();
        var byItem = new Dictionary<ResearchItem, ResearchBox>();
        foreach (ResearchBox box in _boxes) if (box.Item != null) byItem[box.Item] = box;
        var onRing = DrawRings ? BuildRings() : new HashSet<(ResearchItem, ResearchItem)>();
        foreach (ResearchBox box in _boxes)
        {
            if (box.Item == null) continue;
            foreach (ResearchItem p in box.Item.Prerequisites)
            {
                if (p == null || !byItem.TryGetValue(p, out ResearchBox from)) continue;
                if (onRing.Contains((p, box.Item)) || onRing.Contains((box.Item, p))) continue;
                Vector2 a = Lines.InverseTransformPoint(from.transform.position);
                Vector2 b = Lines.InverseTransformPoint(box.transform.position);
                AddLine($"Line {p.Title} > {box.Item.Title}", a, b, p, box.Item);
            }
        }
    }

    private void AddLine(string name, Vector2 a, Vector2 b, ResearchItem from, ResearchItem to)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(Lines, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        Vector2 d = b - a;
        // A little longer than the gap, so the pieces of a circle meet without cracks.
        rt.sizeDelta = new Vector2(d.magnitude + LineWidth * 0.5f, LineWidth);
        rt.anchoredPosition = (a + b) * 0.5f - Lines.rect.center;
        rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = LineColor;
        _lines.Add((image, from, to));
    }

    // The circles and their labels. Returns the pairs of boxes next to each other on a ring.
    private HashSet<(ResearchItem, ResearchItem)> BuildRings()
    {
        var pairs = new HashSet<(ResearchItem, ResearchItem)>();
        var groups = new Dictionary<string, List<(ResearchItem item, Vector2 at)>>();
        var order = new List<string>();
        foreach (ResearchBox box in _boxes)
        {
            if (box.Item == null || string.IsNullOrWhiteSpace(box.Item.Ring)) continue;
            string name = box.Item.Ring.Trim();
            if (!groups.TryGetValue(name, out var list)) { groups[name] = list = new List<(ResearchItem, Vector2)>(); order.Add(name); }
            list.Add((box.Item, (Vector2)Lines.InverseTransformPoint(box.transform.position)));
        }
        TMP_FontAsset font = Header != null ? Header.font : null;
        foreach (string name in order)
        {
            var list = groups[name];
            if (list.Count < 2) continue;
            // The oval through the ring's boxes (a circle when they're on one).
            var points = new List<Vector2>();
            foreach (var e in list) points.Add(e.at);
            FitOval(points, out Vector2 center, out Vector2 radius);
            list.Sort((x, y) => OvalAngle(x.at - center, radius).CompareTo(OvalAngle(y.at - center, radius)));
            for (int i = 0; i < list.Count; i++)
            {
                var a = list[i];
                var b = list[(i + 1) % list.Count];
                float from = OvalAngle(a.at - center, radius), to = OvalAngle(b.at - center, radius);
                if (to <= from) to += Mathf.PI * 2f;
                int pieces = Mathf.Max(2, Mathf.RoundToInt(Mathf.Max(8, RingSegments) * (to - from) / (Mathf.PI * 2f)));
                Vector2 last = center + Vector2.Scale(radius, new Vector2(Mathf.Cos(from), Mathf.Sin(from)));
                for (int s = 1; s <= pieces; s++)
                {
                    float angle = Mathf.Lerp(from, to, s / (float)pieces);
                    Vector2 next = center + Vector2.Scale(radius, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                    AddLine($"Ring {name} {a.item.Title} > {b.item.Title}", last, next, a.item, b.item);
                    last = next;
                }
                pairs.Add((a.item, b.item));
            }
            var go = new GameObject($"Ring {name}", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rt = (RectTransform)go.transform;
            rt.SetParent(Lines, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            // Narrow enough to stay clear of the boxes on the sides and their pigeon badges.
            rt.sizeDelta = new Vector2(Mathf.Max(200f, radius.x * RingLabelWidth), RingLabelSize * 3f);
            rt.anchoredPosition = center - Lines.rect.center;
            var text = go.GetComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = RingLabelSize;
            text.enableAutoSizing = true;
            text.fontSizeMin = RingLabelSize * 0.5f;
            text.fontSizeMax = RingLabelSize;
            text.alignment = TextAlignmentOptions.Center;
            text.fontStyle = FontStyles.Bold;
            text.raycastTarget = false;
            var items = new List<ResearchItem>();
            foreach (var e in list) items.Add(e.item);
            _rings.Add(new RingLabel { Name = name, Text = text, Items = items });
        }
        return pairs;
    }

    private static float OvalAngle(Vector2 v, Vector2 radius) =>
        Mathf.Atan2(v.y / Mathf.Max(1f, radius.y), v.x / Mathf.Max(1f, radius.x));

    // The circle through the points (least squares), or, when they aren't on one, the upright oval through them.
    // Falls back to the circle around their middle.
    private static void FitOval(List<Vector2> points, out Vector2 center, out Vector2 radius)
    {
        Vector2 mean = Vector2.zero;
        foreach (Vector2 p in points) mean += p;
        mean /= Mathf.Max(1, points.Count);
        float r = 0f;
        foreach (Vector2 p in points) r += (p - mean).magnitude;
        r = Mathf.Max(1f, r / Mathf.Max(1, points.Count));
        center = mean;
        radius = new Vector2(r, r);
        if (points.Count < 3) return;
        // Worked out in units of the rough radius, around the middle (numbers near 1).
        var xs = new List<(double x, double y)>();
        foreach (Vector2 p in points) xs.Add(((p.x - mean.x) / r, (p.y - mean.y) / r));

        // Circle: x² + y² + c x + d y + e = 0.
        double[] circle = LeastSquares(xs, q => new[] { q.x, q.y, 1.0 }, q => -(q.x * q.x + q.y * q.y));
        if (circle != null)
        {
            double cx = -circle[0] / 2, cy = -circle[1] / 2, k = cx * cx + cy * cy - circle[2];
            if (k > 0)
            {
                double cr = System.Math.Sqrt(k), worst = 0;
                foreach (var q in xs) worst = System.Math.Max(worst, System.Math.Abs(System.Math.Sqrt((q.x - cx) * (q.x - cx) + (q.y - cy) * (q.y - cy)) - cr));
                if (worst < 0.02 * cr || points.Count < 5)
                {
                    center = mean + new Vector2((float)cx, (float)cy) * r;
                    radius = Vector2.one * (float)cr * r;
                    return;
                }
            }
        }
        // Oval: a x² + b y² + c x + d y = 1.
        double[] oval = LeastSquares(xs, q => new[] { q.x * q.x, q.y * q.y, q.x, q.y }, q => 1.0);
        if (oval == null || oval[0] <= 1e-6 || oval[1] <= 1e-6) return;
        double x0 = -oval[2] / (2 * oval[0]), y0 = -oval[3] / (2 * oval[1]);
        double k2 = 1 + oval[0] * x0 * x0 + oval[1] * y0 * y0;
        if (k2 <= 0) return;
        double rx = System.Math.Sqrt(k2 / oval[0]), ry = System.Math.Sqrt(k2 / oval[1]);
        if (double.IsNaN(rx) || double.IsNaN(ry) || rx > 20 || ry > 20) return;
        center = mean + new Vector2((float)x0, (float)y0) * r;
        radius = new Vector2((float)rx, (float)ry) * r;
    }

    // Solves the least squares problem row(q) . s = value(q) over the points (null when it can't be solved).
    private static double[] LeastSquares(List<(double x, double y)> points, System.Func<(double x, double y), double[]> row,
                                         System.Func<(double x, double y), double> value)
    {
        int n = row(points[0]).Length;
        var m = new double[n, n + 1];
        foreach (var q in points)
        {
            double[] v = row(q);
            double t = value(q);
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++) m[i, j] += v[i] * v[j];
                m[i, n] += v[i] * t;
            }
        }
        for (int c = 0; c < n; c++)
        {
            int best = c;
            for (int k = c + 1; k < n; k++) if (System.Math.Abs(m[k, c]) > System.Math.Abs(m[best, c])) best = k;
            if (System.Math.Abs(m[best, c]) < 1e-9) return null;
            for (int j = 0; j <= n; j++) { double t = m[c, j]; m[c, j] = m[best, j]; m[best, j] = t; }
            for (int k = 0; k < n; k++)
            {
                if (k == c) continue;
                double f = m[k, c] / m[c, c];
                for (int j = c; j <= n; j++) m[k, j] -= f * m[c, j];
            }
        }
        var s = new double[n];
        for (int i = 0; i < n; i++) s[i] = m[i, n] / m[i, i];
        return s;
    }

    // Each ring's name with how many of its boxes are done; a little pop when it's completed while watching.
    private void RefreshRings(ResearchTree tree)
    {
        foreach (RingLabel ring in _rings)
        {
            if (ring.Text == null) continue;
            int done = 0;
            foreach (ResearchItem item in ring.Items) if (tree.IsDone(item)) done++;
            bool complete = done == ring.Items.Count;
            string text = complete ? $"{ring.Name}\n<size=70%>{RingCompleteText}</size>" : $"{ring.Name}\n<size=70%>{done}/{ring.Items.Count}</size>";
            if (ring.Text.text != text) ring.Text.text = text;
            ring.Text.color = complete ? RingDoneLabelColor : RingLabelColor;
            if (complete && !ring.Done && ring.Seen)
            {
                ring.Text.transform.DOKill();
                ring.Text.transform.localScale = Vector3.one;
                ring.Text.transform.DOPunchScale(Vector3.one * 0.35f, 0.7f, 6).SetUpdate(true);
                SoundManager.PlayClip(ResearchSelectedSound, ResearchSelectedVolume, 1.25f, "Research");
            }
            ring.Done = complete;
            ring.Seen = true;
        }
    }

    #endregion
}
