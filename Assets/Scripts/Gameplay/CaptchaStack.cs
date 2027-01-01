using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Server Stack: a server moves from side to side on a cable, and one tap drops it on the tower. What hangs over the
// edge is cut off, so the next server is as narrow as what was left. A drop close enough to the middle is perfect:
// nothing is cut, and the tower gets a little wider again. Stack 6 servers, then 7, 8, 9, 10. One life: a server that
// misses the tower loses the game. The more of the tower's width is left at the end, the better the bonus odds.
// Played with the DROP button over the keyboard, a tap on the board, or Space, Enter, S or the down arrow.
public partial class CaptchaManager
{
    [Header("Server Stack (in board widths and heights)")]
    public bool ServerStack = true;
    [Tooltip("1: a server that misses the tower loses the game. More: it costs a life, and the tower stays.")]
    public int StackLives = 1;
    [Tooltip("Servers to stack the first time; one more after each win, one less after each loss, up to Max Servers.")]
    public int StackFirstServers = 6;
    public int StackMaxServers = 10;
    public float ServerWidth = 0.42f;
    public float ServerHeight = 0.085f;
    [Tooltip("Board widths per second from side to side.")]
    public float ServerSpeed = 0.5f;
    [Tooltip("How much faster it gets with each server stacked (0.05: 5% faster each).")]
    public float ServerSpeedUp = 0.05f;
    [Tooltip("Board heights per second once it's dropped.")]
    public float ServerFallSpeed = 1.8f;
    [Tooltip("Off the middle by this much or less, the drop is perfect and nothing is cut.")]
    public float PerfectDropRoom = 0.02f;
    [Tooltip("A perfect drop makes the tower this much wider again (never wider than at the start).")]
    public float PerfectDropGrows = 0.02f;
    [Tooltip("Seconds before a new server can be dropped, so a double tap doesn't drop two.")]
    public float NextServerSeconds = 0.25f;
    [Tooltip("Share of the tower's width left at the end for a perfect run, and the share at which the bonus odds are the usual ones.")]
    [Range(0f, 1f)] public float PerfectRunWidth = 0.85f;
    [Range(0f, 1f)] public float WorstRunWidth = 0.35f;
    public Color ServerColor = new Color(0.85f, 0.85f, 0.88f, 1f);
    public Color ServerInsideColor = new Color(0.07f, 0.1f, 0.08f, 1f);
    [Tooltip("The server's lights once it stands on the tower.")]
    public Color ServerLightColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color ServerLightOffColor = new Color(0.35f, 0.35f, 0.38f, 1f);

    private RectTransform _tower;        // everything stacked and the server; it slides down as the tower grows
    private RectTransform _server;       // the one on the cable, or falling
    private RectTransform _cable, _claw;
    private Vector2 _serverAt;           // in the tower's space (canvas units, 0 is the bottom middle of the board)
    private float _serverDir;
    private bool _serverFalling;
    private float _serverReady;
    private float _towerTop, _towerX, _towerWidth;
    private int _stacked, _perfectsInARow;
    private float _widthKept;            // share of the tower's first width left (0 to 1)

    private const float RackHeight = 0.05f;      // what the tower stands on
    private const float HangingRoom = 1.4f;      // between the tower and the server over it, in server heights

    private float ServerUnits => Mathf.Round(Mathf.Clamp(ServerHeight, 0.02f, 0.2f) * _arena.rect.height);
    private float FirstServerWidth => Mathf.Clamp(ServerWidth, 0.05f, 0.9f) * _arena.rect.width;

    private void StackStart()
    {
        RectTransform arena = MakeArena("Server Board");
        Rect r = arena.rect;
        // A tap anywhere on the board drops the server too.
        arena.GetComponent<Image>().raycastTarget = true;
        arena.gameObject.AddComponent<ProtestPointer>().Down = _ => StackDrop();

        _stacked = _perfectsInARow = 0;
        _widthKept = 1f;
        _towerX = 0f;
        _towerWidth = FirstServerWidth;
        _towerTop = Mathf.Round(RackHeight * r.height);
        _tower = PlaceholderShapes.AddEmpty(arena, "Tower", new Vector2(0f, -r.height / 2f));
        PlaceholderShapes.AddImage(_tower, "Rack", PlaceholderShapes.Square, PlaceholderShapes.Shade(ServerColor, 0.45f),
            new Vector2(_towerWidth, _towerTop), new Vector2(0f, _towerTop / 2f));
        _cable = PlaceholderShapes.AddImage(_tower, "Cable", PlaceholderShapes.Square, ServerLightOffColor, Vector2.zero, Vector2.zero).rectTransform;
        _claw = PlaceholderShapes.AddImage(_tower, "Claw", PlaceholderShapes.Square, HintColor, new Vector2(ServerUnits, Mathf.Round(ServerUnits * 0.25f)), Vector2.zero).rectTransform;
        _serverDir = -1f;
        NextServer();
        ArenaHint(KeyboardManager.ComputerKeysWork && ComputerKeyboardToo ? "TAP OR PRESS SPACE\n<size=70%>TO DROP THE SERVER</size>" : "TAP TO DROP\n<size=70%>THE SERVER</size>",
            new Vector2(0f, r.height * 0.15f));
    }

    // A server as wide as the tower's top comes in on the cable, from the other side each time.
    private void NextServer()
    {
        _serverFalling = false;
        _serverReady = Mathf.Max(0f, NextServerSeconds);
        _serverDir = -_serverDir;
        _serverAt = new Vector2(-_serverDir * ServerReach, _towerTop + ServerUnits * (HangingRoom + 0.5f));
        _server = MakeServer(_towerWidth, _serverAt, lightsOn: false);
        PlaceServer();
    }

    // How far from the middle it goes on each side (it stays on the board).
    private float ServerReach => Mathf.Max(0f, (_arena.rect.width - _towerWidth) / 2f);

    // A case with a dark front, three lights and its slots; a narrow one has fewer lights.
    private RectTransform MakeServer(float width, Vector2 at, bool lightsOn)
    {
        float h = ServerUnits, edge = Mathf.Max(3f, Mathf.Round(h * 0.08f));
        Image box = PlaceholderShapes.AddImage(_tower, "Server", PlaceholderShapes.Square, ServerColor, new Vector2(width, h - 2f), at);
        float room = width - edge * 2f;
        if (room <= 1f) return box.rectTransform;
        PlaceholderShapes.AddImage(box.rectTransform, "Front", PlaceholderShapes.Square, ServerInsideColor, new Vector2(room, h - 2f - edge * 2f), Vector2.zero);
        float light = Mathf.Round(h * 0.2f), step = light * 1.7f;
        int lights = Mathf.Clamp(Mathf.FloorToInt((room - light * 0.7f) / step), 0, 3);
        for (int i = 0; i < lights; i++)
            PlaceholderShapes.AddImage(box.rectTransform, "Light", PlaceholderShapes.Square, lightsOn ? ServerLightColor : ServerLightOffColor,
                Vector2.one * light, new Vector2(-room / 2f + light * 1.2f + i * step, 0f));
        float slotsFrom = light * 1.2f + lights * step, slots = room - slotsFrom - light * 0.7f;
        if (slots >= light)
            for (int side = -1; side <= 1; side += 2)
                PlaceholderShapes.AddImage(box.rectTransform, "Slot", PlaceholderShapes.Square, PlaceholderShapes.Shade(ServerColor, 0.45f),
                    new Vector2(slots, Mathf.Max(2f, Mathf.Round(h * 0.07f))), new Vector2(-room / 2f + slotsFrom + slots / 2f, side * h * 0.13f));
        return box.rectTransform;
    }

    private void StackDrop()
    {
        if (!IsOpen || _ending || _stage != Stage.Play || !InClicker) return;
        if (_server == null || _serverFalling || _serverReady > 0f) return;
        _started = true;
        if (_arenaHint != null) _arenaHint.gameObject.SetActive(false);
        _serverFalling = true;
        Play(FlapSound, SoundType.CORRECT, 0.9f);
    }

    // Pressed this moment: a key held down doesn't drop one server after the other.
    private bool DropKeyPressed() =>
        ComputerKeyboardToo && KeyboardManager.ComputerKeysWork && !KeyboardManager.TypingInField &&
        (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
         Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow));

    private void StackUpdate(float dt)
    {
        if (_arena == null || _server == null) return;
        Rect r = _arena.rect;
        // The tower slides down to keep the server on the cable in sight.
        float hangingTop = _towerTop + ServerUnits * (HangingRoom + 1f);
        float down = -r.height / 2f - Mathf.Max(0f, hangingTop - r.height * 0.8f);
        _tower.anchoredPosition = new Vector2(0f, Mathf.MoveTowards(_tower.anchoredPosition.y, down, r.height * 0.4f * dt));

        if (_serverFalling)
        {
            _serverAt.y -= Mathf.Max(0.2f, ServerFallSpeed) * r.height * dt;
            if (_serverAt.y <= _towerTop + ServerUnits / 2f) { LandServer(); return; }
        }
        else
        {
            _serverReady -= dt;
            float reach = ServerReach;
            _serverAt.x += _serverDir * ServerSpeed * (1f + ServerSpeedUp * _stacked) * r.width * dt;
            if (Mathf.Abs(_serverAt.x) >= reach)
            {
                _serverDir = _serverAt.x > 0f ? -1f : 1f;
                _serverAt.x = Mathf.Clamp(_serverAt.x, -reach, reach);
            }
            if (DropKeyPressed()) StackDrop();
        }
        PlaceServer();
    }

    private void PlaceServer()
    {
        _server.anchoredPosition = _serverAt;
        float clawY = _towerTop + ServerUnits * (HangingRoom + 1f) + _claw.sizeDelta.y / 2f;
        float ceiling = _arena.rect.height / 2f - _tower.anchoredPosition.y;
        _claw.anchoredPosition = new Vector2(_serverAt.x, clawY);
        _cable.sizeDelta = new Vector2(6f, Mathf.Max(0f, ceiling - clawY));
        _cable.anchoredPosition = new Vector2(_serverAt.x, (ceiling + clawY) / 2f);
    }

    // It reached the tower: what's over the edge is cut off, or it misses and falls past.
    private void LandServer()
    {
        float w = _arena.rect.width, h = ServerUnits;
        float off = _serverAt.x - _towerX, left = _towerWidth - Mathf.Abs(off);
        _serverAt.y = _towerTop + h / 2f;
        RectTransform landed = _server;
        _server = null;
        if (left < w * 0.01f)
        {
            _perfectsInARow = 0;
            landed.anchoredPosition = _serverAt;
            FallOff(landed, Mathf.Sign(off));
            HitEffect(_arena, new Vector2(_serverAt.x, _tower.anchoredPosition.y + _serverAt.y));
            LoseLife();
            return;
        }

        Destroy(landed.gameObject);
        bool perfect = Mathf.Abs(off) <= PerfectDropRoom * w;
        if (perfect)
        {
            _perfectsInARow++;
            _towerWidth = Mathf.Min(FirstServerWidth, _towerWidth + Mathf.Max(0f, PerfectDropGrows) * w);
        }
        else
        {
            _perfectsInARow = 0;
            float side = Mathf.Sign(off), cut = Mathf.Abs(off);
            _towerX += off / 2f;
            _towerWidth = left;
            FallOff(MakeServer(cut, new Vector2(_towerX + side * (left + cut) / 2f, _serverAt.y), lightsOn: false), side);
        }
        RectTransform server = MakeServer(_towerWidth, new Vector2(_towerX, _serverAt.y), lightsOn: true);
        server.DOPunchScale(new Vector3(0.05f, -0.15f, 0f), 0.2f, 6).SetLink(server.gameObject);
        _towerTop += h;
        _stacked++;
        _widthKept = Mathf.Clamp01(_towerWidth / FirstServerWidth);
        if (perfect)
        {
            Play(EatSound, SoundType.CORRECT, 1f + 0.08f * Mathf.Min(6, _perfectsInARow - 1));
            Burst(_tower, server.anchoredPosition, ServerLightColor, h * 2f);
            PerfectText(server.anchoredPosition + new Vector2(0f, h));
        }
        else Thud();
        UpdateInfo();
        if (_stacked >= _goal) Finish(true);
        else NextServer();
    }

    // Tips over and falls out of the board.
    private void FallOff(RectTransform piece, float side)
    {
        float h = _arena.rect.height;
        piece.DOAnchorPos(piece.anchoredPosition + new Vector2(side * h * 0.1f, -h), 0.7f).SetEase(Ease.InQuad)
            .SetLink(piece.gameObject).OnComplete(() => Destroy(piece.gameObject));
        piece.DOLocalRotate(new Vector3(0f, 0f, -side * 70f), 0.7f).SetLink(piece.gameObject);
    }

    private void PerfectText(Vector2 at)
    {
        TextMeshProUGUI text = MakeText(_tower, "Perfect", "PERFECT!", HintSize, TextAlignmentOptions.Center);
        text.color = HintColor;
        text.enableWordWrapping = false;
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 255);
        text.rectTransform.sizeDelta = new Vector2(300f, HintSize * 1.5f);
        text.rectTransform.anchorMin = text.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        text.rectTransform.anchoredPosition = at;
        text.rectTransform.DOAnchorPosY(at.y + ServerUnits, 0.6f).SetLink(text.gameObject);
        text.DOFade(0f, 0.25f).SetDelay(0.4f).SetLink(text.gameObject).OnComplete(() => Destroy(text.gameObject));
    }

    private void ClearStack()
    {
        _tower = _server = _cable = _claw = null;
        _serverFalling = false;
    }
}
