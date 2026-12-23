using Poe2Overlay.Core.Api;
using Poe2Overlay.Core.Game;

namespace GrantedSkillsOverlay;

public sealed class GrantedSkillsOverlaySettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);
    [Menu("Panel X")] public RangeNode<int> X { get; set; } = new(20, 0, 3840);
    [Menu("Panel Y")] public RangeNode<int> Y { get; set; } = new(420, 0, 2160);
    [Menu("Show both weapon sets", "Otherwise only the active set's weapons and levels are listed")]
    public ToggleNode ShowBothSets { get; set; } = new(false);
}

/// <summary>Lists the skills granted by the equipped items. Reads in Tick(): the items every two
/// seconds and the active weapon set a few times a second; Render() only draws.</summary>
public sealed class GrantedSkillsOverlayPlugin : BaseSettingsPlugin<GrantedSkillsOverlaySettings>
{
    private const int RefreshIntervalMs = 2000;
    private const int SetIntervalMs = 200;
    private const float RowHeight = 18f;
    private const float SkillColumn = 130f;
    private const uint TitleColor = 0xFFFFFFFF;
    private const uint TextColor = 0xFFE0E0E0;

    private volatile IReadOnlyList<EquippedGrantedSkill> _skills = Array.Empty<EquippedGrantedSkill>();
    private long _nextRefresh;
    private long _nextSetRead;
    private volatile int _activeSet; // 1 or 2; 0 when unknown, which lists both sets

    public override string PluginName => "Granted skills";

    public override void Tick()
    {
        if (!GameController.IsInGame)
        {
            _skills = Array.Empty<EquippedGrantedSkill>();
            _nextRefresh = 0;
            _nextSetRead = 0;
            return;
        }

        var now = Environment.TickCount64;
        if (now >= _nextSetRead)
        {
            _nextSetRead = now + SetIntervalMs;
            _activeSet = GameController.GetActiveWeaponSet() ?? 0;
        }

        if (now < _nextRefresh) return;
        _nextRefresh = now + RefreshIntervalMs;

        _skills = GameController.GetEquippedGrantedSkills();
    }

    public override void Render()
    {
        var skills = _skills;
        if (skills.Count == 0) return;

        float x = Settings.X.Value;
        float y = Settings.Y.Value;
        Graphics.DrawText("Granted skills", x, y, TitleColor);

        var activeSet = Settings.ShowBothSets.Value ? 0 : _activeSet;
        foreach (var entry in skills)
        {
            var skill = entry.Skill;
            if (activeSet != 0)
            {
                if (WeaponSetOf(entry.Slot) is { } itemSet && itemSet != activeSet) continue;
                skill = skill with { Levels = skill.Levels.Where(l => l.WeaponSet == activeSet).ToArray() };
            }

            y += RowHeight;
            Graphics.DrawText(SlotName(entry.Slot), x, y, TextColor);
            Graphics.DrawText(skill.ToString(), x + SkillColumn, y, TextColor);
        }
    }

    private static int? WeaponSetOf(InventoryId slot) => slot switch
    {
        InventoryId.Weapon or InventoryId.Offhand => 1,
        InventoryId.WeaponSwap or InventoryId.OffhandSwap => 2,
        _ => null,
    };

    private static string SlotName(InventoryId slot) => slot switch
    {
        InventoryId.BodyArmour => "Body armour",
        InventoryId.Offhand => "Off-hand",
        InventoryId.WeaponSwap => "Swap weapon",
        InventoryId.OffhandSwap => "Swap off-hand",
        _ => slot.ToString(),
    };
}
