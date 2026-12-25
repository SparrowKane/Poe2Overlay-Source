using System.Drawing;
using System.Numerics;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace ItemOverlay;

// A star on identified uniques with the best rolls, where they are shown in the side panels.
public sealed partial class ItemOverlayPlugin
{
    private readonly HashSet<nint> _logged = new();

    private bool IsMarked(ItemDetails item)
    {
        var mods = item.Mods.Where(m => m.Category == ModCategory.Explicit).ToList();
        var name = item.UniqueName.Length > 0 ? $"{item.UniqueName}, {item.BaseName}" : item.BaseName;
        return IsPerfect(item.Address, mods, name) || (Settings.PerfectRolls.TestFrame.Value && mods.Count > 0);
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
            GameController.Log($"[itemoverlay] rolls of {name}: {string.Join("; ", rolls)}{(perfect ? " - perfect" : "")}");
        return perfect;
    }

    private void DrawStars(IReadOnlyList<Shown> items)
    {
        var rolls = Settings.PerfectRolls;
        if (!rolls.Show.Value) return;
        var gold = Poe2Overlay.Core.Api.Graphics.ToArgb(Color.FromArgb(255, 255, 215, 0));
        foreach (var shown in items)
        {
            if (!shown.Item.Perfect || (shown.Item.Equipped && !rolls.ShowOnEquipped.Value)) continue;
            // The element is as large as the item's slots, which are smaller in some stash tabs.
            var box = shown.Box;
            var slot = Math.Min(box.Width / shown.Item.Width, box.Height / shown.Item.Height);
            // A star reaches 0.951 of its radius to the sides and 0.809 below its centre.
            var radius = slot * rolls.StarSize.Value / 100f / (2f * 0.951f);
            var inset = slot * 0.04f;
            // It sits above the price box where both are along the bottom.
            var priced = shown.Item.Value is not null && !Settings.Style.BoxesAtTop.Value
                && (shown.Left ? Settings.Stash.PriceBoxes.Value
                    : shown.Item.Equipped ? Settings.Inventory.EquippedBoxes.Value
                    : Settings.Inventory.PriceBoxes.Value);
            // The box is its text and a 2 unit margin.
            var lift = priced ? PriceTextPixels(shown) * (NormalText + 2f) / NormalText : 0f;
            DrawStar(new Vector2(box.Right - inset - radius * 0.951f, box.Bottom - lift - inset - radius * 0.809f), radius, gold);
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
