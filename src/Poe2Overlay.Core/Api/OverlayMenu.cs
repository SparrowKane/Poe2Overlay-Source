using System.Drawing;
using System.Numerics;
using System.Reflection;
using ImGuiNET;
using Poe2Overlay.Core.Plugins;
using Poe2Overlay.Core.Pricing;

namespace Poe2Overlay.Core.Api;

public sealed class CoreSettings
{
    [Menu("Menu key", "Shows or hides this window. While it is open you can click it; otherwise the overlay is click-through.")]
    [Section("General")] public HotkeyNode MenuKey { get; set; } = new(Keys.Insert);

    [Menu("Overlay FPS limit", "How often the overlay is redrawn. Lower it if the game lags. Ignored with --gdi.")]
    [Section("General")] public RangeNode<int> OverlayFps { get; set; } = new(120, 30, 240);

    [Menu("Keep GUI visible unfocused", "Keep this settings window visible even when the game is not in focus.")]
    [Section("Window and Visibility")] public ToggleNode KeepGuiOnTop { get; set; } = new(false);

    [Menu("Keep plugins visible unfocused", "Keep plugin overlays and on-screen drawings visible even when the game is not in focus.")]
    [Section("Window and Visibility")] public ToggleNode KeepPluginsOnTop { get; set; } = new(false);

    [Menu("Auto-reload plugins", "Watch the plugins/ folder and automatically reload plugins when a DLL changes.")]
    [Section("General")] public ToggleNode AutoReloadPlugins { get; set; } = new(false);

    [Menu("Close when the game closes", "Also applies when the game crashes. When off, the program stays open until you close its console window.")]
    [Section("General")] public ToggleNode CloseWithGame { get; set; } = new(true);

    [Menu("Scale panels with the game window", "Panels keep the same share of the window as at the reference size.")]
    [Section("Scaling")] public ToggleNode ScalePanels { get; set; } = new(true);

    [Menu("Scale this window with the game window", "Resizes this window and its text along with the game window.")]
    [Section("Scaling")] public ToggleNode ScaleMenu { get; set; } = new(true);

    [Menu("Reference width", "Window width your panel settings were made for. 0 takes the monitor's width.")]
    [Section("Scaling")] public RangeNode<int> ReferenceWidth { get; set; } = new(0, 0, 7680);

    [Menu("Reference height", "Window height your panel settings were made for. 0 takes the monitor's height.")]
    [Section("Scaling")] public RangeNode<int> ReferenceHeight { get; set; } = new(0, 0, 4320);

    [Menu("League", "The league that prices and other league data are taken from, for every plugin")]
    [Section("League and Prices")] public ListNode League { get; set; } = new(PriceService.CurrentLeague);

    [Menu("Contact for poe.ninja", "Sent with each price request so poe.ninja can reach you")]
    [Section("League and Prices")] public TextNode PriceContact { get; set; } = new(PriceService.DefaultContact);

    public bool PriceSettingsImported { get; set; }

    // Remembered window state. Plain properties are saved but not drawn in the menu.
    public string SelectedTab { get; set; } = ""; // plugin name, or empty for the Settings tab
    public float WindowX { get; set; } = 60;
    public float WindowY { get; set; } = 60;
    public float WindowWidth { get; set; } = 720;
    public float WindowHeight { get; set; } = 520;
}

/// <summary>Thread-safe ring buffer of recent log lines for display in the overlay Diagnostics tab.</summary>
public sealed class LogBuffer
{
    private readonly string[] _entries;
    private readonly object _gate = new();
    private int _next;
    private int _count;

    public LogBuffer(int capacity = 200)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new string[capacity];
    }

    public void Add(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_gate)
        {
            _entries[_next] = line;
            _next = (_next + 1) % _entries.Length;
            if (_count < _entries.Length) _count++;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            Array.Clear(_entries, 0, _entries.Length);
            _next = 0;
            _count = 0;
        }
    }

    public string[] Snapshot()
    {
        lock (_gate)
        {
            var result = new string[_count];
            var start = (_next - _count + _entries.Length) % _entries.Length;
            for (var i = 0; i < _count; i++)
                result[i] = _entries[(start + i) % _entries.Length];
            return result;
        }
    }
}

/// <summary>Optional diagnostics hooks surfaced in <see cref="OverlayMenu"/>'s Diagnostics tab.</summary>
public sealed class OverlayDiagnosticsContext
{
    public LogBuffer? Logs { get; init; }
    public Func<string>? StatusText { get; init; }
    public Action? ReloadOffsets { get; init; }
    public Action? ReloadPlugins { get; init; }
    public Func<string>? CoreTimings { get; init; }
    public Action? ResetCoreTimings { get; init; }
}

/// <summary>Draws one ImGui window with a section per plugin that implements <see cref="ISettingsPlugin"/>.</summary>
public sealed class OverlayMenu
{
    private const string DiagnosticsTabId = "__diagnostics__";

    private readonly Func<IReadOnlyList<IPlugin>> _plugins;
    private readonly PluginLoader? _pluginLoader;
    private readonly OverlayDiagnosticsContext? _diagnostics;
    private readonly string _corePath;
    private readonly Action<string> _log;
    private readonly CoreSettings _core;
    private readonly Dictionary<string, string> _lastSettingsErrors = new(StringComparer.Ordinal);
    private string _pluginFilter = "";
    private string _logFilter = "";
    private bool _open;

    public OverlayMenu(Func<IReadOnlyList<IPlugin>> plugins, string dataDirectory, Action<string> log)
        : this(plugins, dataDirectory, log, pluginLoader: null, diagnostics: null)
    {
    }

    public OverlayMenu(Func<IReadOnlyList<IPlugin>> plugins, string dataDirectory, Action<string> log, PluginLoader? pluginLoader)
        : this(plugins, dataDirectory, log, pluginLoader, diagnostics: null)
    {
    }

    public OverlayMenu(
        Func<IReadOnlyList<IPlugin>> plugins,
        string dataDirectory,
        Action<string> log,
        PluginLoader? pluginLoader,
        OverlayDiagnosticsContext? diagnostics)
    {
        _plugins = plugins;
        _pluginLoader = pluginLoader;
        _diagnostics = diagnostics;
        _log = log;
        _corePath = Path.Combine(dataDirectory, "settings", "Core.json");
        _core = SettingsStore.Load<CoreSettings>(_corePath, log);
        if (!_core.PriceSettingsImported) ImportPriceSettings(Path.Combine(dataDirectory, "settings", "Drop alert.json"));
        _prices = PriceService.Start(dataDirectory, log);
        _prices.Configure(_core.League.Value, _core.PriceContact.Value);
    }

    private readonly PriceService _prices;

    // The league and contact were Drop alert's settings before they applied to every plugin.
    private void ImportPriceSettings(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("League", out var league) && league.GetString() is { Length: > 0 } name)
                    _core.League.Value = name.Trim();
                if (doc.RootElement.TryGetProperty("Contact", out var contact) && contact.GetString() is { Length: > 0 } text)
                    _core.PriceContact.Value = text;
            }
            _core.PriceSettingsImported = true;
        }
        catch (Exception ex) { _log($"[menu] could not bring over the league setting: {ex.Message}"); }
    }

    // Fills the drop-down, keeping a saved league that is not (or not yet) in the list.
    private void UpdateLeagueChoices()
    {
        _prices.WantLeagues();
        var choices = new List<string> { PriceService.CurrentLeague };
        choices.AddRange(_prices.Leagues);
        var chosen = _core.League.Value;
        if (chosen.Length > 0)
        {
            var match = choices.FirstOrDefault(c => c.Equals(chosen, StringComparison.OrdinalIgnoreCase));
            if (match is null) choices.Add(chosen);
            else _core.League.Value = match;
        }
        _core.League.Values = choices;
    }

    public bool IsOpen => _open;

    /// <summary>The saved overlay frame-rate limit; the Host applies it, also while the menu is closed.</summary>
    public int OverlayFps => _core.OverlayFps.Value;

    /// <summary>Called by the Host before plugins draw. A reference size of 0 is filled in from the game's monitor.</summary>
    public void ApplyPanelScale((int Width, int Height)? monitor, System.Numerics.Vector2 window)
    {
        HudScale.NewFrame(window);
        if (monitor is { } size)
        {
            if (_core.ReferenceWidth.Value <= 0) _core.ReferenceWidth.Value = size.Width;
            if (_core.ReferenceHeight.Value <= 0) _core.ReferenceHeight.Value = size.Height;
        }
        HudScale.Enabled = _core.ScalePanels.Value;
        HudScale.MenuEnabled = _core.ScaleMenu.Value;
        HudScale.Reference = new System.Numerics.Vector2(_core.ReferenceWidth.Value, _core.ReferenceHeight.Value);
    }

    public bool KeepGuiOnTop => _core.KeepGuiOnTop.Value;
    public bool KeepPluginsOnTop => _core.KeepPluginsOnTop.Value;
    public bool AutoReloadPlugins => _core.AutoReloadPlugins.Value;
    public bool CloseWithGame => _core.CloseWithGame.Value;

    /// <summary>Handles the menu toggle hotkey when the UI itself is not being drawn.</summary>
    public void PollHotkey()
    {
        if (_core.MenuKey.PressedOnce())
        {
            _open = !_open;
            if (!_open) SaveAll();
        }
    }

    private const float MinMenuScale = 0.5f; // smaller text cannot be read
    private float _menuScale = 1f;
    private Vector2 _menuRatio, _menuPosition, _menuSize;

    /// <summary>Call once per frame from the overlay's UI thread, after the plugins have drawn.</summary>
    public void Draw()
    {
        PollHotkey();
        if (!_open) return;

        var ratio = _core.ScaleMenu.Value ? HudScale.WindowRatio(ImGui.GetIO().DisplaySize) : Vector2.One;
        _menuScale = Math.Max(MinMenuScale, ratio.Y);

        using var scope = ImGuiScale.Push(_menuScale);
        DrawWindow(ratio);
    }

    private void DrawWindow(Vector2 ratio)
    {
        // Saved values are in reference pixels. They are applied at start-up and when the scale changes; in between
        // the user moves and resizes the window freely.
        var apply = ratio != _menuRatio;
        _menuRatio = ratio;
        if (apply)
        {
            ImGui.SetNextWindowPos(new Vector2(_core.WindowX, _core.WindowY) * ratio);
            ImGui.SetNextWindowSize(new Vector2(_core.WindowWidth, _core.WindowHeight) * _menuScale);
        }
        var open = true;
        if (ImGui.Begin("Poe2Overlay", ref open))
        {
            var position = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();
            // Only what the user changed is saved, so that rounding cannot creep in with each rescale.
            if (!apply && position != _menuPosition) (_core.WindowX, _core.WindowY) = (position.X / ratio.X, position.Y / ratio.Y);
            if (!apply && size != _menuSize) (_core.WindowWidth, _core.WindowHeight) = (size.X / _menuScale, size.Y / _menuScale);
            (_menuPosition, _menuSize) = (position, size);

            var settingsPlugins = _plugins().OfType<ISettingsPlugin>().ToList();
            var showDiagnostics = _pluginLoader is not null && string.Equals(_core.SelectedTab, DiagnosticsTabId, StringComparison.Ordinal);
            // A saved tab whose plugin is missing shows Settings, but is kept for when the plugin returns.
            var activePlugin = showDiagnostics
                ? null
                : settingsPlugins.FirstOrDefault(p => string.Equals(p.Name, _core.SelectedTab, StringComparison.OrdinalIgnoreCase));

            // Left sidebar: Settings tab, optional Diagnostics tab, separator, search filter, then plugin tabs.
            if (ImGui.BeginChild("##sidebar", new Vector2(180 * _menuScale, 0), ImGuiChildFlags.Borders))
            {
                if (ImGui.Selectable("Settings##tab_core", !showDiagnostics && activePlugin is null))
                    _core.SelectedTab = "";

                if (_pluginLoader is not null)
                {
                    var disabledCount = _plugins().Count(p => _pluginLoader.IsDisabled(p));
                    var diagLabel = disabledCount > 0 ? $"Diagnostics ({disabledCount}!)##tab_diag" : "Diagnostics##tab_diag";
                    if (disabledCount > 0) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.45f, 0.45f, 1f));
                    if (ImGui.Selectable(diagLabel, showDiagnostics))
                        _core.SelectedTab = DiagnosticsTabId;
                    if (disabledCount > 0) ImGui.PopStyleColor();
                }

                if (settingsPlugins.Count > 0)
                {
                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    if (settingsPlugins.Count >= 4)
                    {
                        ImGui.SetNextItemWidth(-1);
                        ImGui.InputTextWithHint("##plugin_filter", "Filter plugins...", ref _pluginFilter, 64);
                        ImGui.Spacing();
                    }

                    foreach (var sp in settingsPlugins)
                    {
                        if (!string.IsNullOrWhiteSpace(_pluginFilter) &&
                            !sp.Name.Contains(_pluginFilter, StringComparison.OrdinalIgnoreCase))
                            continue;

                        var selected = string.Equals(_core.SelectedTab, sp.Name, StringComparison.OrdinalIgnoreCase);
                        var isDisabled = sp is IPlugin pluginRef && _pluginLoader?.IsDisabled(pluginRef) == true;
                        if (isDisabled) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.45f, 0.45f, 1f));
                        if (ImGui.Selectable($"{sp.Name}##tab_{sp.Name}", selected))
                            _core.SelectedTab = sp.Name;
                        if (isDisabled) ImGui.PopStyleColor();
                    }
                }
            }
            ImGui.EndChild();

            ImGui.SameLine();

            // Right pane: active tab's settings.
            if (ImGui.BeginChild("##content", Vector2.Zero, ImGuiChildFlags.Borders))
            {
                ImGui.PushTextWrapPos(0f); // text wraps at the right edge, plugins' own settings text included
                if (showDiagnostics && _pluginLoader is not null)
                {
                    DrawDiagnostics(_pluginLoader);
                }
                else if (activePlugin is null)
                {
                    ImGui.TextUnformatted("Settings");
                    ImGui.Separator();
                    ImGui.Spacing();
                    ImGui.PushID("core");
                    UpdateLeagueChoices();
                    SettingsUi.Draw(_core);
                    _prices.Configure(_core.League.Value, _core.PriceContact.Value);
                    ImGui.TextDisabled(_prices.Status);
                    ImGui.Spacing();
                    ImGui.TextDisabled(HudScale.Status);
                    ImGui.TextDisabled($"Overlay is running at {ImGui.GetIO().Framerate:0} FPS");
                    ImGui.PopID();
                }
                else
                {
                    ImGui.TextUnformatted(activePlugin.Name);
                    ImGui.Separator();
                    ImGui.Spacing();
                    ImGui.PushID(activePlugin.Name);
                    try
                    {
                        activePlugin.DrawSettings();
                        _lastSettingsErrors.Remove(activePlugin.Name);
                    }
                    catch (Exception ex)
                    {
                        var message = $"{ex.GetType().Name}: {ex.Message}";
                        if (!_lastSettingsErrors.TryGetValue(activePlugin.Name, out var prev) || prev != message)
                        {
                            _lastSettingsErrors[activePlugin.Name] = message;
                            _log($"[menu] {activePlugin.Name}.DrawSettings threw: {message}");
                        }
                        ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), $"Settings error: {ex.Message}");
                    }
                    ImGui.PopID();
                }
                ImGui.PopTextWrapPos();
            }
            ImGui.EndChild();
        }
        ImGui.End();

        if (!open) { _open = false; SaveAll(); }
    }

    private void DrawDiagnostics(PluginLoader loader)
    {
        var plugins = _plugins().ToArray();
        var snapshots = plugins.Select(p => (Plugin: p, Diag: loader.GetDiagnostics(p))).ToArray();
        var disabledCount = snapshots.Count(s => s.Diag.IsDisabled);
        var totalFaults = snapshots.Sum(s => s.Diag.TotalFaults);

        ImGui.TextUnformatted("Diagnostics");
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted($"Overlay FPS: {ImGui.GetIO().Framerate:0.0} (limit {_core.OverlayFps.Value})");
        if (_diagnostics?.StatusText is { } statusFn)
        {
            var status = statusFn();
            if (!string.IsNullOrWhiteSpace(status))
                ImGui.TextDisabled(status);
        }
        if (_diagnostics?.CoreTimings is { } timingsFn)
            ImGui.TextUnformatted(timingsFn());
        if (_diagnostics?.ReloadOffsets is { } reloadFn)
        {
            if (ImGui.SmallButton("Reload Offsets"))
            {
                try { reloadFn(); }
                catch (Exception ex) { _log($"[menu] reload offsets failed: {ex.Message}"); }
            }
            ImGui.SameLine();
        }
        if (_diagnostics?.ReloadPlugins is { } reloadPluginsFn)
        {
            if (ImGui.SmallButton("Reload Plugins"))
            {
                try { reloadPluginsFn(); }
                catch (Exception ex) { _log($"[menu] reload plugins failed: {ex.Message}"); }
            }
            ImGui.SameLine();
        }
        if (ImGui.SmallButton("Reset Timings"))
        {
            loader.ResetTimings();
            _diagnostics?.ResetCoreTimings?.Invoke();
        }
        ImGui.SameLine();
        var autoReload = _core.AutoReloadPlugins.Value;
        if (ImGui.Checkbox("Auto-Reload", ref autoReload))
            _core.AutoReloadPlugins.Value = autoReload;

        ImGui.TextUnformatted($"Plugins: {plugins.Length} loaded, {disabledCount} disabled, {totalFaults} total faults");
        if (disabledCount > 0 || snapshots.Any(s => s.Diag.ConsecutiveFaults > 0))
        {
            ImGui.SameLine();
            if (ImGui.SmallButton("Reset All Faults"))
                loader.ResetAllFaults();
        }

        ImGui.Spacing();
        if (plugins.Length == 0)
        {
            ImGui.TextDisabled("No plugins loaded.");
        }
        else
        {
            var tableHeight = _diagnostics?.Logs is not null ? ImGui.GetContentRegionAvail().Y * 0.55f : 0f;
            var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Resizable | ImGuiTableFlags.ScrollY;
            if (ImGui.BeginTable("##plugin_diag_table", 6, flags, new Vector2(0, tableHeight)))
            {
                ImGui.TableSetupColumn("Plugin", ImGuiTableColumnFlags.WidthFixed, 130 * _menuScale);
                ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 68 * _menuScale);
                ImGui.TableSetupColumn("Tick (ms)", ImGuiTableColumnFlags.WidthFixed, 92 * _menuScale);
                ImGui.TableSetupColumn("Render (ms)", ImGuiTableColumnFlags.WidthFixed, 96 * _menuScale);
                ImGui.TableSetupColumn("Faults", ImGuiTableColumnFlags.WidthFixed, 68 * _menuScale);
                ImGui.TableSetupColumn("Last Error / Actions", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableHeadersRow();
                ImGui.PushTextWrapPos(0f); // wraps at each column's edge

                foreach (var (plugin, d) in snapshots)
                {
                    ImGui.TableNextRow();
                    ImGui.PushID(plugin.Name);

                    ImGui.TableSetColumnIndex(0);
                    var meta = PluginLoader.GetMetadata(plugin);
                    ImGui.TextUnformatted(plugin.Name);
                    if (meta is not null && ImGui.IsItemHovered())
                        SettingsUi.Tooltip($"{plugin.Name} v{meta.Version} by {meta.Author}\nAPI: {meta.ApiKind}\nCaps: {meta.Capabilities}\nTicks: {d.TickCount}  Renders: {d.RenderCount}");

                    ImGui.TableSetColumnIndex(1);
                    if (d.IsDisabled)
                        ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), "DISABLED");
                    else
                        ImGui.TextColored(new Vector4(0.45f, 0.9f, 0.55f, 1f), "Active");

                    ImGui.TableSetColumnIndex(2);
                    ImGui.TextUnformatted($"{d.LastTickMs:0.00} / {d.MaxTickMs:0.00}");

                    ImGui.TableSetColumnIndex(3);
                    ImGui.TextUnformatted($"{d.LastRenderMs:0.00} / {d.MaxRenderMs:0.00}");

                    ImGui.TableSetColumnIndex(4);
                    if (d.TotalFaults > 0)
                        ImGui.TextColored(new Vector4(1f, 0.75f, 0.35f, 1f), $"{d.TotalFaults} ({d.ConsecutiveFaults})");
                    else
                        ImGui.TextUnformatted("0");

                    ImGui.TableSetColumnIndex(5);
                    if (d.IsDisabled || d.ConsecutiveFaults > 0)
                    {
                        if (ImGui.SmallButton("Reset"))
                            loader.ResetFaults(plugin);
                        if (!string.IsNullOrEmpty(d.LastError))
                        {
                            ImGui.SameLine();
                            ImGui.TextDisabled($"[{d.LastErrorPhase}] {d.LastError}");
                        }
                    }
                    else if (!string.IsNullOrEmpty(d.LastError))
                    {
                        ImGui.TextDisabled($"[{d.LastErrorPhase}] {d.LastError}");
                    }
                    else
                    {
                        ImGui.TextDisabled("-");
                    }

                    ImGui.PopID();
                }

                ImGui.PopTextWrapPos();
                ImGui.EndTable();
            }
        }

        if (_diagnostics?.Logs is { } logBuffer)
        {
            ImGui.Spacing();
            ImGui.Separator();
            var lines = logBuffer.Snapshot();
            var filtered = string.IsNullOrWhiteSpace(_logFilter)
                ? lines
                : lines.Where(l => l.Contains(_logFilter, StringComparison.OrdinalIgnoreCase)).ToArray();

            ImGui.TextUnformatted($"Recent Logs ({filtered.Length})");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(160 * _menuScale);
            ImGui.InputTextWithHint("##log_filter", "Filter logs...", ref _logFilter, 64);
            ImGui.SameLine();
            if (ImGui.SmallButton("Copy Logs"))
                ImGui.SetClipboardText(string.Join(Environment.NewLine, filtered));
            ImGui.SameLine();
            if (ImGui.SmallButton("Clear Logs"))
                logBuffer.Clear();

            if (ImGui.BeginChild("##diag_logs", Vector2.Zero, ImGuiChildFlags.Borders))
            {
                ImGui.PushTextWrapPos(0f);
                if (filtered.Length == 0)
                {
                    ImGui.TextDisabled(lines.Length == 0 ? "(no log entries yet)" : "(no matching log entries)");
                }
                else
                {
                    foreach (var line in filtered)
                        ImGui.TextUnformatted(line);
                    if (ImGui.GetScrollY() >= ImGui.GetScrollMaxY())
                        ImGui.SetScrollHereY(1.0f);
                }
                ImGui.PopTextWrapPos();
            }
            ImGui.EndChild();
        }
    }

    public void SaveAll()
    {
        SettingsStore.Save(_core, _corePath, _log);
        foreach (var plugin in _plugins().ToArray())
            if (plugin is ISettingsPlugin sp)
                try { sp.SaveSettings(); } catch (Exception ex) { _log($"[menu] saving {sp.Name} failed: {ex.Message}"); }
    }
}

/// <summary>Draws every setting node of a settings object with the matching ImGui widget.</summary>
public static class SettingsUi
{
    private static ISettingNode? _capturing; // the hotkey node waiting for a key press

    public static void Draw(object settings)
    {
        // Settings without a section come first, then each section in the order it is first named.
        var properties = SettingsStore.Properties(settings.GetType()).ToList();
        DrawProperties(settings, properties.Where(p => p.GetCustomAttribute<SectionAttribute>() is null));
        foreach (var section in properties.GroupBy(p => p.GetCustomAttribute<SectionAttribute>()?.Name))
        {
            if (section.Key is null || !ImGui.TreeNodeEx(TitleCase(section.Key) + "##section_" + section.Key)) continue;
            DrawProperties(settings, section);
            ImGui.TreePop();
        }
    }

    private static void DrawProperties(object settings, IEnumerable<PropertyInfo> properties)
    {
        foreach (var p in properties)
        {
            if (!ShouldDisplay(settings, p)) continue;

            var value = p.GetValue(settings);
            var menu = p.GetCustomAttribute<MenuAttribute>();
            var label = TitleCase(menu?.Name ?? Humanize(p.Name));

            if (value is ISettingNode node)
            {
                DrawNode(node, label, p.Name, menu?.Tooltip);
                continue;
            }

            if (value is not null && SettingsStore.GetSubmenuAttribute(p) is { } submenu)
            {
                if (submenu.EnableMethod is { Length: > 0 } enableName && !EvaluateBool(value, enableName))
                    continue;

                var flags = submenu.CollapsedByDefault ? ImGuiTreeNodeFlags.None : ImGuiTreeNodeFlags.DefaultOpen;
                var open = ImGui.TreeNodeEx(label + "##" + p.Name, flags);
                if (menu?.Tooltip is not null && ImGui.IsItemHovered()) Tooltip(menu.Tooltip);
                if (open)
                {
                    ImGui.PushID(p.Name);
                    Draw(value);
                    ImGui.PopID();
                    ImGui.TreePop();
                }
            }
        }
    }

    private static bool ShouldDisplay(object settings, PropertyInfo property)
    {
        var attr = property.GetCustomAttribute<ConditionalDisplayAttribute>();
        if (attr is null || string.IsNullOrWhiteSpace(attr.ConditionMethodName)) return true;
        return EvaluateBool(settings, attr.ConditionMethodName) == attr.ComparisonValue;
    }

    private static bool EvaluateBool(object target, string memberName)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        try
        {
            var type = target.GetType();
            if (type.GetMethod(memberName, flags, null, Type.EmptyTypes, null) is { ReturnType: var rt } method && rt == typeof(bool))
                return (bool)method.Invoke(target, null)!;

            if (type.GetProperty(memberName, flags) is { CanRead: true } prop)
            {
                var propVal = prop.GetValue(target);
                if (propVal is bool b) return b;
                if (propVal is ToggleNode t) return t.Value;
            }
        }
        catch
        {
            // Fail open so a bad condition never permanently hides settings.
        }
        return true;
    }

    /// <summary>A tooltip that wraps long text, so it stays on screen.</summary>
    internal static void Tooltip(string text)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 30f);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.EndTooltip();
    }

    // ImGui does not wrap a widget's own label, so it is drawn as text beside the widget. True when the label is clicked.
    private static bool Label(string label, string? tooltip)
    {
        if (tooltip is not null && ImGui.IsItemHovered()) Tooltip(tooltip); // over the widget itself
        ImGui.SameLine(0f, ImGui.GetStyle().ItemInnerSpacing.X);
        ImGui.TextUnformatted(label);
        return ImGui.IsItemClicked();
    }

    // Leaves half the width for the label of a slider or box.
    private static void HalfWidth() => ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X * 0.5f);

    private static void DrawNode(ISettingNode node, string label, string id, string? tooltip)
    {
        var hidden = "##" + id;
        switch (node)
        {
            case ToggleNode t:
                {
                    var v = t.Value;
                    if (ImGui.Checkbox(hidden, ref v)) t.Value = v;
                    if (Label(label, tooltip)) t.Value = !t.Value;
                    break;
                }
            case RangeNode<int> ri:
                { var v = ri.Value; HalfWidth(); if (ImGui.SliderInt(hidden, ref v, ri.Min, ri.Max)) ri.Value = v; Label(label, tooltip); break; }
            case RangeNode<float> rf:
                { var v = rf.Value; HalfWidth(); if (ImGui.SliderFloat(hidden, ref v, rf.Min, rf.Max)) rf.Value = v; Label(label, tooltip); break; }
            case ColorNode c:
                {
                    var col = c.Value;
                    var v = new Vector4(col.R / 255f, col.G / 255f, col.B / 255f, col.A / 255f);
                    HalfWidth();
                    if (ImGui.ColorEdit4(hidden, ref v))
                        c.Value = Color.FromArgb((int)(v.W * 255f + 0.5f), (int)(v.X * 255f + 0.5f), (int)(v.Y * 255f + 0.5f), (int)(v.Z * 255f + 0.5f));
                    Label(label, tooltip);
                    break;
                }
            case HotkeyNode h:
                {
                    var capturing = ReferenceEquals(_capturing, h);
                    if (ImGui.Button((capturing ? "Press a key (Esc cancels)" : h.Value.ToString()) + hidden)) _capturing = h;
                    Label(label, tooltip);
                    if (capturing)
                    {
                        var key = Input.FirstPressedKey();
                        if (key != Keys.None) { if (key != Keys.Escape) h.Value = key; _capturing = null; }
                    }
                    break;
                }
            case TextNode tx:
                { var v = tx.Value ?? ""; HalfWidth(); if (ImGui.InputText(hidden, ref v, 256)) tx.Value = v; Label(label, tooltip); break; }
            case ListNode l when l.Values.Count > 0:
                {
                    var index = Math.Max(0, l.Values.IndexOf(l.Value));
                    HalfWidth();
                    if (ImGui.Combo(hidden, ref index, l.Values.ToArray(), l.Values.Count)) l.Value = l.Values[index];
                    Label(label, tooltip);
                    break;
                }
            case ButtonNode b:
                if (ImGui.Button(label + hidden)) b.Press();
                break;
            default:
                ImGui.TextDisabled(label);
                break;
        }
        if (tooltip is not null && ImGui.IsItemHovered()) Tooltip(tooltip);
    }

    private static readonly HashSet<string> SmallWords =
        new() { "a", "an", "and", "as", "at", "but", "by", "for", "from", "in", "of", "on", "or", "per", "the", "to", "vs", "with" };
    private static readonly HashSet<string> UnitWords = new() { "(ms)", "(s)", "(ex)", "(c)", "(div)" };

    // Capitalises each word of a label. Small words stay in lower case unless first; units and names such as
    // poe.ninja are left as they are.
    private static string TitleCase(string label)
    {
        var words = label.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            var word = words[i];
            if (word.Contains('.') || UnitWords.Contains(word)) continue;
            if (i > 0 && SmallWords.Contains(word.TrimEnd(')', ',', ':').ToLowerInvariant()))
            {
                words[i] = word.ToLowerInvariant();
                continue;
            }
            var chars = word.ToCharArray();
            for (var c = 0; c < chars.Length; c++)
            {
                // The first letter of the word, and of each part after a hyphen or slash.
                var starts = c == 0 || chars[c - 1] is '-' or '/' or '(';
                if (starts) chars[c] = char.ToUpperInvariant(chars[c]);
            }
            words[i] = new string(chars);
        }
        return string.Join(' ', words);
    }

    private static string Humanize(string name)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) sb.Append(' ');
            sb.Append(i > 0 && sb.Length > 0 && sb[^1] == ' ' ? char.ToLowerInvariant(name[i]) : name[i]);
        }
        return sb.ToString().Replace("Color", "Colour").Replace("color", "colour").Replace("Center", "Centre").Replace("center", "centre");
    }
}
