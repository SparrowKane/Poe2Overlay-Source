using System.Drawing;
using Poe2Overlay.Core.Api;

namespace ItemOverlay;

public sealed class ItemOverlaySettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(false);
    [Menu("Use poe.ninja prices", "Download prices from poe.ninja, at most hourly. The league is chosen on the Settings tab")]
    public ToggleNode UsePrices { get; set; } = new(true);

    [Menu("Ground Drops")]
    public GroundSettings Ground { get; set; } = new();
    [Menu("Stash")]
    public StashSettings Stash { get; set; } = new();
    [Menu("Inventory")]
    public InventorySettings Inventory { get; set; } = new();
    [Menu("Other Windows", "Ritual rewards, merchants, trades and other windows that show real items")]
    public WindowSettings Windows { get; set; } = new();
    [Menu("Hovered Item")]
    public HoverSettings Hover { get; set; } = new();
    [Menu("Perfect Rolls")]
    public PerfectRollSettings PerfectRolls { get; set; } = new();
    [Menu("Price Boxes and Value Colours", "Used by every price the plugin draws")]
    public ValueStyleSettings Style { get; set; } = new();
}

[Submenu(CollapsedByDefault = true)]
public sealed class GroundSettings
{
    [Menu("Label ground drops")]
    public ToggleNode Show { get; set; } = new(true);
    public ToggleNode ShowCurrency { get; set; } = new(true);
    [Menu("Show uncut gems", "Uncut skill, support and spirit gems")]
    public ToggleNode ShowUncutGems { get; set; } = new(true);
    [Menu("Show lineage gems", "Lineage support gems, known by their poe.ninja price")]
    public ToggleNode ShowLineageGems { get; set; } = new(true);
    public ToggleNode ShowUnique { get; set; } = new(true);
    public ToggleNode ShowRare { get; set; } = new(true);
    public ToggleNode ShowMagic { get; set; } = new(false);
    public ToggleNode ShowNormal { get; set; } = new(false);
    [Menu("Lines to watched items", "Draw a line from your character to each watched item")]
    public ToggleNode LineToWatched { get; set; } = new(true);
    [Menu("Watch all uniques", "Watch uniques (with a minimum value, those worth at least it). Off: they need to be listed")]
    public ToggleNode WatchAllUniques { get; set; } = new(true);
    [Menu("Watched items", "Any items, by name or part of a name, separated by commas, such as: Chaos Orb, Wooden Buckler")]
    public TextNode WatchedItems { get; set; } = new("");
    [Menu("Remember watched items", "Keep pointing to a watched item after you walk too far for the game to keep it loaded")]
    public ToggleNode RememberWatched { get; set; } = new(true);
    [Menu("Forget distance", "A remembered item that is missing when you are this close is dropped (world units)")]
    public RangeNode<int> ForgetDistance { get; set; } = new(500, 100, 2000);
    [Menu("Show value", "Add each priced item's value to its label")]
    public ToggleNode ShowValue { get; set; } = new(true);
    [Menu("Show item name", "Put the item's name on its label")]
    public ToggleNode ShowName { get; set; } = new(true);
    [Menu("Always name watched and valuable items", "Even with Show item name off. Valuable: at least Minimum value, or Valuable from when that is empty")]
    public ToggleNode AlwaysNameImportant { get; set; } = new(true);
    [Menu("Minimum value", "Such as 1ex, 5c or 1d. Priced items at or above it are watched. Empty: no minimum")]
    public TextNode MinimumValue { get; set; } = new("");
    [Menu("Show item drop level", "Append the base item's drop level (from RePoE) to each label")]
    public ToggleNode ShowDropLevel { get; set; } = new(false);
    [Menu("Show distance", "Append distance in world units to each label")]
    public ToggleNode ShowDistance { get; set; } = new(false);
    [Menu("Max distance", "Ignore ground items further away than this (world units)")]
    public RangeNode<int> MaxDistance { get; set; } = new(2000, 100, 6000);
    [Menu("Alert on unique drops", "Log and optionally beep when a unique world item appears")]
    public ToggleNode AlertUnique { get; set; } = new(true);
    [Menu("Alert on currency drops", "Log and optionally beep when a currency world item appears, unless priced below Minimum value")]
    public ToggleNode AlertCurrency { get; set; } = new(false);
    [Menu("Alert sound", "Play a beep via PluginNotifier when a drop alert triggers")]
    public ToggleNode AlertSound { get; set; } = new(true);
}

[Submenu(CollapsedByDefault = true)]
public sealed class StashSettings
{
    [Menu("Price boxes", "A bar with the value on each priced item in the panel on the left")]
    public ToggleNode PriceBoxes { get; set; } = new(true);
    [Menu("Price boxes in quad tabs", "Off: no price boxes on quad tab items, which are too small to read them")]
    public ToggleNode QuadTabBoxes { get; set; } = new(false);
    [Menu("Hide prices on scrolled-out items", "No price box or star on an item scrolled out of a list, such as in the guild Gem tab")]
    public ToggleNode HideScrolledOut { get; set; } = new(true);
    [Menu("Value panel", "Total and most valuable items of what the left panel shows")]
    public ToggleNode ValuePanel { get; set; } = new(true);
    [Menu("Top items listed")]
    public RangeNode<int> TopItems { get; set; } = new(3, 0, 10);
    [Menu("Move value panel", "Off: the panel sits in the top left corner of the game window")]
    public ToggleNode MovePanel { get; set; } = new(false);
    [Menu("Panel X"), ConditionalDisplay(nameof(MovePanel))]
    public RangeNode<int> PanelX { get; set; } = new(100, 0, 5000);
    [Menu("Panel Y"), ConditionalDisplay(nameof(MovePanel))]
    public RangeNode<int> PanelY { get; set; } = new(100, 0, 5000);
}

[Submenu(CollapsedByDefault = true)]
public sealed class InventorySettings
{
    [Menu("Price boxes", "A bar with the value on each priced item in the inventory")]
    public ToggleNode PriceBoxes { get; set; } = new(true);
    [Menu("Price boxes on equipped items")]
    public ToggleNode EquippedBoxes { get; set; } = new(false);
    [Menu("Value panel", "Total of the items you carry (not equipped ones), while the inventory is open")]
    public ToggleNode ValuePanel { get; set; } = new(true);
    [Menu("Panel X")]
    public RangeNode<int> PanelX { get; set; } = new(100, 0, 5000);
    [Menu("Panel Y")]
    public RangeNode<int> PanelY { get; set; } = new(800, 0, 5000);
}

[Submenu(CollapsedByDefault = true)]
public sealed class WindowSettings
{
    [Menu("Price items in other windows", "Price boxes, stars and the value popup on items outside the stash and inventory panels")]
    public ToggleNode Show { get; set; } = new(true);
    [Menu("Record window items", "Testing: with a window open, writes where its items were found to window-items.txt. The game data pauses for a few seconds")]
    public ButtonNode Record { get; set; } = new();
}

[Submenu(CollapsedByDefault = true)]
public sealed class HoverSettings
{
    [Menu("Value popup", "Value, value of each and 7-day change of the item under the mouse")]
    public ToggleNode Show { get; set; } = new(true);
}

[Submenu(CollapsedByDefault = true)]
public sealed class PerfectRollSettings
{
    [Menu("Star perfect rolls")]
    public ToggleNode Show { get; set; } = new(true);
    [Menu("Test star on uniques", "Temporary: star every identified unique, to check how the marker looks")]
    public ToggleNode TestFrame { get; set; } = new(false);
    [Menu("Show on equipped items", "Star the items you have equipped, flasks and charms included")]
    public ToggleNode ShowOnEquipped { get; set; } = new(true);
    [Menu("Star size (% of a slot)", "Width of the star compared with one item slot, so it is smaller in a quad tab")]
    public RangeNode<int> StarSize { get; set; } = new(17, 8, 40);
}

[Submenu(CollapsedByDefault = true)]
public sealed class ValueStyleSettings
{
    [Menu("Price box size", "Height on a normal inventory slot; it shrinks with smaller slots")]
    public RangeNode<int> BoxHeight { get; set; } = new(15, 8, 40);
    [Menu("Boxes at the top of items", "Off: along the bottom")]
    public ToggleNode BoxesAtTop { get; set; } = new(false);
    [Menu("Lowest value with a box", "Such as 1ex or 5c. Empty: every priced item")]
    public TextNode MinimumBoxValue { get; set; } = new("");
    [Menu("Hide boxes while an item is hovered", "So they do not cover the game's item description")]
    public ToggleNode HideWhileHovering { get; set; } = new(false);
    [Menu("Valuable from (ex)")]
    public RangeNode<int> SemiValuableFrom { get; set; } = new(20, 0, 100000);
    [Menu("Very valuable from (ex)")]
    public RangeNode<int> ValuableFrom { get; set; } = new(50, 0, 100000);
    [Menu("Extremely valuable from (ex)")]
    public RangeNode<int> ExtraValuableFrom { get; set; } = new(500, 0, 100000);
    public ColorNode TextColor { get; set; } = new(Color.FromArgb(216, 216, 216));
    [Menu("Valuable colour")]
    public ColorNode SemiValuableColor { get; set; } = new(Color.FromArgb(0, 240, 56));
    [Menu("Very valuable colour")]
    public ColorNode ValuableColor { get; set; } = new(Color.FromArgb(238, 130, 145));
    [Menu("Extremely valuable colour")]
    public ColorNode ExtraValuableColor { get; set; } = new(Color.FromArgb(255, 166, 0));
    public ColorNode BackgroundColor { get; set; } = new(Color.Black);
    [Menu("Extremely valuable background")]
    public ColorNode ExtraValuableBackground { get; set; } = new(Color.FromArgb(89, 0, 255));
}
