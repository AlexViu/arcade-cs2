using CounterStrikeSharp.API;

namespace Arcade.Games;

/// <summary>
/// Against the CPU (left paddle, three misses ends the game) or against another player (versus: the challenger is on
/// the left, first to <see cref="VersusPoints"/> wins). In versus the left player's session calls <see cref="Update"/>
/// and the right player's input arrives through <see cref="RightInput"/>.
/// </summary>
public sealed class Pong : Game
{
    private const int Paddle = 3;
    private const int StartLives = 3;
    public const int VersusPoints = 5;

    private float _bx, _by, _vx, _vy;
    private int _left, _right, _lives, _serveTimer, _cpuTimer, _moveTimerL, _moveTimerR, _hits;

    public bool Versus { get; }
    public int LeftPoints { get; private set; }
    public int RightPoints { get; private set; }
    /// <summary>0 while playing, 1 left won, 2 right won.</summary>
    public int Winner { get; private set; }
    public GameInput RightInput { get; set; }

    public Pong(int width, int height, bool versus = false)
    {
        Width = Math.Clamp(width, 12, 30);
        Height = Math.Clamp(height, 6, 21);
        Versus = versus;
        Reset();
    }

    public override string Id => "pong";
    public override string TitleColor => "#00e5ff";
    public override byte Icon => K.Cyan;

    public override void Reset()
    {
        _left = _right = (Height - Paddle) / 2;
        _lives = StartLives;
        Score = 0; Over = false; _hits = 0;
        LeftPoints = RightPoints = 0; Winner = 0;
        Serve(Random.Shared.Next(2) == 0 ? 1 : -1);
        Dirty = true;
    }

    /// <summary>Ends a versus match early (the other player left): <paramref name="winner"/> 1 = left, 2 = right.</summary>
    public void Forfeit(int winner)
    {
        if (Over) return;
        Winner = winner;
        Over = true;
        Dirty = true;
    }

    private void Serve(int dir)
    {
        _bx = Width / 2f;
        _by = Height / 2f;
        float speed = 0.22f + _hits * 0.005f;
        _vx = dir * Math.Min(speed, 0.4f);
        _vy = (Random.Shared.NextSingle() - 0.5f) * 0.3f;
        _serveTimer = 48;
    }

    private bool MovePaddle(ref int paddle, ref int timer, GameInput input)
    {
        if (++timer < 3 && !input.Down(PlayerButtons.Forward | PlayerButtons.Back)) return false;
        int before = paddle;
        if (input.Holding(PlayerButtons.Forward)) paddle--;
        if (input.Holding(PlayerButtons.Back)) paddle++;
        paddle = Math.Clamp(paddle, 0, Height - Paddle);
        if (paddle == before) return false;
        timer = 0;
        return true;
    }

    public override void Update(GameInput input)
    {
        if (Over) return;

        if (MovePaddle(ref _left, ref _moveTimerL, input)) Dirty = true;

        if (Versus)
        {
            if (MovePaddle(ref _right, ref _moveTimerR, RightInput)) Dirty = true;
        }
        else if (++_cpuTimer >= Math.Max(3, 6 - Score / 3))
        {
            // The CPU follows the ball a little slower than it would need to be perfect
            _cpuTimer = 0;
            float target = _vx > 0 ? _by : Height / 2f;
            int center = _right + Paddle / 2;
            if (target < center - 0.5f) _right--;
            else if (target > center + 0.5f) _right++;
            _right = Math.Clamp(_right, 0, Height - Paddle);
            Dirty = true;
        }

        if (_serveTimer > 0) { _serveTimer--; return; }

        int oldX = (int)_bx, oldY = (int)_by;
        _bx += _vx;
        _by += _vy;

        if (_by < 0) { _by = -_by; _vy = -_vy; }
        if (_by >= Height) { _by = 2 * Height - _by - 0.01f; _vy = -_vy; }

        // Left paddle at x = 0, right paddle at x = Width-1
        if (_bx < 1 && _vx < 0)
        {
            int y = (int)_by;
            if (y >= _left && y < _left + Paddle)
            {
                Bounce(y - _left);
                if (!Versus) Score++;
                _bx = 1;
            }
            else if (_bx < 0) PointFor(right: true);
        }
        else if (_bx >= Width - 1 && _vx > 0)
        {
            int y = (int)_by;
            if (y >= _right && y < _right + Paddle)
            {
                Bounce(y - _right);
                _bx = Width - 1.01f;
            }
            else if (_bx >= Width) PointFor(right: false);
        }

        if ((int)_bx != oldX || (int)_by != oldY) Dirty = true;
    }

    private void PointFor(bool right)
    {
        Dirty = true;
        if (Versus)
        {
            if (right) RightPoints++; else LeftPoints++;
            Score = LeftPoints;
            if (LeftPoints >= VersusPoints || RightPoints >= VersusPoints)
            {
                Winner = LeftPoints > RightPoints ? 1 : 2;
                Over = true;
            }
            else Serve(right ? 1 : -1); // serve towards whoever lost the point
            return;
        }

        if (right)
        {
            _lives--;
            if (_lives <= 0) Over = true;
            else Serve(1);
        }
        else
        {
            Score += 3; // beating the CPU is worth more than a return
            Serve(-1);
        }
    }

    /// <summary>Reverses the ball and angles it by where it hit the paddle (0 = top cell).</summary>
    private void Bounce(int hit)
    {
        _hits++;
        float speed = Math.Min(Math.Abs(_vx) * 1.05f, 0.5f);
        _vx = _vx > 0 ? -speed : speed;
        _vy = (hit - 1) * 0.18f + (Random.Shared.NextSingle() - 0.5f) * 0.06f;
    }

    public override byte Cell(int x, int y)
    {
        int bx = Math.Clamp((int)_bx, 0, Width - 1), by = Math.Clamp((int)_by, 0, Height - 1);
        if (x == bx && y == by && !Over) return K.White;
        if (x == 0 && y >= _left && y < _left + Paddle) return K.Cyan;
        if (x == Width - 1 && y >= _right && y < _right + Paddle) return K.Red;
        if (x == Width / 2 && y % 2 == 0) return K.Mid;
        return K.Empty;
    }

    public override IEnumerable<(string, string)> HudStats(Func<string, string> t) =>
        Versus ? [] : [(t("hud.lives_long"), $"{Math.Max(0, _lives)}")];
    public override IEnumerable<(string, string)> HudControls(Func<string, string> t) => [(t("ctl.paddle"), "W S")];

    public override string HeaderExtra(Func<string, string> t) => Versus
        ? $" <font color='#00e5ff'>{LeftPoints}</font> - <font color='#ff3b3b'>{RightPoints}</font>"
        : $" <font color='gray'>{t("hud.lives")}</font> <font color='#ff3b3b'>{Math.Max(0, _lives)}</font>";
}
