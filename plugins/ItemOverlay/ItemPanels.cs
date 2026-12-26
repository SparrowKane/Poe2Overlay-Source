using System.Drawing;
using System.Numerics;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Game;
using Poe2Overlay.Core.Pricing;

namespace ItemOverlay;

// Items shown in the side panels (stash, inventory, equipment) and other windows: price boxes, value panels and the hover popup. Which
// field of a panel element holds its item is not a known offset, so it is found by looking for the addresses of the
// items the player carries, and found again after a restart. The element gives the item's place on screen, so no
// layout per stash tab type is needed.
public sealed partial class ItemOverlayPlugin
{
    private const int ScanMs = 250;
    private const int RereadMs = 3000; // identifying, splitting a stack or a price update changes the answer
    private const int NewItemsPerScan = 60;
    private const int MaxElements = 20000;
    private const int FirstOffset = 0x298; // past the fields every element has
    private const int SearchBytes = 0x800;

    // What is known about one item. Name is empty for an item that could not be read.
    private sealed record Known(long At, string Name, string Unique, int Stack, int Width, int Height, bool Equipped,
        bool Perfect, ItemValue? Value);

    private enum Place { Left, Right, Window }

    // Clip is the part of the screen the item can be seen in, smaller than the screen inside a scrolling list.
    private sealed record Shown(nint Element, RectangleF Box, Place Place, Known Item)
    {
        // The scrolling list the item is in, and where the item is inside it.
        public nint List { get; init; }
        public SizeF InList { get; init; }
        public RectangleF Clip { get; init; } = new(-100000f, -100000f, 200000f, 200000f);
        public bool InView => Clip.Contains(Box.X + Box.Width / 2f, Box.Y + Box.Height / 2f);

        // Whether the given height on the item is inside the clip, so that nothing is drawn beyond a list's edge.
        public bool EdgeInView(float y) => InView && y >= Clip.Top - 2f && y <= Clip.Bottom + 2f;
    }

    private sealed record ValuePanel(Vector2 Origin, string Text);

    private sealed record Frame(IReadOnlyList<Shown> Items, IReadOnlyList<ValuePanel> Panels, PriceBook Prices);

    private static readonly Frame NothingShown = new(Array.Empty<Shown>(), Array.Empty<ValuePanel>(), PriceBook.Empty);

    private readonly Dictionary<nint, Known> _known = new();
    private readonly Dictionary<nint, Vector2> _places = new(); // of an element inside its parent
    private readonly HashSet<nint> _scrolling = new();
    private Vector2 _clipScreen;
    private volatile Frame _frame = NothingShown;
    private int _itemOffset;
    private nint _itemVtable;
    private long _nextScan;
    private int _budget;
    private bool _reportedMissing;
    private string _panelStatus = "Open the inventory or a stash.";

    private void ClearPanels()
    {
        _known.Clear();
        _places.Clear();
        _scrolling.Clear();
        ClearWindows();
        _frame = NothingShown;
    }

    private void TickPanels()
    {
        var now = Environment.TickCount64;
        if (now < _nextScan) return;
        _nextScan = now + ScanMs;

        var windows = Settings.Windows.Show.Value;
        var wanted = windows || Settings.PerfectRolls.Show.Value || Settings.Hover.Show.Value
            || Settings.Stash.PriceBoxes.Value || Settings.Stash.ValuePanel.Value
            || Settings.Inventory.PriceBoxes.Value || Settings.Inventory.ValuePanel.Value;
        var elements = wanted ? PanelElements() : new List<(nint Address, Place Place)>();
        var found = _itemOffset != 0 || elements.Count > 0 && FindItemOffset(elements);

        _budget = NewItemsPerScan;
        // After the panels, so an item that is in both is shown as a panel item.
        if (found && windows) AddWindowElements(elements, now);
        if (elements.Count == 0)
        {
            _frame = NothingShown;
            _panelStatus = found ? "No window with items is open." : "Open the inventory once, so items can be recognised.";
            return;
        }

        var shown = new List<Shown>();
        if (found)
        {
            var seen = new HashSet<nint>();
            var screen = GameController.ScreenSize;
            foreach (var (element, place) in elements)
            {
                var item = GameController.Memory.ReadPointer(element + _itemOffset);
                // Only an object of the same class as a known item is read as one.
                if (item == 0 || GameController.Memory.ReadPointer(item) != _itemVtable || seen.Contains(item)) continue;
                if (Look(item, now) is not { Name.Length: > 0 } known) continue;
                if (GameController.Ui.Read(element) is not { IsVisible: true } info || info.Rect.Width <= 0 || info.Rect.Height <= 0) continue;
                if (place == Place.Window && !IsItemSlot(info.Rect, known, screen)) continue;
                seen.Add(item);
                shown.Add(new Shown(element, info.Rect.ToRectangleF(), place, known));
            }
            ClipToLists(shown, Settings.Stash.HideScrolledOut.Value);
            _panelStatus = $"{shown.Count} items shown, {shown.Count(s => s.Place == Place.Window)} of them in other windows (item field 0x{_itemOffset:X}).";
        }

        _frame = new Frame(shown, ValuePanels(shown, now), _book);
    }

    // A scrolling list, such as the guild stash's Gem tab, keeps the visible flag on items scrolled out of view. Each
    // item in a side panel is limited to the large elements that contain it. An element that holds none of its items'
    // centres is not a frame around them, so it is ignored. So is one seen to move inside its parent: that is the list
    // being scrolled, not the frame it is scrolled in.
    private void ClipToLists(List<Shown> shown, bool clip)
    {
        var areas = new Dictionary<nint, RectangleF?>();
        var chains = new List<nint>[shown.Count];
        var used = new HashSet<nint>();
        var screen = GameController.ScreenSize;
        if (screen != _clipScreen)
        {
            // A resized window moves everything, so start again.
            _clipScreen = screen;
            _places.Clear();
            _scrolling.Clear();
        }
        for (var i = 0; i < shown.Count; i++)
        {
            chains[i] = new List<nint>();
            var item = shown[i];
            if (item.Place == Place.Window) continue;

            // Three slots each way: anything smaller is a slot's own wrapper, not a list.
            var smallest = SlotPixels(item) * 3f;
            var centre = new PointF(item.Box.X + item.Box.Width / 2f, item.Box.Y + item.Box.Height / 2f);
            foreach (var parent in Ancestors(item.Element))
            {
                if (!areas.TryGetValue(parent, out var area))
                {
                    areas[parent] = area = GameController.Ui.Read(parent)?.Rect.ToRectangleF();
                    if (area is { } read) NoteMovement(parent, read);
                }
                if (area is not { } rect || rect.Width < smallest || rect.Height < smallest) continue;
                chains[i].Add(parent);
                if (rect.Contains(centre)) used.Add(parent);
            }
        }

        for (var i = 0; i < shown.Count; i++)
        {
            if (clip)
                foreach (var parent in chains[i])
                    if (used.Contains(parent) && !_scrolling.Contains(parent))
                        shown[i] = shown[i] with { Clip = RectangleF.Intersect(shown[i].Clip, areas[parent]!.Value) };

            // The nearest moving element, followed while drawing so that labels keep up with scrolling.
            var list = chains[i].FirstOrDefault(_scrolling.Contains);
            if (list != 0 && GameController.Ui.Read(shown[i].Element) is { } item && GameController.Ui.Read(list) is { } moving)
                shown[i] = shown[i] with
                {
                    Box = item.Rect.ToRectangleF(), List = list,
                    InList = new SizeF(item.Rect.X - moving.Rect.X, item.Rect.Y - moving.Rect.Y),
                };
        }
    }

    // Moves items in a scrolling list to where the list is now. Each list is read once a frame.
    private Frame FollowLists(Frame frame)
    {
        if (!frame.Items.Any(s => s.List != 0)) return frame;

        var lists = new Dictionary<nint, PointF?>();
        var items = frame.Items.Select(s =>
        {
            if (s.List == 0) return s;
            if (!lists.TryGetValue(s.List, out var at))
                lists[s.List] = at = GameController.Ui.Read(s.List) is { } info ? new PointF(info.Rect.X, info.Rect.Y) : null;
            return at is { } now ? s with { Box = new RectangleF(now + s.InList, s.Box.Size) } : s;
        }).ToList();
        return frame with { Items = items };
    }

    private void NoteMovement(nint element, RectangleF rect)
    {
        var parent = GameController.Memory.Read<UiElementBaseOffset>(element).ParentPtr;
        if (GameController.Ui.Read(parent) is not { } info) return;

        var place = new Vector2(rect.X - info.Rect.X, rect.Y - info.Rect.Y);
        if (_places.TryGetValue(element, out var before) && Vector2.Distance(before, place) > 2f) _scrolling.Add(element);
        _places[element] = place;
    }

    private IEnumerable<nint> Ancestors(nint element)
    {
        for (var depth = 0; depth < 32; depth++)
        {
            element = GameController.Memory.Read<UiElementBaseOffset>(element).ParentPtr;
            if (element == 0) yield break;
            yield return element;
        }
    }

    // Reads one item, at most NewItemsPerScan per scan. An older answer is kept until its turn comes.
    private Known? Look(nint address, long now)
    {
        _known.TryGetValue(address, out var known);
        if (known is not null && now - known.At < RereadMs) return known;
        if (_budget <= 0) return known;
        _budget--;

        if (GameController.GetItemInfo(address) is not { } item
            || !item.Path.StartsWith("Metadata/Items/", StringComparison.Ordinal))
            return _known[address] = new Known(now, "", "", 0, 1, 1, false, false, null);

        var name = item.DisplayName.Length > 0 ? item.DisplayName : item.BaseName;
        var unique = item.Rarity == Rarity.Unique;
        var equipped = item.Slot is { } slot && (GrantedSkills.IsGearSlot(slot) || slot == InventoryId.Flask);
        var perfect = unique && Settings.PerfectRolls.Show.Value && IsMarked(item);
        return _known[address] = new Known(now, name, item.UniqueName, item.StackSize,
            Math.Max(1, item.Width), Math.Max(1, item.Height), equipped, perfect,
            _book.ValueOf(name, item.UniqueName, unique, item.StackSize));
    }

    private List<ValuePanel> ValuePanels(List<Shown> shown, long now)
    {
        var panels = new List<ValuePanel>();
        if (_book.DivineInEx <= 0 || GameController.IngameState is not { } state) return panels;

        var stash = Settings.Stash;
        var left = shown.Where(s => s.Place == Place.Left).Select(s => s.Item).ToList();
        if (stash.ValuePanel.Value && left.Any(i => i.Value is not null))
            // In the corner, the text starts just far enough in for its background to meet the window's edges.
            panels.Add(new ValuePanel(stash.MovePanel.Value ? new Vector2(stash.PanelX.Value, stash.PanelY.Value) : new Vector2(4f, 2f),
                PanelText("Stash", left, stash.TopItems.Value)));

        var inventory = Settings.Inventory;
        if (inventory.ValuePanel.Value && state.IsOpen(UiNames.RightPanel)
            && GameController.ServerData?.GetInventory(InventoryId.MainInventory) is { } carried)
        {
            var items = carried.Items.Select(i => Look(i.ItemEntityAddress, now)).OfType<Known>()
                .Where(i => i.Name.Length > 0).ToList();
            panels.Add(new ValuePanel(new Vector2(inventory.PanelX.Value, inventory.PanelY.Value),
                PanelText("Inventory", items, 0)));
        }
        return panels;
    }

    // Totals use the lowest value of an item that could be several uniques.
    private string PanelText(string title, List<Known> items, int top)
    {
        var priced = items.Where(i => i.Value is not null).ToList();
        var total = priced.Sum(i => i.Value!.Value.Min);
        var text = $"{title}\nExalted: {PriceBook.Number(total)}";
        if (_book.DivineInEx > 0) text += $"\nDivine: {PriceBook.Number(total / _book.DivineInEx)}";
        if (_book.ChaosInEx > 0) text += $"\nChaos: {PriceBook.Number(total / _book.ChaosInEx)}";
        if (top <= 0 || priced.Count == 0) return text;

        var best = priced.GroupBy(i => i.Unique.Length > 0 ? i.Unique : i.Name)
            .Select(g => (Name: g.Key, Value: g.Sum(i => i.Value!.Value.Min), Count: g.Sum(i => Math.Max(1, i.Stack))))
            .OrderByDescending(g => g.Value).Take(top);
        return text + "\nTop value:\n" + string.Join('\n', best.Select(g => $"{_book.Format(g.Value)}: {g.Name} ({g.Count})"));
    }

    // Every visible element under the open side panels. A hidden element hides its children, so they are skipped.
    private List<(nint Address, Place Place)> PanelElements()
    {
        var found = new List<(nint Address, Place Place)>();
        if (GameController.IngameState is not { } state) return found;

        foreach (var (name, place) in new[] { (UiNames.LeftPanel, Place.Left), (UiNames.RightPanel, Place.Right) })
            if (state.IsOpen(name) && state.Get(name) is { } panel) AddVisible(panel.Address, place, found);
        return found;
    }

    // Adds the element and every visible element under it.
    private void AddVisible(nint root, Place place, List<(nint Address, Place Place)> found)
    {
        var queue = new Queue<nint>();
        queue.Enqueue(root);
        for (var count = 0; queue.Count > 0 && count < MaxElements; count++)
        {
            var address = queue.Dequeue();
            found.Add((address, place));
            foreach (var child in GameController.Ui.ReadChildren(address))
                if (child != 0 && IsVisible(child)) queue.Enqueue(child);
        }
    }

    private bool IsVisible(nint element) =>
        UiElementBaseFuncs.IsVisibleChecker(GameController.Memory.Read<UiElementBaseOffset>(element).Flags);

    // The offset at which the most carried items are found among the elements.
    private bool FindItemOffset(List<(nint Address, Place Place)> elements)
    {
        var carried = GameController.ServerData?.Inventories.SelectMany(i => i.Items)
            .Select(i => i.ItemEntityAddress).Where(a => a != 0).ToHashSet();
        if (carried is null || carried.Count == 0)
        {
            _panelStatus = "Waiting for the inventory to be read.";
            return false;
        }

        var hits = new Dictionary<int, HashSet<nint>>();
        foreach (var (element, _) in elements)
        {
            var bytes = GameController.Memory.ReadBytes(element, SearchBytes)
                ?? GameController.Memory.ReadBytes(element, SearchBytes / 2);
            if (bytes is null) continue;
            for (var at = FirstOffset; at + 8 <= bytes.Length; at += 8)
            {
                var value = (nint)BitConverter.ToInt64(bytes, at);
                if (!carried.Contains(value)) continue;
                if (!hits.TryGetValue(at, out var set)) hits[at] = set = new HashSet<nint>();
                set.Add(value);
            }
        }

        if (hits.Count == 0)
        {
            _nextScan = Environment.TickCount64 + 1000; // searching every element is the slow part
            _panelStatus = $"No item found in {elements.Count} panel elements; {carried.Count} carried items. Open the inventory.";
            // The stash on its own shows no carried item, so this is only worth reporting with the inventory open.
            if (!_reportedMissing && GameController.IngameState?.IsOpen(UiNames.RightPanel) == true)
            {
                _reportedMissing = true;
                GameController.Log($"[itemoverlay] {_panelStatus}");
            }
            return false;
        }

        var best = hits.MaxBy(h => h.Value.Count);
        _itemVtable = GameController.Memory.ReadPointer(best.Value.First());
        if (_itemVtable == 0) return false;
        _itemOffset = best.Key;
        GameController.Log($"[itemoverlay] item field 0x{best.Key:X}, {best.Value.Count} carried items found");
        return true;
    }

    private void RenderPanels()
    {
        var frame = _frame;
        if (frame.Items.Count == 0 && frame.Panels.Count == 0) return;
        frame = FollowLists(frame);

        Shown? hovered = null;
        var mouse = Vector2.Zero;
        if (Graphics.SupportsImGui)
        {
            mouse = ImGui.GetMousePos();
            hovered = frame.Items
                .Where(s => s.Box.Contains(mouse.X, mouse.Y) && s.Clip.Contains(mouse.X, mouse.Y))
                .MinBy(s => s.Box.Width * s.Box.Height);
        }

        if (hovered is null || !Settings.Style.HideWhileHovering.Value) DrawPriceBoxes(frame);
        DrawStars(frame.Items.Where(s => s.EdgeInView(s.Box.Bottom)).ToList());
        foreach (var panel in frame.Panels) DrawValuePanel(panel);
        if (hovered is not null && Settings.Hover.Show.Value) DrawPopup(hovered.Item, frame.Prices, mouse);
    }

    private void DrawPriceBoxes(Frame frame)
    {
        var style = Settings.Style;
        var minimum = frame.Prices.TryParse(style.MinimumBoxValue.Value, out var parsed) ? parsed : 0;
        foreach (var shown in frame.Items)
        {
            if (shown.Item.Value is not { } value || value.Max < minimum) continue;
            if (!BoxesOn(shown) || !shown.EdgeInView(style.BoxesAtTop.Value ? shown.Box.Top : shown.Box.Bottom)) continue;

            // "~" marks an item that could be one of several uniques; the lowest value is shown.
            var text = (value.Min == value.Max ? "" : "~") + frame.Prices.Format(value.Min);
            var top = style.BoxesAtTop.Value;
            // A box along the bottom leaves the right corner to the star.
            var starred = !top && HasStar(shown);
            var right = starred ? shown.Box.Right - StarInset(shown) - StarRadius(shown) * 2f * 0.951f : shown.Box.Right;
            var zoom = 1f;
            var width = Graphics.MeasureText(text).X + 4f; // on screen, in the GDI window
            if (Graphics.SupportsImGui) // the GDI window cannot resize text
            {
                var ratio = HudScale.Ratio(GameController.ScreenSize).Y;
                zoom = PriceTextPixels(shown) / (NormalText * ratio);
                // A long value on a small item is shrunk further, to stay inside it.
                var wide = Graphics.MeasureText(text).X + 4f * ratio;
                zoom = Math.Min(zoom, (right - shown.Box.X) / wide);
                width = wide * zoom;
            }

            var middle = shown.Box.X + shown.Box.Width / 2f;
            var anchor = new Vector2(starred ? Math.Min(middle, right - width / 2f) : middle, top ? shown.Box.Top : shown.Box.Bottom);
            using var scaled = Graphics.At(anchor, zoom);
            var size = Graphics.MeasureText(text);
            var box = new RectangleF(anchor.X - size.X / 2f - 2f, top ? anchor.Y : anchor.Y - size.Y - 2f, size.X + 4f, size.Y + 2f);
            var colors = ColorsFor(value.Min);
            Graphics.DrawBox(box, colors.Background);
            Graphics.DrawText(text, new Vector2(box.X + 2f, box.Y + 1f), colors.Text);
        }
    }

    // Whether price boxes are on for where the item is. Items in other windows are only listed while those are on.
    private bool BoxesOn(Shown shown) => shown.Place switch
    {
        Place.Window => true,
        Place.Left => Settings.Stash.PriceBoxes.Value && (Settings.Stash.QuadTabBoxes.Value || !IsQuadSlot(shown)),
        _ => shown.Item.Equipped ? Settings.Inventory.EquippedBoxes.Value : Settings.Inventory.PriceBoxes.Value,
    };

    private const float NormalText = 13f;   // height of the overlay's text at the reference size
    private const float SmallestText = 9f;  // smaller cannot be read
    private const float NormalSlot = 52.7f; // width of an inventory slot, in pixels, on a 1080p window
    private const float NormalBox = 15f;    // the default price box size

    // A quad tab's slots are half the normal width.
    private bool IsQuadSlot(Shown shown) => SlotPixels(shown) < NormalSlot * 0.7f * GameController.ScreenSize.Y / 1080f;

    // Text height of a price box in screen pixels. It follows the item's slot size, so it shrinks in quad tabs.
    private float PriceTextPixels(Shown shown)
    {
        return Math.Max(SmallestText, NormalText * SlotPixels(shown) / NormalSlot * Settings.Style.BoxHeight.Value / NormalBox);
    }

    private void DrawValuePanel(ValuePanel panel)
    {
        using var hud = Graphics.Hud(panel.Origin);
        DrawTextBlock(panel.Origin, panel.Text, Settings.Style.TextColor.Value);
    }

    private void DrawPopup(Known item, PriceBook prices, Vector2 mouse)
    {
        if (item.Value is not { } value) return;

        var lines = new List<string> { item.Stack > 1 ? $"{item.Name} x{item.Stack}" : item.Name };
        if (item.Unique.Length > 0)
        {
            var names = item.Unique.Split(" / ", StringSplitOptions.RemoveEmptyEntries);
            if (names.Length == 1) lines.Add(names[0]);
            else
            {
                lines.Add("One of:");
                lines.AddRange(names.Select(n => "  " + n));
            }
        }

        string Range(double rate) => value.Min == value.Max
            ? PriceBook.Number(value.Min / rate)
            : $"{PriceBook.Number(value.Min / rate)} - {PriceBook.Number(value.Max / rate)}";
        string Each(double rate) => item.Stack > 1 ? $" ({PriceBook.Number(value.Min / item.Stack / rate)} each)" : "";

        if (prices.DivineInEx > 0 && value.Max >= prices.DivineInEx * 0.1)
            lines.Add($"Divine: {Range(prices.DivineInEx)}{Each(prices.DivineInEx)}");
        if (prices.ChaosInEx > 0 && value.Max >= prices.ChaosInEx * 0.1)
            lines.Add($"Chaos: {Range(prices.ChaosInEx)}{Each(prices.ChaosInEx)}");
        lines.Add($"Exalted: {Range(1)}{Each(1)}");
        if (Math.Abs(value.Change) > 0.5)
            lines.Add($"Change in last 7 days: {(value.Change > 0 ? "+" : "")}{value.Change:0}%");

        var text = string.Join('\n', lines);
        using var scaled = Graphics.At(mouse);
        var size = Graphics.MeasureText(text);
        var ratio = HudScale.Ratio(GameController.ScreenSize).Y;
        var screen = GameController.ScreenSize;
        // Below and right of the pointer, or on the other side where the screen ends.
        var position = mouse + new Vector2(24f, 24f);
        if (mouse.X + (24f + size.X + 8f) * ratio > screen.X) position.X = mouse.X - 24f - size.X;
        if (mouse.Y + (24f + size.Y + 8f) * ratio > screen.Y) position.Y = mouse.Y - 24f - size.Y;
        DrawTextBlock(position, text, ColorsFor(value.Min).Text);
    }

    // Lines of text on one background, drawn line by line so that either overlay window shows them.
    private void DrawTextBlock(Vector2 position, string text, Color color)
    {
        var lines = text.Split('\n');
        var sizes = lines.Select(Graphics.MeasureText).ToArray();
        var width = sizes.Max(s => s.X);
        var height = sizes.Sum(s => s.Y);
        Graphics.DrawBox(new RectangleF(position.X - 4f, position.Y - 2f, width + 8f, height + 4f), Color.FromArgb(225, 10, 10, 12));
        var y = position.Y;
        for (var i = 0; i < lines.Length; i++)
        {
            Graphics.DrawText(lines[i], new Vector2(position.X, y), color);
            y += sizes[i].Y;
        }
    }
}
