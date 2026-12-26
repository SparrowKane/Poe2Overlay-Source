using System.Drawing;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace MonsterOverlay;

// One small tag under a monster's life bar.
internal readonly record struct StatusIcon(string Text, Color Colour);

internal static class StatusIcons
{
    // Matched against the game's internal effect names. The first match wins.
    private static readonly (string Part, string Text, Color Colour)[] Known =
    {
        ("ignite", "Ign", Color.FromArgb(255, 120, 60)),
        ("chill", "Chl", Color.FromArgb(150, 200, 255)),
        ("frozen", "Frz", Color.FromArgb(200, 240, 255)),
        ("freeze", "Frz", Color.FromArgb(200, 240, 255)),
        ("shock", "Shk", Color.FromArgb(255, 240, 90)),
        ("electrocut", "Ele", Color.FromArgb(255, 255, 170)),
        ("poison", "Psn", Color.FromArgb(120, 220, 90)),
        ("bleed", "Bld", Color.FromArgb(230, 80, 80)),
        ("exposure", "Exp", Color.FromArgb(240, 170, 220)),
        ("armour_break", "Brk", Color.FromArgb(200, 180, 150)),
        ("broken_armour", "Brk", Color.FromArgb(200, 180, 150)),
    };

    public static StatusIcon[] For(IEnumerable<StatusEffect> effects, bool otherDebuffs, bool buffs)
    {
        var icons = new List<StatusIcon>();
        int curses = 0, marks = 0, debuffs = 0, good = 0;
        foreach (var effect in effects)
        {
            var known = Array.FindIndex(Known, k => effect.Name.Contains(k.Part, StringComparison.OrdinalIgnoreCase));
            // A buff with one of these words in its name, such as shock immunity, is not the ailment.
            if (known >= 0 && !effect.IsBuff)
            {
                var icon = new StatusIcon(Known[known].Text, Known[known].Colour);
                if (!icons.Contains(icon)) icons.Add(icon);
            }
            else if (effect.Invisible || effect.IsInternal) continue;
            else if (effect.Kind == BuffKind.Hex) curses++;
            else if (effect.Kind == BuffKind.Mark) marks++;
            else if (effect.IsDebuff) debuffs++;
            else if (effect.IsBuff) good++;
        }

        void Count(string text, int count, Color colour)
        {
            if (count > 0) icons.Add(new StatusIcon(count > 1 ? $"{text} {count}" : text, colour));
        }
        Count("Curse", curses, Color.FromArgb(190, 140, 255));
        Count("Mark", marks, Color.FromArgb(255, 150, 150));
        if (otherDebuffs) Count("Debuff", debuffs, Color.FromArgb(210, 210, 210));
        if (buffs) Count("Buff", good, Color.FromArgb(120, 230, 200));
        return icons.ToArray();
    }
}
