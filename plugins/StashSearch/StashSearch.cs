using ImGuiNET;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Game;
using Poe2Overlay.Core.Pricing;

namespace StashSearch;

public sealed class StashSearchSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    public ToggleNode IncludeCarried { get; set; } = new(false);

    // Lists how many of each item there are (of the matches, or of everything when nothing is typed).
    public ToggleNode ShowTotals { get; set; } = new(false);

    [Menu("Show values", "Each result's value and the total, from poe.ninja prices for the league chosen on the Settings tab")]
    public ToggleNode ShowValues { get; set; } = new(true);

    // For tabs that are not 12x12 or 24x24; may also list inventories that are not stash tabs.
    public ToggleNode IncludeOtherInventories { get; set; } = new(false);
}

/// <summary>
/// Read only: searches the items of the stash tabs the game holds (those viewed in game). A button also scans memory for
/// tabs outside the player's own list, such as guild stash tabs. The search box and results
/// are on the plugin's settings page, and nothing is read unless that page is open with something typed or totals switched on or values shown.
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
    private readonly Dictionary<(nint Address, string Path), (string Text, Rarity Rarity, string Name, string UniqueName)> _items = new();
    private string _query = "";          // written by DrawSettings (UI thread), read by Tick
    private long _pageSeen;              // when the settings page was last drawn
    private volatile Results _results = Empty;

    // Inventories found outside the player's list (guild stash tabs). Written by the scan task, read by Tick.
    private sealed record Scan(int AreaChange, IReadOnlyList<nint> Addresses, nint Type, double Seconds);
    private volatile Scan? _scan;
    private volatile bool _scanRequested, _scanning;
    private IReadOnlyList<InventoryInfo> _extra = Array.Empty<InventoryInfo>();
    private long _nextExtraRead;

    public override string PluginName => "Stash Search";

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
        var valuing = Settings.ShowValues.Value;
        if ((terms.Length == 0 && !totalling && !valuing) || Environment.TickCount64 - Interlocked.Read(ref _pageSeen) > 1000)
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

        // Prices are asked for only while the page is open with values on.
        var prices = valuing ? PriceService.Shared : null;
        prices?.Use();
        var book = prices?.Prices ?? PriceBook.Empty;
        valuing = book.DivineInEx > 0;

        var lines = new List<string>();
        var totals = new Dictionary<string, (long Count, double Value)>(StringComparer.Ordinal);
        double ownValue = 0, guildValue = 0;
        int priced = 0, unpriced = 0;
        int tabs = 0, searched = 0, pending = 0, matches = 0, budget = NewItemsPerTick;
        ReadExtra(data);
        var counted = new HashSet<nint>(); // an old copy of a tab must not count its items twice
        foreach (var inventory in data.Inventories.OrderBy(i => i.InventoryId).Concat(_extra))
        {
            var found = inventory.InventoryId < 0;
            var carried = inventory.InventoryId == (int)InventoryId.MainInventory;
            string? label = null; // worked out at the first match
            if (!found && (carried ? !Settings.IncludeCarried.Value : !IsSearchable(inventory))) continue;
            if (!carried && inventory.Items.Count > 0) tabs++;

            foreach (var item in inventory.Items.OrderBy(i => i.SlotY).ThenBy(i => i.SlotX))
            {
                if (!counted.Add(item.ItemEntityAddress)) continue;

                // Counting needs no item details, so items are only examined when something is typed or valued.
                var rarity = "";
                var unique = "";
                ItemValue? value = null;
                if (terms.Length > 0 || valuing)
                {
                    var key = (item.ItemEntityAddress, item.Path);
                    if (!_items.TryGetValue(key, out var known))
                    {
                        if (budget == 0) { pending++; continue; }
                        budget--;
                        if (GameController.GetItemInfo(item.ItemEntityAddress) is not { } info) continue;
                        var mods = string.Join(' ', info.Mods.Select(m => $"{m.Id} {m.Name}"));
                        if (info.ArtPath.Length > 0 && info.UniqueName.Length == 0)
                            GameController.Log($"[stashsearch] no unique name for {item.DisplayName}, art {info.ArtPath}");
                        known = ($"{info.UniqueName} {item.DisplayName} {info.BaseName} {info.RePoE?.ItemClass} {item.Path} {info.Rarity} {mods}", info.Rarity,
                            item.DisplayName.Length > 0 ? item.DisplayName : info.BaseName, info.UniqueName);
                        _items[key] = known;
                    }

                    searched++;
                    if (!terms.All(t => known.Text.Contains(t, StringComparison.OrdinalIgnoreCase))) continue;
                    rarity = known.Rarity.ToString();
                    unique = known.UniqueName.Length > 0 ? $"{known.UniqueName}, " : "";
                    if (valuing) value = book.ValueOf(known.Name, known.UniqueName, known.Rarity == Rarity.Unique, item.StackSize);
                }
                else searched++;

                matches++;
                // An item that could be one of several uniques counts at its lowest value.
                if (value is { } worth)
                {
                    priced++;
                    if (found) guildValue += worth.Min;
                    else ownValue += worth.Min;
                }
                else if (valuing) unpriced++;

                if (totalling)
                {
                    var name = item.DisplayName.Length > 0 ? item.DisplayName : item.Path;
                    var sum = totals.GetValueOrDefault(name);
                    totals[name] = (sum.Count + Math.Max(1, item.StackSize), sum.Value + (value?.Min ?? 0));
                    continue;
                }
                // With nothing typed and totals off, only the value of everything is wanted.
                if (terms.Length == 0 || matches > MaxLines) continue;

                var where = found ? label ??= Describe(inventory)
                    : carried ? "Carried"
                    : inventory.InventoryId >= FirstStashInventoryId && IsTabSized(inventory)
                        ? $"Tab position {inventory.InventoryId - FirstStashInventoryId + 1}"
                        : $"Inventory {inventory.InventoryId}";
                var stack = item.StackSize > 1 ? $" x{item.StackSize}" : "";
                lines.Add($"{where}, column {item.SlotX + 1}, row {item.SlotY + 1}: {unique}{item.DisplayName}{stack} ({rarity}){(value is { } shown ? $" - {book.FormatRange(shown)}" : "")}");
            }
        }

        if (totalling)
            lines.AddRange(totals.OrderByDescending(t => t.Value.Value).ThenByDescending(t => t.Value.Count).ThenBy(t => t.Key).Take(MaxLines)
                .Select(t => $"{t.Value.Count} x {t.Key}{(t.Value.Value > 0 ? $" - {book.Format(t.Value.Value)}" : "")}"));

        var status = $"Matches: {matches}. Items searched: {searched}. Tabs with items: {tabs}.";
        if (pending > 0) status += $" Reading {pending} more.";
        if ((totalling ? totals.Count : terms.Length > 0 ? matches : 0) > MaxLines) status += $" First {MaxLines} shown.";
        if (valuing)
        {
            var what = terms.Length > 0 ? "Value of matches" : "Total value";
            status += $"\n{what}: {Worth(book, ownValue + guildValue)}" +
                $"\nGuild scan tabs: {Worth(book, guildValue)}. Own tabs{(Settings.IncludeCarried.Value ? " and carried" : "")}: {Worth(book, ownValue)}." +
                $"\nPriced: {priced}. No price: {unpriced}.";
        }
        else if (Settings.ShowValues.Value) status += $"\nValues: {PriceService.Shared?.Status ?? "prices are not available."}";
        _results = new(status, lines);
    }

    // The total in the usual unit, with Exalted Orbs beside it when that unit is larger.
    private static string Worth(PriceBook book, double ex)
    {
        var text = book.Format(ex);
        return text.EndsWith("ex", StringComparison.Ordinal) ? text : $"{text} ({PriceBook.Number(ex)}ex)";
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
                var timer = System.Diagnostics.Stopwatch.StartNew();
                var (addresses, type) = ServerDataReader.FindUnlisted(GameController.Memory, GameController.Reader);
                if (area == GameController.AreaChangeCount) _scan = new(area, addresses, type, timer.Elapsed.TotalSeconds);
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

    // Found tabs have no known name or position, so they are told apart by size and contents. The label does not depend
    // on the order in memory, so it stays the same between scans while the contents do. Two alike pages can share one.
    private static string Describe(InventoryInfo inventory)
    {
        var kinds = inventory.Items
            .GroupBy(i => i.DisplayName.Length > 0 ? i.DisplayName : i.Path[(i.Path.LastIndexOf('/') + 1)..])
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .ToList();
        var names = string.Join(", ", kinds.Take(2));
        if (kinds.Count > 2) names += $" +{kinds.Count - 2} more";
        var count = inventory.Items.Count;
        return $"{inventory.Columns}x{inventory.Rows} with {names} ({count} {(count == 1 ? "item" : "items")})";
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
        if (_scan is { } scan) ImGui.TextUnformatted($"Tabs and pages found outside your own list: {scan.Addresses.Count} (scan took {scan.Seconds:0.0} s)");
        ImGui.TextUnformatted("Guild stash: open each tab and page first. Changing area clears them.");
        var query = _query;
        if (ImGui.InputText("Search", ref query, 100)) Volatile.Write(ref _query, query);

        if (string.IsNullOrWhiteSpace(query) && !Settings.ShowTotals.Value)
        {
            ImGui.TextUnformatted("Type a name, item type, rarity or mod. All words must match.");
            ImGui.TextUnformatted("Only tabs you have viewed in game can be searched.");
            if (!Settings.ShowValues.Value) return;
        }

        var results = _results;
        ImGui.TextUnformatted(results.Status);
        foreach (var line in results.Lines) ImGui.TextUnformatted(line);
    }
}
