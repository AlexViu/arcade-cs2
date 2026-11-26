using CounterStrikeSharp.API;

namespace Arcade.Games;

/// <summary>Falling blocks: complete rows to clear them.</summary>
public sealed class Blocks : Game
{
    // Piece cells in a 4x4 box, rotation 0; the other rotations are computed.
    private static readonly (int X, int Y)[][] Shapes =
    [
        [(0, 1), (1, 1), (2, 1), (3, 1)], // I
        [(1, 0), (2, 0), (1, 1), (2, 1)], // O
        [(1, 0), (0, 1), (1, 1), (2, 1)], // T
        [(1, 0), (2, 0), (0, 1), (1, 1)], // S
        [(0, 0), (1, 0), (1, 1), (2, 1)], // Z
        [(0, 0), (0, 1), (1, 1), (2, 1)], // J
        [(2, 0), (0, 1), (1, 1), (2, 1)], // L
    ];
    private static readonly string[] Names = ["I", "O", "T", "S", "Z", "J", "L"];
    private static readonly byte[] Kinds = [K.Cyan, K.Yellow, K.Purple, K.Green, K.Red, K.Blue, K.Orange];
    private static readonly int[] LinePoints = [0, 100, 300, 500, 800];

    private readonly bool _coloredStack;
    private int[,] _board = null!; // -1 empty, otherwise piece index
    private readonly List<int> _bag = new();

    private int _piece, _next, _rot, _px, _py;
    private int _lines, _level, _gravityTimer;

    // Cached per frame
    private readonly HashSet<(int, int)> _active = new(), _ghost = new();

    public Blocks(int width, int height, bool coloredStack)
    {
        Width = Math.Clamp(width, 6, 14);
        Height = Math.Clamp(height, 8, 24);
        _coloredStack = coloredStack;
        Reset();
    }

    public override string Id => "blocks";
    public override string TitleColor => "#b24dff";
    public override byte Icon => K.Purple;

    public override void Reset()
    {
        _board = new int[Width, Height];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++) _board[x, y] = -1;
        _bag.Clear();
        Score = 0; _lines = 0; _level = 1; Over = false;
        _next = TakeFromBag();
        Spawn();
        Dirty = true;
    }

    private int TakeFromBag()
    {
        if (_bag.Count == 0)
        {
            _bag.AddRange(Enumerable.Range(0, Shapes.Length));
            for (int i = _bag.Count - 1; i > 0; i--)
            {
                int j = Random.Shared.Next(i + 1);
                (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
            }
        }
        int p = _bag[^1];
        _bag.RemoveAt(_bag.Count - 1);
        return p;
    }

    private void Spawn()
    {
        _piece = _next;
        _next = TakeFromBag();
        _rot = 0;
        _px = Width / 2 - 2;
        _py = _piece == 0 ? -1 : 0; // the I piece lives in row 1 of its box
        _gravityTimer = 0;
        if (!Fits(_px, _py, _rot)) Over = true;
    }

    private static IEnumerable<(int X, int Y)> ShapeCells(int piece, int px, int py, int rot)
    {
        int size = piece <= 1 ? 4 : 3;
        foreach (var (cx, cy) in Shapes[piece])
        {
            int x = cx, y = cy;
            if (piece != 1) // O does not rotate
                for (int r = 0; r < rot; r++) (x, y) = (size - 1 - y, x);
            yield return (px + x, py + y);
        }
    }

    private IEnumerable<(int X, int Y)> Cells(int px, int py, int rot) => ShapeCells(_piece, px, py, rot);

    private bool Fits(int px, int py, int rot)
    {
        foreach (var (x, y) in Cells(px, py, rot))
        {
            if (x < 0 || x >= Width || y >= Height) return false;
            if (y >= 0 && _board[x, y] >= 0) return false;
        }
        return true;
    }

    private int GravityTicks => Math.Max(3, 40 - (_level - 1) * 4);

    public override void Update(GameInput input)
    {
        if (Over) return;

        if (input.Repeating(PlayerButtons.Moveleft) && Fits(_px - 1, _py, _rot)) { _px--; Dirty = true; }
        if (input.Repeating(PlayerButtons.Moveright) && Fits(_px + 1, _py, _rot)) { _px++; Dirty = true; }

        if (input.Down(PlayerButtons.Forward))
        {
            int rot = (_rot + 1) % 4;
            foreach (int kick in new[] { 0, -1, 1, -2, 2 })
                if (Fits(_px + kick, _py, rot)) { _px += kick; _rot = rot; Dirty = true; break; }
        }

        if (input.Down(PlayerButtons.Use))
        {
            int dropped = 0;
            while (Fits(_px, _py + 1, _rot)) { _py++; dropped++; }
            Score += dropped * 2;
            Lock();
            return;
        }

        bool soft = input.Repeating(PlayerButtons.Back);
        if (soft || ++_gravityTimer >= GravityTicks)
        {
            _gravityTimer = 0;
            if (Fits(_px, _py + 1, _rot))
            {
                _py++;
                if (soft) Score += 1;
            }
            else Lock();
            Dirty = true;
        }
    }

    private void Lock()
    {
        foreach (var (x, y) in Cells(_px, _py, _rot))
        {
            if (y < 0) { Over = true; Dirty = true; return; }
            _board[x, y] = _piece;
        }

        int cleared = 0;
        for (int y = Height - 1; y >= 0; y--)
        {
            bool full = true;
            for (int x = 0; x < Width && full; x++) full = _board[x, y] >= 0;
            if (!full) continue;

            cleared++;
            for (int yy = y; yy > 0; yy--)
                for (int x = 0; x < Width; x++) _board[x, yy] = _board[x, yy - 1];
            for (int x = 0; x < Width; x++) _board[x, 0] = -1;
            y++; // check the row that moved down into this one
        }

        if (cleared > 0)
        {
            Score += LinePoints[cleared] * _level;
            _lines += cleared;
            _level = 1 + _lines / 10;
        }
        Spawn();
        Dirty = true;
    }

    public override void PrepareFrame()
    {
        _active.Clear();
        _ghost.Clear();
        if (Over) return;
        foreach (var c in Cells(_px, _py, _rot)) _active.Add(c);
        int gy = _py;
        while (Fits(_px, gy + 1, _rot)) gy++;
        foreach (var c in Cells(_px, gy, _rot)) _ghost.Add(c);
    }

    public override byte Cell(int x, int y)
    {
        if (_active.Contains((x, y))) return Kinds[_piece];
        int b = _board[x, y];
        if (b >= 0) return _coloredStack ? Kinds[b] : K.Stack;
        if (_ghost.Contains((x, y))) return K.GhostPiece;
        return K.Empty;
    }

    public override byte[,]? Preview
    {
        get
        {
            var p = new byte[4, 2];
            int dy = _next == 0 ? -1 : 0;
            foreach (var (x, y) in ShapeCells(_next, 0, dy, 0))
                if (x is >= 0 and < 4 && y is >= 0 and < 2) p[x, y] = Kinds[_next];
            return p;
        }
    }

    public override string HudSubtitle(Func<string, string> t) => $"{t("hud.level_long")} {_level}";
    public override IEnumerable<(string, string)> HudStats(Func<string, string> t) =>
        [(t("hud.lines"), $"{_lines}"), (t("hud.level_long"), $"{_level}")];
    public override IEnumerable<(string, string)> HudControls(Func<string, string> t) =>
        [(t("ctl.move"), "A D"), (t("ctl.rotate"), "W"), (t("ctl.down"), "S"), (t("ctl.drop"), "E")];
    public override float HudProgress => _lines % 10 / 10f;
    public override bool HasProgress => true;

    public override string HeaderExtra(Func<string, string> t) =>
        $" <font color='gray'>►</font><font color='{K.HtmlColors[Kinds[_next]]}'>{Names[_next]}</font>" +
        $" <font color='gray'>{t("hud.level")}</font>{_level}";
}
