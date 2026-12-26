using System.Drawing;
using System.Numerics;
using System.Text.RegularExpressions;
using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;
using Poe2Overlay.Core.Game;

namespace AreaMap;

// Expedition encounters: buried markers, relics, the detonator and placed explosives. They are told apart by their
// metadata paths, which are written to AreaMap.log when first seen so that they can be checked.
public sealed partial class AreaMapPlugin
{
    private readonly HashSet<uint> _expeditionLogged = new();

    private static Sort? ExpeditionSort(string path)
    {
        if (!path.Contains("Expedition", StringComparison.Ordinal)) return null;
        if (path.Contains("ExpeditionMarker", StringComparison.Ordinal)) return Sort.Marker;
        if (path.Contains("ExpeditionRelic", StringComparison.Ordinal)) return Sort.Relic;
        if (path.Contains("ExpeditionDetonator", StringComparison.Ordinal)) return Sort.Detonator;
        if (path.Contains("ExpeditionExplosive", StringComparison.Ordinal)) return Sort.Explosive;
        return null;
    }

    // What the map shows for an expedition object, and notes it in the log the first time.
    private string ExpeditionLabel(Entity entity, Sort sort)
    {
        var mods = sort == Sort.Relic
            ? entity.GetComponent<ObjectMagicProperties>()?.AllMods.Select(m => m.Id).ToArray() ?? Array.Empty<string>()
            : Array.Empty<string>();
        if (Settings.LogIconChanges.Value && _expeditionLogged.Add(entity.Id))
            Log($"expedition\t{entity.Path}\tmods={string.Join(',', mods)}\t" +
                $"components={string.Join(',', entity.Snapshot.Components.Keys)}");

        return sort switch
        {
            Sort.Marker => "Buried",
            Sort.Detonator => "Detonator",
            Sort.Relic => Settings.ShowRelicMods.Value && mods.Length > 0
                ? string.Join(", ", mods.Select(ModText).Distinct())
                : "Relic",
            _ => "",
        };
    }

    // "ExpeditionRelicUpsidePackSize1" -> "+ Pack Size", "ExpeditionRelicDownsideFirePenetration" -> "- Fire Penetration"
    private static string ModText(string id)
    {
        var sign = id.Contains("ExpeditionRelicUpside", StringComparison.Ordinal) ? "+ "
            : id.Contains("ExpeditionRelicDownside", StringComparison.Ordinal) ? "- " : "";
        var text = id.Replace("ExpeditionRelicUpside", "").Replace("ExpeditionRelicDownside", "").Replace("Expedition", "")
            .TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9', '_');
        return sign + WordStart.Replace(text, " ").Replace('_', ' ').Trim();
    }

    private static readonly Regex WordStart = new("(?<=[a-z])(?=[A-Z])");

    private static Color ExpeditionColor(Sort sort) => sort switch
    {
        Sort.Marker => Color.FromArgb(255, 205, 60),
        Sort.Relic => Color.FromArgb(235, 100, 255),
        Sort.Detonator => Color.FromArgb(255, 90, 90),
        _ => Color.FromArgb(255, 150, 40),
    };

    // Rings and names on the ground for the expedition objects nearby.
    private void DrawExpeditionInWorld(Vector2 me)
    {
        if (!Settings.ShowExpedition.Value || !Settings.ExpeditionInWorld.Value) return;
        foreach (var marker in _markers)
        {
            if (marker.Sort is not (Sort.Marker or Sort.Relic or Sort.Detonator) || !marker.InRange
                || Vector2.Distance(marker.Grid, me) > SeenRange) continue;
            var world = new Vector3(marker.Grid.X * TerrainData.WorldToGrid, marker.Grid.Y * TerrainData.WorldToGrid, marker.Height);
            if (GameController.WorldToScreen(world) is not { } p) continue;

            using var scaled = Graphics.At(p);
            var color = ExpeditionColor(marker.Sort);
            Graphics.DrawCircle(p, 8, color, 2);
            if (marker.Label.Length > 0) Graphics.DrawText(marker.Label, p + new Vector2(11, -8), color);
        }
    }
}
