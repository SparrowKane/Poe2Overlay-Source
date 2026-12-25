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
    [Menu("Test frame on uniques", "Temporary: frame every identified unique, to check how the marker looks")]
    public ToggleNode TestFrame { get; set; } = new(false);
}

/// <summary>
/// Read only towards the game. Frames identified uniques with best rolls where they are shown in the side panels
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

    private readonly Dictionary<nint, (long At, bool Mark)> _verdicts = new();
    private readonly HashSet<nint> _logged = new();
    private volatile IReadOnlyList<UiRect> _marks = Array.Empty<UiRect>();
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
        _marks = Array.Empty<UiRect>();
    }

    public override void Tick()
    {
        var now = Environment.TickCount64;
        if (now < _nextScan) return;
        _nextScan = now + ScanMs;

        var elements = VisiblePanelElements();
        if (elements.Count == 0)
        {
            _marks = Array.Empty<UiRect>();
            _status = "Open the inventory or a stash.";
            return;
        }
        if (_itemOffset == 0 && !FindItemOffset(elements)) return;

        var marks = new List<UiRect>();
        var items = 0;
        foreach (var element in elements)
        {
            var item = GameController.Memory.ReadPointer(element + _itemOffset);
            // Only an object of the same class as a known item is read as one.
            if (item == 0 || GameController.Memory.ReadPointer(item) != _itemVtable) continue;
            items++;
            if (!Judge(item, now)) continue;
            if (GameController.Ui.Read(element) is { IsVisible: true } info && info.Rect.Width > 0 && info.Rect.Height > 0)
                marks.Add(info.Rect);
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

    private bool Judge(nint address, long now)
    {
        if (_verdicts.TryGetValue(address, out var known) && now - known.At < RejudgeMs)
            return known.Mark;

        var mark = false;
        if (GameController.GetItemInfo(address) is { Rarity: Rarity.Unique } item
            && item.Path.StartsWith("Metadata/Items/", StringComparison.Ordinal))
        {
            var mods = item.Mods.Where(m => m.Category == ModCategory.Explicit).ToList();
            var name = item.UniqueName.Length > 0 ? $"{item.UniqueName}, {item.BaseName}" : item.BaseName;
            mark = IsPerfect(address, mods, name) || (Settings.TestFrame.Value && mods.Count > 0);
        }
        _verdicts[address] = (now, mark);
        return mark;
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
        var ratio = HudScale.Ratio(GameController.ScreenSize).Y;
        var gold = Color.FromArgb(255, 255, 215, 0);
        var corner = 9f * ratio;
        var thickness = Math.Max(1, (int)MathF.Round(2f * ratio));
        foreach (var mark in marks)
        {
            var box = mark.ToRectangleF();
            Graphics.DrawFrame(box, gold, thickness);
            Graphics.DrawBox(new RectangleF(box.Right - corner, box.Y, corner, corner), gold);
        }
    }
}
