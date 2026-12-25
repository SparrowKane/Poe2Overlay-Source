using Poe2Overlay.Core.Entities;
using Poe2Overlay.Core.Entities.Components;

namespace Poe2Overlay.Core.Game;

/// <summary>
/// Everything known about one item, as returned by <c>GameController.GetItemInfo</c>. <see cref="Slot"/> is the
/// player inventory holding it, or null (for example a ground drop). Width and Height are 0, and BaseName is empty,
/// when they could not be read.
/// </summary>
public sealed record ItemDetails(
    nint Address,
    string Path,
    string BaseName,
    int Width,
    int Height,
    Rarity Rarity,
    InventoryId? Slot,
    IReadOnlyList<ItemMod> Mods,
    IReadOnlyList<GrantedSkill> GrantedSkills,
    BaseItemTypeInfo? BaseItemType,
    RePoEBaseItem? RePoE)
{
    /// <summary>2D art path of a unique item; empty for other items.</summary>
    public string ArtPath { get; init; } = "";

    /// <summary>A unique item's name, worked out from its art; empty when not unique or the art is not in the data.</summary>
    public string UniqueName { get; init; } = "";

    /// <summary>The name shown in game, which price data is listed under; empty when it could not be read.</summary>
    public string DisplayName { get; init; } = "";

    /// <summary>Size of the stack; 0 for items that do not stack.</summary>
    public int StackSize { get; init; }
}
