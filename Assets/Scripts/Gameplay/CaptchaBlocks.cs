using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

// Block Drop: falling blocks of four squares. Fill a whole row to clear it: clear 1 row, then 2, then 3. One life:
// blocks piling up to the top lose the game. Played with the 4 pixel arrow keys over the keyboard (left and right
// move, up turns, down drops) or the computer's arrow keys and W A S D. The quicker it's solved, the better the bonus
// odds (Par Seconds Per Line). A couple of rows with holes are there from the start, so the first line comes soon.
public partial class CaptchaManager
{
    [Header("Block Drop")]
    public bool BlockDrop = true;
    public int BlocksLives = 1;
    [Tooltip("Rows to clear the first time; one more after each win, one less after each loss, up to Max Lines.")]
    public int BlocksFirstLines = 1;
    public int BlocksMaxLines = 3;
    public int BlocksColumns = 8;
    public int BlocksRows = 14;
    [Tooltip("Seconds a block takes to fall one square.")]
    public float BlocksFallSeconds = 0.6f;
    [Tooltip("Rows at the bottom at the start, each with Start Row Holes empty squares.")]
    public int BlocksStartRows = 2;
    public int BlocksStartRowHoles = 2;
    [Tooltip("Down drops the block all the way (off: one square at a time).")]
    public bool DownDropsAllTheWay = true;
    [Tooltip("Seconds per row for a perfect run (twice this is the usual odds).")]
    public float BlocksParSecondsPerLine = 25f;
    public Color BlockColor = new Color(0.22f, 1f, 0.08f, 1f);
    public Color StartRowColor = new Color(0.45f, 0.45f, 0.5f, 1f);

    // The seven shapes of four squares, around the square they turn on.
    private static readonly Vector2Int[][] BlockShapes =
    {
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(2, 0) },
        new[] { new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(0, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(1, 0), new Vector2Int(-1, 1) },
        new[] { new Vector2Int(-1, 0), new Vector2Int(0, 0), new Vector2Int(0, 1), new Vector2Int(1, 1) },
        new[] { new Vector2Int(-1, 1), new Vector2Int(0, 1), new Vector2Int(0, 0), new Vector2Int(1, 0) },
    };

    private int[,] _cells;           // 0 empty, 1 start row, 2 a landed block
    private Image[,] _cellImages;
    private Vector2Int[] _piece;
    private Vector2Int _pieceAt;
    private bool _pieceTurns;
    private float _fallTimer, _cellSize;
    private int _linesCleared;
    private readonly List<int> _bag = new List<int>();

    private int Columns => Mathf.Max(5, BlocksColumns);
    private int Rows => Mathf.Max(8, BlocksRows);

    private void BlocksStart()
    {
        _linesCleared = 0;
        RectTransform arena = MakeArena("Block Board");
        Rect r = arena.rect;
        int cols = Columns, rows = Rows;
        _cellSize = Mathf.Floor(Mathf.Min(r.width / cols, r.height / rows));
        _cells = new int[cols, rows];
        _cellImages = new Image[cols, rows];
        // The well, in the middle of the board, with a thin frame.
        Image frame = PlaceholderShapes.AddImage(arena, "Well", PlaceholderShapes.Square, new Color(EdgeColor.r, EdgeColor.g, EdgeColor.b, 0.35f),
            new Vector2(cols, rows) * _cellSize + Vector2.one * 4f, Vector2.zero);
        frame.raycastTarget = false;
        Image well = PlaceholderShapes.AddImage(frame.rectTransform, "Inside", PlaceholderShapes.Square, BoardColor, new Vector2(cols, rows) * _cellSize, Vector2.zero);
        well.raycastTarget = false;
        for (int x = 0; x < cols; x++)
            for (int y = 0; y < rows; y++)
            {
                Image cell = PlaceholderShapes.AddImage(well.rectTransform, "Square", PlaceholderShapes.Square, Color.clear,
                    Vector2.one * (_cellSize - 2f), CellPosition(x, y));
                cell.raycastTarget = false;
                _cellImages[x, y] = cell;
            }
        BlocksReset();
        ArenaHint("TAP THE ARROWS\n<size=70%>UP TURNS, DOWN DROPS</size>", new Vector2(0f, r.height * 0.1f));
    }

    private Vector2 CellPosition(int x, int y) => new Vector2((x - (Columns - 1) / 2f) * _cellSize, (y - (Rows - 1) / 2f) * _cellSize);

    // The start rows (with holes) and the first block.
    private void BlocksReset()
    {
        int cols = Columns, rows = Rows;
        _cells = new int[cols, rows];
        int start = Mathf.Clamp(BlocksStartRows, 0, rows - 5);
        for (int y = 0; y < start; y++)
        {
            var holes = new List<int>();
            int count = Mathf.Clamp(BlocksStartRowHoles, 1, cols - 1);
            while (holes.Count < count)
            {
                int h = Random.Range(0, cols);
                if (!holes.Contains(h)) holes.Add(h);
            }
            for (int x = 0; x < cols; x++) _cells[x, y] = holes.Contains(x) ? 0 : 1;
        }
        _bag.Clear();
        _fallTimer = Mathf.Max(0.05f, BlocksFallSeconds);
        SpawnBlock();
    }

    private void SpawnBlock()
    {
        if (_bag.Count == 0)
        {
            for (int i = 0; i < BlockShapes.Length; i++) _bag.Add(i);
            for (int i = _bag.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); (_bag[i], _bag[k]) = (_bag[k], _bag[i]); }
        }
        int shape = _bag[0];
        _bag.RemoveAt(0);
        _piece = (Vector2Int[])BlockShapes[shape].Clone();
        _pieceTurns = shape != 1;   // the square doesn't turn
        _pieceAt = new Vector2Int(Columns / 2 - 1, Rows - 2);
        if (!Fits(_piece, _pieceAt))
        {
            // Piled up to the top.
            DrawBlocks();
            HitEffect(_arena, Vector2.zero);
            _piece = null;
            LoseLife();
            return;
        }
        DrawBlocks();
    }

    private bool Fits(Vector2Int[] piece, Vector2Int at)
    {
        foreach (Vector2Int p in piece)
        {
            Vector2Int c = at + p;
            if (c.x < 0 || c.x >= Columns || c.y < 0) return false;
            if (c.y < Rows && _cells[c.x, c.y] != 0) return false;
        }
        return true;
    }

    private bool StartedByKey()
    {
        if (_started) return true;
        _started = true;
        if (_arenaHint != null) _arenaHint.gameObject.SetActive(false);
        UpdateInfo();
        return true;
    }

    private void BlocksKey(string letter)
    {
        if (letter == "A") BlocksMove(Vector2Int.left);
        else if (letter == "D") BlocksMove(Vector2Int.right);
        else if (letter == "W") BlocksMove(Vector2Int.up);
        else if (letter == "S" || letter == " ") BlocksMove(Vector2Int.down);
    }

    // Left and right move, up turns, down drops.
    private void BlocksMove(Vector2Int dir)
    {
        if (_piece == null || _cells == null) return;
        StartedByKey();
        if (dir == Vector2Int.left || dir == Vector2Int.right)
        {
            if (Fits(_piece, _pieceAt + dir)) { _pieceAt += dir; Thud(); }
        }
        else if (dir == Vector2Int.up)
        {
            if (!_pieceTurns) return;
            var turned = new Vector2Int[_piece.Length];
            for (int i = 0; i < _piece.Length; i++) turned[i] = new Vector2Int(_piece[i].y, -_piece[i].x);
            // Against a wall or a block it slides over a little to make room, if it can.
            foreach (int shift in new[] { 0, -1, 1, -2, 2 })
            {
                Vector2Int at = _pieceAt + new Vector2Int(shift, 0);
                if (!Fits(turned, at)) continue;
                _piece = turned;
                _pieceAt = at;
                Play(FlapSound, SoundType.CORRECT, 1.3f);
                break;
            }
        }
        else if (dir == Vector2Int.down)
        {
            if (DownDropsAllTheWay)
            {
                while (Fits(_piece, _pieceAt + Vector2Int.down)) _pieceAt += Vector2Int.down;
                LandBlock();
                return;
            }
            if (Fits(_piece, _pieceAt + Vector2Int.down)) _pieceAt += Vector2Int.down;
            else { LandBlock(); return; }
        }
        DrawBlocks();
    }

    private void BlocksUpdate(float dt)
    {
        if (_cells == null || _piece == null || !_started) return;
        _fallTimer -= dt;
        if (_fallTimer > 0f) return;
        _fallTimer = Mathf.Max(0.05f, BlocksFallSeconds);
        if (Fits(_piece, _pieceAt + Vector2Int.down))
        {
            _pieceAt += Vector2Int.down;
            DrawBlocks();
        }
        else LandBlock();
    }

    // The block stays where it is; full rows clear (the ones above come down).
    private void LandBlock()
    {
        foreach (Vector2Int p in _piece)
        {
            Vector2Int c = _pieceAt + p;
            if (c.y < Rows) _cells[c.x, c.y] = 2;
        }
        _piece = null;
        SoundManager.PlaySound(SoundType.CORRECT, 0.5f, 0.7f);
        int cleared = 0;
        for (int y = 0; y < Rows; y++)
        {
            bool full = true;
            for (int x = 0; x < Columns && full; x++) full = _cells[x, y] != 0;
            if (!full) continue;
            cleared++;
            for (int x = 0; x < Columns; x++) Burst(_arena, CellPosition(x, y), x % 2 == 0 ? BlockColor : PlayerColor, _cellSize * 1.4f, 3);
            for (int yy = y; yy < Rows - 1; yy++)
                for (int x = 0; x < Columns; x++) _cells[x, yy] = _cells[x, yy + 1];
            for (int x = 0; x < Columns; x++) _cells[x, Rows - 1] = 0;
            y--;
        }
        if (cleared > 0)
        {
            _linesCleared += cleared;
            Play(EatSound, SoundType.CORRECT);
            if (_board != null)
            {
                DOTween.Complete(_board);
                _board.DOShakeAnchorPos(0.2f, 8f * cleared, 25).SetTarget(_board);
            }
            UpdateInfo();
            if (_linesCleared >= _goal)
            {
                DrawBlocks();
                Finish(true);
                return;
            }
        }
        SpawnBlock();
    }

    private void DrawBlocks()
    {
        if (_cellImages == null) return;
        Color empty = new Color(1f, 1f, 1f, 0.04f);
        for (int x = 0; x < Columns; x++)
            for (int y = 0; y < Rows; y++)
            {
                int c = _cells[x, y];
                _cellImages[x, y].color = c == 1 ? StartRowColor : c == 2 ? BlockColor : empty;
            }
        if (_piece == null) return;
        // Where it will land, faint, then the block itself.
        Vector2Int landing = _pieceAt;
        while (Fits(_piece, landing + Vector2Int.down)) landing += Vector2Int.down;
        foreach (Vector2Int p in _piece)
        {
            Vector2Int c = landing + p;
            if (c.y < Rows) _cellImages[c.x, c.y].color = new Color(PlayerColor.r, PlayerColor.g, PlayerColor.b, 0.22f);
        }
        foreach (Vector2Int p in _piece)
        {
            Vector2Int c = _pieceAt + p;
            if (c.y < Rows) _cellImages[c.x, c.y].color = PlayerColor;
        }
    }

    private void ClearBlocks()
    {
        _cells = null;
        _cellImages = null;
        _piece = null;
        _bag.Clear();
    }
}
