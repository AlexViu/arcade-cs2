using System.Text;
using Arcade.Games;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Utils;
using Microsoft.Extensions.Logging;

namespace Arcade;

/// <summary>
/// Retro minigames for players who are dead or spectating. Three ways to draw them, picked per player:
/// <list type="bullet">
/// <item>Panorama: the Arcade panel inside RandomPicksHud's layout (board, side panel, menu). Needs the Workshop addon.</item>
/// <item>RpMenu: RandomPicksHud's menu panel for menu/score/controls, board in the center HTML.</item>
/// <item>Html: everything in the center HTML.</item>
/// </list>
/// Input comes from the buttons of the controller's current pawn, which is the observer pawn while dead.
/// </summary>
public partial class ArcadePlugin : BasePlugin, IPluginConfig<ArcadeConfig>
{
    public override string ModuleName => "Arcade";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "Random Picks";
    public override string ModuleDescription => "Retro minigames while you wait to respawn";

    private const PlayerButtons Watched = PlayerButtons.Forward | PlayerButtons.Back | PlayerButtons.Moveleft |
                                          PlayerButtons.Moveright | PlayerButtons.Use | PlayerButtons.Reload |
                                          PlayerButtons.Inspect;
    private static readonly PlayerButtons[] Repeatable =
        [PlayerButtons.Forward, PlayerButtons.Back, PlayerButtons.Moveleft, PlayerButtons.Moveright];

    /// <summary>Ticks of ignored input after a game starts, so the E that chose it in the menu is not a hard drop.</summary>
    private const int StartGraceTicks = 10;

    // Board sizes of the Panorama panel; they must match addon/gen-arcade.sh
    private static readonly Dictionary<string, (int W, int H)> PanoramaSizes = new()
    {
        ["blocks"] = (10, 20), ["snake"] = (18, 14), ["pong"] = (21, 13), ["mines"] = (12, 12), ["maze"] = (19, 21),
    };
    private static readonly string[] AllGames = ["blocks", "snake", "pong", "mines", "maze"];
    private static readonly string[] HtmlGames = ["blocks", "snake", "pong"];
    private static readonly string[] BoardClasses = AllGames.Select(g => "G" + g).ToArray();
    private static readonly string[] KindClasses = Enumerable.Range(0, K.Count).Select(k => $"K{k}").ToArray();
    private static readonly string[] FillClasses = Enumerable.Range(0, 11).Select(i => $"p{i}").ToArray();
    private const int MenuRows = 5, StatRows = 2, KeyRows = 5;

    public ArcadeConfig Config { get; set; } = new();

    private enum Display { Panorama, RpMenu, Html }

    private sealed class Session
    {
        public CCSPlayerController Player = null!;
        public Display Mode;
        public Game? Game;            // null = choosing a game
        public int MenuIndex;
        public PlayerButtons Last;
        public readonly Dictionary<PlayerButtons, int> HeldTicks = new();
        public string Html = "";
        public bool MenuDirty = true;
        public int DrawnFrame = -1;   // game frame last drawn for this player
        public bool Pending;          // Panorama board not fully sent yet (budget)
        public string? HudKey;        // last view drawn in the RandomPicksHud panel
        public int Grace;
        public bool Reported;         // score of the finished game already sent to chat

        // Pong versus: both sessions share the game; the left (challenger) session advances it
        public Session? Opponent;
        public bool RightSide;
        public string? OpponentName;

        public string[] Games => Mode == Display.Panorama ? AllGames : HtmlGames;
    }

    private readonly Dictionary<int, Session> _sessions = new();
    private readonly Dictionary<Game, int> _frames = new();
    private readonly Dictionary<ulong, Dictionary<string, int>> _personalBest = new();
    private readonly Dictionary<string, (int Score, string Name)> _records = new();
    private readonly Dictionary<ulong, DateTime> _lastHint = new();
    private HudBridge? _hud;
    private PanoramaHud _pano = null!;

    public void OnConfigParsed(ArcadeConfig config) => Config = config;

    public override void Load(bool hotReload)
    {
        _pano = new PanoramaHud(Config.HudLayout);
        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientDisconnect>(OnDisconnect);
        RegisterListener<Listeners.OnMapStart>(_ => { _sessions.Clear(); _invites.Clear(); _pano.ForgetAll(); });
        AddTimer(0.5f, WatchHud, TimerFlags.REPEAT);
    }

    public override void OnAllPluginsLoaded(bool hotReload)
    {
        try { _hud = HudBridge.TryCreate(); }
        catch (Exception) { _hud = null; }
        Logger.LogInformation("Panorama panel: {P}. RandomPicksHud menu API: {R}",
            Config.Panorama ? "on" : "off", _hud is null ? "not found" : "found");
    }

    public override void Unload(bool hotReload)
    {
        foreach (var s in _sessions.Values.ToList())
            if (s.Player.IsValid) Close(s.Player);
        _sessions.Clear();
    }

    // ---- Commands ----

    [ConsoleCommand("css_arcade", "Play a retro minigame while dead")]
    [ConsoleCommand("css_juegos", "Play a retro minigame while dead")]
    [ConsoleCommand("css_bloques", "Play falling blocks while dead")]
    [ConsoleCommand("css_blocks", "Play falling blocks while dead")]
    [ConsoleCommand("css_snake", "Play Snake while dead")]
    [ConsoleCommand("css_buscaminas", "Play mines while dead")]
    [ConsoleCommand("css_mines", "Play mines while dead")]
    [ConsoleCommand("css_laberinto", "Play the maze while dead")]
    [ConsoleCommand("css_maze", "Play the maze while dead")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnArcadeCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (player is not { IsValid: true, IsBot: false }) return;
        string cmd = info.GetArg(0).ToLowerInvariant().Replace("css_", "");
        string? game = cmd switch
        {
            "bloques" or "blocks" => "blocks",
            "snake" => "snake",
            "buscaminas" or "mines" => "mines",
            "laberinto" or "maze" => "maze",
            _ => null,
        };
        Toggle(player, game);
    }

    /// <summary>!pong alone plays against the CPU; !pong &lt;name&gt; challenges another dead player.</summary>
    [ConsoleCommand("css_pong", "Play Pong while dead, or challenge someone: !pong <name>")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnPongCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (player is not { IsValid: true, IsBot: false }) return;
        if (info.ArgCount > 1 && !string.IsNullOrWhiteSpace(info.ArgString)) Challenge(player, info.ArgString.Trim());
        else Toggle(player, "pong");
    }

    private void Toggle(CCSPlayerController player, string? game)
    {
        if (_sessions.ContainsKey(player.Slot)) { Close(player); return; }
        if (IsAlive(player)) { Chat(player, "chat.only_dead"); return; }

        var s = Open(player);
        int index = game is null ? -1 : Array.IndexOf(s.Games, game);
        if (game is not null && index < 0) Chat(player, "chat.needs_hud");
        if (index >= 0) StartGame(s, index);
        else ShowMenu(s);
    }

    private Session Open(CCSPlayerController player)
    {
        var s = new Session { Player = player, Last = GetButtons(player), Mode = PickMode(player) };
        _sessions[player.Slot] = s;
        return s;
    }

    private Display PickMode(CCSPlayerController player)
    {
        if (Config.Panorama && _pano.Ensure()) return Display.Panorama;
        return HudFor(player) ? Display.RpMenu : Display.Html;
    }

    // ---- Events ----

    [GameEventHandler]
    public HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (player is not { IsValid: true }) return HookResult.Continue;
        int slot = player.Slot;
        // Spawn fires before the pawn is fully alive: check on the next frame
        Server.NextFrame(() =>
        {
            if (Utilities.GetPlayerFromSlot(slot) is { IsValid: true } p && IsAlive(p) && _sessions.ContainsKey(slot))
                Close(p);
        });
        return HookResult.Continue;
    }

    [GameEventHandler]
    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo info)
    {
        var player = @event.Userid;
        if (!Config.DeathHint || player is not { IsValid: true, IsBot: false } || _sessions.ContainsKey(player.Slot))
            return HookResult.Continue;

        var now = DateTime.UtcNow;
        if (_lastHint.TryGetValue(player.SteamID, out var last) && (now - last).TotalSeconds < Config.DeathHintCooldownSeconds)
            return HookResult.Continue;
        _lastHint[player.SteamID] = now;

        int slot = player.Slot;
        // A little later, so it is not lost among the kill messages; skip it if they already respawned
        AddTimer(2f, () =>
        {
            if (Utilities.GetPlayerFromSlot(slot) is { IsValid: true } p && !IsAlive(p) && !_sessions.ContainsKey(slot))
                Chat(p, "chat.death_hint");
        });
        return HookResult.Continue;
    }

    /// <summary>CS2 clears HUD texts of players already in the server when someone joins: resend everything.</summary>
    [GameEventHandler]
    public HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo info)
    {
        if (!Config.Panorama) return HookResult.Continue;
        AddTimer(2f, ResendAll);
        AddTimer(5f, ResendAll);
        return HookResult.Continue;
    }

    private void OnDisconnect(int slot)
    {
        if (_sessions.TryGetValue(slot, out var s)) EndVersus(s, left: true);
        _sessions.Remove(slot);
        _pano.Remove(slot);
        _invites.Remove(slot);
        foreach (var k in _invites.Where(kv => kv.Value.From == slot).Select(kv => kv.Key).ToList()) _invites.Remove(k);
    }

    private void WatchHud()
    {
        if (!Config.Panorama || !_sessions.Values.Any(s => s.Mode == Display.Panorama)) return;
        if (_pano.CheckRecreated()) MarkAllForRedraw();
    }

    private void ResendAll()
    {
        _pano.ForgetAll();
        MarkAllForRedraw();
    }

    private void MarkAllForRedraw()
    {
        foreach (var s in _sessions.Values)
        {
            s.DrawnFrame = -1;
            s.MenuDirty = true;
        }
    }

    // ---- Flow ----

    private void ShowMenu(Session s)
    {
        s.Game = null;
        s.MenuDirty = true;
        if (s.Mode != Display.RpMenu) return;

        var player = s.Player;
        string T(string key) => Loc(player, key);
        try
        {
            var items = s.Games.Select((id, i) =>
            {
                int pb = PersonalBest(player, id);
                return new HudBridge.Item(T("game." + id), pb > 0 ? $"{pb}" : "", _ => StartGame(s, i));
            });
            _hud!.OpenMenu(player, T("menu.title"), T("menu.subtitle"), items, () => OnHudMenuClosed(s));
            player.PrintToCenterHtml(" ");
        }
        catch (Exception ex)
        {
            Logger.LogWarning("RandomPicksHud menu failed, using center HTML: {Msg}", ex.Message);
            s.Mode = Display.Html;
        }
    }

    /// <summary>The player left the RandomPicksHud menu (its exit button, or another menu replaced it).</summary>
    private void OnHudMenuClosed(Session s)
    {
        if (s.Game is not null) return; // closed because a game started
        if (_sessions.TryGetValue(s.Player.Slot, out var current) && current == s)
            _sessions.Remove(s.Player.Slot);
    }

    private void StartGame(Session s, int index)
    {
        s.MenuIndex = index;
        SetGame(s, CreateGame(s.Games[index], s.Mode == Display.Panorama));
    }

    private void SetGame(Session s, Game game)
    {
        s.Game = game;
        s.Reported = false;
        s.Grace = StartGraceTicks;
        s.HudKey = null;
        s.DrawnFrame = -1;

        if (s.Mode == Display.RpMenu)
        {
            // Outside the menu's own callback; the game view is drawn by the next tick
            var player = s.Player;
            Server.NextFrame(() =>
            {
                if (!player.IsValid || !_sessions.TryGetValue(player.Slot, out var cur) || cur != s) return;
                try { if (_hud!.IsOpen(player)) _hud.Close(player); }
                catch (Exception) { }
                s.HudKey = null;
            });
        }
    }

    /// <summary>Back from a game to the menu (R).</summary>
    private void LeaveGame(Session s)
    {
        EndVersus(s, left: false);
        ReportScore(s);
        ShowMenu(s);
    }

    private void Close(CCSPlayerController player)
    {
        if (!_sessions.Remove(player.Slot, out var s)) return;
        EndVersus(s, left: false);
        ReportScore(s);
        if (!player.IsValid) return;

        switch (s.Mode)
        {
            case Display.Panorama:
                _pano.Class(player, _pano.For(player.Slot), "ar_root", "hidden", true);
                break;
            case Display.RpMenu:
                player.PrintToCenterHtml(" ");
                try
                {
                    if (_hud!.IsOpen(player)) _hud.Close(player);
                    else _hud.Hide(player);
                }
                catch (Exception) { }
                break;
            default:
                player.PrintToCenterHtml(" ");
                break;
        }
    }

    private Game CreateGame(string id, bool panorama)
    {
        if (panorama)
        {
            var (w, h) = PanoramaSizes[id];
            return id switch
            {
                "snake" => new Snake(w, h),
                "pong" => new Pong(w, h),
                "mines" => new Mines(w, h, Config.Mines),
                "maze" => new Maze(),
                _ => new Blocks(w, h, true),
            };
        }
        return id switch
        {
            "snake" => new Snake(Config.SnakeWidth, Config.SnakeHeight),
            "pong" => new Pong(Config.PongWidth, Config.PongHeight),
            _ => new Blocks(Config.BlocksWidth, Config.BlocksHeight, Config.BlocksColoredStack),
        };
    }

    // ---- Tick ----

    private void OnTick()
    {
        if (_sessions.Count == 0) return;
        var sessions = _sessions.Values.ToList();

        // 1. Input and game logic
        foreach (var s in sessions)
        {
            var player = s.Player;
            if (!player.IsValid) { OnDisconnect(player.Slot); continue; }

            var input = ReadInput(s, GetButtons(player));

            if (s.Game is null)
            {
                if (s.Mode != Display.RpMenu) UpdateMenu(s, input); // RandomPicksHud runs its own menu
                continue;
            }

            if (s.Grace > 0) { s.Grace--; input = default; }
            UpdateGame(s, input);
        }

        // 2. A new frame for every game that changed (a versus game is shared by two sessions)
        foreach (var s in sessions)
            if (s.Game is { Dirty: true } g)
            {
                g.Dirty = false;
                _frames[g] = _frames.GetValueOrDefault(g) + 1;
            }

        // 3. Drawing
        foreach (var s in sessions)
        {
            var player = s.Player;
            if (!player.IsValid || !_sessions.TryGetValue(player.Slot, out var cur) || cur != s) continue;
            if (s.Game is null && s.Mode == Display.RpMenu) continue;

            int frame = s.Game is null ? 0 : _frames.GetValueOrDefault(s.Game);
            bool changed = s.Game is null ? s.MenuDirty : frame != s.DrawnFrame;

            if (s.Mode == Display.Panorama)
            {
                if (changed || s.Pending) DrawPanorama(s);
                s.DrawnFrame = frame;
                continue;
            }

            if (changed) s.Html = RenderHtml(s);
            s.DrawnFrame = frame;
            if (s.Mode == Display.RpMenu && s.Game is not null) DrawRpPanel(s);

            // Center HTML fades out unless it is re-sent every tick
            player.PrintToCenterHtml(s.Html);
        }

        // Forget frames of games nobody plays any more
        if (_frames.Count > _sessions.Count * 2)
        {
            var live = _sessions.Values.Select(x => x.Game).Where(g => g is not null).ToHashSet();
            foreach (var g in _frames.Keys.Where(g => !live.Contains(g)).ToList()) _frames.Remove(g);
        }
    }

    private GameInput ReadInput(Session s, PlayerButtons now)
    {
        now &= Watched;
        var pressed = now & ~s.Last;
        s.Last = now;

        var repeat = pressed;
        foreach (var b in Repeatable)
        {
            if ((now & b) == 0) { s.HeldTicks[b] = 0; continue; }
            int t = s.HeldTicks.GetValueOrDefault(b) + 1;
            s.HeldTicks[b] = t;
            if (t > Config.RepeatDelayTicks && (t - Config.RepeatDelayTicks) % Math.Max(1, Config.RepeatRateTicks) == 0)
                repeat |= b;
        }
        return new GameInput(pressed, now, repeat);
    }

    private void UpdateMenu(Session s, GameInput input)
    {
        int n = s.Games.Length;
        if (input.Repeating(PlayerButtons.Forward)) { s.MenuIndex = (s.MenuIndex + n - 1) % n; s.MenuDirty = true; }
        if (input.Repeating(PlayerButtons.Back)) { s.MenuIndex = (s.MenuIndex + 1) % n; s.MenuDirty = true; }
        if (input.Down(PlayerButtons.Use)) StartGame(s, s.MenuIndex);
        else if (input.Down(PlayerButtons.Reload)) Close(s.Player);
    }

    private void UpdateGame(Session s, GameInput input)
    {
        var game = s.Game!;
        if (input.Down(PlayerButtons.Reload)) { LeaveGame(s); return; }

        if (game is Pong { Versus: true } pong)
        {
            if (pong.Over)
            {
                if (input.Down(PlayerButtons.Use)) LeaveGame(s);
                return;
            }
            if (s.RightSide) pong.RightInput = input;
            else pong.Update(input);
            if (pong.Over) AnnounceVersus(s, pong);
            return;
        }

        if (game.Over)
        {
            ReportScore(s);
            if (input.Down(PlayerButtons.Use)) { game.Reset(); s.Reported = false; }
            return;
        }

        game.Update(input);
        if (game.Over) game.Dirty = true;
    }

    // ---- Scores ----

    private int PersonalBest(CCSPlayerController player, string gameId) =>
        _personalBest.TryGetValue(player.SteamID, out var b) ? b.GetValueOrDefault(gameId) : 0;

    private int Record(Game game) => Math.Max(_records.TryGetValue(game.Id, out var rec) ? rec.Score : 0, game.Score);

    private void ReportScore(Session s)
    {
        if (s.Reported || s.Game is not { } game || game.Score <= 0 || game is Pong { Versus: true }) return;
        s.Reported = true;

        var player = s.Player;
        var best = _personalBest.TryGetValue(player.SteamID, out var b) ? b : _personalBest[player.SteamID] = new();
        int pb = Math.Max(best.GetValueOrDefault(game.Id), game.Score);
        best[game.Id] = pb;
        string title = Loc(player, "game." + game.Id);
        if (player.IsValid) Chat(player, "chat.score", title, game.Score, pb);

        if (!_records.TryGetValue(game.Id, out var rec) || game.Score > rec.Score)
        {
            bool hadRecord = _records.ContainsKey(game.Id);
            _records[game.Id] = (game.Score, player.PlayerName);
            if (Config.AnnounceRecords && hadRecord)
                foreach (var p in Utilities.GetPlayers().Where(p => p is { IsValid: true, IsBot: false }))
                    Chat(p, "chat.record", player.PlayerName, Loc(p, "game." + game.Id), game.Score);
        }
        game.Dirty = true;
    }

    // ---- Helpers ----

    private string T(CCSPlayerController player, string key) => Loc(player, key);

    /// <summary>Text in Config.Language (like StoreHud), or in the player's own language when it is empty.</summary>
    private string Loc(CCSPlayerController player, string key, params object[] args)
    {
        if (string.IsNullOrEmpty(Config.Language)) return Localizer.ForPlayer(player, key, args);
        var prev = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(Config.Language);
        try { return Localizer[key, args].Value; }
        finally { System.Globalization.CultureInfo.CurrentUICulture = prev; }
    }

    private bool HudFor(CCSPlayerController player)
    {
        if (_hud is null || !Config.UseHud) return false;
        try { return _hud.Enabled(player, ModuleName); }
        catch (Exception) { return false; }
    }

    private static bool IsAlive(CCSPlayerController player) =>
        player.PawnIsAlive && player.Team is CsTeam.Terrorist or CsTeam.CounterTerrorist;

    /// <summary>Buttons of the pawn the player is controlling now: the observer pawn while dead or spectating.</summary>
    private static PlayerButtons GetButtons(CCSPlayerController player)
    {
        try
        {
            var pawn = player.Pawn.Value;
            if (pawn?.MovementServices is { } ms) return (PlayerButtons)ms.Buttons.ButtonStates[0];
        }
        catch (Exception) { }
        return 0;
    }

    private void Chat(CCSPlayerController player, string key, params object[] args) =>
        player.PrintToChat($" {Loc(player, "prefix")} {Loc(player, key, args)}");
}
