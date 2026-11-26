using CounterStrikeSharp.API;

namespace Arcade.Games;

/// <summary>
/// Maze chase: eat every dot while four enemies hunt you. Power dots turn them blue for a few seconds so you can eat
/// them. Row 10 wraps around at both sides. Only drawn in the Panorama HUD (the board is too tall for the center HTML).
/// </summary>
public sealed class Maze : Game
{
    // # wall  . dot  o power dot  - gate of the enemy house  G enemy start  P player start
    private static readonly string[] Map =
    [
        "###################",
        "#........#........#",
        "#o##.###.#.###.##o#",
        "#.##.###.#.###.##.#",
        "#.................#",
        "#....#.#####.#....#",
        "#.##.#.......#.##.#",
        "#.##...##.##...##.#",
        "#....#.......#....#",
        "#.##.#.##-##.#.##.#",
        ".......#GGG#.......",
        "#.##.#.#####.#.##.#",
        "#....#.......#....#",
        "#.##.#.#####.#.##.#",
        "#........P........#",
        "#.##.###.#.###.##.#",
        "#o.#...........#.o#",
        "##.#.#.#####.#.#.##",
        "#....#...#...#....#",
        "#.................#",
        "###################",
    ];

    private static readonly (int X, int Y)[] Dirs = [(0, -1), (-1, 0), (0, 1), (1, 0)];
    private static readonly (int X, int Y)[] Corners = [(17, 1), (1, 1), (17, 19), (1, 19)];
    private static readonly byte[] EnemyKinds = [K.Enemy1, K.Enemy2, K.Enemy3, K.Enemy4];
    private const int Fps = 64;

    private sealed class Enemy
    {
        public int X, Y, PrevX, PrevY, Timer, ReleaseAt;
        public (int X, int Y) Dir = (-1, 0);
        public bool InHouse, Scared;
    }

    private readonly char[,] _tiles;
    private readonly Enemy[] _enemies = Enumerable.Range(0, 4).Select(_ => new Enemy()).ToArray();
    private (int X, int Y) _hero, _heroPrev, _heroStart, _dir, _want;
    private readonly List<(int X, int Y)> _houseStarts = new();
    private int _dots, _heroTimer, _ticks, _fright, _combo, _lives, _level, _pause;
    private readonly Dictionary<(int, int), byte> _frame = new();

    public Maze()
    {
        Width = Map[0].Length;
        Height = Map.Length;
        _tiles = new char[Width, Height];
        Reset();
    }

    public override string Id => "maze";
    public override string TitleColor => "#ffe600";
    public override byte Icon => K.Hero;

    public override void Reset()
    {
        Score = 0; Over = false; _lives = 3; _level = 1;
        LoadMap();
        ResetPositions();
        Dirty = true;
    }

    private void LoadMap()
    {
        _houseStarts.Clear();
        _dots = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                char c = Map[y][x];
                if (c == 'P') { _heroStart = (x, y); c = ' '; }
                else if (c == 'G') { _houseStarts.Add((x, y)); c = ' '; }
                else if (c is '.' or 'o') _dots++;
                _tiles[x, y] = c;
            }
    }

    private void ResetPositions()
    {
        _hero = _heroPrev = _heroStart;
        _dir = (-1, 0);
        _want = _dir;
        _heroTimer = 0; _ticks = 0; _fright = 0; _combo = 0;
        _pause = Fps; // a short breath before moving

        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            // The first enemy starts outside, above the gate; the rest wait in the house
            (e.X, e.Y) = i == 0 ? (9, 8) : _houseStarts[(i - 1) % _houseStarts.Count];
            e.PrevX = e.X; e.PrevY = e.Y;
            e.InHouse = i != 0;
            e.Scared = false;
            e.Dir = (-1, 0);
            e.Timer = 0;
            e.ReleaseAt = i * 3 * Fps;
        }
    }

    private bool Wrap(ref int x)
    {
        if (x < 0) { x = Width - 1; return true; }
        if (x >= Width) { x = 0; return true; }
        return true;
    }

    private bool Open(int x, int y, bool gateOk)
    {
        if (y < 0 || y >= Height) return false;
        Wrap(ref x);
        char c = _tiles[x, y];
        return c != '#' && (gateOk || c != '-');
    }

    private int HeroTicks => Math.Max(5, 8 - _level / 2);
    private int EnemyTicks(Enemy e) => e.Scared ? 13 : e.InHouse ? 9 : Math.Max(6, 9 - _level / 2);
    private bool Scatter => _ticks / Fps % 27 < 7; // 7 s going to their corners, then 20 s hunting

    public override void Update(GameInput input)
    {
        if (Over) return;

        if (input.Down(PlayerButtons.Forward)) _want = (0, -1);
        if (input.Down(PlayerButtons.Back)) _want = (0, 1);
        if (input.Down(PlayerButtons.Moveleft)) _want = (-1, 0);
        if (input.Down(PlayerButtons.Moveright)) _want = (1, 0);

        if (_pause > 0) { _pause--; return; }
        _ticks++;

        if (_fright > 0)
        {
            _fright--;
            if (_fright == 0) foreach (var e in _enemies) e.Scared = false;
            if (_fright < 2 * Fps && _fright % 16 == 0) Dirty = true; // blinking
        }

        _heroPrev = _hero;
        if (++_heroTimer >= HeroTicks)
        {
            _heroTimer = 0;
            StepHero();
        }

        for (int i = 0; i < _enemies.Length; i++)
        {
            var e = _enemies[i];
            e.PrevX = e.X; e.PrevY = e.Y;
            if (++e.Timer >= EnemyTicks(e))
            {
                e.Timer = 0;
                StepEnemy(i, e);
            }
        }

        Collide();
    }

    private void StepHero()
    {
        if (Open(_hero.X + _want.X, _hero.Y + _want.Y, false)) _dir = _want;
        int nx = _hero.X + _dir.X, ny = _hero.Y + _dir.Y;
        if (!Open(nx, ny, false)) return;
        Wrap(ref nx);
        _hero = (nx, ny);
        Dirty = true;

        char c = _tiles[nx, ny];
        if (c == '.') { Score += 10; Eat(nx, ny); }
        else if (c == 'o')
        {
            Score += 50;
            Eat(nx, ny);
            _fright = Math.Max(2 * Fps, 7 * Fps - (_level - 1) * Fps / 2);
            _combo = 0;
            foreach (var e in _enemies)
                if (!e.InHouse) { e.Scared = true; e.Dir = (-e.Dir.X, -e.Dir.Y); }
        }
    }

    private void Eat(int x, int y)
    {
        _tiles[x, y] = ' ';
        if (--_dots > 0) return;
        // Board cleared: next level, a little faster
        Score += 500;
        _level++;
        LoadMap();
        ResetPositions();
    }

    private void StepEnemy(int index, Enemy e)
    {
        Dirty = true;
        if (e.InHouse)
        {
            if (_ticks < e.ReleaseAt) return;
            // Out through the gate: line up with it, then go up
            if (e.X != 9) e.X += Math.Sign(9 - e.X);
            else if (e.Y > 8) e.Y--;
            if (e.X == 9 && e.Y == 8) { e.InHouse = false; e.Dir = Random.Shared.Next(2) == 0 ? (-1, 0) : (1, 0); }
            return;
        }

        var options = Dirs.Where(d => (d.X != -e.Dir.X || d.Y != -e.Dir.Y) && Open(e.X + d.X, e.Y + d.Y, false)).ToList();
        if (options.Count == 0) options.Add((-e.Dir.X, -e.Dir.Y));

        (int X, int Y) choice;
        if (e.Scared) choice = options[Random.Shared.Next(options.Count)];
        else
        {
            var target = Target(index, e);
            choice = options.MinBy(d =>
            {
                int dx = e.X + d.X - target.X, dy = e.Y + d.Y - target.Y;
                return dx * dx + dy * dy;
            });
        }

        e.Dir = choice;
        int nx = e.X + choice.X;
        Wrap(ref nx);
        e.X = nx;
        e.Y += choice.Y;
    }

    /// <summary>Each enemy hunts differently: straight at you, ahead of you, from the far side, or wandering.</summary>
    private (int X, int Y) Target(int index, Enemy e)
    {
        if (Scatter) return Corners[index];
        switch (index)
        {
            case 0: return _hero;
            case 1: return (_hero.X + _dir.X * 4, _hero.Y + _dir.Y * 4);
            case 2:
                var lead = _enemies[0];
                return (2 * _hero.X - lead.X, 2 * _hero.Y - lead.Y);
            default:
                int dx = e.X - _hero.X, dy = e.Y - _hero.Y;
                return dx * dx + dy * dy > 36 ? _hero : Corners[index];
        }
    }

    private void Collide()
    {
        foreach (var e in _enemies)
        {
            bool same = e.X == _hero.X && e.Y == _hero.Y;
            bool crossed = e.X == _heroPrev.X && e.Y == _heroPrev.Y && e.PrevX == _hero.X && e.PrevY == _hero.Y;
            if (!same && !crossed) continue;

            if (e.Scared)
            {
                Score += 200 << Math.Min(_combo, 3);
                _combo++;
                (e.X, e.Y) = _houseStarts[1 % _houseStarts.Count];
                e.InHouse = true;
                e.Scared = false;
                e.ReleaseAt = _ticks + 3 * Fps;
                Dirty = true;
                continue;
            }

            _lives--;
            Dirty = true;
            if (_lives <= 0) { Over = true; return; }
            ResetPositions();
            return;
        }
    }

    public override void PrepareFrame()
    {
        _frame.Clear();
        bool blinkWhite = _fright > 0 && _fright < 2 * Fps && _fright / 16 % 2 == 0;
        for (int i = _enemies.Length - 1; i >= 0; i--)
        {
            var e = _enemies[i];
            _frame[(e.X, e.Y)] = e.Scared ? (blinkWhite ? K.White : K.Scared) : EnemyKinds[i];
        }
        _frame[_hero] = Over ? K.Dead : K.Hero;
    }

    public override byte Cell(int x, int y)
    {
        if (_frame.TryGetValue((x, y), out var k)) return k;
        return _tiles[x, y] switch
        {
            '#' => K.Wall,
            '.' => K.Dot,
            'o' => K.Power,
            '-' => K.Mid,
            _ => K.Empty,
        };
    }

    public override string HudSubtitle(Func<string, string> t) => $"{t("hud.level_long")} {_level}";
    public override IEnumerable<(string, string)> HudStats(Func<string, string> t) =>
        [(t("hud.lives_long"), $"{_lives}"), (t("hud.dots"), $"{_dots}")];
    public override IEnumerable<(string, string)> HudControls(Func<string, string> t) => [(t("ctl.move"), "W A S D")];
}
