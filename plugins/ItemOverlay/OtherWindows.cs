using System.Text;
using Poe2Overlay.Core.Game;

namespace ItemOverlay;

// Items in windows other than the side panels, such as Ritual rewards, merchants and trades. Every window hangs off
// the game UI, so no place per window is needed: the open ones are searched for elements holding an item, in the same
// field as in the panels. Windows with items are read on every scan, the others only now and then.
public sealed partial class ItemOverlayPlugin
{
    private const int WindowRecheckMs = 1500;

    private readonly Dictionary<nint, long> _nextWindowCheck = new();
    private readonly HashSet<nint> _itemWindows = new();
    private readonly HashSet<int> _reportedWindows = new();
    private volatile bool _recordRequested;

    private void ClearWindows()
    {
        _nextWindowCheck.Clear();
        _itemWindows.Clear();
    }

    private void AddWindowElements(List<(nint Address, Place Place)> found, long now)
    {
        if (GameController.IngameState is not { GameUiAddress: not 0 } state) return;

        // The side panels are read already; the rest here show items the player is not choosing between, or none.
        var skip = new[]
            {
                UiNames.LeftPanel, UiNames.RightPanel, UiNames.PassiveTree, UiNames.AtlasSkills, UiNames.Chat,
                UiNames.MapParent, UiNames.WorldMap,
            }
            .Select(n => state.Get(n)?.Address ?? 0).ToHashSet();

        var open = new HashSet<nint>();
        var windows = GameController.Ui.ReadChildren(state.GameUiAddress);
        for (var index = 0; index < windows.Count; index++)
        {
            var window = windows[index];
            if (window == 0 || skip.Contains(window) || !IsVisible(window)) continue;
            open.Add(window);
            if (!_itemWindows.Contains(window) && _nextWindowCheck.TryGetValue(window, out var due) && now < due) continue;

            var elements = new List<(nint Address, Place Place)>();
            AddVisible(window, Place.Window, elements);
            if (elements.Any(e => HoldsItem(e.Address, now)))
            {
                _itemWindows.Add(window);
                found.AddRange(elements);
                if (_reportedWindows.Add(index)) GameController.Log($"[itemoverlay] items found in window {index}");
            }
            else
            {
                _itemWindows.Remove(window);
                // Spread out, so the windows are not all searched again in the same scan.
                _nextWindowCheck[window] = now + WindowRecheckMs + index % 8 * ScanMs;
            }
        }

        // A window that closed is searched at once when it opens again.
        _itemWindows.IntersectWith(open);
        foreach (var closed in _nextWindowCheck.Keys.Where(w => !open.Contains(w)).ToList()) _nextWindowCheck.Remove(closed);
    }

    private bool HoldsItem(nint element, long now)
    {
        var item = GameController.Memory.ReadPointer(element + _itemOffset);
        return item != 0 && GameController.Memory.ReadPointer(item) == _itemVtable && Look(item, now) is { Name.Length: > 0 };
    }

    // Outside the panels an element can point to an item without being its slot, such as a tooltip or a ground label.
    // A slot has the item's shape. Worn gear and flasks shown on the screen are left alone.
    private static bool IsItemSlot(UiRect rect, Known item, System.Numerics.Vector2 screen)
    {
        var shape = rect.Width / rect.Height / ((float)item.Width / item.Height);
        return !item.Equipped && shape is > 0.75f and < 1.33f && rect.Width < screen.X * 0.2f;
    }

    // For testing a window whose items get no price: searches every field of every visible element for items.
    private void RecordWindowItems()
    {
        _recordRequested = false;
        if (_itemVtable == 0 || GameController.IngameState is not { GameUiAddress: not 0 } state)
        {
            GameController.Log("[itemoverlay] open the inventory once, then record again");
            return;
        }

        var names = new Dictionary<nint, string>(); // by address looked at; empty when it is not an item
        string NameOf(nint address)
        {
            if (names.TryGetValue(address, out var name)) return name;
            name = GameController.Memory.ReadPointer(address) == _itemVtable
                && GameController.GetItemInfo(address) is { } item && item.Path.StartsWith("Metadata/Items/", StringComparison.Ordinal)
                    ? item.DisplayName.Length > 0 ? item.DisplayName : item.BaseName
                    : "";
            return names[address] = name;
        }

        var report = new StringBuilder($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} item field in use: 0x{_itemOffset:X}\n");
        var windows = GameController.Ui.ReadChildren(state.GameUiAddress);
        for (var index = 0; index < windows.Count; index++)
        {
            if (windows[index] == 0 || !IsVisible(windows[index])) continue;
            var elements = new List<(nint Address, Place Place)>();
            AddVisible(windows[index], Place.Window, elements);
            var hits = new Dictionary<int, (HashSet<nint> Items, string Size)>();
            foreach (var (element, _) in elements)
            {
                var bytes = GameController.Memory.ReadBytes(element, SearchBytes)
                    ?? GameController.Memory.ReadBytes(element, SearchBytes / 2);
                if (bytes is null) continue;
                for (var at = FirstOffset; at + 8 <= bytes.Length; at += 8)
                {
                    var value = (nint)BitConverter.ToInt64(bytes, at);
                    if (value < 0x10000 || value % 8 != 0 || NameOf(value).Length == 0) continue;
                    if (!hits.TryGetValue(at, out var hit))
                    {
                        var rect = GameController.Ui.Read(element)?.Rect ?? default;
                        hits[at] = hit = (new HashSet<nint>(), $"{rect.Width:0}x{rect.Height:0}");
                    }
                    hit.Items.Add(value);
                }
            }
            foreach (var (offset, hit) in hits.OrderByDescending(h => h.Value.Items.Count))
                report.Append($"window {index}: field 0x{offset:X}, {hit.Items.Count} items, first element {hit.Size}, such as {string.Join(", ", hit.Items.Take(3).Select(NameOf))}\n");
        }

        // The elements around each side panel item, for a list that hides or wrongly keeps prices.
        foreach (var item in _frame.Items.Where(s => s.Place != Place.Window).OrderBy(s => s.InView).Take(8))
        {
            report.Append($"{item.Item.Name} at {item.Box}, in view: {item.InView}\n");
            foreach (var parent in Ancestors(item.Element))
                report.Append($"  inside {parent:X} {GameController.Ui.Read(parent)?.Rect}, scrolls: {_scrolling.Contains(parent)}\n");
        }

        Storage?.WriteText("window-items.txt", report.ToString());
        GameController.Log($"[itemoverlay] window items recorded in {Storage?.RootDirectory}");
    }
}
