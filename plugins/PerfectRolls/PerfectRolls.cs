using System.Drawing;
using System.Numerics;
using GameOffsets.Objects.UiElement;
using ImGuiNET;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace PerfectRolls;

public sealed class PerfectRollsSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("Test star on uniques", "Temporary: star every identified unique, to check how the marker looks")]
    public ToggleNode TestFrame { get; set; } = new(false);
    [Menu("Show on equipped items", "Star the items you have equipped, flasks and charms included")]
    public ToggleNode ShowOnEquipped { get; set; } = new(true);
    [Menu("Star size (% of a slot)", "Width of the star compared with one item slot, so it is smaller in a quad tab")]
    public RangeNode<int> StarSize { get; set; } = new(17, 8, 40);
}

/// <summary>
/// Read only towards the game. Stars identified uniques with best rolls where they are shown in the side panels
/// (inventory, equipment and stash). Which field of a panel element holds its item is not a known offset, so it is
/// found by looking for the addresses of the items the player carries, and found again after a restart.
/// </summary>
public sealed class PerfectRollsPlugin : BaseSettingsPlugin<PerfectRollsSettings>
{
    private const int ScanMs = 250;
    private const int RejudgeMs = 2000; // identifying an item changes the answer
    private const int MaxElements = 20000;
    private const int FirstOffset = 0x298; // past the fields every element has
    private const int SearchBytes = 0x800;

    private readonly Dictionary<nint, (long At, bool Mark, int Width, int Height, bool Equipped)> _verdicts = new();
    private readonly HashSet<nint> _logged = new();
    private volatile IReadOnlyList<(RectangleF Box, float Slot)> _marks = Array.Empty<(RectangleF, float)>();
    private int _itemOffset;
    private nint _itemVtable;
    private long _nextScan;
    private bool _reportedMissing;
    private string _status = "Open the inventory or a stash.";

    public override string PluginName => "Perfect rolls";

    public override void DrawSettings()
    {
        base.DrawSettings();
        ImGui.Separator();
        ImGui.TextUnformatted(_status);
    }

    public override void AreaChange(int areaChangeCount)
    {
        _verdicts.Clear();
        _logged.Clear();
        _marks = Array.Empty<(RectangleF, float)>();
    }

    public override void Tick()
    {
        var now = Environment.TickCount64;
        if (now < _nextScan) return;
        _nextScan = now + ScanMs;

        var elements = VisiblePanelElements();
        if (elements.Count == 0)
        {
            _marks = Array.Empty<(RectangleF, float)>();
            _status = "Open the inventory or a stash.";
            return;
        }
        if (_itemOffset == 0 && !FindItemOffset(elements)) return;

        var marks = new List<(RectangleF Box, float Slot)>();
        var items = 0;
        foreach (var element in elements)
        {
            var item = GameController.Memory.ReadPointer(element + _itemOffset);
            // Only an object of the same class as a known item is read as one.
            if (item == 0 || GameController.Memory.ReadPointer(item) != _itemVtable) continue;
            items++;
            var verdict = Judge(item, now);
            if (!verdict.Mark || (verdict.Equipped && !Settings.ShowOnEquipped.Value)) continue;
            if (GameController.Ui.Read(element) is { IsVisible: true } info && info.Rect.Width > 0 && info.Rect.Height > 0)
            {
                // The element is as large as the item's slots, which are smaller in some stash tabs.
                var box = info.Rect.ToRectangleF();
                marks.Add((box, Math.Min(box.Width / verdict.Width, box.Height / verdict.Height)));
            }
        }
        _marks = marks;
        _status = $"{items} items shown, {marks.Count} marked (item field 0x{_itemOffset:X}).";
    }

    // Every visible element under the open side panels. A hidden element hides its children, so they are skipped.
    private List<nint> VisiblePanelElements()
    {
        var found = new List<nint>();
        if (GameController.IngameState is not { } state) return found;

        var queue = new Queue<nint>();
        foreach (var name in new[] { UiNames.LeftPanel, UiNames.RightPanel })
            if (state.IsOpen(name) && state.Get(name) is { } panel) queue.Enqueue(panel.Address);

        while (queue.Count > 0 && found.Count < MaxElements)
        {
            var address = queue.Dequeue();
            found.Add(address);
            foreach (var child in GameController.Ui.ReadChildren(address))
            {
                if (child == 0) continue;
                var data = GameController.Memory.Read<UiElementBaseOffset>(child);
                if (UiElementBaseFuncs.IsVisibleChecker(data.Flags)) queue.Enqueue(child);
            }
        }
        return found;
    }

    // The offset at which the most carried items are found among the elements.
    private bool FindItemOffset(List<nint> elements)
    {
        var carried = GameController.ServerData?.Inventories.SelectMany(i => i.Items)
            .Select(i => i.ItemEntityAddress).Where(a => a != 0).ToHashSet();
        if (carried is null || carried.Count == 0)
        {
            _status = "Waiting for the inventory to be read.";
            return false;
        }

        var hits = new Dictionary<int, HashSet<nint>>();
        foreach (var element in elements)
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
            _status = $"No item found in {elements.Count} panel elements; {carried.Count} carried items. Open the inventory.";
            // The stash on its own shows no carried item, so this is only worth reporting with the inventory open.
            if (!_reportedMissing && GameController.IngameState?.IsOpen(UiNames.RightPanel) == true)
            {
                _reportedMissing = true;
                GameController.Log($"[perfectrolls] {_status}");
            }
            return false;
        }

        var best = hits.MaxBy(h => h.Value.Count);
        _itemVtable = GameController.Memory.ReadPointer(best.Value.First());
        if (_itemVtable == 0) return false;
        _itemOffset = best.Key;
        GameController.Log($"[perfectrolls] item field 0x{best.Key:X}, {best.Value.Count} carried items found");
        return true;
    }

    private (long At, bool Mark, int Width, int Height, bool Equipped) Judge(nint address, long now)
    {
        if (_verdicts.TryGetValue(address, out var known) && now - known.At < RejudgeMs)
            return known;

        var mark = false;
        int width = 1, height = 1;
        var equipped = false;
        if (GameController.GetItemInfo(address) is { Rarity: Rarity.Unique } item
            && item.Path.StartsWith("Metadata/Items/", StringComparison.Ordinal))
        {
            (width, height) = (Math.Max(1, item.Width), Math.Max(1, item.Height));
            equipped = item.Slot is { } slot && (GrantedSkills.IsGearSlot(slot) || slot == InventoryId.Flask);
            var mods = item.Mods.Where(m => m.Category == ModCategory.Explicit).ToList();
            var name = item.UniqueName.Length > 0 ? $"{item.UniqueName}, {item.BaseName}" : item.BaseName;
            mark = IsPerfect(address, mods, name) || (Settings.TestFrame.Value && mods.Count > 0);
        }
        return _verdicts[address] = (now, mark, width, height, equipped);
    }

    // True when every explicit stat that can vary is at the end of its range that is best for the player. False when it
    // cannot be judged: no mods (unidentified), a mod or value that is unknown, or nothing that varies. The rolls of each
    // judged unique are logged once, to check them in game.
    private bool IsPerfect(nint address, List<ItemMod> mods, string name)
    {
        if (mods.Count == 0) return false;

        var perfect = true;
        var varies = false;
        var rolls = new List<string>();
        foreach (var mod in mods)
        {
            if (!RePoEData.TryGetMod(mod.Id, out var known) || mod.Values.Count < known.Rolls.Count)
            {
                rolls.Add($"{mod.Id} unknown");
                perfect = false;
                continue;
            }
            for (var i = 0; i < known.Rolls.Count; i++)
            {
                var (min, max) = known.Rolls[i];
                var stat = known.Stats[i];
                if (min == max || RollDirection.IsIgnored(stat)) continue;
                var low = Math.Min(min, max);
                var high = Math.Max(min, max);
                varies = true;
                rolls.Add($"{mod.Id} {mod.Values[i]} ({low} to {high}, best {RollDirection.Best(stat, low, high)})");
                if (!RollDirection.IsBest(stat, mod.Values[i], low, high)) perfect = false;
            }
        }

        perfect &= varies;
        if (_logged.Add(address))
            GameController.Log($"[perfectrolls] rolls of {name}: {string.Join("; ", rolls)}{(perfect ? " - perfect" : "")}");
        return perfect;
    }

    public override void Render()
    {
        var marks = _marks;
        if (marks.Count == 0) return;
        var gold = Graphics.ToArgb(Color.FromArgb(255, 255, 215, 0));
        foreach (var (box, slot) in marks)
        {
            // A star reaches 0.951 of its radius to the sides and 0.809 below its centre.
            var radius = slot * Settings.StarSize.Value / 100f / (2f * 0.951f);
            var inset = slot * 0.04f;
            DrawStar(new Vector2(box.Right - inset - radius * 0.951f, box.Bottom - inset - radius * 0.809f), radius, gold);
        }
    }

    // A filled five-pointed star, one point up, drawn as one-pixel rows so that it needs no polygon support.
    private void DrawStar(Vector2 center, float radius, uint argb)
    {
        Span<Vector2> points = stackalloc Vector2[10];
        for (var i = 0; i < points.Length; i++)
        {
            var angle = -MathF.PI / 2f + i * MathF.PI / 5f;
            var reach = i % 2 == 0 ? radius : radius * 0.45f;
            points[i] = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * reach;
        }

        Span<float> crossings = stackalloc float[10];
        for (var y = MathF.Floor(center.Y - radius); y <= center.Y + radius; y++)
        {
            var middle = y + 0.5f;
            var count = 0;
            for (var i = 0; i < points.Length; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                if (a.Y <= middle == b.Y <= middle) continue;
                crossings[count++] = a.X + (middle - a.Y) / (b.Y - a.Y) * (b.X - a.X);
            }
            crossings[..count].Sort();
            for (var i = 0; i + 1 < count; i += 2)
                Graphics.DrawBox(crossings[i], y, crossings[i + 1] - crossings[i], 1f, argb);
        }
    }
}
