using System.Numerics;
using Poe2Overlay.Core.Game;

namespace AreaMap;

// The orange line for the main quest: the quest tracker says which quest and objective are showing, and the tables below
// say where that leads. Only Act 1 so far. Where the way is not known, nothing is drawn. Reads only.
public sealed partial class AreaMapPlugin
{
    private const int ElementIdOffset = 0x98;    // from a recording of the tracker
    private const int ElementTextOffset = 0x358; // the same recording
    private const int QuestScanMs = 1000;
    private const string Obelisk = "Obelisk of Rust"; // by its map icon, or its room until then

    private nint _trackerRoot;
    private long _nextQuestScan;
    private List<(string Name, List<string> Objectives)> _quests = new();
    private Vector2? _questGoal;
    private string _questState = "";

    // Areas of Act 1 that lead to each other, without waypoints.
    private static readonly (string From, string To)[] Links =
    {
        ("G1_1", "G1_town"), ("G1_town", "G1_2"), ("G1_2", "G1_3"), ("G1_2", "G1_4"), ("G1_4", "G1_5"),
        ("G1_4", "G1_6"), ("G1_6", "G1_7"), ("G1_7", "G1_8"), ("G1_7", "G1_9"), ("G1_7", "G1_11"),
        ("G1_11", "G1_12"), ("G1_11", "G1_13_1"), ("G1_13_1", "G1_13_2"), ("G1_13_2", "G1_14"), ("G1_14", "G1_15"),
    };

    // The names used by exits and by data/targets.json.
    private static readonly Dictionary<string, string> AreaNames = new()
    {
        ["G1_1"] = "The Riverbank", ["G1_town"] = "Clearfell Encampment", ["G1_2"] = "Clearfell", ["G1_3"] = "Mud Burrow",
        ["G1_4"] = "The Grelwood", ["G1_5"] = "The Red Vale", ["G1_6"] = "The Grim Tangle",
        ["G1_7"] = "Cemetery of the Eternals", ["G1_8"] = "Mausoleum of the Praetor", ["G1_9"] = "Tomb of the Consort",
        ["G1_11"] = "Hunting Grounds", ["G1_12"] = "Freythorn", ["G1_13_1"] = "Ogham Farmlands",
        ["G1_13_2"] = "Ogham Village", ["G1_14"] = "The Manor Ramparts", ["G1_15"] = "Ogham Manor",
    };

    // Where a main quest objective leads: an area, and the named place inside it when known. The wording comes from the
    // owner's tracker and pathofexile2.th.gl's quest list. Rules are tried in order.
    private static (string Area, string? Place)? QuestGoal(string quest, IReadOnlyList<string> objectives)
    {
        if (quest is not ("Mercy for the Miller" or "Reaching Clearfell" or "Secrets in the Dark" or "The Mysterious Shade"
            or "Sorrow Among Stones" or "The Trail of Corruption" or "The Mad Wolf of Ogham")) return null;

        bool Says(params string[] texts) =>
            objectives.Any(o => texts.Any(t => o.Contains(t, StringComparison.OrdinalIgnoreCase)));
        (string, string?) Town() => ("G1_town", null);

        if (Says("impassable")) return null;

        // "Travel to <area>": the tracker shows this whenever the next step is somewhere else.
        foreach (var objective in objectives)
        {
            if (!objective.StartsWith("Travel to ", StringComparison.OrdinalIgnoreCase)) continue;
            // Longest first, so that "Clearfell Encampment" is not taken for "Clearfell".
            foreach (var (id, name) in AreaNames.OrderByDescending(a => a.Value.Length))
                if (objective.Contains(name.StartsWith("The ") ? name[4..] : name, StringComparison.OrdinalIgnoreCase))
                    return (id, null);
        }

        switch (quest)
        {
            case "Mercy for the Miller" or "Reaching Clearfell":
                return Town();
            case "Secrets in the Dark":
                if (Says("Renly", "Clearfell")) return Town();
                if (Says("Spike", "Tree of Souls", "about the entity", "what you have just witnessed")) return ("G1_4", null);
                if (Says("Rust King")) return ("G1_5", null);
                if (Says("Obelisk", "Rune of Power", "Runes of Power", "Red Vale")) return ("G1_5", Obelisk);
                return Says("Grelwood") ? ("G1_4", null) : null;
            case "The Mysterious Shade":
                if (Says("Bring Count", "revival")) return Town();
                if (Says("Summon Una", "Speak to Una", "Find the Grim Tangle")) return ("G1_6", null);
                return Says("Grim Tangle", "Graveyard", "Cemetery", "grave", "Ring") ? ("G1_7", null) : null;
            case "Sorrow Among Stones":
                var tomb = Says("Asinia", "Tomb of the Consort");
                var mausoleum = Says("Draven", "Mausoleum");
                if (Says("Asinia") || tomb && !mausoleum) return ("G1_9", "Asinia");
                if (mausoleum && !tomb) return ("G1_8", "Draven");
                return ("G1_7", null);
            case "The Trail of Corruption":
                return Says("Clearfell") ? Town() : ("G1_13_2", "Executioner's Block");
            default:
                return Says("Clearfell", "Return to Town", "Travel East") ? Town() : ("G1_15", "Throne of the Wolf");
        }
    }

    // The area to walk to next on the shortest way, or null.
    private static string? NextArea(string from, string to)
    {
        var queue = new Queue<string>();
        var towards = new Dictionary<string, string> { [to] = to };
        queue.Enqueue(to);
        while (queue.Count > 0)
        {
            var area = queue.Dequeue();
            foreach (var (a, b) in Links)
            {
                var next = a == area ? b : b == area ? a : null;
                if (next is null || !towards.TryAdd(next, area)) continue;
                queue.Enqueue(next);
            }
        }
        return towards.GetValueOrDefault(from);
    }

    private void UpdateQuestRoute()
    {
        var now = Environment.TickCount64;
        if (now < _nextQuestScan) return;
        _nextQuestScan = now + QuestScanMs;
        _questGoal = null;
        var area = GameController.WorldArea?.Id;
        if (!Settings.MainQuestRoute.Value || area is null || !area.StartsWith("G1_", StringComparison.Ordinal) ||
            GameController.Player is not { Pos: { } pos }) return;

        ReadTracker();
        var me = TerrainData.ToGrid(pos);
        foreach (var (name, objectives) in _quests)
        {
            if (QuestGoal(name, objectives) is not { } goal) continue;
            string? place = goal.Place;
            if (area != goal.Area)
            {
                if (NextArea(area, goal.Area) is not { } next) continue;
                place = AreaNames.GetValueOrDefault(next);
            }
            if (place is null) continue;
            var found = place == Obelisk
                ? ObeliskToVisit(me, objectives.Any(o => o.StartsWith("Collect", StringComparison.OrdinalIgnoreCase)))
                : PlaceNamed(place, me);
            if (found is not { } at) continue;

            _questGoal = at;
            var state = $"{area}\t{name}\t{string.Join(" / ", objectives)}\tto {place}";
            if (state != _questState && Settings.LogIconChanges.Value) Log($"quest\t{state}");
            _questState = state;
            return;
        }
    }

    // Obelisk rooms (named "Rust" in data/targets.json) that turned out to hold none.
    private readonly HashSet<Vector2> _emptyRooms = new();

    // The nearest unfinished obelisk, seen or still only known by its room. When a rune is left to collect and there is
    // no unfinished one, the nearest finished one.
    private Vector2? ObeliskToVisit(Vector2 me, bool collecting)
    {
        var places = _obelisks.Values.Where(o => !o.Done).Select(o => o.Grid).ToList();
        foreach (var (room, name) in _targets)
        {
            if (name != "Rust" || _emptyRooms.Contains(room) || _obelisks.Values.Any(o => Vector2.Distance(o.Grid, room) < 70)) continue;
            // Close enough that an obelisk there would have been loaded.
            if (Vector2.Distance(me, room) < 40) _emptyRooms.Add(room);
            else places.Add(room);
        }
        if (places.Count == 0 && collecting) places = _obelisks.Values.Select(o => o.Grid).ToList();
        return places.Count == 0 ? null : places.MinBy(p => Vector2.DistanceSquared(p, me));
    }

    // The nearest named place or exit with this name.
    private Vector2? PlaceNamed(string name, Vector2 me)
    {
        bool Matches(string other) => other.Equals(name, StringComparison.OrdinalIgnoreCase)
            || other.EndsWith("/ " + name, StringComparison.OrdinalIgnoreCase);
        var places = _targets.Where(t => Matches(t.Name)).Select(t => t.Grid)
            .Concat(_known.Where(k => k.Value.Sort == Sort.Exit && _destinations.TryGetValue(k.Key, out var to)
                && to.Name is not null && Matches(to.Name)).Select(k => k.Value.Grid))
            .ToList();
        return places.Count == 0 ? null : places.MinBy(p => Vector2.DistanceSquared(p, me));
    }

    private string ElementId(nint element) => GameController.Memory.ReadStdWString(element + ElementIdOffset, 64);

    // The quests showing in the tracker, in its order. Kept as they were while the tracker is hidden.
    private void ReadTracker()
    {
        if (GameController.IngameState is not { GameUiAddress: not 0 } state) return;
        if (_trackerRoot == 0 || ElementId(_trackerRoot) != "quests_display_pages_root")
            _trackerRoot = FindTracker(state.GameUiAddress);
        if (_trackerRoot == 0 || GameController.Ui.Read(_trackerRoot) is not { IsVisible: true }) return;

        var quests = new List<(string Name, List<string> Objectives)>();
        void Visit(nint element, int depth)
        {
            if (depth > 8 || GameController.Ui.Read(element) is not { IsVisible: true }) return;
            var id = ElementId(element);
            if (id is "title_label" or "quest_info")
            {
                var text = GameController.Memory.ReadStdWString(element + ElementTextOffset, 300).Trim();
                if (text.Length == 0) return;
                if (id == "title_label") quests.Add((text, new List<string>()));
                else if (quests.Count > 0) quests[^1].Objectives.Add(text);
                return;
            }
            foreach (var child in GameController.Ui.ReadChildren(element))
                if (child != 0) Visit(child, depth + 1);
        }

        Visit(_trackerRoot, 0);
        _quests = quests;
    }

    private nint FindTracker(nint root)
    {
        var queue = new Queue<(nint Address, int Depth)>();
        queue.Enqueue((root, 0));
        while (queue.Count > 0)
        {
            var (address, depth) = queue.Dequeue();
            if (ElementId(address) == "quests_display_pages_root") return address;
            if (depth >= 4 || GameController.Ui.Read(address) is not { IsVisible: true }) continue;
            foreach (var child in GameController.Ui.ReadChildren(address))
                if (child != 0) queue.Enqueue((child, depth + 1));
        }
        return 0;
    }
}
