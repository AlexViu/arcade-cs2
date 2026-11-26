using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace Arcade;

public class ArcadeConfig : BasePluginConfig
{
    /// <summary>Language of all texts (lang/<language>.json), like StoreHud. Empty: each player's own language.</summary>
    [JsonPropertyName("Language")] public string Language { get; set; } = "es";

    /// <summary>Chat hint telling dead players about !arcade.</summary>
    [JsonPropertyName("DeathHint")] public bool DeathHint { get; set; } = true;
    /// <summary>Do not repeat the death hint to the same player more often than this.</summary>
    [JsonPropertyName("DeathHintCooldownSeconds")] public int DeathHintCooldownSeconds { get; set; } = 300;
    /// <summary>Announce in chat when someone beats the record of a game.</summary>
    [JsonPropertyName("AnnounceRecords")] public bool AnnounceRecords { get; set; } = true;
    /// <summary>Seconds a Pong challenge waits for !aceptar.</summary>
    [JsonPropertyName("ChallengeSeconds")] public int ChallengeSeconds { get; set; } = 30;

    // ---- Panorama HUD (the Arcade panel inside RandomPicksHud's layout, published in the Workshop addon) ----

    /// <summary>
    /// Draw the games in the Arcade panel of the HUD. Turn it on only once the addon with that panel is published,
    /// otherwise players see nothing. Off: RandomPicksHud menu panel + center HTML (or only center HTML).
    /// </summary>
    [JsonPropertyName("Panorama")] public bool Panorama { get; set; } = false;
    /// <summary>Layout of the custom_hud_layout entity to write into (RandomPicksHud's).</summary>
    [JsonPropertyName("HudLayout")] public string HudLayout { get; set; } = "panorama/layout/custom_game/randompicks_hud.xml";
    /// <summary>Most board updates sent to one player per tick; a big redraw is spread over several ticks.</summary>
    [JsonPropertyName("HudCellsPerTick")] public int HudCellsPerTick { get; set; } = 40;
    [JsonPropertyName("Mines")] public int Mines { get; set; } = 22;

    // ---- Without the Panorama panel ----

    /// <summary>Menu, score and controls in the RandomPicksHud menu panel when that plugin is installed (players can turn it off there).</summary>
    [JsonPropertyName("UseHud")] public bool UseHud { get; set; } = true;
    /// <summary>Glyph used for every cell of the center HTML; empty cells use the same glyph in EmptyColor so columns line up.</summary>
    [JsonPropertyName("Cell")] public string Cell { get; set; } = "■";
    [JsonPropertyName("EmptyColor")] public string EmptyColor { get; set; } = "#1e1e1e";
    /// <summary>Panorama font class of the grid (fontSize-xs, fontSize-s, fontSize-sm, fontSize-m...).</summary>
    [JsonPropertyName("GridFontClass")] public string GridFontClass { get; set; } = "fontSize-s";
    [JsonPropertyName("BlocksWidth")] public int BlocksWidth { get; set; } = 10;
    [JsonPropertyName("BlocksHeight")] public int BlocksHeight { get; set; } = 13;
    /// <summary>false draws the stack in grey, which makes the HTML much shorter.</summary>
    [JsonPropertyName("BlocksColoredStack")] public bool BlocksColoredStack { get; set; } = true;
    [JsonPropertyName("SnakeWidth")] public int SnakeWidth { get; set; } = 16;
    [JsonPropertyName("SnakeHeight")] public int SnakeHeight { get; set; } = 10;
    [JsonPropertyName("PongWidth")] public int PongWidth { get; set; } = 20;
    [JsonPropertyName("PongHeight")] public int PongHeight { get; set; } = 9;

    /// <summary>Ticks a held key waits before repeating, and between repeats.</summary>
    [JsonPropertyName("RepeatDelayTicks")] public int RepeatDelayTicks { get; set; } = 12;
    [JsonPropertyName("RepeatRateTicks")] public int RepeatRateTicks { get; set; } = 4;
}
