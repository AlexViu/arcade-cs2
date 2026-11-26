using CounterStrikeSharp.API;

namespace Arcade.Games;

/// <summary>
/// Find the mines: WASD moves the cursor, E opens a cell (or its neighbours when the flags around a number are complete),
/// F places a flag. The first cell opened is never a mine.
/// </summary>
public sealed class Mines : Game
{
    private readonly int _mineCount;
    private bool[,] _mine = null!, _open = null!, _flag = null!;
    private int[,] _count = null!;
    private int _cx, _cy, _opened, _flags, _ticks;
    private bool _placed, _won;
    private (int X, int Y) _boom = (-1, -1);

    public Mines(int width, int height, int mines)
    {
        Width = Math.Clamp(width, 6, 12);
        Height = Math.Clamp(height, 6, 12);
        _mineCount = Math.Clamp(mines, 1, Width * Height / 3);
        Reset();
    }

    public override string Id => "mines";
    public override string TitleColor => "#ff8c1a";
    public override byte Icon => K.Orange;
    public override bool Won => _won;

    public override void Reset()
    {
        _mine = new bool[Width, Height];
        _open = new bool[Width, Height];
        _flag = new bool[Width, Height];
        _count = new int[Width, Height];
        _cx = Width / 2; _cy = Height / 2;
        _opened = _flags = _ticks = 0;
        _placed = _won = false;
        _boom = (-1, -1);
        Score = 0; Over = false;
        Dirty = true;
    }

    private void PlaceMines(int sx, int sy)
    {
        var free = new List<(int X, int Y)>();
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                if (Math.Abs(x - sx) > 1 || Math.Abs(y - sy) > 1) free.Add((x, y));

        for (int i = 0; i < _mineCount && free.Count > 0; i++)
        {
            int j = Random.Shared.Next(free.Count);
            var (x, y) = free[j];
            free[j] = free[^1];
            free.RemoveAt(free.Count - 1);
            _mine[x, y] = true;
        }

        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                foreach (var (nx, ny) in Neighbours(x, y))
                    if (_mine[nx, ny]) _count[x, y]++;
        _placed = true;
    }

    private IEnumerable<(int X, int Y)> Neighbours(int x, int y)
    {
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                int nx = x + dx, ny = y + dy;
                if (nx >= 0 && nx < Width && ny >= 0 && ny < Height) yield return (nx, ny);
            }
    }

    public override void Update(GameInput input)
    {
        if (Over) return;
        if (_placed && ++_ticks % 64 == 0) Dirty = true; // the clock in the side panel

        int ox = _cx, oy = _cy;
        if (input.Repeating(PlayerButtons.Moveleft)) _cx = Math.Max(0, _cx - 1);
        if (input.Repeating(PlayerButtons.Moveright)) _cx = Math.Min(Width - 1, _cx + 1);
        if (input.Repeating(PlayerButtons.Forward)) _cy = Math.Max(0, _cy - 1);
        if (input.Repeating(PlayerButtons.Back)) _cy = Math.Min(Height - 1, _cy + 1);
        if (_cx != ox || _cy != oy) Dirty = true;

        if (input.Down(PlayerButtons.Inspect) && !_open[_cx, _cy])
        {
            _flag[_cx, _cy] = !_flag[_cx, _cy];
            _flags += _flag[_cx, _cy] ? 1 : -1;
            Dirty = true;
        }

        if (input.Down(PlayerButtons.Use))
        {
            if (!_placed) PlaceMines(_cx, _cy);
            if (_open[_cx, _cy]) Chord(_cx, _cy);
            else Reveal(_cx, _cy);
            Dirty = true;
        }
    }

    /// <summary>On an open number whose flags are all placed, opens the other neighbours.</summary>
    private void Chord(int x, int y)
    {
        int flags = Neighbours(x, y).Count(n => _flag[n.X, n.Y]);
        if (flags != _count[x, y]) return;
        foreach (var (nx, ny) in Neighbours(x, y))
            if (!Over) Reveal(nx, ny);
    }

    private void Reveal(int sx, int sy)
    {
        if (_open[sx, sy] || _flag[sx, sy]) return;
        if (_mine[sx, sy])
        {
            _boom = (sx, sy);
            Over = true;
            return;
        }

        // Flood fill from cells with no mines around
        var stack = new Stack<(int X, int Y)>();
        stack.Push((sx, sy));
        while (stack.Count > 0)
        {
            var (x, y) = stack.Pop();
            if (_open[x, y] || _flag[x, y] || _mine[x, y]) continue;
            _open[x, y] = true;
            _opened++;
            Score += 10;
            if (_count[x, y] == 0)
                foreach (var n in Neighbours(x, y)) stack.Push(n);
        }

        if (_opened == Width * Height - _mineCount)
        {
            _won = true;
            Over = true;
            Score += Math.Max(0, 3000 - _ticks / 64 * 10); // faster wins are worth more
        }
    }

    public override byte Cell(int x, int y)
    {
        if (_open[x, y]) return K.Open;
        if (Over && _mine[x, y]) return (x, y) == _boom ? K.Boom : _flag[x, y] ? K.Flag : K.Mine;
        return _flag[x, y] ? K.Flag : K.Hidden;
    }

    public override (string Text, string? Class) CellText(int x, int y)
    {
        if (_open[x, y]) return _count[x, y] > 0 ? ($"{_count[x, y]}", $"n{_count[x, y]}") : ("", null);
        if (Over && _mine[x, y] && !_flag[x, y]) return ("●", "nm");
        if (_flag[x, y]) return ("▲", "nf");
        return ("", null);
    }

    public override bool Cursor(int x, int y) => !Over && x == _cx && y == _cy;

    public override IEnumerable<(string, string)> HudStats(Func<string, string> t) =>
        [(t("hud.mines"), $"{_mineCount - _flags}"), (t("hud.time"), $"{_ticks / 64}s")];
    public override IEnumerable<(string, string)> HudControls(Func<string, string> t) =>
        [(t("ctl.cursor"), "W A S D"), (t("ctl.open"), "E"), (t("ctl.flag"), "F")];
    public override bool HasProgress => true;
    public override float HudProgress => Width * Height == _mineCount ? 0 : (float)_opened / (Width * Height - _mineCount);
}
