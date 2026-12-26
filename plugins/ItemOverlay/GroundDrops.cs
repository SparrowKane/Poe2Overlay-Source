using System.Collections.Concurrent;
using System.Drawing;
using System.Numerics;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;
using ImGuiNET;
using Poe2Overlay.Core.Game;
using Poe2Overlay.Core.Pricing;

namespace ItemOverlay;

// Ground drop labels and alerts. Uniques are named from their art, so unidentified ones are named too. Watched items
// (every unique, and anything the owner lists) get a line from the character, with the label held at the screen edge
// while off screen.
public sealed partial class ItemOverlayPlugin
{
    private GroundSettings Ground => Settings.Ground;

    // How long to wait for a unique's art before alerting without its name.
    private const int ArtWaitMs = 1000;
    // Off screen, the direction to a target is taken from a point no further than this (world units), because very
    // distant points can fall behind the camera and project to the wrong side.
    private const float DirectionReach = 1000f;
    // The same item within this distance of a remembered one is that drop under a new entity id.
    private const float SameDropDistance = 5f;

    private enum GemKind { None, Uncut, Lineage }

    private sealed record Remembered(ItemLabel Label, ItemFacts Facts);

    private sealed record ItemFacts(string Name, string BaseName, string Unique, int Stack, bool IsUnique);

    private sealed record ItemLabel(Vector3 WorldPos, string Name, string Details, Color Color, bool IsImportant, bool Pointed, string Value, double Worth);

    private readonly ConcurrentDictionary<Entity, byte> _worldItems = new();
    private readonly HashSet<uint> _alertedIds = new();
    private readonly Dictionary<uint, long> _waitingForArt = new();
    private readonly Dictionary<uint, Remembered> _remembered = new();
    private volatile IReadOnlyList<ItemLabel> _labels = Array.Empty<ItemLabel>();

    public override void EntityAdded(Entity entity)
    {
        if (entity.Kind == EntityKind.WorldItem)
            _worldItems[entity] = 0;
    }

    public override void EntityRemoved(Entity entity) => _worldItems.TryRemove(entity, out _);

    private void ClearGround()
    {
        _worldItems.Clear();
        _alertedIds.Clear();
        _waitingForArt.Clear();
        _remembered.Clear();
        _labels = Array.Empty<ItemLabel>();
    }

    private void TickGround()
    {
        var player = GameController.Player;
        if (player is null || !Ground.Show.Value)
        {
            _labels = Array.Empty<ItemLabel>();
            return;
        }

        var maxDistance = (float)Ground.MaxDistance.Value;
        var next = new List<ItemLabel>();
        var watched = Ground.WatchedItems.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var seen = new HashSet<uint>();

        var prices = _book;
        var minimum = prices.TryParse(Ground.MinimumValue.Value, out var parsed) ? parsed : (double?)null;

        var drops = _worldItems.Keys;
        var loaded = drops.Select(e => e.Id).ToHashSet();
        foreach (var entity in drops)
        {
            if (!entity.IsValid) continue;
            var dist = entity.DistanceTo(player);
            if (entity.Pos is not { } pos) continue;

            var wi = entity.GetComponent<WorldItem>();
            var item = wi?.ReadItemEntity(GameController.Reader);
            if (item is null) continue;

            var baseComp = item.GetComponent<Base>();
            var itemClass = baseComp?.RePoEItem?.ItemClass ?? "";
            var isCurrency = itemClass.Contains("Currency", StringComparison.OrdinalIgnoreCase);
            var rarity = item.Rarity;

            var isUnique = rarity == Rarity.Unique && !isCurrency;
            var art = isUnique ? item.GetComponent<RenderItem>()?.ResourcePath ?? "" : "";
            var unique = art.Length > 0 && RePoEData.TryGetUniqueName(art, out var found) ? found : "";
            var name = baseComp?.DisplayName;
            if (string.IsNullOrWhiteSpace(name))
                name = ShortName(item.Path);

            var stack = item.GetComponent<Stack>()?.Size ?? 0;
            var baseName = name;
            // Gems with their own poe.ninja categories. Lineage supports are the only support gems with a price.
            var gem = itemClass.StartsWith("Uncut", StringComparison.OrdinalIgnoreCase) ? GemKind.Uncut
                : itemClass == "Support Skill Gem" && prices.Items.ContainsKey(baseName) ? GemKind.Lineage
                : GemKind.None;
            if (unique.Length > 0) name = $"{unique}, {name}";

            var facts = new ItemFacts(name, baseName, unique, stack, isUnique);
            var (isListed, isWatched, worth, belowMinimum, best) = Judge(facts, watched, prices, minimum);
            var valueText = worth.Length > 0 && Ground.ShowValue.Value ? $" [{worth}]" : "";

            // Watched items are shown at any distance, whatever the rarity switches say.
            if (!isWatched && (dist > maxDistance || !Wanted(rarity, isCurrency, gem))) continue;

            var details = stack > 1 ? $" x{stack}" : "";
            if (Ground.ShowDropLevel.Value && baseComp?.RePoEItem is { DropLevel: > 0 } info)
                details += $" (lvl {info.DropLevel})";

            var color = ColorFor(rarity, isCurrency, gem);
            var important = isWatched || rarity == Rarity.Unique || isCurrency || gem != GemKind.None;
            var shownName = Named(isWatched, best, minimum) ? name : "";
            var label = new ItemLabel(pos, shownName, details, color, important, isWatched && Ground.LineToWatched.Value, valueText, best);
            next.Add(Ground.ShowDistance.Value ? label with { Details = $"{details} ({dist:0})" } : label);

            if (isWatched)
            {
                seen.Add(entity.Id);
                var replaced = _remembered
                    .Where(m => m.Key != entity.Id && m.Value.Facts == facts
                        && !loaded.Contains(m.Key)
                        && Flat(m.Value.Label.WorldPos, pos) < SameDropDistance)
                    .Select(m => m.Key).ToList();
                foreach (var id in replaced)
                {
                    _remembered.Remove(id);
                    _alertedIds.Add(entity.Id); // already announced under its old id
                }
                _remembered[entity.Id] = new Remembered(label, facts);
            }

            var waiting = false;
            if (isUnique && isWatched && art.Length == 0)
            {
                if (!_waitingForArt.TryGetValue(entity.Id, out var since))
                    _waitingForArt[entity.Id] = since = Environment.TickCount64;
                waiting = Environment.TickCount64 - since < ArtWaitMs;
            }

            if (!waiting && ShouldAlert(entity.Id, rarity, isCurrency && !belowMinimum, isListed, isWatched, isWatched && !isUnique && minimum is not null))
            {
                if (isUnique && unique.Length == 0)
                    GameController.Log($"[itemoverlay] no unique name for {name}, art {art}");
                Notifier?.Log(PluginName, $"{(rarity == Rarity.Unique ? "Unique" : isListed ? "Watched item" : gem == GemKind.Uncut ? "Uncut gem" : gem == GemKind.Lineage ? "Lineage gem" : isCurrency ? "Currency" : "Valuable item")} drop: {name}{(stack > 1 ? $" x{stack}" : "")}{valueText}");
                if (Ground.AlertSound.Value)
                    Notifier?.TryBeep(rarity == Rarity.Unique ? 1046 : 784, 140, 800);
            }
        }

        AddRemembered(next, seen, player, watched, prices, minimum);
        _labels = next;
    }

    // Watched items that are no longer loaded. One that is still missing close by has been picked up or removed.
    private void AddRemembered(List<ItemLabel> next, HashSet<uint> seen, Entity player, string[] watched,
        PriceBook prices, double? minimum)
    {
        if (!Ground.RememberWatched.Value)
        {
            _remembered.Clear();
            return;
        }
        if (player.Pos is not { } playerPos) return;

        foreach (var (id, memory) in _remembered.ToList())
        {
            if (seen.Contains(id)) continue;
            var dist = Flat(memory.Label.WorldPos, playerPos);
            var (_, stillWatched, worth, _, best) = Judge(memory.Facts, watched, prices, minimum);
            if (dist < Ground.ForgetDistance.Value || !stillWatched)
            {
                _remembered.Remove(id);
                continue;
            }

            var distance = Ground.ShowDistance.Value ? $" ({dist:0})" : "";
            next.Add(memory.Label with
            {
                Name = Named(true, best, minimum) ? memory.Facts.Name : "",
                Details = $"{memory.Label.Details} (remembered){distance}",
                Pointed = Ground.LineToWatched.Value,
                Value = worth.Length > 0 && Ground.ShowValue.Value ? $" [{worth}]" : "",
                Worth = best,
            });
        }
    }

    // Whether an item is on the owner's list, whether it is watched, its value as text (empty when unknown), and whether
    // it is priced under the minimum, which silences the currency alert.
    // Listed items are always watched. With a minimum, priced items are watched by value alone, except that uniques
    // still need Watch all uniques. A unique without a price is watched like any unique, so it is not missed.
    private (bool Listed, bool Watched, string Value, bool BelowMinimum, double Best) Judge(ItemFacts item, string[] watched, PriceBook prices, double? minimum)
    {
        // Uniques that share art give several candidates, so their values are shown as a range.
        var value = prices.ValueOf(item.BaseName, item.Unique, item.IsUnique, item.Stack);
        var text = value is { } known ? prices.FormatRange(known) : "";
        var best = value?.Max ?? 0;

        var listed = watched.Any(w => item.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
        var enough = minimum is null || value is null || best >= minimum;
        var asUnique = item.IsUnique && enough
            && (Ground.WatchAllUniques.Value || (item.Unique.Length == 0 && watched.Length > 0));
        var byValue = !item.IsUnique && minimum is not null && value is not null && best >= minimum;
        return (listed, listed || asUnique || byValue, text, !enough, best);
    }

    // Whether the label carries the item's name.
    private bool Named(bool watched, double worth, double? minimum) => Ground.ShowName.Value
        || (Ground.AlwaysNameImportant.Value && (watched || worth >= (minimum ?? Settings.Style.SemiValuableFrom.Value)));

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));

    private void RenderGround()
    {
        var labels = _labels;
        if (labels.Count == 0) return;
        var screen = GameController.ScreenSize;
        var ratio = HudScale.Ratio(screen);
        var margin = new Vector2(160f, 60f) * ratio.Y;
        var playerPos = GameController.Player?.Pos;
        var from = playerPos is { } at ? GameController.WorldToScreen(at) : null;

        foreach (var label in labels)
        {
            if (ScreenPoint(label, playerPos, from, screen, margin) is not { } p) continue;

            if (label.Pointed && from is { } start)
                Graphics.DrawLine(start, p, 2f * ratio.Y, label.Color);

            // With names off and no value or other detail there is nothing to write; the line above is still drawn.
            var text = (label.Name + label.Details).TrimStart();
            var value = text.Length == 0 ? label.Value.TrimStart() : label.Value;
            if (text.Length + value.Length == 0) continue;

            using var scaled = Graphics.At(p);
            var textWidth = Graphics.MeasureText(text).X;
            var size = Graphics.MeasureText(text + value);
            var box = new RectangleF(p.X - size.X * 0.5f - 4f, p.Y - size.Y - 12f, size.X + 8f, size.Y + 4f);
            Graphics.DrawBox(box, Color.FromArgb(205, 18, 18, 22));
            Graphics.DrawFrame(box, label.IsImportant ? label.Color : Color.FromArgb(180, 90, 90, 95));
            Graphics.DrawText(text, new Vector2(box.X + 4f, box.Y + 2f), label.Color);
            if (value.Length == 0) continue;
            // The value takes the color of its worth; ordinary values keep the label's color.
            var valueColor = label.Worth >= Settings.Style.SemiValuableFrom.Value ? ColorsFor(label.Worth).Text : label.Color;
            Graphics.DrawText(value, new Vector2(box.X + 4f + textWidth, box.Y + 2f), valueColor);
        }
    }

    // Where to draw a label: on the item while it is on screen, otherwise (pointed ones only) at the screen edge.
    private Vector2? ScreenPoint(ItemLabel label, Vector3? playerPos, Vector2? from, Vector2 screen, Vector2 margin)
    {
        var target = label.WorldPos;
        var far = false;
        if (playerPos is { } player && Flat(player, target) is var dist && dist > DirectionReach)
        {
            target = Vector3.Lerp(player, target, DirectionReach / dist);
            far = true;
        }
        if (GameController.WorldToScreen(target) is not { } near) return null;

        var direct = far ? GameController.WorldToScreen(label.WorldPos) : near;
        if (direct is { } p && p.X >= 0 && p.Y >= 0 && p.X <= screen.X && p.Y <= screen.Y
            && (!far || from is not { } origin || Vector2.Dot(p - origin, near - origin) > 0))
            return p;

        if (!label.Pointed || from is not { } start) return null;
        var direction = near - start;
        if (direction.LengthSquared() < 1f) return null;

        // Follow the direction from the character to the edge of the screen.
        var low = margin;
        var high = Vector2.Max(margin, screen - margin);
        var reach = float.MaxValue;
        if (direction.X != 0) reach = MathF.Min(reach, ((direction.X > 0 ? high.X : low.X) - start.X) / direction.X);
        if (direction.Y != 0) reach = MathF.Min(reach, ((direction.Y > 0 ? high.Y : low.Y) - start.Y) / direction.Y);
        return Vector2.Clamp(start + direction * MathF.Max(0f, reach), low, high);
    }

    private bool Wanted(Rarity rarity, bool isCurrency, GemKind gem) => gem == GemKind.Uncut
        ? Ground.ShowUncutGems.Value
        : gem == GemKind.Lineage ? Ground.ShowLineageGems.Value
        : isCurrency
        ? Ground.ShowCurrency.Value
        : rarity switch
        {
            Rarity.Unique => Ground.ShowUnique.Value,
            Rarity.Rare => Ground.ShowRare.Value,
            Rarity.Magic => Ground.ShowMagic.Value,
            _ => Ground.ShowNormal.Value,
        };

    private bool ShouldAlert(uint entityId, Rarity rarity, bool isCurrency, bool isListed, bool isWatched, bool byValue)
    {
        var trigger = isListed || byValue ||
                      (isWatched && rarity == Rarity.Unique && Ground.AlertUnique.Value) ||
                      (isCurrency && Ground.AlertCurrency.Value);
        return trigger && _alertedIds.Add(entityId);
    }

    private static Color ColorFor(Rarity rarity, bool isCurrency, GemKind gem)
    {
        if (gem != GemKind.None) return Color.FromArgb(255, 120, 230, 120);
        if (rarity == Rarity.Unique) return Color.FromArgb(255, 255, 150, 50);
        if (isCurrency) return Color.FromArgb(255, 90, 235, 220);
        return rarity switch
        {
            Rarity.Rare => Color.FromArgb(255, 255, 225, 90),
            Rarity.Magic => Color.FromArgb(255, 120, 150, 255),
            _ => Color.FromArgb(255, 225, 225, 225),
        };
    }

    private static string ShortName(string path)
    {
        var slash = path.LastIndexOf('/');
        return slash >= 0 ? path[(slash + 1)..] : path;
    }
}
