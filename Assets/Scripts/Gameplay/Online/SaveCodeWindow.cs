using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Everything the player sees of the online save (OnlineSave.cs), in one window with a few pages:
// - the card with the save code (COPY, DOWNLOAD IMAGE, ADD EMAIL, I SAVED IT, REMIND ME LATER), also in the menu,
// - adding an email: the address, then the 6 digits that were emailed,
// - "I have a code" on the title screen: the code, or the email instead,
// - which progress to keep, when there are two.
// The game stands still while it's open. It makes itself, or can be put in the Main scene to restyle it (AI Takeover >
// Place script-made objects in the scene, as "Save Code"). The pages change the texts and show the parts they need.
public class SaveCodeWindow : MonoBehaviour
{
    private static SaveCodeWindow _instance;
    public static bool IsOpen => _instance != null && _instance._panel != null && _instance._panel.activeSelf;

    public Color MainButton = new Color(0.2f, 0.55f, 0.3f), OtherButton = new Color(0.25f, 0.4f, 0.7f), QuietButton = new Color(0.3f, 0.3f, 0.36f);
    public Color StatusColor = new Color(1f, 0.82f, 0.15f);
    [Tooltip("How far up the window goes on the pages with a text box, to stay clear of a phone's keyboard.")]
    public float RoomForKeyboard = 300f;

    [Header("Parts (filled in when it's made)")]
    [SerializeField] private GameObject _panel;
    [SerializeField] private RectTransform _frame;
    [SerializeField] private TextMeshProUGUI _title, _body, _code, _status;
    [SerializeField] private GameObject _codeBox, _codeButtons;
    [SerializeField] private Button _copy, _download;
    [SerializeField] private TMP_InputField _input;
    [SerializeField] private Button[] _buttons = new Button[0];

    private bool _wired, _paused, _busy;
    private float _timeScaleBefore = 1f;
    private int _page;          // goes up with every page: an answer that comes after the page was left is ignored
    private Action _submit;     // Enter in the text box
    private string _email;

    private static SaveCodeWindow Get()
    {
        if (_instance == null) _instance = FindObjectOfType<SaveCodeWindow>(true);
        if (_instance == null)
        {
            var go = new GameObject("Save Code (runtime)", typeof(RectTransform));
            go.transform.SetParent(RuntimeObjects.Root, false);
            _instance = go.AddComponent<SaveCodeWindow>();
            _instance.MakeCanvas(true);
            _instance.Build(FindObjectOfType<TextMeshProUGUI>(true));
        }
        _instance.Wire();
        return _instance;
    }

    private void OnDestroy()
    {
        if (_paused) Time.timeScale = 1f;
        _paused = false;
    }

    #region The save code

    private bool _reminder, _offer, _moreReminders;

    // The card that offers the code. reminder: the player chose REMIND ME LATER before.
    public static void OpenOffer(bool reminder, bool moreReminders)
    {
        SaveCodeWindow w = Get();
        w._offer = true;
        w._reminder = reminder;
        w._moreReminders = moreReminders;
        w.Open();
        w.ShowCard("");
    }

    // From the menu.
    public static void OpenFromMenu()
    {
        SaveCodeWindow w = Get();
        w._offer = false;
        w.Open();
        if (OnlineSave.TwoSaves) w.ShowTwoSaves();
        else if (OnlineSave.HasCode) w.ShowCard("");
        else w.GetFirstCode();
    }

    private void GetFirstCode()
    {
        int page = Page("YOUR SAVE CODE", "Getting your code...");
        Buttons(("CLOSE", QuietButton, Close));
        OnlineSave.Instance.Send(worked =>
        {
            if (page != _page) return;
            if (OnlineSave.HasCode) { ShowCard(""); return; }
            Page("YOUR SAVE CODE", "Couldn't get a code right now. Your progress is still saved in this browser.");
            Buttons(("TRY AGAIN", MainButton, GetFirstCode), ("CLOSE", QuietButton, Close));
        });
    }

    private void ShowCard(string status)
    {
        string body = !_offer
            ? "Type this code on the title screen of any browser to get your progress back."
            : _reminder
                ? "Your progress isn't safe yet: a browser can lose it. With this code you can always get it back."
                : "A browser can lose your progress. With this code you can get it back, on any device. Keep it somewhere safe.";
        if (_offer && !_moreReminders) body += "\n<size=85%>You can always find it in MENU > SAVE CODE.</size>";
        Page(_offer ? _reminder ? "KEEP YOUR PROGRESS SAFE" : "SAVE YOUR PROGRESS" : "YOUR SAVE CODE", body);
        ShowCode();
        if (string.IsNullOrEmpty(status) && !_offer) status = OnlineStatus();
        Status(status);

        var email = ("ADD EMAIL", OtherButton, (Action)AskEmail);
        bool canAdd = OnlineSave.EmailAvailable && !OnlineSave.HasEmail;
        var keep = ("I SAVED IT", MainButton, (Action)(() => { OnlineSave.MarkKept(); Close(); }));
        if (!_offer)
        {
            var close = ("CLOSE", QuietButton, (Action)Close);
            var load = ("USE ANOTHER CODE", QuietButton, (Action)AskCode);
            if (OnlineSave.Kept) { if (canAdd) Buttons(email, load, close); else Buttons(load, close); }
            else if (canAdd) Buttons(keep, email, load, close);
            else Buttons(keep, load, close);
            return;
        }
        var later = (_moreReminders ? "REMIND ME LATER" : "NOT NOW", QuietButton, (Action)(() => { OnlineSave.RemindLater(); Close(); }));
        var stop = ("DON'T REMIND ME", QuietButton, (Action)(() => { OnlineSave.StopAsking(); Close(); }));
        bool canStop = _reminder && _moreReminders;
        if (canAdd && canStop) Buttons(keep, email, later, stop);
        else if (canAdd) Buttons(keep, email, later);
        else if (canStop) Buttons(keep, later, stop);
        else Buttons(keep, later);
    }

    private static string OnlineStatus()
    {
        string text = OnlineSave.State == OnlineSave.OnlineState.Unreachable
            ? "Can't reach the online save right now. Your progress is safe in this browser."
            : OnlineSave.SavedOnlineAt >= 0f ? $"Saved online {OnlineSave.Ago(Time.unscaledTime - OnlineSave.SavedOnlineAt)}." : "";
        if (!OnlineSave.HasEmail) return text;
        string email = string.IsNullOrEmpty(OnlineSave.Email) ? "An email was added." : $"Email: {OnlineSave.Email}";
        return text == "" ? email : $"{text}\n{email}";
    }

    private void ArmCopy()
    {
        int page = _page;
        OnlineSave.ArmCopy(worked => { if (page == _page) Copied(worked); });
    }

    private void Copy()
    {
        int page = _page;
        OnlineSave.Copy(worked => { if (page == _page) Copied(worked); });
    }

    private void Copied(bool worked) =>
        Status(worked ? "Copied. Now paste it somewhere you'll find it again." : "This browser didn't allow it. Write the code down or take a screenshot.");

    private void Download() =>
        Status(OnlineSave.DownloadImage() ? "The picture should be in your downloads." : "That didn't work here. Write the code down or take a screenshot.");

    #endregion

    #region Adding an email

    private void AskEmail()
    {
        Page("ADD YOUR EMAIL", "If you lose the code, your email gets your progress back. It's used for nothing else.");
        Input("you@example.com", _email, TMP_InputField.ContentType.EmailAddress, 100);
        Do(("SEND ME A CODE", MainButton, () => SendEmail(false)), ("BACK", QuietButton, () => ShowCard("")));
    }

    private void SendEmail(bool recovering)
    {
        string email = _input.text.Trim();
        if (!OnlineSave.LooksLikeEmail(email)) { Status("That email address doesn't look right."); return; }
        _email = email;
        int page = Busy("Sending...");
        OnlineSave.Instance.SendEmailCode(email, recovering, error =>
        {
            if (!Answer(page)) return;
            if (error != null) { Status(error); return; }
            _sentAt = Time.unscaledTime;
            AskDigits(recovering, "");
        });
    }

    private float _sentAt = -100f;

    private void AskDigits(bool recovering, string status)
    {
        Page("CHECK YOUR EMAIL", recovering
            ? $"If progress was saved with {Plain(_email)}, a code is on its way. Type it here. Look in spam too."
            : $"We sent a code to {Plain(_email)}. Type it here. Look in spam too.");
        Input("Code from the email", "", TMP_InputField.ContentType.IntegerNumber, 10);
        Status(status);
        Do(("CONFIRM", MainButton, () => CheckDigits(recovering)),
           ("SEND AGAIN", QuietButton, () => SendAgain(recovering)),
           ("BACK", QuietButton, recovering ? (Action)AskRecoveryEmail : AskEmail));
    }

    private void SendAgain(bool recovering)
    {
        // The server sends one a minute at most.
        int wait = Mathf.CeilToInt(60f - (Time.unscaledTime - _sentAt));
        if (wait > 0) { Status($"Wait {wait} more seconds before sending another one."); return; }
        int page = Busy("Sending...");
        OnlineSave.Instance.SendEmailCode(_email, recovering, error =>
        {
            if (!Answer(page)) return;
            if (error == null) _sentAt = Time.unscaledTime;
            Status(error ?? "Sent again.");
        });
    }

    private void CheckDigits(bool recovering)
    {
        string digits = _input.text.Trim();
        if (digits.Length < 6) { Status("Type all the digits from the email."); return; }
        int page = Busy("Checking...");
        if (!recovering)
        {
            OnlineSave.Instance.AddEmail(_email, digits, error =>
            {
                if (!Answer(page)) return;
                if (error != null) { Status(error); return; }
                _offer = false;
                ShowCard("Your email was added. Your progress is safe.");
            });
            return;
        }
        OnlineSave.Instance.FindByEmail(_email, digits, (error, saves) =>
        {
            if (!Answer(page)) return;
            if (error != null) { Status(error); return; }
            if (saves.Length == 1) Load(saves[0].code);
            else ShowSaves(saves);
        });
    }

    #endregion

    #region Bringing progress back

    // "I have a code" on the title screen.
    public static void OpenRestore()
    {
        SaveCodeWindow w = Get();
        w._offer = false;
        w.Open();
        w.AskCode();
    }

    private void BackFromCode()
    {
        if (GameManager.instance != null && OnlineSave.HasCode) ShowCard("");
        else Close();
    }

    private void AskCode()
    {
        Page("ENTER YOUR SAVE CODE", "Three words, each with its number, like PIGEON7-CLOUD42-BAGEL9.");
        Input("Your code", "", TMP_InputField.ContentType.Standard, 60);
        Action load = () =>
        {
            string code = _input.text.Trim();
            if (code.Length < 8) { Status("Type the whole code."); return; }
            Load(code);
        };
        if (OnlineSave.EmailAvailable)
            Do(("CONTINUE", MainButton, load), ("I LOST IT, USE MY EMAIL", OtherButton, AskRecoveryEmail), ("BACK", QuietButton, BackFromCode));
        else Do(("CONTINUE", MainButton, load), ("BACK", QuietButton, BackFromCode));
    }

    private void AskRecoveryEmail()
    {
        Page("USE YOUR EMAIL", "Type the email you added to your progress.");
        Input("you@example.com", _email, TMP_InputField.ContentType.EmailAddress, 100);
        Do(("SEND ME A CODE", MainButton, () => SendEmail(true)), ("BACK", QuietButton, AskCode));
    }

    private void ShowSaves(OnlineSave.Listed[] saves)
    {
        Page("WHICH PROGRESS?", "Your email has more than one.");
        var list = new (string, Color, Action)[Mathf.Min(3, saves.Length) + 1];
        for (int i = 0; i < list.Length - 1; i++)
        {
            string code = saves[i].code;
            list[i] = ($"<size=70%>{Plain(OnlineSave.Describe(OnlineSave.ReadSummary(saves[i].summary)))}</size>", OtherButton, () => Load(code));
        }
        list[list.Length - 1] = ("BACK", QuietButton, AskCode);
        Buttons(list);
    }

    private void Load(string code)
    {
        int page = Busy("Looking for it...");
        OnlineSave.Instance.Get(code, online =>
        {
            if (!Answer(page)) return;
            if (!online.ok) { Status(OnlineSave.Explain(online.error)); return; }
            SaveData here = SaveGame.Read();
            if (here == null) { Restore(online); return; }
            // There's progress in this browser: it's only replaced after a yes.
            bool kept = OnlineSave.HasCode && OnlineSave.Code != online.code;
            Page("LOAD THIS PROGRESS?",
                 $"<color=#{ColorUtility.ToHtmlStringRGB(StatusColor)}>{Plain(OnlineSave.Describe(OnlineSave.ReadSummary(online.summary)))}</color>\n\n" +
                 $"It replaces the progress in this browser:\n{Plain(OnlineSave.Describe(OnlineSave.Summarize(here)))}." +
                 (kept ? $"\n<size=85%>That one's online save is {OnlineSave.Code}. Write it down if you want to go back to it.</size>" : ""));
            Buttons(("LOAD IT", MainButton, () => Restore(online)), ("CANCEL", QuietButton, AskCode));
        });
    }

    private void Restore(OnlineSave.Reply online)
    {
        string error = OnlineSave.Restore(online);
        if (error == null) return;   // the game is starting from it
        Page("THAT DIDN'T WORK", error);
        Buttons(("BACK", QuietButton, AskCode));
    }

    #endregion

    #region Two saves

    // The player went on playing on another device.
    public static void OpenTwoSaves()
    {
        SaveCodeWindow w = Get();
        w._offer = false;
        w.Open();
        w.ShowTwoSaves();
    }

    private void ShowTwoSaves()
    {
        int page = Page("WHICH PROGRESS?", "Your online save has different progress. Loading it...");
        Buttons(("LATER", QuietButton, Later));
        OnlineSave.Instance.Get(OnlineSave.Code, online =>
        {
            if (page != _page) return;
            if (!online.ok)
            {
                Page("WHICH PROGRESS?", OnlineSave.Explain(online.error));
                Buttons(("LATER", QuietButton, Later));
                return;
            }
            SaveGame.Save();
            Page("WHICH PROGRESS?", "You have two. Pick the one to keep: it replaces the other one.\n\n" +
                 $"<b>Online</b>\n{Plain(OnlineSave.Describe(OnlineSave.ReadSummary(online.summary)))}\n\n" +
                 $"<b>In this browser</b>\n{Plain(OnlineSave.Describe(OnlineSave.Summarize(SaveGame.Read())))}");
            Buttons(("KEEP ONLINE", OtherButton, () => Restore(online)),
                    ("KEEP THIS BROWSER'S", OtherButton, () => { OnlineSave.Instance.KeepThisOne(online); Close(); }),
                    ("LATER", QuietButton, Later));
        });
    }

    private void Later()
    {
        OnlineSave.DecideLater();
        Close();
    }

    #endregion

    #region Pages

    private void Open()
    {
        if (_panel == null) return;
        _panel.SetActive(true);
        transform.SetAsLastSibling();
        if (_paused || Time.timeScale <= 0f) return;   // opened from the menu: the game stands still already
        _paused = true;
        _timeScaleBefore = Time.timeScale;
        Time.timeScale = 0f;
    }

    public void Close()
    {
        _page++;
        _busy = false;
        if (_panel != null) _panel.SetActive(false);
        if (!_paused) return;
        _paused = false;
        Time.timeScale = _timeScaleBefore;
    }

    // A new page with only a title and a text. The rest is switched on by what follows.
    private int Page(string title, string body)
    {
        _busy = false;
        _submit = null;
        if (_title != null) _title.text = title;
        if (_body != null) _body.text = body;
        if (_codeBox != null) _codeBox.SetActive(false);
        if (_codeButtons != null) _codeButtons.SetActive(false);
        if (_input != null) _input.gameObject.SetActive(false);
        if (_frame != null) _frame.anchoredPosition = Vector2.zero;
        Status("");
        Buttons();
        return ++_page;
    }

    private void ShowCode()
    {
        if (_code != null) _code.text = OnlineSave.Code;
        if (_codeBox != null) _codeBox.SetActive(true);
        if (_codeButtons != null) _codeButtons.SetActive(true);
    }

    private void Input(string hint, string text, TMP_InputField.ContentType type, int length)
    {
        if (_input == null) return;
        _input.gameObject.SetActive(true);
        _input.contentType = type;
        _input.characterLimit = length;
        _input.text = text ?? "";
        if (_input.placeholder is TextMeshProUGUI placeholder) placeholder.text = hint;
        if (_frame != null && MobileKeyboard.Needed) _frame.anchoredPosition = new Vector2(0f, RoomForKeyboard);
    }

    // The buttons of a page with a text box: Enter presses the first one.
    private void Do(params (string, Color, Action)[] buttons)
    {
        Buttons(buttons);
        _submit = buttons[0].Item3;
    }

    private void Buttons(params (string text, Color color, Action click)[] buttons)
    {
        for (int i = 0; i < _buttons.Length; i++)
        {
            Button button = _buttons[i];
            if (button == null) continue;
            bool on = i < buttons.Length;
            button.gameObject.SetActive(on);
            button.onClick.RemoveAllListeners();
            if (!on) continue;
            Action click = buttons[i].click;
            button.onClick.AddListener(() => { if (!_busy || click == (Action)Close) click(); });
            if (button.targetGraphic != null) button.targetGraphic.color = buttons[i].color;
            TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null) label.text = buttons[i].text;
        }
    }

    private void Status(string text)
    {
        if (_status == null) return;
        _status.text = text ?? "";
        _status.gameObject.SetActive(!string.IsNullOrEmpty(text));
    }

    // Waiting for an answer: the buttons do nothing until it's there.
    private int Busy(string text)
    {
        _busy = true;
        Status(text);
        return _page;
    }

    private bool Answer(int page)
    {
        if (page != _page) return false;
        _busy = false;
        Status("");
        return true;
    }

    // Text from outside (an email, an online summary) shown as it is, not as formatting.
    private static string Plain(string text) => (text ?? "").Replace("<", "(").Replace(">", ")");

    private void Wire()
    {
        if (_wired) return;
        _wired = true;
        if (_copy != null)
        {
            _copy.onClick.AddListener(Copy);
            _copy.gameObject.AddComponent<PressedDown>().Pressed = ArmCopy;
        }
        if (_download != null) _download.onClick.AddListener(Download);
        if (_input != null)
        {
            _input.onSubmit.AddListener(_ => { if (!_busy) _submit?.Invoke(); });
            MobileKeyboard.UsePageBox(_input);   // also on a computer: only the page's own text box can paste
        }
        if (_panel != null) _panel.SetActive(false);
    }

    #endregion

    #region Making it

#if UNITY_EDITOR
    // Puts it at the end of the game's canvas, in the editor. False when it's there already.
    public static bool PlaceInScene(Canvas gameCanvas)
    {
        if (gameCanvas == null || FindObjectOfType<SaveCodeWindow>(true) != null) return false;
        var go = new GameObject("Save Code", typeof(RectTransform));
        go.transform.SetParent(gameCanvas.transform, false);
        go.transform.SetAsLastSibling();
        Stretch((RectTransform)go.transform);
        var window = go.AddComponent<SaveCodeWindow>();
        window.MakeCanvas(false);
        window.Build(gameCanvas.GetComponentInChildren<TextMeshProUGUI>(true));
        return true;
    }
#endif

    private void MakeCanvas(bool overlay)
    {
        var canvas = gameObject.AddComponent<Canvas>();
        if (overlay)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }
        canvas.overrideSorting = true;
        canvas.sortingOrder = 2100;   // over the menu
        gameObject.AddComponent<GraphicRaycaster>();
    }

    private TMP_FontAsset _font;

    private void Build(TextMeshProUGUI like)
    {
        _font = like != null ? like.font : null;
        RectTransform panel = NewRect(transform, "Panel");
        Stretch(panel);
        Image dim = panel.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.8f);
        _panel = panel.gameObject;

        // The window is as tall as what's in it.
        Image edge = PlaceholderShapes.AddImage(panel, "Window Edge", PlaceholderShapes.Square, new Color(0.22f, 1f, 0f, 0.7f), new Vector2(912f, 600f), Vector2.zero);
        edge.raycastTarget = true;
        _frame = edge.rectTransform;
        Column(edge.gameObject, 6, 0f);
        edge.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        Image window = PlaceholderShapes.AddImage(_frame, "Window", PlaceholderShapes.Square, new Color(0.06f, 0.06f, 0.09f, 1f), Vector2.zero, Vector2.zero);
        window.raycastTarget = true;
        Column(window.gameObject, 50, 26f);
        RectTransform w = window.rectTransform;

        _title = Text(w, "Title", "SAVE YOUR PROGRESS", 54f);
        _title.color = new Color(0.22f, 1f, 0f, 1f);
        _body = Text(w, "Text", "", 36f);

        Image codeBox = PlaceholderShapes.AddImage(w, "Code Box", PlaceholderShapes.Square, new Color(1f, 1f, 1f, 0.1f), Vector2.zero, Vector2.zero);
        Height(codeBox.gameObject, 130f);
        _codeBox = codeBox.gameObject;
        _code = Text(codeBox.rectTransform, "Code", "PIGEON7-CLOUD42-BAGEL9", 72f);
        Stretch(_code.rectTransform);
        _code.margin = new Vector4(16f, 8f, 16f, 8f);
        _code.enableWordWrapping = false;
        _code.enableAutoSizing = true;   // one line, whatever the word in it
        _code.fontSizeMin = 30f;
        _code.fontSizeMax = 72f;

        RectTransform row = NewRect(w, "Code Buttons");
        Height(row.gameObject, 100f);
        _codeButtons = row.gameObject;
        var side = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        side.spacing = 20f;
        side.childControlWidth = side.childControlHeight = side.childForceExpandWidth = side.childForceExpandHeight = true;
        _copy = MakeButton(row, "Copy", "COPY", OtherButton);
        _download = MakeButton(row, "Download Image", "DOWNLOAD IMAGE", OtherButton);

        _input = MakeInput(w);
        _status = Text(w, "Status", "", 32f);
        _status.color = StatusColor;

        _buttons = new Button[4];
        for (int i = 0; i < _buttons.Length; i++) _buttons[i] = MakeButton(w, $"Button {i + 1}", "BUTTON", i == 0 ? MainButton : QuietButton);
        _panel.SetActive(false);
    }

    private static void Column(GameObject go, int padding, float spacing)
    {
        var column = go.AddComponent<VerticalLayoutGroup>();
        column.padding = new RectOffset(padding, padding, padding, padding);
        column.spacing = spacing;
        column.childControlWidth = column.childControlHeight = column.childForceExpandWidth = true;
        column.childForceExpandHeight = false;
    }

    private static void Height(GameObject go, float height)
    {
        LayoutElement element = go.AddComponent<LayoutElement>();
        element.minHeight = element.preferredHeight = height;
    }

    private Button MakeButton(RectTransform parent, string name, string label, Color color)
    {
        Image image = PlaceholderShapes.AddImage(parent, name, PlaceholderShapes.Square, color, Vector2.zero, Vector2.zero);
        image.raycastTarget = true;
        Height(image.gameObject, 100f);
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        TextMeshProUGUI text = Text(image.rectTransform, "Text", label, 40f);
        Stretch(text.rectTransform);
        text.margin = new Vector4(12f, 4f, 12f, 4f);
        text.enableAutoSizing = true;
        text.fontSizeMin = 18f;
        text.fontSizeMax = 40f;
        return button;
    }

    private TMP_InputField MakeInput(RectTransform parent)
    {
        Image box = PlaceholderShapes.AddImage(parent, "Text Box", PlaceholderShapes.Square, new Color(0.2f, 0.2f, 0.26f), Vector2.zero, Vector2.zero);
        box.raycastTarget = true;
        Height(box.gameObject, 110f);
        RectTransform area = NewRect(box.rectTransform, "Text Area");
        Stretch(area);
        area.offsetMin = new Vector2(20f, 8f);
        area.offsetMax = new Vector2(-20f, -8f);
        area.gameObject.AddComponent<RectMask2D>();
        TextMeshProUGUI hint = Text(area, "Placeholder", "", 40f);
        Stretch(hint.rectTransform);
        hint.alignment = TextAlignmentOptions.Left;
        hint.color = new Color(1f, 1f, 1f, 0.35f);
        TextMeshProUGUI text = Text(area, "Text", "", 40f);
        Stretch(text.rectTransform);
        text.alignment = TextAlignmentOptions.Left;
        text.enableWordWrapping = false;
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area;
        input.textComponent = text;
        input.placeholder = hint;
        input.targetGraphic = box;
        if (_font != null) input.fontAsset = _font;
        input.pointSize = 40f;
        input.lineType = TMP_InputField.LineType.SingleLine;
        return input;
    }

    private TextMeshProUGUI Text(RectTransform parent, string name, string value, float size)
    {
        var text = NewRect(parent, name).gameObject.AddComponent<TextMeshProUGUI>();
        if (_font != null) text.font = _font;
        text.text = value;
        text.fontSize = size;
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

    // The finger or mouse button went down on this button (before its click).
    private class PressedDown : MonoBehaviour, IPointerDownHandler
    {
        public Action Pressed;
        public void OnPointerDown(PointerEventData e) => Pressed?.Invoke();
    }
}
