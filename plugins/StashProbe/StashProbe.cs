using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Game;

namespace StashProbe;

public sealed class StashProbeSettings : ISettings
{
    // Off until the owner runs the stash check.
    public ToggleNode Enable { get; set; } = new(false);
}

/// <summary>
/// Temporary, read only: records which inventories the game holds, and when they change, in data/StashProbe.log,
/// to find out whether character and guild stash tabs are among them.
/// </summary>
public sealed class StashProbePlugin : BaseSettingsPlugin<StashProbeSettings>
{
    private readonly Dictionary<nint, string> _known = new(); // by inventory address
    private string _panels = "";
    private long _next;

    public override string PluginName => "Stash probe";

    public override void Tick()
    {
        var now = Environment.TickCount64;
        if (now < _next) return;
        _next = now + 500;
        if (GameController.ServerData is not { } data || GameController.IngameState is not { } ui) return;

        var lines = new List<string>();
        var panels = $"left panel {ui.IsOpen(UiNames.LeftPanel)}, right panel {ui.IsOpen(UiNames.RightPanel)}";
        if (panels != _panels) lines.Add(_panels = panels);

        foreach (var inventory in data.Inventories)
        {
            var first = string.Join(", ", inventory.Items.Take(3).Select(i => i.DisplayName));
            var text = $"inventory {inventory.InventoryId}\t{inventory.Columns}x{inventory.Rows}\t" +
                       $"{inventory.Items.Count} items\trequest {inventory.ServerRequestCounter}\t{first}";
            if (_known.GetValueOrDefault(inventory.Address) == text) continue;
            _known[inventory.Address] = text;
            lines.Add(text);
        }

        if (lines.Count == 0) return;
        var stamp = DateTime.Now.ToString("HH:mm:ss.fff");
        var path = Path.Combine(GameController.DataDirectory, "StashProbe.log");
        try { File.AppendAllLines(path, lines.Select(l => $"{stamp}\t{l}")); }
        catch (Exception ex) { GameController.Log($"[stashprobe] could not write {path}: {ex.Message}"); }
    }
}
