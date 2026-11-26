using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;

namespace Arcade;

/// <summary>
/// Writes into RandomPicksHud's custom_hud_layout (the client only shows one, so the Arcade panel lives inside it, see
/// addon/). Everything is per player: classes with SetHasClassForPlayer and texts with SetDialogVariableStringForPlayer.
/// Only changes are sent, and board cells are limited per tick so a full redraw is spread over a few ticks.
/// </summary>
public sealed class PanoramaHud
{
    public const int MaxW = 21, MaxH = 21;
    /// <summary>Cells with a text label (mine counts): the top-left LabelW x LabelH of the board.</summary>
    public const int LabelW = 12, LabelH = 12;
    public const byte Unknown = 255;

    private readonly string _layout;
    private CCSCustomHudLayout? _hud;
    private nint _ptr;

    public sealed class Cache
    {
        public readonly byte[] Kinds = new byte[MaxW * MaxH];
        public readonly byte[] Cursor = new byte[MaxW * MaxH];
        public readonly string?[] Texts = new string?[LabelW * LabelH];
        public readonly string?[] TextClasses = new string?[LabelW * LabelH];
        public readonly Dictionary<string, string> Sent = new();
        public int Start; // rotating start cell, so a budget-limited redraw does not always favour the top rows

        public Cache() => Forget();

        /// <summary>The HUD may have been reset on the client: nothing is known to be shown.</summary>
        public void Forget()
        {
            Array.Fill(Kinds, Unknown);
            Array.Fill(Cursor, Unknown);
            Array.Fill(Texts, null);
            Array.Fill(TextClasses, null);
            Sent.Clear();
        }
    }

    private readonly Dictionary<int, Cache> _caches = new();

    public PanoramaHud(string layout) => _layout = layout;

    public Cache For(int slot) => _caches.TryGetValue(slot, out var c) ? c : _caches[slot] = new Cache();
    public void Remove(int slot) => _caches.Remove(slot);
    public void ForgetAll()
    {
        foreach (var c in _caches.Values) c.Forget();
    }

    private CCSCustomHudLayout? Find() => Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout")
        .FirstOrDefault(e => e.IsValid && e.StrLayout == _layout);

    public bool Ensure()
    {
        if (_hud is { IsValid: true } && _hud.Handle == _ptr) return true;
        _hud = Find();
        _ptr = _hud?.Handle ?? 0;
        ForgetAll();
        return _hud is not null;
    }

    /// <summary>True when RandomPicksHud recreated its entity (it does when someone joins): everything must be resent.</summary>
    public bool CheckRecreated()
    {
        var now = Find();
        if (now is not null && now.Handle == _ptr) return false;
        _hud = now;
        _ptr = now?.Handle ?? 0;
        ForgetAll();
        return true;
    }

    public void Text(CCSPlayerController p, Cache c, string id, string value)
    {
        if (_hud is not { IsValid: true } hud) return;
        if (c.Sent.TryGetValue(id, out var old) && old == value) return;
        c.Sent[id] = value;
        hud.SetDialogVariableStringForPlayer(p, id, id, value);
    }

    public void Class(CCSPlayerController p, Cache c, string id, string cls, bool on)
    {
        if (_hud is not { IsValid: true } hud) return;
        var key = id + "." + cls;
        var v = on ? "1" : "0";
        if (c.Sent.TryGetValue(key, out var old) && old == v) return;
        // Unknown and off: after a reset the class is already off, no need to send it. Except the classes the
        // layout starts with ("hidden" on most panels, "p0" on the progress bar): those must be removed explicitly.
        if (old is null && !on && cls != "hidden" && cls != "p0") { c.Sent[key] = v; return; }
        c.Sent[key] = v;
        hud.SetHasClassForPlayer(p, id, cls, on);
    }

    /// <summary>Exactly one class of a group on (or none).</summary>
    public void OneOf(CCSPlayerController p, Cache c, string id, IEnumerable<string> all, string? on)
    {
        foreach (var cls in all) Class(p, c, id, cls, cls == on);
    }

    public static string CellId(int x, int y) => $"ar_c_{y}_{x}";

    /// <summary>
    /// Brings the board to <paramref name="kindAt"/>. Returns false if the budget ran out before every cell was
    /// up to date (call again next tick).
    /// </summary>
    public bool DrawBoard(CCSPlayerController p, Cache c, int width, int height,
        Func<int, int, byte> kindAt, Func<int, int, (string Text, string? Class)> textAt, Func<int, int, bool> cursorAt,
        int budget)
    {
        if (_hud is not { IsValid: true } hud) return true;
        int total = MaxW * MaxH;
        int start = c.Start;
        int calls = 0;

        for (int n = 0; n < total; n++)
        {
            int i = (start + n) % total;
            int x = i % MaxW, y = i / MaxW;
            bool inside = x < width && y < height;

            byte want = inside ? kindAt(x, y) : (byte)0;
            byte have = c.Kinds[i];
            byte wantCur = (byte)(inside && cursorAt(x, y) ? 1 : 0);

            string? wantText = null, wantTextCls = null;
            bool label = x < LabelW && y < LabelH;
            if (label)
            {
                (wantText, wantTextCls) = inside ? textAt(x, y) : ("", null);
            }

            if (have == want && c.Cursor[i] == wantCur &&
                (!label || (c.Texts[y * LabelW + x] == wantText && c.TextClasses[y * LabelW + x] == wantTextCls)))
                continue;

            if (calls >= budget)
            {
                c.Start = i; // resume here next tick
                return false;
            }

            string id = CellId(x, y);
            if (have != want)
            {
                if (have != Unknown && have != 0) { hud.SetHasClassForPlayer(p, id, $"K{have}", false); calls++; }
                if (want != 0) { hud.SetHasClassForPlayer(p, id, $"K{want}", true); calls++; }
                c.Kinds[i] = want;
            }
            if (c.Cursor[i] != wantCur)
            {
                if (wantCur == 1 || c.Cursor[i] != Unknown) { hud.SetHasClassForPlayer(p, id, "cur", wantCur == 1); calls++; }
                c.Cursor[i] = wantCur;
            }
            if (label)
            {
                int li = y * LabelW + x;
                if (c.Texts[li] != wantText)
                {
                    hud.SetDialogVariableStringForPlayer(p, id, id, wantText ?? "");
                    c.Texts[li] = wantText;
                    calls++;
                }
                if (c.TextClasses[li] != wantTextCls)
                {
                    if (c.TextClasses[li] is { } oldCls) { hud.SetHasClassForPlayer(p, id, oldCls, false); calls++; }
                    if (wantTextCls is not null) { hud.SetHasClassForPlayer(p, id, wantTextCls, true); calls++; }
                    c.TextClasses[li] = wantTextCls;
                }
            }
        }
        c.Start = 0;
        return true;
    }
}
