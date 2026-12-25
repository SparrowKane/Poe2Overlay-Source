using System.Collections.Concurrent;
using System.Drawing;
using System.Numerics;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;
using ImGuiNET;
using Poe2Overlay.Core.Game;

namespace DropAlert;

public sealed class DropAlertSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    public ToggleNode ShowCurrency { get; set; } = new(true);
    [Menu("Show uncut gems", "Uncut skill, support and spirit gems")]
    public ToggleNode ShowUncutGems { get; set; } = new(true);
    [Menu("Show lineage gems", "Lineage support gems, known by their poe.ninja price")]
    public ToggleNode ShowLineageGems { get; set; } = new(true);
    public ToggleNode ShowUnique { get; set; } = new(true);
    public ToggleNode ShowRare { get; set; } = new(true);
    public ToggleNode ShowMagic { get; set; } = new(false);
    public ToggleNode ShowNormal { get; set; } = new(false);
    [Menu("Lines to watched items", "Draw a line from your character to each watched item")]
    public ToggleNode LineToWatched { get; set; } = new(true);
    [Menu("Watch all uniques", "Watch uniques (with a minimum value, those worth at least it). Off: they need to be listed")]
    public ToggleNode WatchAllUniques { get; set; } = new(true);
    [Menu("Watched items", "Any items, by name or part of a name, separated by commas, such as: Chaos Orb, Wooden Buckler")]
    public TextNode WatchedItems { get; set; } = new("");
    [Menu("Remember watched items", "Keep pointing to a watched item after you walk too far for the game to keep it loaded")]
    public ToggleNode RememberWatched { get; set; } = new(true);
    [Menu("Forget distance", "A remembered item that is missing when you are this close is dropped (world units)")]
    public RangeNode<int> ForgetDistance { get; set; } = new(500, 100, 2000);
    [Menu("Use poe.ninja prices", "Download prices from poe.ninja, at most hourly")]
    public ToggleNode UsePrices { get; set; } = new(true);
    [Menu("Show value", "Add each priced item's value to its label")]
    public ToggleNode ShowValue { get; set; } = new(true);
    [Menu("Minimum value", "Such as 1ex, 5c or 1d. Priced items at or above it are watched. Empty: no minimum")]
    public TextNode MinimumValue { get; set; } = new("");
    [Menu("League", "Leave empty for the current challenge league, or type one, such as Standard")]
    public TextNode League { get; set; } = new("");
    [Menu("Contact for poe.ninja", "Sent with each price request so poe.ninja can reach you")]
    public TextNode Contact { get; set; } = new("https://github.com/SparrowKane/Poe2Overlay-Source");
    [Menu("Show item drop level", "Append the base item's drop level (from RePoE) to each label")]
    public ToggleNode ShowDropLevel { get; set; } = new(false);
    [Menu("Show distance", "Append distance in world units to each label")]
    public ToggleNode ShowDistance { get; set; } = new(false);
    [Menu("Max distance", "Ignore ground items further away than this (world units)")]
    public RangeNode<int> MaxDistance { get; set; } = new(2000, 100, 6000);
    [Menu("Alert on unique drops", "Log and optionally beep when a unique world item appears")]
    public ToggleNode AlertUnique { get; set; } = new(true);
    [Menu("Alert on currency drops", "Log and optionally beep when a currency world item appears, unless priced below Minimum value")]
    public ToggleNode AlertCurrency { get; set; } = new(false);
    [Menu("Alert sound", "Play a beep via PluginNotifier when a drop alert triggers")]
    public ToggleNode AlertSound { get; set; } = new(true);
}

/// <summary>
/// Read only towards the game. Labels ground drops and alerts on them. Uniques are named from their art, so unidentified ones are named
/// too. Watched items (every unique, and anything the owner lists) get a line from the character, with the label held at
/// the screen edge while off screen.
/// </summary>
public sealed class DropAlertPlugin : BaseSettingsPlugin<DropAlertSettings>
{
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

    private sealed record ItemLabel(Vector3 WorldPos, string Text, Color Color, bool IsImportant, bool Pointed, string Value);

    private readonly ConcurrentDictionary<Entity, byte> _worldItems = new();
    private readonly HashSet<uint> _alertedIds = new();
    private readonly Dictionary<uint, long> _waitingForArt = new();
    private readonly Dictionary<uint, Remembered> _remembered = new();
    private PoeNinjaClient? _ninja;
    private volatile IReadOnlyList<ItemLabel> _labels = Array.Empty<ItemLabel>();

    public override string PluginName => "Drop alert";

    public override void OnClose() => _ninja?.Dispose();

    public override void DrawSettings()
    {
        base.DrawSettings();
        ImGui.Separator();
        if (!Settings.UsePrices.Value) return;
        ImGui.TextUnformatted(_ninja?.Status ?? "Prices start once the plugin is enabled.");
        var minimum = Settings.MinimumValue.Value;
        if (minimum.Trim().Length > 0 && _ninja is { } ninja && ninja.Prices.DivineInEx > 0 && !ninja.Prices.TryParse(minimum, out _))
            ImGui.TextUnformatted("Minimum value is not understood; use a number followed by ex, c, d or div.");
    }

    public override void EntityAdded(Entity entity)
    {
        if (entity.Kind == EntityKind.WorldItem)
            _worldItems[entity] = 0;
    }

    public override void EntityRemoved(Entity entity) => _worldItems.TryRemove(entity, out _);

    public override void AreaChange(int areaChangeCount)
    {
        _worldItems.Clear();
        _alertedIds.Clear();
        _waitingForArt.Clear();
        _remembered.Clear();
        _labels = Array.Empty<ItemLabel>();
    }

    public override void Tick()
    {
        var player = GameController.Player;
        if (player is null)
        {
            _labels = Array.Empty<ItemLabel>();
            return;
        }

        var maxDistance = (float)Settings.MaxDistance.Value;
        var next = new List<ItemLabel>();
        var watched = Settings.WatchedItems.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var seen = new HashSet<uint>();

        if (Settings.UsePrices.Value && _ninja is null && Storage is { } storage)
            _ninja = new PoeNinjaClient(storage, GameController.Log);
        if (Settings.UsePrices.Value) _ninja?.Use(Settings.League.Value, Settings.Contact.Value);
        var prices = Settings.UsePrices.Value ? _ninja?.Prices ?? PriceBook.Empty : PriceBook.Empty;
        var minimum = prices.TryParse(Settings.MinimumValue.Value, out var parsed) ? parsed : (double?)null;

        foreach (var entity in _worldItems.Keys)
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
            var (isListed, isWatched, worth, belowMinimum) = Judge(facts, watched, prices, minimum);
            var valueText = worth.Length > 0 && Settings.ShowValue.Value ? $" [{worth}]" : "";

            // Watched items are shown at any distance, whatever the rarity switches say.
            if (!isWatched && (dist > maxDistance || !Wanted(rarity, isCurrency, gem))) continue;

            var text = stack > 1 ? $"{name} x{stack}" : name;
            if (Settings.ShowDropLevel.Value && baseComp?.RePoEItem is { DropLevel: > 0 } info)
                text += $" (lvl {info.DropLevel})";

            var color = ColorFor(rarity, isCurrency, gem);
            var important = isWatched || rarity == Rarity.Unique || isCurrency || gem != GemKind.None;
            var label = new ItemLabel(pos, text, color, important, isWatched && Settings.LineToWatched.Value, valueText);
            next.Add(Settings.ShowDistance.Value ? label with { Text = $"{text} ({dist:0})" } : label);

            if (isWatched)
            {
                seen.Add(entity.Id);
                var replaced = _remembered
                    .Where(m => m.Key != entity.Id && m.Value.Label.Text == text
                        && !_worldItems.Keys.Any(e => e.Id == m.Key)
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
                    GameController.Log($"[dropalert] no unique name for {name}, art {art}");
                Notifier?.Log(PluginName, $"{(rarity == Rarity.Unique ? "Unique" : isListed ? "Watched item" : gem == GemKind.Uncut ? "Uncut gem" : gem == GemKind.Lineage ? "Lineage gem" : isCurrency ? "Currency" : "Valuable item")} drop: {name}{(stack > 1 ? $" x{stack}" : "")}{valueText}");
                if (Settings.AlertSound.Value)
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
        if (!Settings.RememberWatched.Value)
        {
            _remembered.Clear();
            return;
        }
        if (player.Pos is not { } playerPos) return;

        foreach (var (id, memory) in _remembered.ToList())
        {
            if (seen.Contains(id)) continue;
            var dist = Flat(memory.Label.WorldPos, playerPos);
            var (_, stillWatched, worth, _) = Judge(memory.Facts, watched, prices, minimum);
            if (dist < Settings.ForgetDistance.Value || !stillWatched)
            {
                _remembered.Remove(id);
                continue;
            }

            var distance = Settings.ShowDistance.Value ? $" ({dist:0})" : "";
            next.Add(memory.Label with
            {
                Text = $"{memory.Label.Text} (remembered){distance}",
                Pointed = Settings.LineToWatched.Value,
                Value = worth.Length > 0 && Settings.ShowValue.Value ? $" [{worth}]" : "",
            });
        }
    }

    // Whether an item is on the owner's list, whether it is watched, its value as text (empty when unknown), and whether
    // it is priced under the minimum, which silences the currency alert.
    // Listed items are always watched. With a minimum, priced items are watched by value alone, except that uniques
    // still need Watch all uniques. A unique without a price is watched like any unique, so it is not missed.
    private (bool Listed, bool Watched, string Value, bool BelowMinimum) Judge(ItemFacts item, string[] watched, PriceBook prices, double? minimum)
    {
        var found = new List<double>();
        if (item.IsUnique)
        {
            // Uniques that share art give several candidates, so their values are shown as a range.
            foreach (var candidate in item.Unique.Split(" / ", StringSplitOptions.RemoveEmptyEntries))
                if (prices.Uniques.TryGetValue(PriceBook.UniqueKey(candidate, item.BaseName), out var ex)) found.Add(ex);
        }
        else if (prices.Items.TryGetValue(item.BaseName, out var each))
            found.Add(each * Math.Max(1, item.Stack));

        var text = found.Count == 0 ? ""
            : found.Min() == found.Max() ? prices.Format(found[0])
            : $"{prices.Format(found.Min())}-{prices.Format(found.Max())}";

        var listed = watched.Any(w => item.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
        var enough = minimum is null || found.Count == 0 || found.Max() >= minimum;
        var asUnique = item.IsUnique && enough
            && (Settings.WatchAllUniques.Value || (item.Unique.Length == 0 && watched.Length > 0));
        var byValue = !item.IsUnique && minimum is not null && found.Count > 0 && found.Max() >= minimum;
        return (listed, listed || asUnique || byValue, text, !enough);
    }

    private static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));

    public override void Render()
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

            using var scaled = Graphics.At(p);
            var shown = label.Text + label.Value;
            var size = Graphics.MeasureText(shown);
            var box = new RectangleF(p.X - size.X * 0.5f - 4f, p.Y - size.Y - 12f, size.X + 8f, size.Y + 4f);
            Graphics.DrawBox(box, Color.FromArgb(205, 18, 18, 22));
            Graphics.DrawFrame(box, label.IsImportant ? label.Color : Color.FromArgb(180, 90, 90, 95));
            Graphics.DrawText(shown, new Vector2(box.X + 4f, box.Y + 2f), label.Color);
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
        ? Settings.ShowUncutGems.Value
        : gem == GemKind.Lineage ? Settings.ShowLineageGems.Value
        : isCurrency
        ? Settings.ShowCurrency.Value
        : rarity switch
        {
            Rarity.Unique => Settings.ShowUnique.Value,
            Rarity.Rare => Settings.ShowRare.Value,
            Rarity.Magic => Settings.ShowMagic.Value,
            _ => Settings.ShowNormal.Value,
        };

    private bool ShouldAlert(uint entityId, Rarity rarity, bool isCurrency, bool isListed, bool isWatched, bool byValue)
    {
        var trigger = isListed || byValue ||
                      (isWatched && rarity == Rarity.Unique && Settings.AlertUnique.Value) ||
                      (isCurrency && Settings.AlertCurrency.Value);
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
