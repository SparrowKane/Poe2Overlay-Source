using ImGuiNET;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Game;

namespace StashSearch;

public sealed class StashSearchSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    public ToggleNode IncludeCarried { get; set; } = new(false);

    // Lists how many of each item there are (of the matches, or of everything when nothing is typed).
    public ToggleNode ShowTotals { get; set; } = new(false);

    // For tabs that are not 12x12 or 24x24; may also list inventories that are not stash tabs.
    public ToggleNode IncludeOtherInventories { get; set; } = new(false);
}

/// <summary>
/// Read only: searches the items of the stash tabs the game holds (those viewed in game). A button also scans memory for
/// tabs outside the player's own list, such as guild stash tabs. The search box and results
/// are on the plugin's settings page, and nothing is read unless that page is open with something typed or totals switched on.
/// </summary>
public sealed class StashSearchPlugin : BaseSettingsPlugin<StashSearchSettings>
{
    private const int NewItemsPerTick = 40;
    private const int MaxLines = 200;
    // Seen with four tabs: the tab at position 1 is inventory 165, and at position 3 it is 167.
    private const int FirstStashInventoryId = 165;

    private sealed record Results(string Status, IReadOnlyList<string> Lines);
    private static readonly Results Empty = new("", Array.Empty<string>());

    // Searchable text per item, so each item's mods are read once while the page stays open.
    private readonly Dictionary<(nint Address, string Path), (string Text, string Rarity)> _items = new();
    private string _query = "";          // written by DrawSettings (UI thread), read by Tick
    private long _pageSeen;              // when the settings page was last drawn
    private volatile Results _results = Empty;

    // Inventories found outside the player's list (guild stash tabs). Written by the scan task, read by Tick.
    private sealed record Scan(int AreaChange, IReadOnlyList<nint> Addresses, nint Type);
    private volatile Scan? _scan;
    private volatile bool _scanRequested, _scanning;
    private IReadOnlyList<InventoryInfo> _extra = Array.Empty<InventoryInfo>();
    private long _nextExtraRead;

    public override string PluginName => "Stash search";

    public override void AreaChange(int areaChangeCount)
    {
        _items.Clear();
        _results = Empty;
        _scan = null; // the addresses are only trusted in the area they were found in
        _extra = Array.Empty<InventoryInfo>();
    }

    public override void Tick()
    {
        if (_scanRequested && !_scanning) StartScan();

        var terms = Volatile.Read(ref _query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var totalling = Settings.ShowTotals.Value;
        if ((terms.Length == 0 && !totalling) || Environment.TickCount64 - Interlocked.Read(ref _pageSeen) > 1000)
        {
            _items.Clear();
            _results = Empty;
            return;
        }

        if (GameController.ServerData is not { } data)
        {
            _results = new("Waiting for inventory data.", Array.Empty<string>());
            return;
        }

        var lines = new List<string>();
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        int tabs = 0, searched = 0, pending = 0, matches = 0, budget = NewItemsPerTick;
        ReadExtra(data);
        var counted = new HashSet<nint>(); // an old copy of a tab must not count its items twice
        var scanned = 0;
        foreach (var inventory in data.Inventories.OrderBy(i => i.InventoryId).Concat(_extra))
        {
            var found = inventory.InventoryId < 0;
            var carried = inventory.InventoryId == (int)InventoryId.MainInventory;
            if (found) scanned++;
            else if (carried ? !Settings.IncludeCarried.Value : !IsSearchable(inventory)) continue;
            if (!carried && inventory.Items.Count > 0) tabs++;

            foreach (var item in inventory.Items.OrderBy(i => i.SlotY).ThenBy(i => i.SlotX))
            {
                if (!counted.Add(item.ItemEntityAddress)) continue;

                // Totals of everything need no mods, so items are only examined when something is typed.
                var rarity = "";
                if (terms.Length > 0)
                {
                    var key = (item.ItemEntityAddress, item.Path);
                    if (!_items.TryGetValue(key, out var known))
                    {
                        if (budget == 0) { pending++; continue; }
                        budget--;
                        if (GameController.GetItemInfo(item.ItemEntityAddress) is not { } info) continue;
                        var mods = string.Join(' ', info.Mods.Select(m => $"{m.Id} {m.Name}"));
                        known = ($"{item.DisplayName} {info.BaseName} {info.RePoE?.ItemClass} {item.Path} {info.Rarity} {mods}", info.Rarity.ToString());
                        _items[key] = known;
                    }

                    searched++;
                    if (!terms.All(t => known.Text.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
                    rarity = known.Rarity;
                }
                else searched++;

                matches++;
                if (totalling)
                {
                    var name = item.DisplayName.Length > 0 ? item.DisplayName : item.Path;
                    totals[name] = totals.GetValueOrDefault(name) + Math.Max(1, item.StackSize);
                    continue;
                }
                if (matches > MaxLines) continue;

                var where = found ? $"Found tab {scanned} ({inventory.Columns}x{inventory.Rows})"
                    : carried ? "Carried"
                    : inventory.InventoryId >= FirstStashInventoryId && IsTabSized(inventory)
                        ? $"Tab position {inventory.InventoryId - FirstStashInventoryId + 1}"
                        : $"Inventory {inventory.InventoryId}";
                var stack = item.StackSize > 1 ? $" x{item.StackSize}" : "";
                lines.Add($"{where}, column {item.SlotX + 1}, row {item.SlotY + 1}: {item.DisplayName}{stack} ({rarity})");
            }
        }

        if (totalling)
            lines.AddRange(totals.OrderByDescending(t => t.Value).ThenBy(t => t.Key).Take(MaxLines).Select(t => $"{t.Value} x {t.Key}"));

        var status = $"Matches: {matches}. Items searched: {searched}. Tabs with items: {tabs}.";
        if (pending > 0) status += $" Reading {pending} more.";
        if ((totalling ? totals.Count : matches) > MaxLines) status += $" First {MaxLines} shown.";
        _results = new(status, lines);
    }

    private void StartScan()
    {
        _scanRequested = false;
        _scanning = true;
        var area = GameController.AreaChangeCount;
        Task.Run(() =>
        {
            try
            {
                var (addresses, type) = ServerDataReader.FindUnlisted(GameController.Memory, GameController.Reader);
                if (area == GameController.AreaChangeCount) _scan = new(area, addresses, type);
                _nextExtraRead = 0;
            }
            catch (Exception ex) { GameController.Log($"[stashsearch] scan failed: {ex.Message}"); }
            finally { _scanning = false; }
        });
    }

    // Reading many tabs is slow, so the found ones are read once a second rather than every tick.
    private void ReadExtra(ServerDataSnapshot data)
    {
        if (_scan is not { } scan) { _extra = Array.Empty<InventoryInfo>(); return; }
        var now = Environment.TickCount64;
        if (now < _nextExtraRead) return;
        _nextExtraRead = now + 1000;

        var listed = data.Inventories.Select(i => i.Address).ToHashSet();
        var extra = new List<InventoryInfo>();
        foreach (var address in scan.Addresses)
        {
            if (listed.Contains(address) || !ServerDataReader.IsInventoryOfType(GameController.Memory, address, scan.Type)) continue;
            // Id -1 marks an inventory found by the scan.
            if (ServerDataReader.ReadInventory(GameController.Memory, GameController.Reader, address, -1) is { } inventory)
                extra.Add(inventory);
        }
        _extra = extra;
    }

    private bool IsSearchable(InventoryInfo inventory)
    {
        if (Enum.IsDefined((InventoryId)inventory.InventoryId)) return false; // worn gear, flasks, skills
        return Settings.IncludeOtherInventories.Value || IsTabSized(inventory);
    }

    private static bool IsTabSized(InventoryInfo inventory) =>
        inventory.Columns == inventory.Rows && inventory.Columns is 12 or 24;

    public override void DrawSettings()
    {
        base.DrawSettings();
        ImGui.Separator();
        if (!Settings.Enable.Value)
        {
            ImGui.TextUnformatted("Turn Enable on to search.");
            return;
        }

        Interlocked.Exchange(ref _pageSeen, Environment.TickCount64);
        if (_scanning) ImGui.TextUnformatted("Looking for guild stash tabs...");
        else if (ImGui.Button("Find guild stash tabs")) _scanRequested = true;
        if (_scan is { } scan) ImGui.TextUnformatted($"Tabs found outside your own list: {scan.Addresses.Count}");
        var query = _query;
        if (ImGui.InputText("Search", ref query, 100)) Volatile.Write(ref _query, query);

        if (string.IsNullOrWhiteSpace(query) && !Settings.ShowTotals.Value)
        {
            ImGui.TextUnformatted("Type a name, item type, rarity or mod. All words must match.");
            ImGui.TextUnformatted("Only tabs you have viewed in game can be searched.");
            return;
        }

        var results = _results;
        ImGui.TextUnformatted(results.Status);
        foreach (var line in results.Lines) ImGui.TextUnformatted(line);
    }
}
