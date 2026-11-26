using System.Text;
using Arcade.Games;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;

namespace Arcade;

public partial class ArcadePlugin
{
    // ---- Panorama: the Arcade panel (addon/arcade.xml) ----

    private void DrawPanorama(Session s)
    {
        var p = s.Player;
        if (!_pano.Ensure()) return;
        var c = _pano.For(p.Slot);
        string L(string key) => T(p, key);

        _pano.Class(p, c, "ar_root", "hidden", false);
        bool menu = s.Game is null;
        _pano.Class(p, c, "ar_board", "hidden", menu);
        _pano.Class(p, c, "ar_menu", "hidden", !menu);
        _pano.Text(p, c, "ar_brand", L("menu.title"));

        if (s.Game is not { } game)
        {
            s.MenuDirty = false;
            s.Pending = false;
            _pano.Text(p, c, "ar_title", L("menu.choose"));
            _pano.Text(p, c, "ar_sub", L("menu.subtitle"));
            _pano.Class(p, c, "ar_stats", "hidden", true);
            _pano.Class(p, c, "ar_prev", "hidden", true);
            _pano.Class(p, c, "ar_bar", "hidden", true);
            _pano.Class(p, c, "ar_over", "hidden", true);

            var games = s.Games;
            for (int i = 0; i < MenuRows; i++)
            {
                string id = $"ar_m{i}";
                bool visible = i < games.Length;
                _pano.Class(p, c, id, "hidden", !visible);
                if (!visible) continue;
                string g = games[i];
                int pb = PersonalBest(p, g);
                _pano.Text(p, c, $"{id}_name", L("game." + g));
                _pano.Text(p, c, $"{id}_desc", L("desc." + g));
                _pano.Text(p, c, $"{id}_best", pb > 0 ? $"{L("hud.best_short")} {pb}" : "");
                _pano.Class(p, c, id, "sel", i == s.MenuIndex);
                _pano.OneOf(p, c, $"{id}_icon", KindClasses, $"K{GameInfo(g).Icon}");
            }
            DrawKeys(p, c, [(L("menu.k_choose"), "W S"), (L("menu.k_play"), "E"), (L("menu.k_exit"), "R")]);
            return;
        }

        var versus = game as Pong is { Versus: true } ? (Pong)game : null;
        game.PrepareFrame();
        _pano.OneOf(p, c, "ar_board", BoardClasses, "G" + game.Id);

        // Header
        _pano.Text(p, c, "ar_title", versus is null ? L("game." + game.Id) : L("game.pong") + " 1v1");
        _pano.Text(p, c, "ar_sub", versus is null ? game.HudSubtitle(L) : L(s.RightSide ? "hud.side_right" : "hud.side_left"));

        // Score and best (in versus: you and your rival)
        _pano.Class(p, c, "ar_stats", "hidden", false);
        if (versus is not null)
        {
            int mine = s.RightSide ? versus.RightPoints : versus.LeftPoints;
            int theirs = s.RightSide ? versus.LeftPoints : versus.RightPoints;
            _pano.Text(p, c, "ar_score_l", L("hud.you"));
            _pano.Text(p, c, "ar_score", $"{mine}");
            _pano.Text(p, c, "ar_best_l", s.OpponentName ?? "?");
            _pano.Text(p, c, "ar_best", $"{theirs}");
        }
        else
        {
            _pano.Text(p, c, "ar_score_l", L("hud.score"));
            _pano.Text(p, c, "ar_score", $"{game.Score}");
            _pano.Text(p, c, "ar_best_l", L("hud.best"));
            _pano.Text(p, c, "ar_best", $"{Record(game)}");
        }

        var stats = versus is null ? game.HudStats(L).Take(StatRows).ToList() : [(L("hud.first_to"), $"{Pong.VersusPoints}")];
        for (int i = 0; i < StatRows; i++)
        {
            string id = $"ar_s{i}";
            _pano.Class(p, c, id, "hidden", i >= stats.Count);
            if (i >= stats.Count) continue;
            _pano.Text(p, c, $"{id}_l", stats[i].Item1);
            _pano.Text(p, c, $"{id}_v", stats[i].Item2);
        }

        // Next block
        var preview = game.Preview;
        _pano.Class(p, c, "ar_prev", "hidden", preview is null);
        if (preview is not null)
        {
            _pano.Text(p, c, "ar_prev_l", L("hud.next"));
            for (int y = 0; y < 2; y++)
                for (int x = 0; x < 4; x++)
                    _pano.OneOf(p, c, $"ar_p_{y}_{x}", KindClasses, preview[x, y] == 0 ? null : $"K{preview[x, y]}");
        }

        // Progress (level in blocks, cleared cells in mines)
        _pano.Class(p, c, "ar_bar", "hidden", !game.HasProgress);
        if (game.HasProgress)
            _pano.OneOf(p, c, "ar_fill", FillClasses, $"p{Math.Clamp((int)Math.Round(game.HudProgress * 10), 0, 10)}");

        // Game over
        _pano.Class(p, c, "ar_over", "hidden", !game.Over);
        if (game.Over)
        {
            bool won = versus is not null ? versus.Winner == (s.RightSide ? 2 : 1) : game.Won;
            _pano.Class(p, c, "ar_over", "win", won);
            _pano.Text(p, c, "ar_over_t", won ? L("hud.win") : versus is not null ? L("hud.lose") : L("hud.gameover"));
            _pano.Text(p, c, "ar_over_s", versus is not null ? L("hud.over_vs") : L("hud.gameover_hint"));
        }

        // Controls
        var keys = new List<(string, string)>();
        if (game.Over) keys.Add(versus is not null ? (L("ctl.menu"), "E") : (L("ctl.again"), "E"));
        else keys.AddRange(game.HudControls(L));
        keys.Add((L("ctl.menu"), "R"));
        DrawKeys(p, c, keys);

        s.Pending = !_pano.DrawBoard(p, c, game.Width, game.Height, game.Cell, game.CellText, game.Cursor, Config.HudCellsPerTick);
    }

    private void DrawKeys(CCSPlayerController p, PanoramaHud.Cache c, IReadOnlyList<(string Text, string Key)> keys)
    {
        for (int i = 0; i < KeyRows; i++)
        {
            string id = $"ar_k{i}";
            _pano.Class(p, c, id, "hidden", i >= keys.Count);
            if (i >= keys.Count) continue;
            _pano.Text(p, c, $"{id}_key", keys[i].Key);
            _pano.Text(p, c, $"{id}_txt", keys[i].Text);
        }
    }

    // Only Id/Icon/TitleColor are used for menus
    private readonly Dictionary<string, Game> _infoCache = new();
    private Game GameInfo(string id) => _infoCache.TryGetValue(id, out var g) ? g : _infoCache[id] = CreateGame(id, id == "maze" || id == "mines");

    // ---- RandomPicksHud menu panel (score and controls) + center HTML board ----

    private void DrawRpPanel(Session s)
    {
        var player = s.Player;
        var game = s.Game!;
        string L(string key) => T(player, key);
        var versus = game as Pong is { Versus: true } ? (Pong)game : null;

        var rows = new List<(string Text, string Value)>();
        if (versus is not null)
        {
            rows.Add((L("hud.you"), $"{(s.RightSide ? versus.RightPoints : versus.LeftPoints)}"));
            rows.Add((s.OpponentName ?? "?", $"{(s.RightSide ? versus.LeftPoints : versus.RightPoints)}"));
        }
        else
        {
            rows.Add((L("hud.score"), $"{game.Score}"));
            rows.Add((L("hud.best"), $"{Record(game)}"));
        }

        string subtitle;
        if (game.Over)
        {
            bool won = versus is not null ? versus.Winner == (s.RightSide ? 2 : 1) : game.Won;
            subtitle = won ? L("hud.win") : versus is not null ? L("hud.lose") : L("hud.gameover");
            if (versus is null) rows.Add((L("ctl.again"), "E"));
        }
        else
        {
            subtitle = versus is not null ? L(s.RightSide ? "hud.side_right" : "hud.side_left") : game.HudSubtitle(L);
            if (versus is null) rows.AddRange(game.HudStats(L).Take(1));
            rows.AddRange(game.HudControls(L));
        }
        rows.Add((L("ctl.menu"), "R"));
        float progress = game.HasProgress ? game.HudProgress : 0f;
        string title = L("game." + game.Id) + (versus is not null ? " 1v1" : "");

        string key = $"{title}|{subtitle}|{progress}|" + string.Join("|", rows.Select(r => r.Text + "=" + r.Value));
        if (key == s.HudKey) return;
        s.HudKey = key;

        try { _hud!.Draw(player, title, subtitle, rows, progress); }
        catch (Exception ex)
        {
            Logger.LogWarning("RandomPicksHud draw failed, using center HTML: {Msg}", ex.Message);
            s.Mode = Display.Html;
            s.DrawnFrame = -1;
        }
    }

    private string RenderHtml(Session s)
    {
        var player = s.Player;
        string L(string key) => T(player, key);
        var sb = new StringBuilder(2048);

        if (s.Game is not { } game)
        {
            s.MenuDirty = false;
            sb.Append("<font class='fontSize-l' color='#ffcc00'><b>").Append(L("menu.title")).Append("</b></font><br>");
            var games = s.Games;
            for (int i = 0; i < games.Length; i++)
            {
                var g = GameInfo(games[i]);
                int pb = PersonalBest(player, g.Id);
                string best = pb > 0 ? $" <font color='gray'>({pb})</font>" : "";
                string name = L("game." + g.Id);
                if (i == s.MenuIndex)
                    sb.Append($"<font color='yellow'>► </font><font class='fontSize-m' color='{g.TitleColor}'>{name}</font>{best}<font color='yellow'> ◄</font><br>");
                else
                    sb.Append($"<font class='fontSize-m' color='#aaaaaa'>{name}</font>{best}<br>");
            }
            sb.Append("<font class='fontSize-sm' color='#f5a142'>").Append(L("menu.hint")).Append("</font>");
            return sb.ToString();
        }

        var versus = game as Pong is { Versus: true } ? (Pong)game : null;
        bool won = versus is not null ? versus.Winner == (s.RightSide ? 2 : 1) : game.Won;
        string overTitle = won ? L("hud.win") : versus is not null ? L("hud.lose") : L("hud.gameover");

        if (s.Mode == Display.RpMenu)
        {
            // The RandomPicksHud panel shows score and controls: the center is only the board
            game.RenderHtml(sb, Config);
            if (game.Over) sb.Append($"<font color='#ff3b3b'><b>{overTitle}</b></font>");
            return sb.ToString();
        }

        // One short line: if it wraps, the board is pushed down and its last row is cut off
        string title = L("game." + game.Id);
        if (versus is not null) sb.Append($"<font color='{game.TitleColor}'><b>{title}</b></font>");
        else
        {
            sb.Append($"<font color='{game.TitleColor}'><b>{title}</b></font> <font color='white'>{game.Score}</font>");
            sb.Append($" <font color='gray'>{L("hud.best_short")}</font> <font color='#ffcc00'>{Record(game)}</font>");
        }
        sb.Append(game.HeaderExtra(L)).Append("<br>");

        game.RenderHtml(sb, Config);

        string hint = versus is not null ? L("hint.pong") : L("hint." + game.Id);
        if (game.Over)
            sb.Append($"<font color='#ff3b3b'><b>{overTitle}</b></font> <font class='fontSize-sm' color='#f5a142'>{(versus is not null ? L("hud.over_vs") : L("hud.gameover_hint"))}</font>");
        else
            sb.Append($"<font class='fontSize-sm' color='#f5a142'>{hint}</font>");
        return sb.ToString();
    }
}
