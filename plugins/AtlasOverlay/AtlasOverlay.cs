using System.Drawing;
using System.Numerics;
using System.Text;
using GameOffsets.Objects.FilesStructures;
using GameOffsets.Objects.UiElement;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Game;

namespace AtlasOverlay;

public sealed class AtlasOverlaySettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    [Menu("Show map names", "The name of each map on the Atlas")]
    public ToggleNode ShowNames { get; set; } = new(true);
    [Menu("Highlight maps", "Map names or parts of names, separated by commas")]
    public TextNode Highlight { get; set; } = new("");
    [Menu("Lines to highlighted maps", "A line from the middle of the screen to each highlighted map")]
    public ToggleNode ShowLines { get; set; } = new(true);
    [Menu("Record Atlas nodes", "Writes the nodes and their raw state to a file, with the Atlas open")]
    public ButtonNode Record { get; set; } = new();
}

/// <summary>
/// Names the maps on the Atlas and points at chosen ones. Nodes are found by what they hold rather than by their place
/// in the window: a visible element under the world map whose world area row names a known area. Draws only.
/// </summary>
public sealed class AtlasOverlayPlugin : BaseSettingsPlugin<AtlasOverlaySettings>
{
    private const int ScanMs = 500;
    private const int MaxElements = 30000;
    private static readonly int RowAt = AtlasNodeOffsets.DataOffset + 0x2C0;    // AtlasNodeDataOffsets.WorldAreasRowPtr
    private static readonly int StatusAt = AtlasNodeOffsets.DataOffset + 0x2F7; // AtlasNodeDataOffsets.StatusBits

    // Where a node is inside its parent, so that dragging the Atlas only needs the parents read again.
    private sealed record Node(nint Element, nint Parent, Vector2 Offset, string Id, string Name);

    private volatile IReadOnlyList<Node> _nodes = Array.Empty<Node>();
    private readonly Dictionary<nint, (string Id, string Name)?> _rows = new();
    private volatile bool _record;
    private long _nextScan;

    public override string PluginName => "Atlas Overlay";

    public override bool Initialise()
    {
        Settings.Record.OnPressed += RequestRecord;
        return true;
    }

    public override void OnClose() => Settings.Record.OnPressed -= RequestRecord;

    private void RequestRecord() => _record = true;

    public override void AreaChange(int areaChangeCount)
    {
        _nodes = Array.Empty<Node>();
        _rows.Clear();
    }

    public override void Tick()
    {
        var now = Environment.TickCount64;
        if (now < _nextScan && !_record) return;
        _nextScan = now + ScanMs;

        var nodes = new List<Node>();
        if (GameController.IngameState is { } state && state.IsOpen(UiNames.WorldMap) && state.Get(UiNames.WorldMap) is { } map)
        {
            var queue = new Queue<(nint Element, nint Parent)>();
            queue.Enqueue((map.Address, 0));
            var parents = new Dictionary<nint, Vector2?>();
            for (var count = 0; queue.Count > 0 && count < MaxElements; count++)
            {
                var (element, parent) = queue.Dequeue();
                if (parent != 0 && AreaOf(GameController.Memory.ReadPointer(element + RowAt)) is { } area
                    && GameController.Ui.Read(element) is { IsVisible: true } info)
                {
                    if (!parents.TryGetValue(parent, out var at)) parents[parent] = at = PositionOf(parent);
                    if (at is { } origin) nodes.Add(new Node(element, parent, info.Rect.Center - origin, area.Id, area.Name));
                }
                foreach (var child in GameController.Ui.ReadChildren(element))
                    if (child != 0 && IsVisible(child)) queue.Enqueue((child, element));
            }
        }
        _nodes = nodes;

        if (!_record) return;
        _record = false;
        var report = new StringBuilder($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {nodes.Count} nodes\n");
        foreach (var node in nodes)
            report.Append($"{node.Name} ({node.Id}) status 0x{GameController.Memory.Read<byte>(node.Element + StatusAt):X2} at {node.Offset}\n");
        Storage?.WriteText("atlas-nodes.txt", report.ToString());
        GameController.Log($"[atlas] {nodes.Count} nodes recorded in {Storage?.RootDirectory}");
    }

    private Vector2? PositionOf(nint element) =>
        GameController.Ui.Read(element) is { } info ? new Vector2(info.Rect.X, info.Rect.Y) : null;

    private bool IsVisible(nint element) =>
        UiElementBaseFuncs.IsVisibleChecker(GameController.Memory.Read<UiElementBaseOffset>(element).Flags);

    // The area a row describes, or null when the pointer is not a world area row.
    private (string Id, string Name)? AreaOf(nint row)
    {
        if (row == 0) return null;
        if (_rows.TryGetValue(row, out var known)) return known;

        var data = GameController.Memory.Read<WorldAreaDatOffsets>(row);
        var id = data.IdPtr == 0 ? "" : GameController.Memory.ReadUtf16(data.IdPtr, 128);
        (string, string)? area = null;
        if (id.Length > 0)
        {
            var name = data.NamePtr == 0 ? "" : GameController.Memory.ReadUtf16(data.NamePtr, 128);
            if (RePoEData.TryGetWorldArea(id, out var listed)) area = (id, name.Length > 0 ? name : listed.Name);
            // Without the downloaded area list, only map areas are accepted.
            else if (RePoEData.WorldAreas.Count == 0 && id.StartsWith("Map", StringComparison.Ordinal) && name.Length > 0)
                area = (id, name);
        }
        return _rows[row] = area;
    }

    public override void Render()
    {
        var nodes = _nodes;
        if (nodes.Count == 0 || GameController.IngameState?.IsOpen(UiNames.WorldMap) != true) return;

        var wanted = Settings.Highlight.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var screen = GameController.ScreenSize;
        var parents = new Dictionary<nint, Vector2?>();
        var gold = Color.FromArgb(255, 255, 215, 0);

        foreach (var node in nodes)
        {
            if (!parents.TryGetValue(node.Parent, out var at)) parents[node.Parent] = at = PositionOf(node.Parent);
            if (at is not { } origin) continue;

            var centre = origin + node.Offset;
            var highlighted = wanted.Any(w => node.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
            if (highlighted && Settings.ShowLines.Value)
                Graphics.DrawLine(screen / 2f, centre, 2f * HudScale.Ratio(screen).Y, gold);

            if (centre.X < 0 || centre.Y < 0 || centre.X > screen.X || centre.Y > screen.Y) continue;
            if (!highlighted && !Settings.ShowNames.Value) continue;

            using var scaled = Graphics.At(centre);
            var size = Graphics.MeasureText(node.Name);
            var box = new RectangleF(centre.X - size.X / 2f - 3f, centre.Y + 14f, size.X + 6f, size.Y + 2f);
            Graphics.DrawBox(box, Color.FromArgb(200, 10, 10, 12));
            if (highlighted) Graphics.DrawFrame(box, gold);
            Graphics.DrawText(node.Name, new Vector2(box.X + 3f, box.Y + 1f), highlighted ? gold : Color.White);
        }
    }
}
