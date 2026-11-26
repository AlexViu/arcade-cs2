namespace Arcade.Games;

/// <summary>
/// What a board cell shows. In the Panorama HUD each kind is a CSS class "K{n}" on the cell
/// (see addon/arcade.css); in the center HTML it is a colour from <see cref="HtmlColors"/>.
/// </summary>
public static class K
{
    public const byte Empty = 0;
    public const byte Cyan = 1, Yellow = 2, Purple = 3, Green = 4, Red = 5, Blue = 6, Orange = 7; // pieces and accents
    public const byte GhostPiece = 8;   // where the falling block will land
    public const byte White = 9;        // pong ball, blinking scared enemy
    public const byte SnakeBody = 10, SnakeHead = 11;
    public const byte Mid = 12;         // pong net, maze gate
    public const byte Wall = 13, Dot = 14, Power = 15, Hero = 16;
    public const byte Enemy1 = 17, Enemy2 = 18, Enemy3 = 19, Enemy4 = 20, Scared = 21;
    public const byte Hidden = 22, Open = 23, Flag = 24, Mine = 25, Boom = 26; // mines
    public const byte Food = 27, Stack = 28, Dead = 29;

    public const int Count = 30;

    public static readonly string[] HtmlColors =
    [
        "", "#00e5ff", "#ffd500", "#b24dff", "#33dd33", "#ff3b3b", "#3b6bff", "#ff8c1a",
        "#555555", "#ffffff", "#33bb33", "#b6ff6b", "#3a3a3a",
        "#2a44d8", "#ffd8a0", "#ffd8a0", "#ffe600",
        "#ff3b3b", "#ff8ad8", "#00e5ff", "#ffaa33", "#3b6bff",
        "#56607a", "#20252f", "#ff8c1a", "#ff3b3b", "#ff3b3b",
        "#ff3b3b", "#8a8a8a", "#ff3b3b",
    ];
}
