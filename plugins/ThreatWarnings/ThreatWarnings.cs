using System.Drawing;
using System.Numerics;
using System.Text.RegularExpressions;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace ThreatWarnings;

public sealed class ThreatWarningsSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    [Menu("On-death effects")] [Section("Warnings")] public ToggleNode OnDeath { get; set; } = new(true);
    [Section("Warnings")] public ToggleNode Volatiles { get; set; } = new(true);
    [Section("Warnings")] public ToggleNode Beacons { get; set; } = new(true);
    [Menu("Other hazards", "Storms, meteors, vortexes, walls, siphons and mirages")]
    [Section("Warnings")] public ToggleNode Other { get; set; } = new(true);
    [Section("Range and Size")] public RangeNode<int> Range { get; set; } = new(90, 30, 150);
    [Menu("Circle size")] [Section("Range and Size")] public RangeNode<int> Radius { get; set; } = new(150, 50, 500);
    [Menu("Diagnostic log (temporary)", "New effect objects and rare monster modifiers, in data/ThreatWarnings.log")]
    [Section("Diagnostics")] public ToggleNode Log { get; set; } = new(true);
}

/// <summary>
/// Marks monsters whose modifiers are dangerous (above all on death) and hazard objects near the player.
/// Reads and draws only. Circle sizes are a fixed setting: the true size of an effect is not read.
/// </summary>
public sealed class ThreatWarningsPlugin : BaseSettingsPlugin<ThreatWarningsSettings>
{
    private enum Danger { OnDeath, Volatile, Beacon, Other }

    // Checked in order, against monster modifier ids and hazard object paths.
    private static readonly (Danger Danger, Regex Match)[] Rules =
    {
        (Danger.Volatile, Rule("Volatile")),
        (Danger.Beacon, Rule("Beacon")),
        (Danger.OnDeath, Rule("OnDeath|ExplodesOnDeath|CorpseExplo|ExplodeOnDeath")),
        (Danger.Other, Rule("LightningStorm|Firestorm|Meteor|Vortex|DrowningOrb|ManaSiphon|SiphonAura|LightningMirage|MagmaBarrier|Flamewall|CrystalMine|ShadeWalker")),
    };
    // Modifiers that name a death or a hazard but put the player in no danger.
    private static readonly Regex Harmless = Rule("Experience|DropSlots|FrenzyCharge|Charges|Text$|ReviveOnDeath|ConvertsOnDeath|TrapsMinesTotems|MirageOfBones");
    private static Regex Rule(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private sealed record Threat(Vector3 At, string Label, Danger Danger);
    private volatile Threat[] _threats = Array.Empty<Threat>();
    private readonly Dictionary<uint, (string Label, Danger Danger)[]> _mods = new(); // by monster, per area
    private readonly Dictionary<uint, (Vector3 At, long Until)> _corpses = new();
    private readonly HashSet<uint> _seenAlive = new();
    private readonly HashSet<string> _logged = new();
    private Task _writes = Task.CompletedTask;
    private long _nextScan;

    public override string PluginName => "Threat Warnings";

    public override void AreaChange(int areaChangeCount)
    {
        _threats = Array.Empty<Threat>();
        _mods.Clear();
        _corpses.Clear();
        _seenAlive.Clear();
        _logged.Clear();
    }

    public override void Tick()
    {
        var now = Environment.TickCount64;
        if (now < _nextScan) return;
        _nextScan = now + 100;
        if (GameController.Player is not { Pos: { } me }) { _threats = Array.Empty<Threat>(); return; }

        var range = Settings.Range.Value * TerrainData.WorldToGrid;
        var found = new List<Threat>();
        foreach (var entity in GameController.EntityList)
        {
            if (!entity.IsValid || entity.Kind is EntityKind.Player or EntityKind.WorldItem) continue;
            if (entity.GroundPos is not { } at || Vector2.Distance(new(at.X, at.Y), new(me.X, me.Y)) > range) continue;

            var monster = entity.Kind == EntityKind.Monster;
            if (monster && entity.GetComponent<Positioned>()?.IsHostile != true) continue;

            // Effect objects: only game-made monster effects, so that the player's own skills are not marked.
            var hazardPath = entity.Path.StartsWith("Metadata/Monsters/", StringComparison.Ordinal) ||
                             entity.Path.Contains("MonsterMods", StringComparison.Ordinal) ||
                             entity.Path.Contains("OnDeath", StringComparison.Ordinal);
            if (!monster) Record($"object\t{entity.Path}");
            if (hazardPath && Classify(entity.Path) is { } hazard)
            {
                Record($"hazard\t{entity.Path}");
                if (Wanted(hazard)) found.Add(new(at, Short(entity.Path), hazard));
                continue;
            }
            if (!monster) continue;

            if (entity.IsAlive)
            {
                _seenAlive.Add(entity.Id);
                foreach (var (label, danger) in ModsOf(entity))
                    if (Wanted(danger)) found.Add(new(at, label, danger));
            }
            // Keep warning where a monster with a death effect has just died.
            else if (_seenAlive.Remove(entity.Id) && ModsOf(entity).Any(m => m.Danger is Danger.OnDeath or Danger.Volatile))
                _corpses[entity.Id] = (at, now + 4000);
        }

        foreach (var (id, corpse) in _corpses)
        {
            if (now > corpse.Until) _corpses.Remove(id);
            else if (Settings.OnDeath.Value) found.Add(new(corpse.At, "DIED HERE", Danger.OnDeath));
        }
        _threats = found.ToArray();
    }

    private static Danger? Classify(string text)
    {
        foreach (var (danger, match) in Rules)
            if (match.IsMatch(text)) return danger;
        return null;
    }

    private (string Label, Danger Danger)[] ModsOf(Entity monster)
    {
        if (_mods.TryGetValue(monster.Id, out var known)) return known;
        var properties = monster.GetComponent<ObjectMagicProperties>();
        var mods = properties?.AllMods ?? Array.Empty<ItemMod>();
        if (properties is not null && properties.Rarity >= Rarity.Rare && mods.Count > 0)
            Record($"{properties.Rarity}\t{monster.Path}\t{string.Join(",", mods.Select(m => m.Id))}");

        var result = mods.Where(m => !Harmless.IsMatch(m.Id))
            .Select(m => (m.Id, Danger: Classify(m.Id)))
            .Where(m => m.Danger is not null)
            .Select(m => (Short(m.Id), m.Danger!.Value))
            .Distinct().ToArray();
        // Mods can be empty while a monster is still loading, so only a non-empty list is kept.
        if (mods.Count > 0) _mods[monster.Id] = result;
        return result;
    }

    private bool Wanted(Danger danger) => danger switch
    {
        Danger.OnDeath => Settings.OnDeath.Value,
        Danger.Volatile => Settings.Volatiles.Value,
        Danger.Beacon => Settings.Beacons.Value,
        _ => Settings.Other.Value,
    };

    // "Metadata/.../VolatileRocks@40" or "MonsterBurningGroundOnDeath1" to a few readable words.
    private static string Short(string id)
    {
        var name = id.Split('@')[0];
        name = name[(name.LastIndexOf('/') + 1)..];
        name = Regex.Replace(name, @"^(Player)?Monster(Mod)?|\d+$|_+$", "");
        return Regex.Replace(name, "(?<=[a-z])(?=[A-Z])|_", " ");
    }

    public override void Render()
    {
        var ui = GameController.IngameState;
        if (ui is null || ui.IsOpen(UiNames.WorldTravelMap) || ui.IsOpen(UiNames.PassiveTree) ||
            ui.IsOpen(UiNames.AtlasSkills)) return;

        var scale = HudScale.Ratio(GameController.ScreenSize).Y;
        // Several warnings at one place stack their labels.
        foreach (var place in _threats.GroupBy(t => t.At))
        {
            var line = 0;
            foreach (var threat in place)
            {
                var color = threat.Danger switch
                {
                    Danger.OnDeath => Color.FromArgb(255, 80, 60),
                    Danger.Volatile => Color.FromArgb(255, 150, 30),
                    Danger.Beacon => Color.FromArgb(90, 190, 255),
                    _ => Color.FromArgb(220, 110, 255),
                };
                Graphics.DrawCircleInWorld(threat.At, Settings.Radius.Value, color, GameController.WorldToScreen, 2 * scale);
                if (GameController.WorldToScreen(threat.At) is { } screen)
                    Graphics.DrawText(threat.Label, screen + new Vector2(0, line++ * 16 * scale), color);
            }
        }
    }

    // Temporary: each different line once per area, so that missing hazards and boss effects can be added.
    private void Record(string line)
    {
        if (!Settings.Log.Value || !_logged.Add(line)) return;
        var area = GameController.WorldArea?.Id ?? "?";
        var text = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{area}\t{line}{Environment.NewLine}";
        var path = Path.Combine(GameController.DataDirectory, "ThreatWarnings.log");
        var host = GameController;
        _writes = _writes.ContinueWith(_ =>
        {
            try { File.AppendAllText(path, text); }
            catch (Exception ex) { host.Log($"[threats] could not write {path}: {ex.Message}"); }
        }, TaskScheduler.Default);
    }

    public override void OnClose() => _writes.Wait(2000);
}
