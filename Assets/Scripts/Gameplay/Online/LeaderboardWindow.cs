using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The leaderboard, opened from the menu (LEADERBOARD). Five tabs: Monopolist (total data mined), Most merciless
// (humans killed), Fastest typing (right letters per minute), Longest streak and Highest multiplier (everything on
// one key multiplied together). The top places are listed; the player's own place is highlighted, at the bottom,
// even before joining. JOIN LEADERBOARD asks for a username (kept in this browser).
// It's made with the menu (AI Takeover > Place script-made objects in the scene puts it in the Menu, as
// "Leaderboard"), so every part can be moved and restyled in the Inspector. Rows are copies of "Row Template".
public class LeaderboardWindow : MonoBehaviour
{
    public static readonly string[] TabNames = { "MONOPOLIST", "MERCILESS", "FASTEST", "STREAK", "MULTIPLIER" };
    public static readonly string[] TabTitles =
    {
        "Monopolist: total data mined", "Most merciless: humans killed", "Fastest typing: right letters per minute",
        "Longest streak", "Highest data multiplier: all bonuses stacked"
    };

    public Color TabColor = new Color(0.25f, 0.25f, 0.3f);
    public Color SelectedTabColor = new Color(0.2f, 0.55f, 0.3f);
    public Color RowColor = new Color(1f, 1f, 1f, 0.05f);
    public Color MyRowColor = new Color(1f, 0.82f, 0.15f, 0.35f);

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private RectTransform _window;
    [SerializeField] private Button _close;
    [SerializeField] private Button[] _tabs = new Button[0];
    [SerializeField] private TextMeshProUGUI _subtitle, _status;
    [SerializeField] private RectTransform _list, _rowTemplate;
    [SerializeField] private Image _myRow;
    [SerializeField] private TextMeshProUGUI _myRank, _myName, _myValue;
    [SerializeField] private Button _joinButton;
    [SerializeField] private RectTransform _joinPanel;
    [SerializeField] private TMP_InputField _nameInput;
    [SerializeField] private Button _joinConfirm, _joinCancel;
    [SerializeField] private TextMeshProUGUI _joinMessage;

    private int _tab;
    private bool _wired, _busy;
    private int _request;
    private readonly List<GameObject> _rows = new List<GameObject>();
    private TMP_FontAsset _font;

    public bool IsOpen => gameObject.activeSelf;

    public void Open()
    {
        Wire();
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        if (_joinPanel != null) _joinPanel.gameObject.SetActive(false);
        // The best scores go first, so this player's place is up to date.
        OnlineGame online = OnlineGame.Instance;
        if (online != null) online.SendScores(() => { if (IsOpen) Show(_tab); });
        Show(_tab);
    }

    public void Close()
    {
        if (_joinPanel != null) _joinPanel.gameObject.SetActive(false);
        gameObject.SetActive(false);
    }

    private void Wire()
    {
        if (_wired) return;
        _wired = true;
        if (_close != null) _close.onClick.AddListener(Close);
        var backdrop = GetComponent<BackdropClick>();
        if (backdrop != null) backdrop.Clicked = Close;
        for (int i = 0; i < _tabs.Length; i++)
        {
            int tab = i;
            if (_tabs[i] != null) _tabs[i].onClick.AddListener(() => Show(tab));
        }
        if (_joinButton != null) _joinButton.onClick.AddListener(OpenJoin);
        if (_joinConfirm != null) _joinConfirm.onClick.AddListener(Join);
        if (_joinCancel != null) _joinCancel.onClick.AddListener(() => _joinPanel.gameObject.SetActive(false));
        if (_nameInput != null) _nameInput.onSubmit.AddListener(_ => Join());
        if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
    }

    private void Show(int tab)
    {
        _tab = Mathf.Clamp(tab, 0, OnlineGame.Boards.Length - 1);
        string board = OnlineGame.Boards[_tab];
        for (int i = 0; i < _tabs.Length; i++)
            if (_tabs[i] != null && _tabs[i].targetGraphic != null) _tabs[i].targetGraphic.color = i == _tab ? SelectedTabColor : TabColor;
        if (_subtitle != null) _subtitle.text = TabTitles[_tab];
        ShowMine(0);
        ClearRows();
        OnlineGame online = OnlineGame.Instance;
        if (online == null || !online.IsSetUp)
        {
            SetStatus("The leaderboard isn't set up yet.");
            return;
        }
        SetStatus("Loading...");
        int request = ++_request;
        online.GetBoard(board, result =>
        {
            if (request != _request || !IsOpen) return;   // another tab was picked meanwhile
            if (!result.ok)
            {
                SetStatus("Couldn't reach the leaderboard.\nTry again later.");
                return;
            }
            SetStatus(result.rows == null || result.rows.Length == 0 ? "Nobody has joined yet.\nBe the first!" : "");
            if (result.rows != null) foreach (OnlineGame.BoardRow row in result.rows) AddRow(row);
            ShowMine(result.myRank);
        });
    }

    // This player's place, at the bottom: highlighted, with JOIN LEADERBOARD before joining.
    private void ShowMine(int rank)
    {
        string board = OnlineGame.Boards[_tab];
        if (_myRow != null) _myRow.color = MyRowColor;
        if (_myRank != null) _myRank.text = rank > 0 ? $"#{rank}" : "-";
        if (_myName != null)
        {
            _myName.text = GameStats.Joined ? GameStats.PlayerName : "You";
            _myName.enableWordWrapping = false;   // one line: the text shrinks to fit instead
        }
        if (_myValue != null)
        {
            _myValue.text = GameStats.BoardText(board, GameStats.BoardValue(board));
            OneLine(_myValue);   // the row saved in the scene before this wrapped long amounts ("2.54 Terabytes")
        }
        if (_myRank != null) OneLine(_myRank);
        if (_joinButton != null)
        {
            _joinButton.gameObject.SetActive(!GameStats.Joined);
            foreach (TextMeshProUGUI label in _joinButton.GetComponentsInChildren<TextMeshProUGUI>(true)) OneLine(label);
        }
        if (GameStats.DevPanelWasUsed && _myName != null) _myName.text += " <size=70%>(dev panel, not sent)</size>";
    }

    private void AddRow(OnlineGame.BoardRow row)
    {
        if (_rowTemplate == null || _list == null) return;
        RectTransform copy = Instantiate(_rowTemplate, _list);
        copy.gameObject.SetActive(true);
        copy.name = $"Row {row.rank}";
        var background = copy.GetComponent<Image>();
        if (background != null) background.color = row.me ? MyRowColor : RowColor;
        foreach (TextMeshProUGUI text in copy.GetComponentsInChildren<TextMeshProUGUI>(true)) OneLine(text);
        SetChildText(copy, "Rank", $"#{row.rank}");
        SetChildText(copy, "Name", row.name);
        SetChildText(copy, "Value", string.IsNullOrEmpty(row.text) ? GameStats.BoardText(OnlineGame.Boards[_tab], row.value) : row.text);
        _rows.Add(copy.gameObject);
    }

    private static void SetChildText(Transform row, string child, string text)
    {
        Transform t = row.Find(child);
        if (t != null && t.TryGetComponent(out TextMeshProUGUI tmp)) tmp.text = text;
    }

    private void ClearRows()
    {
        foreach (GameObject row in _rows) if (row != null) Destroy(row);
        _rows.Clear();
    }

    private void SetStatus(string text)
    {
        if (_status == null) return;
        _status.text = text;
        _status.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    #region Joining

    private void OpenJoin()
    {
        if (_joinPanel == null) return;
        _joinPanel.gameObject.SetActive(true);
        _joinPanel.SetAsLastSibling();
        if (_joinMessage != null) _joinMessage.text = "Pick a username for the leaderboard.";
        if (_nameInput != null)
        {
            _nameInput.text = "";
            _nameInput.Select();
            _nameInput.ActivateInputField();
        }
    }

    // 3 to 16 letters, numbers, spaces, _ or -.
    public static string CleanName(string name)
    {
        if (name == null) return "";
        var clean = new System.Text.StringBuilder();
        foreach (char c in name.Trim())
            if (char.IsLetterOrDigit(c) || c == ' ' || c == '_' || c == '-') clean.Append(c);
        string result = System.Text.RegularExpressions.Regex.Replace(clean.ToString(), " +", " ").Trim();
        return result.Length > 16 ? result.Substring(0, 16) : result;
    }

    private void Join()
    {
        if (_busy || _nameInput == null) return;
        string name = CleanName(_nameInput.text);
        if (name.Length < 3)
        {
            Message("Use 3 to 16 letters, numbers, spaces, _ or -.");
            return;
        }
        OnlineGame online = OnlineGame.Instance;
        if (online == null || !online.IsSetUp)
        {
            Message("The leaderboard isn't set up yet.");
            return;
        }
        _busy = true;
        Message("Joining...");
        online.Join(name, result =>
        {
            _busy = false;
            if (!result.ok)
            {
                Message(result.error == "taken" ? "That name is taken. Try another one."
                      : result.error == "bad_name" ? "Use 3 to 16 letters, numbers, spaces, _ or -."
                      : "Couldn't reach the leaderboard. Try again later.");
                return;
            }
            _joinPanel.gameObject.SetActive(false);
            if (IsOpen) Show(_tab);
        });
    }

    private void Message(string text)
    {
        if (_joinMessage != null) _joinMessage.text = text;
    }

    #endregion

    #region Making it

    // Makes the window (closed) inside the menu. Used in the editor to put it in the scene, and when playing if
    // it isn't there.
    public static LeaderboardWindow Build(RectTransform menuRoot, TMP_FontAsset font)
    {
        RectTransform root = NewRect(menuRoot, "Leaderboard");
        Stretch(root);
        root.SetAsLastSibling();
        Image dim = root.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.75f);
        dim.raycastTarget = true;
        root.gameObject.AddComponent<BackdropClick>();
        var w = root.gameObject.AddComponent<LeaderboardWindow>();
        w._font = font;
        w.MakeParts(root);
        root.gameObject.SetActive(false);
        return w;
    }

    private void MakeParts(RectTransform root)
    {
        Image edge = PlaceholderShapes.AddImage(root, "Window Edge", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.18f), new Vector2(992f, 1572f), Vector2.zero);
        edge.raycastTarget = true;
        Image back = PlaceholderShapes.AddImage(root, "Window", PlaceholderShapes.Square, new Color(0.08f, 0.08f, 0.11f, 0.98f), new Vector2(980f, 1560f), Vector2.zero);
        back.raycastTarget = true;
        _window = back.rectTransform;

        MakeText(_window, "Title", "LEADERBOARD", 60f, new Vector2(0f, 715f), new Vector2(760f, 90f));
        _close = MakeButton(_window, "Close", "X", new Color(0.75f, 0.2f, 0.25f), new Vector2(80f, 80f), 44f, new Vector2(430f, 720f));

        // The tabs.
        _tabs = new Button[TabNames.Length];
        float tabWidth = 184f, gap = 8f;
        float x0 = -(TabNames.Length - 1) * (tabWidth + gap) / 2f;
        for (int i = 0; i < TabNames.Length; i++)
            _tabs[i] = MakeButton(_window, "Tab " + TabNames[i], TabNames[i], TabColor, new Vector2(tabWidth, 90f), 26f, new Vector2(x0 + i * (tabWidth + gap), 600f));
        _subtitle = MakeText(_window, "Subtitle", TabTitles[0], 32f, new Vector2(0f, 515f), new Vector2(920f, 60f));

        // The list (scrolls).
        RectTransform view = NewRect(_window, "List");
        view.anchoredPosition = new Vector2(0f, -15f);
        view.sizeDelta = new Vector2(920f, 980f);
        Image viewBack = view.gameObject.AddComponent<Image>();
        viewBack.color = new Color(0f, 0f, 0f, 0.25f);
        viewBack.raycastTarget = true;
        view.gameObject.AddComponent<RectMask2D>();
        _list = NewRect(view, "Rows");
        _list.anchorMin = new Vector2(0f, 1f);
        _list.anchorMax = new Vector2(1f, 1f);
        _list.pivot = new Vector2(0.5f, 1f);
        _list.sizeDelta = Vector2.zero;
        var layout = _list.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 6f;
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.childControlHeight = false;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = _list.gameObject.AddComponent<ContentSizeFitter>();
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = view;
        scroll.content = _list;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 40f;
        _status = MakeText(view, "Status", "Loading...", 40f, Vector2.zero, new Vector2(800f, 200f));

        // The row that's copied for each place.
        _rowTemplate = MakeRow(_list, "Row Template", RowColor, out _, out _, out _);
        _rowTemplate.gameObject.SetActive(false);

        // This player's place.
        RectTransform mine = MakeRow(_window, "Your Place", MyRowColor, out _myRank, out _myName, out _myValue);
        mine.anchoredPosition = new Vector2(0f, -575f);
        mine.sizeDelta = new Vector2(920f, 90f);
        _myRow = mine.GetComponent<Image>();
        _joinButton = MakeButton(_window, "Join Leaderboard", "JOIN LEADERBOARD", new Color(0.25f, 0.4f, 0.7f), new Vector2(560f, 100f), 36f, new Vector2(0f, -695f));

        MakeJoinPanel();
    }

    // One line that shrinks to fit its box instead of wrapping.
    private static void OneLine(TextMeshProUGUI text)
    {
        text.enableWordWrapping = false;
        if (text.enableAutoSizing) return;
        text.fontSizeMax = text.fontSize;
        text.fontSizeMin = Mathf.Min(text.fontSize, 18f);
        text.enableAutoSizing = true;
    }

    private RectTransform MakeRow(RectTransform parent, string name, Color color, out TextMeshProUGUI rank, out TextMeshProUGUI who, out TextMeshProUGUI value)
    {
        Image row = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, new Vector2(900f, 72f), Vector2.zero);
        row.raycastTarget = false;
        RectTransform rt = row.rectTransform;
        rank = MakeText(rt, "Rank", "#1", 34f, Vector2.zero, Vector2.zero);
        rank.enableWordWrapping = false;
        Anchor(rank.rectTransform, 0f, 0.14f);
        rank.alignment = TextAlignmentOptions.Center;
        who = MakeText(rt, "Name", "Name", 34f, Vector2.zero, Vector2.zero);
        who.enableWordWrapping = false;
        Anchor(who.rectTransform, 0.14f, 0.6f);
        who.alignment = TextAlignmentOptions.Left;
        value = MakeText(rt, "Value", "0", 34f, Vector2.zero, Vector2.zero);
        value.enableWordWrapping = false;
        Anchor(value.rectTransform, 0.6f, 0.98f);
        value.alignment = TextAlignmentOptions.Right;
        return rt;
    }

    private static void Anchor(RectTransform rt, float from, float to)
    {
        rt.anchorMin = new Vector2(from, 0f);
        rt.anchorMax = new Vector2(to, 1f);
        rt.offsetMin = new Vector2(8f, 4f);
        rt.offsetMax = new Vector2(-8f, -4f);
    }

    private void MakeJoinPanel()
    {
        _joinPanel = NewRect(_window, "Join");
        Stretch(_joinPanel);
        Image dim = _joinPanel.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.8f);
        dim.raycastTarget = true;
        Image box = PlaceholderShapes.AddImage(_joinPanel, "Box", PlaceholderShapes.Square, new Color(0.1f, 0.1f, 0.14f, 1f), new Vector2(820f, 560f), Vector2.zero);
        box.raycastTarget = true;
        RectTransform b = box.rectTransform;
        _joinMessage = MakeText(b, "Message", "Pick a username for the leaderboard.", 38f, new Vector2(0f, 180f), new Vector2(740f, 120f));
        _nameInput = MakeInput(b, "Username", new Vector2(0f, 40f), new Vector2(660f, 110f));
        _joinConfirm = MakeButton(b, "Join", "JOIN", new Color(0.2f, 0.55f, 0.3f), new Vector2(300f, 100f), 40f, new Vector2(-170f, -150f));
        _joinCancel = MakeButton(b, "Cancel", "CANCEL", new Color(0.3f, 0.3f, 0.36f), new Vector2(300f, 100f), 40f, new Vector2(170f, -150f));
        _joinPanel.gameObject.SetActive(false);
    }

    private TMP_InputField MakeInput(RectTransform parent, string hint, Vector2 position, Vector2 size)
    {
        Image box = PlaceholderShapes.AddImage(parent, "Name Input", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.26f), size, position);
        box.raycastTarget = true;
        RectTransform area = NewRect(box.rectTransform, "Text Area");
        Stretch(area);
        area.offsetMin = new Vector2(20f, 8f);
        area.offsetMax = new Vector2(-20f, -8f);
        area.gameObject.AddComponent<RectMask2D>();
        TextMeshProUGUI placeholder = MakeText(area, "Placeholder", hint, 44f, Vector2.zero, Vector2.zero);
        placeholder.enableAutoSizing = false;
        placeholder.fontStyle = FontStyles.Italic;
        placeholder.color = new Color(1f, 1f, 1f, 0.35f);
        placeholder.alignment = TextAlignmentOptions.Left;
        Stretch(placeholder.rectTransform);
        TextMeshProUGUI text = MakeText(area, "Text", "", 44f, Vector2.zero, Vector2.zero);
        text.enableAutoSizing = false;
        text.alignment = TextAlignmentOptions.Left;
        Stretch(text.rectTransform);
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = placeholder;
        input.targetGraphic = box;
        if (_font != null) input.fontAsset = _font;
        input.pointSize = 44f;
        input.characterLimit = 16;
        input.lineType = TMP_InputField.LineType.SingleLine;
        return input;
    }

    private Button MakeButton(RectTransform parent, string name, string label, Color color, Vector2 size, float fontSize, Vector2 position)
    {
        Image image = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, size, position);
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        TextMeshProUGUI text = MakeText(image.rectTransform, "Text", label, fontSize, Vector2.zero, size);
        Stretch(text.rectTransform);
        text.margin = new Vector4(6f, 2f, 6f, 2f);
        return button;
    }

    private TextMeshProUGUI MakeText(RectTransform parent, string name, string value, float size, Vector2 position, Vector2 box)
    {
        RectTransform rt = NewRect(parent, name);
        rt.sizeDelta = box;
        rt.anchoredPosition = position;
        var text = rt.gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.text = value;
        text.fontSize = size;
        text.enableAutoSizing = true;
        text.fontSizeMin = 12f;
        text.fontSizeMax = size;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform NewRect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    #endregion
}
