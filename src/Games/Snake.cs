using CounterStrikeSharp.API;

namespace Arcade.Games;

public sealed class Snake : Game
{
    private readonly LinkedList<(int X, int Y)> _body = new();
    private readonly HashSet<(int, int)> _occupied = new();
    private readonly Queue<(int X, int Y)> _turns = new();
    private (int X, int Y) _dir, _food;
    private int _timer;

    public Snake(int width, int height)
    {
        Width = Math.Clamp(width, 8, 30);
        Height = Math.Clamp(height, 6, 21);
        Reset();
    }

    public override string Id => "snake";
    public override string TitleColor => "#33dd33";
    public override byte Icon => K.Green;

    public override void Reset()
    {
        _body.Clear(); _occupied.Clear(); _turns.Clear();
        int y = Height / 2;
        for (int x = 3; x >= 1; x--) { _body.AddLast((x, y)); _occupied.Add((x, y)); }
        _dir = (1, 0);
        Score = 0; Over = false; _timer = 0;
        PlaceFood();
        Dirty = true;
    }

    private void PlaceFood()
    {
        var free = new List<(int, int)>();
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                if (!_occupied.Contains((x, y))) free.Add((x, y));
        if (free.Count == 0) { Over = true; return; }
        _food = free[Random.Shared.Next(free.Count)];
    }

    // Starts at ~7 moves/s and speeds up to ~16 moves/s
    private int StepTicks => Math.Max(4, 9 - Score / 4);

    public override void Update(GameInput input)
    {
        if (Over) return;

        if (input.Down(PlayerButtons.Forward)) Turn((0, -1));
        if (input.Down(PlayerButtons.Back)) Turn((0, 1));
        if (input.Down(PlayerButtons.Moveleft)) Turn((-1, 0));
        if (input.Down(PlayerButtons.Moveright)) Turn((1, 0));

        if (++_timer < StepTicks) return;
        _timer = 0;

        if (_turns.Count > 0) _dir = _turns.Dequeue();
        var head = _body.First!.Value;
        var next = (X: head.X + _dir.X, Y: head.Y + _dir.Y);

        bool eating = next == _food;
        if (!eating)
        {
            // The tail moves away this step, so the head may take its place
            var tail = _body.Last!.Value;
            _body.RemoveLast();
            _occupied.Remove(tail);
        }

        if (next.X < 0 || next.X >= Width || next.Y < 0 || next.Y >= Height || _occupied.Contains(next))
        {
            Over = true;
            Dirty = true;
            return;
        }

        _body.AddFirst(next);
        _occupied.Add(next);
        if (eating)
        {
            Score++;
            PlaceFood();
        }
        Dirty = true;
    }

    /// <summary>Queues up to two turns so quick "up, right" inputs between steps are not lost.</summary>
    private void Turn((int X, int Y) d)
    {
        var last = _turns.Count > 0 ? _turns.Last() : _dir;
        if (d == last || (d.X == -last.X && d.Y == -last.Y)) return;
        if (_turns.Count < 2) _turns.Enqueue(d);
    }

    public override byte Cell(int x, int y)
    {
        if ((x, y) == _body.First!.Value) return Over ? K.Dead : K.SnakeHead;
        if (_occupied.Contains((x, y))) return K.SnakeBody;
        if ((x, y) == _food) return K.Food;
        return K.Empty;
    }

    public override IEnumerable<(string, string)> HudStats(Func<string, string> t) => [(t("hud.length"), $"{_body.Count}")];
    public override IEnumerable<(string, string)> HudControls(Func<string, string> t) => [(t("ctl.steer"), "W A S D")];
}
