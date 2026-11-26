using System.Runtime.CompilerServices;
using CounterStrikeSharp.API.Core;
using RandomPicksHud.Api;

namespace Arcade;

/// <summary>
/// RandomPicksHud's Panorama menu panel. Only this class touches RandomPicksHudApi, so if that shared DLL is missing
/// the failure stays here (caught by the caller) and the plugin falls back to the center HTML only.
/// </summary>
public sealed class HudBridge
{
    private readonly IRpMenuApi _api;
    private HudBridge(IRpMenuApi api) => _api = api;

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static HudBridge? TryCreate() => IRpMenuApi.Capability.Get() is { } api ? new HudBridge(api) : null;

    public bool Enabled(CCSPlayerController p, string plugin) => _api.IsEnabled(p, plugin);
    public bool IsOpen(CCSPlayerController p) => _api.IsOpen(p);
    public void Close(CCSPlayerController p) => _api.Close(p);
    public void Hide(CCSPlayerController p) => _api.Hide(p);

    public record Item(string Text, string Value, Action<CCSPlayerController> OnSelect);

    public void OpenMenu(CCSPlayerController p, string title, string subtitle, IEnumerable<Item> items, Action onClose)
    {
        var menu = new RpMenu(title) { Subtitle = subtitle, ExitButton = true, OnClose = _ => onClose() };
        foreach (var it in items) menu.Add(it.Text, (pl, _) => it.OnSelect(pl), it.Value);
        _api.Open(p, menu);
    }

    /// <summary>A view in the menu panel that takes no keys: the game's score and controls.</summary>
    public void Draw(CCSPlayerController p, string title, string subtitle, IEnumerable<(string Text, string Value)> rows, float progress)
    {
        var view = new RpMenuView { Title = title, Subtitle = subtitle, Selected = 0, Progress = progress };
        foreach (var (text, value) in rows) view.Rows.Add(new RpMenuRow(text, value));
        _api.Draw(p, view);
    }
}
