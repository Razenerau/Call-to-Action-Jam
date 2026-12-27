using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The research tree screen, opened with the Research button in the footer (see "Research Tree" in the planner
// doc). The header shows the total data mined. The tree grows upward like a battle pass: the first items are
// at the bottom. Tapping a box shows what it does at the bottom of the screen, with a button to research it.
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
        Refresh();
        // Start at the bottom, where the tree begins, or at a protest upgrade that can be bought now (they're in
        // the columns on the right, easy to miss on a phone).
        if (Scroll != null)
        {
            Scroll.verticalNormalizedPosition = 0f;
            Scroll.horizontalNormalizedPosition = 0f;
            ResearchBox buy = CheapestToBuy(tree);
            if (buy != null) ScrollTo(buy);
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
            Header.text = $"DATA MINED\n{Adding.FormatBytesTitle(game.TotalResourceCount)}";
            if (HasKillItems(tree)) Header.text += $"\n<size=55%><voffset=-0.35em>{tree.KillsToSpend} protesters killed to spend</voffset></size>";
        }
        if (Status != null)
            Status.text = tree.Active != null
                ? $"Researching {tree.Active.Title}: {Mathf.FloorToInt(tree.Fraction(tree.Active) * 100f)}%"
                : "Tap a box to choose what to research";
        foreach (ResearchBox box in _boxes) box.Refresh(tree);
        foreach (var (line, from, to) in _lines)
            if (line != null) line.color = tree.IsDone(from) && tree.IsDone(to) ? LineDoneColor : LineColor;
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
                : $"\nData to mine: {Adding.FormatBytes(item.DataNeeded, false)}";
            InfoText.text = (revealed ? item.Description : "Research what comes before it to find out.") + data + bonus + needs;
        }
        if (InfoButton != null)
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
        bool can = tree.CanResearch(_selected.Item) && tree.Active != _selected.Item && tree.CanAfford(_selected.Item);
        tree.Choose(_selected.Item);
        if (can) SoundManager.PlayClip(ResearchSelectedSound, ResearchSelectedVolume, 1f, "Research");
        Refresh();
    }

    #endregion

    #region Lines

    // A line from each box to the boxes of its prerequisites, drawn behind the boxes.
    public void BuildLines()
    {
        if (Lines == null) return;
        for (int i = Lines.childCount - 1; i >= 0; i--) Destroy(Lines.GetChild(i).gameObject);
        _lines.Clear();
        var byItem = new Dictionary<ResearchItem, ResearchBox>();
        foreach (ResearchBox box in _boxes) if (box.Item != null) byItem[box.Item] = box;
        foreach (ResearchBox box in _boxes)
        {
            if (box.Item == null) continue;
            foreach (ResearchItem p in box.Item.Prerequisites)
            {
                if (p == null || !byItem.TryGetValue(p, out ResearchBox from)) continue;
                Vector2 a = Lines.InverseTransformPoint(from.transform.position);
                Vector2 b = Lines.InverseTransformPoint(box.transform.position);
                var go = new GameObject($"Line {p.Title} > {box.Item.Title}", typeof(RectTransform), typeof(Image));
                var rt = (RectTransform)go.transform;
                rt.SetParent(Lines, false);
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                Vector2 d = b - a;
                rt.sizeDelta = new Vector2(d.magnitude, LineWidth);
                rt.anchoredPosition = (a + b) * 0.5f - Lines.rect.center;
                rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                var image = go.GetComponent<Image>();
                image.raycastTarget = false;
                image.color = LineColor;
                _lines.Add((image, p, box.Item));
            }
        }
    }

    #endregion
}
