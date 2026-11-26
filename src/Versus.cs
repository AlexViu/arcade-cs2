using Arcade.Games;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;

namespace Arcade;

/// <summary>Pong between two dead players: !pong &lt;name&gt; challenges, the other answers with !aceptar or !rechazar.</summary>
public partial class ArcadePlugin
{
    // Challenged slot -> challenger slot and expiry
    private readonly Dictionary<int, (int From, DateTime Expires)> _invites = new();

    private void Challenge(CCSPlayerController player, string name)
    {
        if (IsAlive(player)) { Chat(player, "chat.only_dead"); return; }
        if (InVersus(player.Slot)) { Chat(player, "chat.vs_busy_self"); return; }

        var matches = Utilities.GetPlayers()
            .Where(p => p is { IsValid: true, IsBot: false } && p.Slot != player.Slot &&
                        p.PlayerName.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        // An exact name wins over partial matches
        var exact = matches.Where(p => p.PlayerName.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (exact.Count == 1) matches = exact;

        if (matches.Count == 0) { Chat(player, "chat.vs_not_found", name); return; }
        if (matches.Count > 1) { Chat(player, "chat.vs_many", name); return; }

        var target = matches[0];
        if (IsAlive(target)) { Chat(player, "chat.vs_alive", target.PlayerName); return; }
        if (InVersus(target.Slot)) { Chat(player, "chat.vs_busy", target.PlayerName); return; }

        _invites[target.Slot] = (player.Slot, DateTime.UtcNow.AddSeconds(Config.ChallengeSeconds));
        Chat(player, "chat.vs_sent", target.PlayerName, Config.ChallengeSeconds);
        Chat(target, "chat.vs_invite", player.PlayerName);

        int targetSlot = target.Slot, fromSlot = player.Slot;
        AddTimer(Config.ChallengeSeconds, () =>
        {
            if (!_invites.TryGetValue(targetSlot, out var inv) || inv.From != fromSlot || inv.Expires > DateTime.UtcNow.AddSeconds(1)) return;
            _invites.Remove(targetSlot);
            if (Utilities.GetPlayerFromSlot(fromSlot) is { IsValid: true } from) Chat(from, "chat.vs_expired");
        });
    }

    [ConsoleCommand("css_aceptar", "Accept a Pong challenge")]
    [ConsoleCommand("css_accept", "Accept a Pong challenge")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnAccept(CCSPlayerController? player, CommandInfo info)
    {
        if (player is not { IsValid: true, IsBot: false }) return;
        if (!_invites.Remove(player.Slot, out var inv) || inv.Expires < DateTime.UtcNow) { Chat(player, "chat.vs_none"); return; }

        var from = Utilities.GetPlayerFromSlot(inv.From);
        if (from is not { IsValid: true }) { Chat(player, "chat.vs_none"); return; }
        if (IsAlive(player)) { Chat(player, "chat.only_dead"); return; }
        if (IsAlive(from)) { Chat(player, "chat.vs_alive", from.PlayerName); return; }
        if (InVersus(from.Slot)) { Chat(player, "chat.vs_busy", from.PlayerName); return; }

        // Both players get a session (reusing an open one); the challenger plays on the left
        var left = GetOrOpen(from);
        var right = GetOrOpen(player);
        ReportScore(left);
        ReportScore(right);

        var (w, h) = left.Mode == Display.Panorama && right.Mode == Display.Panorama
            ? PanoramaSizes["pong"]
            : (Config.PongWidth, Config.PongHeight);
        var pong = new Pong(w, h, versus: true);
        left.RightSide = false;
        right.RightSide = true;
        left.OpponentName = player.PlayerName;
        right.OpponentName = from.PlayerName;
        left.Opponent = right;
        right.Opponent = left;
        SetGame(left, pong);
        SetGame(right, pong);

        Chat(from, "chat.vs_start", player.PlayerName, Pong.VersusPoints);
        Chat(player, "chat.vs_start", from.PlayerName, Pong.VersusPoints);
    }

    [ConsoleCommand("css_rechazar", "Decline a Pong challenge")]
    [ConsoleCommand("css_decline", "Decline a Pong challenge")]
    [CommandHelper(whoCanExecute: CommandUsage.CLIENT_ONLY)]
    public void OnDecline(CCSPlayerController? player, CommandInfo info)
    {
        if (player is not { IsValid: true, IsBot: false }) return;
        if (!_invites.Remove(player.Slot, out var inv)) { Chat(player, "chat.vs_none"); return; }
        Chat(player, "chat.vs_declined_self");
        if (Utilities.GetPlayerFromSlot(inv.From) is { IsValid: true } from) Chat(from, "chat.vs_declined", player.PlayerName);
    }

    private Session GetOrOpen(CCSPlayerController player)
    {
        if (_sessions.TryGetValue(player.Slot, out var s))
        {
            if (s.Mode == Display.RpMenu && s.Game is null)
            {
                try { if (_hud!.IsOpen(player)) _hud.Close(player); }
                catch (Exception) { }
            }
            return s;
        }
        return Open(player);
    }

    private bool InVersus(int slot) => _sessions.TryGetValue(slot, out var s) && s.Opponent is not null;

    /// <summary>One player left a versus match (R, respawn, disconnect): the other one wins.</summary>
    private void EndVersus(Session s, bool left)
    {
        if (s.Opponent is not { } other) return;
        s.Opponent = null;
        other.Opponent = null;
        if (s.Game is not Pong { Versus: true } pong || pong.Over) return;

        pong.Forfeit(other.RightSide ? 2 : 1);
        if (other.Player.IsValid) Chat(other.Player, "chat.vs_forfeit", s.Player.IsValid ? s.Player.PlayerName : "?");
    }

    private void AnnounceVersus(Session s, Pong pong)
    {
        var other = s.Opponent;
        var players = new[] { s, other }.Where(x => x is { Player.IsValid: true }).Select(x => x!).ToList();
        var leftSession = players.FirstOrDefault(x => !x.RightSide);
        var rightSession = players.FirstOrDefault(x => x.RightSide);
        string winner = (pong.Winner == 1 ? leftSession : rightSession)?.Player.PlayerName ?? "?";
        string loser = (pong.Winner == 1 ? rightSession : leftSession)?.Player.PlayerName ?? "?";
        int hi = Math.Max(pong.LeftPoints, pong.RightPoints), lo = Math.Min(pong.LeftPoints, pong.RightPoints);
        foreach (var x in players) Chat(x.Player, "chat.vs_result", winner, loser, hi, lo);

        // Finished: no forfeit any more, each one can go back to the menu
        if (other is not null) other.Opponent = null;
        s.Opponent = null;
    }
}
