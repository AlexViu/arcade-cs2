using System.Text;
using CounterStrikeSharp.API;

namespace Arcade.Games;

/// <summary>Buttons for one tick: <see cref="Pressed"/> fires once per press, <see cref="Repeat"/> also while held (like a keyboard).</summary>
public readonly record struct GameInput(PlayerButtons Pressed, PlayerButtons Held, PlayerButtons Repeat)
{
    public bool Down(PlayerButtons b) => (Pressed & b) != 0;
    public bool Repeating(PlayerButtons b) => (Repeat & b) != 0;
    public bool Holding(PlayerButtons b) => (Held & b) != 0;
}

/// <summary>A minigame advanced once per server tick (64/s) and drawn as a grid of cells (<see cref="K"/>).</summary>
public abstract class Game
{
    /// <summary>Also the translation key suffix ("game.{Id}") and the board CSS class ("G{Id}").</summary>
    public abstract string Id { get; }
    public abstract string TitleColor { get; }
    /// <summary>Accent of the game in menus (a <see cref="K"/> kind).</summary>
    public abstract byte Icon { get; }

    public int Width { get; protected init; }
    public int Height { get; protected init; }

    public int Score { get; protected set; }
    public bool Over { get; protected set; }
    public virtual bool Won => false;

    /// <summary>Set whenever the picture changed, so the HUD is only redrawn when needed.</summary>
    public bool Dirty { get; set; } = true;

    public abstract void Reset();
    public abstract void Update(GameInput input);

    /// <summary>Called once before a frame is drawn, to cache what <see cref="Cell"/> needs.</summary>
    public virtual void PrepareFrame() { }
    public abstract byte Cell(int x, int y);
    /// <summary>Text drawn on a cell (mine counts) and its CSS class; only the Panorama HUD shows it.</summary>
    public virtual (string Text, string? Class) CellText(int x, int y) => ("", null);
    public virtual bool Cursor(int x, int y) => false;
    /// <summary>4x2 preview (next block) or null.</summary>
    public virtual byte[,]? Preview => null;

    // ---- Side panel / RandomPicksHud panel ----
    public virtual string HudSubtitle(Func<string, string> t) => "";
    /// <summary>Rows after score and best (next piece, lives...).</summary>
    public virtual IEnumerable<(string Text, string Value)> HudStats(Func<string, string> t) => [];
    /// <summary>Control rows (action, keys), without the common "menu" row.</summary>
    public abstract IEnumerable<(string Text, string Value)> HudControls(Func<string, string> t);
    public virtual float HudProgress => 0f;
    public virtual bool HasProgress => false;

    /// <summary>Extra text for the header line of the center HTML.</summary>
    public virtual string HeaderExtra(Func<string, string> t) => "";

    /// <summary>The board in the center HTML: the same glyph in every cell, so empty and full cells keep the same width.</summary>
    public void RenderHtml(StringBuilder sb, ArcadeConfig cfg)
    {
        PrepareFrame();
        sb.Append("<font class='").Append(cfg.GridFontClass).Append("'>");
        for (int y = 0; y < Height; y++)
        {
            string? run = null;
            int runLen = 0;
            for (int x = 0; x < Width; x++)
            {
                byte k = Cell(x, y);
                string c = k == K.Empty ? cfg.EmptyColor : K.HtmlColors[k];
                if (c != run)
                {
                    Flush(sb, run, runLen, cfg.Cell);
                    run = c;
                    runLen = 0;
                }
                runLen++;
            }
            Flush(sb, run, runLen, cfg.Cell);
            sb.Append("<br>");
        }
        sb.Append("</font>");
    }

    private static void Flush(StringBuilder sb, string? color, int count, string glyph)
    {
        if (color is null || count == 0) return;
        sb.Append("<font color='").Append(color).Append("'>");
        for (int i = 0; i < count; i++) sb.Append(glyph);
        sb.Append("</font>");
    }
}
