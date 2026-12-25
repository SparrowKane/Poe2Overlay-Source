using System.Drawing;
using System.Text.Json;
using ImGuiNET;
using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Pricing;

namespace ItemOverlay;

/// <summary>
/// Read only towards the game. The one plugin for what is drawn on or about items: ground drop labels and alerts
/// (GroundDrops.cs), price boxes, value panels and the hover popup (ItemPanels.cs) and stars on perfect rolls
/// (PerfectRolls.cs). New item displays, such as reward windows, belong here and use the same value style.
/// </summary>
public sealed partial class ItemOverlayPlugin : BaseSettingsPlugin<ItemOverlaySettings>
{
    private PriceBook _book = PriceBook.Empty;

    public override string PluginName => "Item Overlay";

    public override void OnLoad()
    {
        if (!File.Exists(SettingsPath)) ImportOldSettings();
        ImportLootHighlighter();
        Settings.Windows.Record.OnPressed += () => _recordRequested = true;
    }

    public override void Tick()
    {
        var prices = PriceService.Shared;
        if (Settings.UsePrices.Value) prices?.Use();
        _book = Settings.UsePrices.Value ? prices?.Prices ?? PriceBook.Empty : PriceBook.Empty;
        TickGround();
        TickPanels();
        if (_recordRequested) RecordWindowItems();
    }

    public override void Render()
    {
        RenderGround();
        RenderPanels();
    }

    public override void AreaChange(int areaChangeCount)
    {
        ClearGround();
        ClearPanels();
    }

    public override void DrawSettings()
    {
        base.DrawSettings();
        ImGui.Separator();
        ImGui.TextUnformatted(_panelStatus);
        if (!Settings.UsePrices.Value || PriceService.Shared is not { } service) return;
        ImGui.TextUnformatted(service.Status);
        var book = service.Prices;
        if (book.DivineInEx <= 0) return;
        foreach (var (label, text) in new[]
        {
            ("Ground drops: Minimum value", Settings.Ground.MinimumValue.Value),
            ("Lowest value with a box", Settings.Style.MinimumBoxValue.Value),
        })
            if (text.Trim().Length > 0 && !book.TryParse(text, out _))
                ImGui.TextUnformatted($"{label} is not understood; use a number followed by ex, c, d or div.");
    }

    // Text and background for a value, the same wherever a value is drawn.
    private (Color Text, Color Background) ColorsFor(double ex)
    {
        var style = Settings.Style;
        if (ex >= style.ExtraValuableFrom.Value) return (style.ExtraValuableColor.Value, style.ExtraValuableBackground.Value);
        var text = ex >= style.ValuableFrom.Value ? style.ValuableColor.Value
            : ex >= style.SemiValuableFrom.Value ? style.SemiValuableColor.Value
            : style.TextColor.Value;
        return (text, style.BackgroundColor.Value);
    }

    // Takes over the settings of Drop alert and Perfect rolls, which this plugin replaces.
    private void ImportOldSettings()
    {
        var folder = Path.GetDirectoryName(SettingsPath)!;
        using var drops = ReadOld(Path.Combine(folder, "Drop alert.json"));
        using var rolls = ReadOld(Path.Combine(folder, "Perfect rolls.json"));
        if (drops is null && rolls is null) return;

        Copy(drops, Settings.Ground);
        Copy(rolls, Settings.PerfectRolls);
        if (drops?.RootElement.TryGetProperty("UsePrices", out var use) == true) Settings.UsePrices.ReadJson(use);

        var dropsOn = WasEnabled(drops);
        var rollsOn = WasEnabled(rolls);
        Settings.Enable.Value = dropsOn || rollsOn;
        Settings.Ground.Show.Value = dropsOn;
        Settings.PerfectRolls.Show.Value = rollsOn;
    }

    // Takes over from Loot Highlighter. Where Item Overlay was already labelling drops, its choices stay, and only
    // label details still at their default are taken. The old file is renamed, so this happens once.
    private void ImportLootHighlighter()
    {
        var path = Path.Combine(Path.GetDirectoryName(SettingsPath)!, "Loot Highlighter.json");
        if (!File.Exists(path)) return;
        using var old = ReadOld(path);
        if (old is null) return;

        var ground = Settings.Ground;
        var takeAll = WasEnabled(old) && !(Settings.Enable.Value && ground.Show.Value);
        var defaults = new GroundSettings();
        foreach (var property in SettingsStore.Properties(typeof(GroundSettings)))
        {
            if (property.GetValue(ground) is not ISettingNode node || !old.RootElement.TryGetProperty(property.Name, out var value)) continue;
            var detail = property.Name is nameof(GroundSettings.MaxDistance) or nameof(GroundSettings.ShowDropLevel)
                or nameof(GroundSettings.ShowDistance);
            var unchanged = Equals(node.ToJsonValue(), ((ISettingNode)property.GetValue(defaults)!).ToJsonValue());
            if (takeAll || detail && unchanged) node.ReadJson(value);
        }
        if (takeAll)
        {
            Settings.Enable.Value = true;
            ground.Show.Value = true;
        }

        SaveSettings();
        if (!SettingsStore.Flush(2000)) return;
        try { File.Move(path, path + ".imported", overwrite: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GameController.Log($"[itemoverlay] could not rename {Path.GetFileName(path)}: {ex.Message}");
        }
    }

    private JsonDocument? ReadOld(string path)
    {
        try { return File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)) : null; }
        catch (Exception ex)
        {
            GameController.Log($"[itemoverlay] could not read {Path.GetFileName(path)}: {ex.Message}");
            return null;
        }
    }

    private static bool WasEnabled(JsonDocument? old) =>
        old?.RootElement.TryGetProperty("Enable", out var enable) == true && enable.ValueKind == JsonValueKind.True;

    // Settings keep their names, so each one is taken from the old file by name.
    private static void Copy(JsonDocument? old, object section)
    {
        if (old is null) return;
        foreach (var property in SettingsStore.Properties(section.GetType()))
            if (property.GetValue(section) is ISettingNode node && old.RootElement.TryGetProperty(property.Name, out var value))
                node.ReadJson(value);
    }
}
