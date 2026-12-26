using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AreaMap;

/// <summary>
/// Places named in data/targets.json (Radar's format), found by the file names of the area's tiles and rooms, so they
/// are known across the whole map from the start. Entries that need entities are skipped.
/// </summary>
internal static class Targets
{
    private const float ClusterRange = 70; // grid cells; about three tiles

    public static (Vector2 Grid, string Name)[] Find(string file, string areaId, IReadOnlyDictionary<string, List<Vector2>> tiles,
        IReadOnlyList<(string Path, Vector2 Min, Vector2 Max)> rooms)
    {
        var found = new List<(Vector2, string)>();
        var options = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
        using var json = JsonDocument.Parse(File.ReadAllText(file), options);
        foreach (var area in json.RootElement.EnumerateObject())
        {
            if (!Like(area.Name).IsMatch(areaId)) continue;
            foreach (var target in area.Value.EnumerateArray())
            {
                if (Text(target, "TargetType") == "Entity") continue;
                var choices = new List<JsonElement> { target };
                if (target.TryGetProperty("Alternatives", out var more) && more.ValueKind == JsonValueKind.Array)
                    choices.AddRange(more.EnumerateArray());

                foreach (var choice in choices)
                {
                    var pattern = Text(choice, "Name");
                    if (pattern.Length == 0) continue;
                    var cells = Cells(choice, pattern, tiles, rooms);
                    if (cells.Count == 0) continue;

                    var expected = choice.TryGetProperty("ExpectedCount", out var n) && n.TryGetInt32(out var count) ? count : 1;
                    var name = Text(target, "DisplayName");
                    if (name.Length == 0) name = Text(target, "Name");
                    foreach (var place in Cluster(cells).OrderByDescending(c => c.Count).Take(Math.Max(1, expected)))
                        found.Add((place.Aggregate(Vector2.Zero, (sum, p) => sum + p) / place.Count, name));
                    break;
                }
            }
        }
        return found.ToArray();
    }

    // The tiles with a matching file. An entry that lists rooms takes only the tiles inside a matching room, and with
    // the name "*" the middle of each such room.
    private static List<Vector2> Cells(JsonElement choice, string pattern, IReadOnlyDictionary<string, List<Vector2>> tiles,
        IReadOnlyList<(string Path, Vector2 Min, Vector2 Max)> rooms)
    {
        var match = Like(pattern);
        bool Matches(Regex regex, string path) =>
            regex.IsMatch(path) || regex.IsMatch(Path.GetFileNameWithoutExtension(path));
        var cells = tiles.Where(t => Matches(match, t.Key)).SelectMany(t => t.Value);
        if (!choice.TryGetProperty("Rooms", out var names) || names.ValueKind != JsonValueKind.Array) return cells.ToList();

        var wanted = names.EnumerateArray().Where(n => n.ValueKind == JsonValueKind.String).Select(n => Like(n.GetString() ?? "")).ToList();
        var inside = rooms.Where(r => wanted.Any(w => Matches(w, r.Path))).ToList();
        if (pattern == "*") return inside.Select(r => (r.Min + r.Max) / 2).ToList();
        return cells.Where(c => inside.Any(r => c.X >= r.Min.X && c.X <= r.Max.X && c.Y >= r.Min.Y && c.Y <= r.Max.Y)).ToList();
    }

    private static List<List<Vector2>> Cluster(List<Vector2> cells)
    {
        var clusters = new List<List<Vector2>>();
        foreach (var cell in cells)
        {
            var near = clusters.FirstOrDefault(c => c.Any(p => Vector2.Distance(p, cell) <= ClusterRange));
            if (near is null) clusters.Add(new() { cell });
            else near.Add(cell);
        }
        return clusters;
    }

    private static string Text(JsonElement e, string property) =>
        e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static Regex Like(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase);
}
