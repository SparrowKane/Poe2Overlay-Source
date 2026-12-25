using System.Drawing;
using System.Numerics;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace ItemOverlay;

// A star on identified uniques with the best rolls, where they are shown in the side panels.
public sealed partial class ItemOverlayPlugin
{
    private bool IsMarked(ItemDetails item)
    {
        var mods = item.Mods.Where(m => m.Category == ModCategory.Explicit).ToList();
        return IsPerfect(mods) || (Settings.PerfectRolls.TestFrame.Value && mods.Count > 0);
    }

    // True when every explicit stat that can vary is at the end of its range that is best for the player. False when it
    // cannot be judged: no mods (unidentified), a mod or value that is unknown, or nothing that varies.
    private static bool IsPerfect(List<ItemMod> mods)
    {
        var varies = false;
        foreach (var mod in mods)
        {
            if (!RePoEData.TryGetMod(mod.Id, out var known) || mod.Values.Count < known.Rolls.Count) return false;
            for (var i = 0; i < known.Rolls.Count; i++)
            {
                var (min, max) = known.Rolls[i];
                var stat = known.Stats[i];
                if (min == max || RollDirection.IsIgnored(stat)) continue;
                varies = true;
                if (!RollDirection.IsBest(stat, mod.Values[i], Math.Min(min, max), Math.Max(min, max))) return false;
            }
        }
        return varies;
    }

    private bool HasStar(Shown shown) => Settings.PerfectRolls.Show.Value && shown.Item.Perfect
        && (!shown.Item.Equipped || Settings.PerfectRolls.ShowOnEquipped.Value);

    // The size of one of the item's slots on screen. The element is as large as the item's slots, which are smaller in
    // some stash tabs.
    private static float SlotPixels(Shown shown) =>
        Math.Min(shown.Box.Width / shown.Item.Width, shown.Box.Height / shown.Item.Height);

    // A star reaches 0.951 of its radius to the sides and 0.809 below its centre.
    private float StarRadius(Shown shown) => SlotPixels(shown) * Settings.PerfectRolls.StarSize.Value / 100f / (2f * 0.951f);

    private static float StarInset(Shown shown) => SlotPixels(shown) * 0.04f;

    private void DrawStars(IReadOnlyList<Shown> items)
    {
        var gold = Poe2Overlay.Core.Api.Graphics.ToArgb(Color.FromArgb(255, 255, 215, 0));
        foreach (var shown in items)
        {
            if (!HasStar(shown)) continue;
            var box = shown.Box;
            var radius = StarRadius(shown);
            var inset = StarInset(shown);
            // Always the bottom right corner; a price box there makes room for it.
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
