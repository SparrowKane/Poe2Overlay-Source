using ExileCore2;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;

namespace ExileCore2Demo;

// A template for porting ExileCore2 plugins, and the check that the compatibility layer loads. It draws nothing:
// area and vitals are on the Status panel, monster counts on the Monster overlay.
public class ExileCore2DemoSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new ToggleNode(false);
}

public class ExileCore2Demo : BaseSettingsPlugin<ExileCore2DemoSettings>
{
    public override string PluginName => "ExileCore2 Demo";

    public override void OnLoad()
    {
        // The settings file is named after the plugin, which was "ExileCore2Demo".
        var old = Path.Combine(Path.GetDirectoryName(SettingsPath)!, "ExileCore2Demo.json");
        if (!File.Exists(SettingsPath) && File.Exists(old))
            Settings = Poe2Overlay.Core.Api.SettingsStore.Load<ExileCore2DemoSettings>(old);
        LogMessage("ExileCore2 Demo loaded.");
    }

    public override bool Initialise() => true;
}
