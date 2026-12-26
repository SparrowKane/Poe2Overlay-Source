# Poe2Overlay

AI assistants and other helpers: read `AGENTS.md` before doing any work.

From-scratch overlay framework for Path of Exile 2.

Design rules: The overlay is click-through. The framework has read and write access to the game's memory.

The overlay is an ImGui/DirectX 11 window (ClickableTransparentOverlay, vendored in `ThirdParty/`, Apache-2.0). Run the Host with `--gdi` to use the older GDI window instead. Everything (Host, Core, GameOffsets and plugins) targets .NET 10 (`net10.0-windows`).

## Build
    dotnet build Poe2Overlay.slnx -c Release
Each plugin project automatically copies its built DLL into the Host output's `plugins/` folder via its `CopyToHost` target. The game must run in windowed or borderless mode for the overlay to show. If the game runs elevated, `Poe2Overlay.Host` will detect `Access Denied` on attach and prompt you to restart it as Administrator.

## GameOffsets (GH2 structs)
`src/GameOffsets` is the typed offset library from Gordin/GameHelper2 (`[FieldOffset]` structs, patterns, helpers such as `EntityFilter`).
Core references it and reads structs through `MemoryReader.Read<T>`; `EntityListReader` is the first user. Signatures and per-patch
overrides remain in `config/offsets.json`, so existing code keeps working while more readers move onto the typed structs.
`GameController.Entities` is a snapshot list of awake entities (path, id, world/ground position, component addresses).
`GameController.IngameState` is a snapshot of the camera, the known UI panels (`UiNames`) and the hovered entity, with
`WorldToScreen(Vector3)` and `HoveredEntity` as shortcuts; `GameController.Ui` reads any UI element or its children on demand.
The `EntityOverlay` plugin is the demo for all of this: entity labels, hovered entity, and UI debug frames to check the camera and
UI maths against what you see in game.

## Granted Skills
`GameController.GetGrantedSkills(itemEntity)` lists the skills an item grants, from its base item (RePoE) or its unique
mod. Each `GrantedSkill` has a `Name`, `Source` and `Levels` per weapon set; levels come from the character's active skills,
so they are only known while the item is equipped, and unique mod skills are only named then. Call it from `Tick` and keep
the result. The console's `mods` command shows the same list. `GetEquippedGrantedSkills()` returns it for every gear slot
at once, which `plugins/GrantedSkillsOverlay` draws as a panel.

## Item information

`GameController.GetItemInfo(entity)` (or an item entity address) returns one `ItemDetails` for an equipped, carried or dropped item: base name, size, rarity, inventory slot, mods and granted skills. The console's `mods` command uses it. Inventories and character skills are read at most every 250 ms and shared by all callers, so a change can take that long to show.

## Gear and weapon set events

`GameController.GearChanged` reports each gear slot whose item changed, and `WeaponSetChanged` reports a weapon swap. Both fire on the tick thread, after the area, entity, level-up and death events that already existed. Gear is checked every 250 ms and must read the same twice. The first state is not reported, and an item that only gets a new address (as after an area change) is recognised by its path, rarity and mods. Plugins should unsubscribe in `OnClose`. The Host logs both events.

## Entities and components (ExileCore-style)
`GameController.EntityList` gives `Entity` objects (path, id, `Pos`, `Kind`, `Rarity`, `IsAlive`, `DistanceTo`) and
`GameController.Player` is the local player as an `Entity`. Components are typed wrappers found with `GetComponent<T>()`
(`Life`, `Render`, `Positioned`, `Targetable`, `Chest`, `ObjectMagicProperties`, `Mods`, `Player`, `Base`, `Buffs`, `Stats`,
`WorldItem`, `Stack`, `Charges`, `Shrine`, `RenderItem`, `StateMachine`, `Actor`, `Transitionable`, `TriggerableBlockage`, `Monolith`, `MinimapIcon`); the class name is the
game's component name, and values are read live through the GameOffsets structs, so fixing a struct fixes every plugin.
`EntityKind` includes `Player`, `Monster`, `Npc`, `WorldItem`, `Chest`, `Terrain`, `Portal`, `Shrine`, and `AreaTransition`.
`GameController.ServerData` gives a lazy snapshot of the local player's `ServerDataStructure` and `PlayerInventories` (including `Base`, RePoE metadata, `Stack`, and `Charges` for flasks).
As in ExileCore, an `Entity` object lasts as long as the entity does, `Pos` is read live, and plugins can override
`EntityAdded` / `EntityRemoved` (see `plugins/MonsterOverlay`). `AreaChange` runs first and should clear the plugin's collections.
`GameController.Terrain` is the area's walkable grid (`IsWalkable(x, y)`); `plugins/TerrainOverlay` draws it around
the character. Turn it off in the menu once you have checked it.
`GameController.LargeMap` gives the open map's centre and grid-to-pixel scale, and `TerrainData.HeightAt(x, y)` gives
ground height. Walls are built in the background, so they can appear a moment after loading.

`plugins/AreaMap` ("Area Map") draws the walls and monsters on the large map, plus markers on the large map for players, NPCs,
chests, shrines, exits and anything else the game has an icon for. Things that stay put are remembered after they go out
of range, until the area changes. Where the game has its own icon, only the label is added until the thing is out of
range. A shrine or other game icon that stops being targetable is treated as used and dropped, and one whose icon changes
loses its label. Checkpoints are diamonds (blue once activated; grey before), labelled only while not active. Other labels show at any distance until the
thing is used. Exits are labelled with the area they lead to when it can be read, until
they have been on screen in that area instance. With a `data/targets.json` in Radar's format, the places it names by
tile file or room are shown across the whole map from the start. Nothing is drawn over the checkpoint travel screen. Changes to shrines and game icons, transition destinations and
spirits are recorded in
`data/AreaMap.log`. Ordinary chests are off by
default. It replaces Map Overlay: on its first run it takes over that plugin's wall colour, thickness and alignment
where its own are still at their defaults, or all of its settings if only Map Overlay was drawing walls.

Route lines never use a colour close to the wall colour, and an orange line (**Main Quest Route**, Acts 1 and 2 so far) leads towards the main quest shown in the tracker. A
place's reward, where `data/targets.json` gives one, stays labelled after the place has been seen. **Record Quest Data**
(temporary) saves server data to `data/quest-dumps`, to find where quest progress is kept.

In an expedition, Area Map marks buried markers, relics (with their modifiers, `+` for an upside and `-` for a downside), the detonator and placed explosives, on
the large map and optionally on the ground nearby (**Expedition** settings). It does not yet tell what a marker holds.

Area Map also draws walkable routes on the large map: "Lines to zone transitions" (exits found so far, or named in
`data/targets.json`) and "Paths to named places", where "Named place" picks one or all. "Also draw paths in the world"
shows the nearby part on the ground. Each destination has its own line colour, also used for its marker and label. Routes are recalculated as you move; an unreachable place gets no line.

To add a component: write `public sealed class Foo : EntityComponent` in `Entities/Components.cs`. `plugins/MonsterOverlay` is the example.

`Entity.IsKnownFriendly` marks entities on the `KnownFriendlies` list (`Entities/KnownFriendlies.cs`), currently the
Ravenous Swarm and the Skeleton Warrior and Skeleton Archer summons. They stay in the entity list. Monster Overlay
leaves friendly creatures (listed, or marked friendly by the game) out of counts and alerts and draws their bars in
green (**Show Friendly Bars**). Their names have their own switch (**Show Friendly Names**). The Ravenous Swarm gets neither.

## Atlas Overlay

With the Atlas open, **Atlas Overlay** names each map. Put map names or parts of names, separated by commas, in
**Highlight Maps** to frame them in gold, with a line from the middle of the screen (**Lines to Highlighted Maps**).
**Record Atlas Nodes** writes each node and its raw state byte to `data/plugin-storage/`.

Monster Overlay draws energy shield as a thin bar above the life bar, and status icons below it: `Ign`, `Chl`, `Frz`,
`Shk`, `Ele`, `Psn`, `Bld`, `Exp` (exposure), `Brk` (armour break), `Curse` and `Mark`, plus optional counts of other
debuffs and of buffs. Ailments are recognised by the game's internal effect names. Each part can be turned off.

`Buffs.StatusEffects` lists an entity's effects (name, time left, charges, source id, flask slot), enriched with RePoE display name/description/category when `data/repoe/buffs.json` is loaded; `HasBuff(name)` and `GetBuff(name)` are shortcuts.
`Stats` holds the (key, value) pairs the game keeps for an entity: `StatsChangedByItems`, `StatsChangedByBuffsAndActions`, `AllStats`, `GetValue`, `GetNamedStats`. `AllStats` and `GetValue` give one value per key (buffs/actions first, then items); the two lists repeat each other, so they are never added.
`Base` exposes `RePoEItem` and `DisplayName` (live name with RePoE fallback).
Keys are Stats.dat row indexes plus 1 and the process has no names for them, so to look stats up by id put a JSON object such as
`{"1234": "base_maximum_life"}` in `data/stat_names.json`; without it everything still works by number.

## How it finds your character
No memory scanning at runtime. Each tick `GameReader` follows the game's own pointers:

    "GameStates" signature -> static -> game-state object
      -> state table / state stack -> InGameState
      -> area instance (+AreaLevel, +AreaHash, +LocalPlayer, +AwakeEntities, +SleepingEntities)
      -> local player entity -> component list + name lookup -> "Life", "Player", ...

Every hop is validated (for example the Life component must point back at the entity), and `GameReader.Status` says
which hop failed, so a stale offset after a patch gives a clear message instead of wrong numbers.
All game-specific numbers live in `config/offsets.json`; after a patch you edit the JSON, not the source.
MSVC container layouts that are not game-specific (std::wstring) live in code.

## Writing a plugin (ExileCore-style API)
Derive from `BaseSettingsPlugin<TSettings>` (see `plugins/MonsterOverlay`). `TSettings` implements `ISettings` and declares setting nodes
(`ToggleNode`, `RangeNode<T>`, `ColorNode`, `HotkeyNode`, `TextNode`, `ListNode`, `ButtonNode`). Override `Initialise`, `Tick` (tick thread),
`Render` (UI thread, draw only), `AreaChange`, `DrawSettings`, `OnClose`. Use `GameController` for game data and `Graphics` for drawing; ImGui.NET
is referenced by Core, so `ImGui.*` is available in plugins while `Graphics.SupportsImGui` is true. Settings live in `data/settings/<PluginName>.json`.
Press **Insert** (configurable) in game to open the settings window (it includes the overlay FPS limit); it is click-through the rest of the time. Plugins written against the
older `IPlugin` interface keep working unchanged.

## Porting ExileCore2 plugins (compatibility layer)
`src/Poe2Overlay.Compat.ExileCore2` provides the `ExileCore2.*` namespaces on top of Core, so an ExileCore2 plugin can be ported by pointing
its project at this one (see `plugins/ExileCore2Demo`) instead of `ExileCore2.dll`. It is source compatible, not binary compatible.
The common ExileCore2 names (`Entity.Pos`, `GridPos`, `Buff.Timer`, `MaxTime`, `BuffCharges`, `TryGetBuff`, `MPPercentage`, `EnchantedMods`, `ActiveWeaponSetIndex`) work beside the older ones.
What exists so far: `ExileCore2.BaseSettingsPlugin<T>` (`OnLoad`, `Initialise`, `AreaChange(AreaInstance)`, `EntityAdded/EntityRemoved(Entity)`,
`Tick`, `Render`, `DrawSettings`, `OnClose`, `LocalPlayer`, `LogMessage`, `LogError`, `DirectoryFullName`, `ConfigDirectory`), `ExileCore2.GameController`
(`Game`, `IngameState`, `Data`, `Camera`, `EntityListWrapper`, `Area`, `Player`, `WorldToScreen`, `Core`), `ExileCore2.Shared.Interfaces.ISettings`,
the setting nodes in `ExileCore2.Shared.Nodes` (`ToggleNode`, `RangeNode<T>`, `ColorNode`, `HotkeyNode`, `TextNode`, `ListNode`, `ButtonNode`),
attributes in `ExileCore2.Shared.Attributes` (`MenuAttribute`, `SubmenuAttribute`, `ConditionalDisplayAttribute` — all handled at runtime by `SettingsUi` and `SettingsStore`), `MonsterRarity` in `ExileCore2.Shared.Enums`,
`AreaInstance` / `Entity` (with `GetComponent<T>()`, `TryGetComponent<T>()`, `HasComponent<T>()`, and `Rarity`) in `ExileCore2.PoEMemory.MemoryObjects`,
and typed component wrappers in `ExileCore2.PoEMemory.Components` (`Life`, `Render`, `Positioned`, `Targetable`, `Chest`, `ObjectMagicProperties`, `Mods`, `Player`, `Base`, `Buffs`, `Stats`, `WorldItem`, `Stack`, `Charges`, `Shrine`, `RenderItem`, `StateMachine`, `Actor`, `Transitionable`, `TriggerableBlockage`, `Monolith`).
Thin shims for `ExileCore2.Graphics`, `ExileCore2.Input`, and live UI tree reading via `ExileCore2.PoEMemory.Element` (`IngameUi.GetElement(name)`) are also included.
`AreaInstance.Area` (`Id`, `Name`, `Act`, `AreaLevel`, `IsTown`, `HasWaypoint`, `IsPeaceful`, `Tags`) is read defensively from `WorldAreas.dat` via `WorldAreaReader` and enriched from `RePoEData` when loaded; if the patch offsets do not validate, `IsKnown` stays false.
`AreaInstance.Area.Id` / `Name` are empty and `IsPeaceful` is false until WorldAreas.dat is read. As in ExileCore2, `IsPeaceful` is true in towns and hideouts, and `Life.HPPercentage` and `MPPercentage` are fractions of the unreserved amount.
Any settings class works with Core's base class if it has a public `ToggleNode Enable` property, so `ISettings` is no longer required there.

## Porting GameHelper2 plugins (compatibility layer)
`src/Poe2Overlay.Compat.GameHelper2` provides a source-compatibility layer for MordWraith/Gordin GameHelper2 plugins on top of Core:
`GameHelper.Plugin.IPSettings`, `GameHelper.Plugin.PCore<TSettings>` (`OnEnable`, `OnDisable`, `DrawUI`, `DrawSettings`, `DllDirectory`, `Core`),
and `GameHelper.RemoteObjects` (`GameHelperCore` with `GetLocalPlayerLife`/`GetLocalPlayerBuffs`/`GetLocalPlayerStats`/`GetLocalPlayerNamedStats`/`GetLocalPlayerActor`/`GetLocalPlayerPlayer` and RePoE lookups, `GameStates`, `InGameStateObject` with `HoveredEntity`/`IsUiOpen`/`GameUi` (`ImportantUiElements` + live `UiElement`), `AreaInstance` with `CurrentAreaName`/`CurrentAreaId`/`IsTown`/`AreaTags`/`ValidEntities`/`ServerData`/`PlayerInventories`/`GetInventory`, `WorldData`).
See `plugins/GameHelper2Demo` for a minimal template. It and `plugins/ExileCore2Demo` draw nothing.

## RePoE PoE2 static data
Run `scripts/update-repoe.ps1` to download `world_areas.json`, `base_items.json`, and `buffs.json` (plus optional `mods.json` and `stats.json`) from `https://repoe-fork.github.io/poe2/` into `data/repoe/`, and `uniques.json` from the `repoe-fork/poe2` repository on GitHub.
The Host loads whichever files exist at startup via `RePoEData` (loading makes no network calls). Use `repoe`, `repoe area <id>`, `repoe item <metadataId>`, or `repoe buff <id>` in the console to inspect loaded entries.

## PoE2 Schema v7 Structs & Readers
`src/GameOffsets/Objects/FilesStructures/` includes typed PoE2 schema v7 layouts (`WorldAreaDatOffsets`, `BuffDefinitionsOffset`, `GrantedEffectsDatOffset`, `GrantedEffectsPerLevelDatOffset`, `ActiveSkillsDatOffset`, `StatsDatOffset`, `BaseItemTypesDatOffset`, `ModsDatOffset`) and generated enums (`PoE2SchemaEnums.cs`).
- `WorldAreaReader` reads live `AreaLevel`, `IsMapArea`, `MaxLevel`, and `Hash16` from `WorldAreas.dat` (with RePoE fallback).
- `Buffs.StatusEffects` reads live `DisplayName`, `Description`, `Invisible`, `Removable`, `CancelOnDeath`, `BuffLimit`, and `IsRecovery` from `BuffDefinitions.dat` (with RePoE fallback).
- `Base.BaseItemType` reads typed `BaseItemTypes.dat` row metadata.
- `Mods` and `ObjectMagicProperties` decode all 5 mod arrays (`Implicit`, `Explicit`, `Enchant`, `Hellscape`, `Crucible`) via `Mods.dat`.
- `Actor.ActiveSkills` and `Actor.Cooldowns` read skill/granted-effect metadata and cooldown buckets (cached with a 4 ms TTL alongside `Buffs.StatusEffects`, `Stats.AllStats`, and `AllMods`).
- `GameController` exposes safe tick-thread events: `AreaChanged`, `EntityAdded`, `EntityRemoved`, `PlayerLevelUp`, and `PlayerDied`. Switching to another character does not count as a level-up or death.
- A plugin that fails while loading is closed again (`Shutdown`), and the other plugins in its DLL still load.
- `PluginLoader` supports optional `IPluginMetadata` (`PluginApiKind`, `PluginCapabilities`), automatic disable after 10 consecutive faults in `Tick` or in `Render`, counted separately (`IsDisabled`, `ResetFaults`, `ResetAllFaults`), runtime diagnostics (`GetDiagnostics` with `LastTickMs`/`MaxTickMs`/`LastRenderMs`/`MaxRenderMs`/`TotalFaults`/`LastError`, plus `ResetTimings`), and collectible in-memory hot-reload (`LoadFromCollectible`, `ReloadCollectible`) with shared-batch sibling assembly resolution for compat plugins.
- `OverlayMenu` includes a sidebar plugin filter (when 4+ plugins are loaded) and a **Diagnostics** tab with live FPS, offset/game status, **Reload offsets**, **Reload plugins**, **Auto-reload** (debounced `plugins/` DLL watcher), **Reset timings**, per-plugin fault/timing table with **Reset** / **Reset all faults**, and a filterable **Recent Logs** viewer with **Copy logs** and **Clear logs**.
- `BaseSettingsPlugin<TSettings>` exposes `Storage` (`PluginStorage`) and `Notifier` (`PluginNotifier`) from `OnLoad` onward. Built-in plugins: `XpBar` includes rolling XP/hour, time-to-level, session XP, and a reset button; `BuffList` supports opt-in low-time flask and wildcard-matched buff alerts (`alerts` in `data/BuffList.json`); `ItemOverlay` labels and alerts on ground drops and shows item prices (see "Item Overlay"); `MinionTracker` shows active deployed entities grouped by skill name with optional drop alerts; `MonsterOverlay` highlights rare/unique monsters with optional proximity alerts and monster counts; `SamplePlugin` (Status Panel) shows character level, vitals, area name, level and hash, and entity counts; `GrantedSkillsOverlay` lists the skills your equipped items grant, with levels.
- Effect types (`BuffKind`): 1 buff, 2 debuff, 4 flask, 5 hex, 13 herald, 14 mark, 17 charm, 18 no RePoE category. `IsDebuff` covers debuffs, hexes and marks. `BuffList` announces a type that is not listed, and its **Hide Internal Effects** setting hides effects marked invisible (flasks excepted).
- Stateful / interactive plugin services (`PluginServices.cs`) are wired into `PluginContext` per plugin by `PluginLoader.CreatePluginContext`:
  - `Storage` (`PluginStorage`) — sandboxed local storage under `data/plugin-storage/<plugin>/` with atomic writes, JSON helpers, and path-traversal guards.
  - `Notifier` (`PluginNotifier`) — rate-limited audio/console alerts (`TryBeep`, `TrySystemAlert`, `Log`).
  - `Http` (`PluginHttpClient`) — opt-in outbound HTTP helper populated when a plugin declares `PluginCapabilities.Network` (for webhooks, price-check APIs, or dashboards).
- `UiElementReader` (plus `ExileCore2.PoEMemory.Element` and `GameHelper.RemoteObjects.UiElement`) includes `ReadChildByPath` / `GetChildByPath` and `FindChildByStringId`.

## Closing, crashes and graphics resets
The program closes when the game closes or crashes. Turn **Close When the Game Closes** off in the settings window to keep it open; With the setting on or off, the program never attaches to a new or second game instance after its first attach; restart it for that. A game exit code that shows a crash, and any unhandled error in the program, are logged to `data/crash.log` and summarised in the console at the next start. A run that ends without closing (for example ended from Task Manager) is reported as such, with no cause. An exit code names the kind of crash, not what led to it.

If the graphics driver resets, the ImGui overlay creates a new device and carries on. This does not apply to `--gdi`.

A settings file that cannot be opened (locked by another program) is left untouched; defaults are used until it can be read again.
A save that finds the file held is tried a few times, and an interrupted save is recovered from its `.tmp` or `.bak` copy.

## Writing memory
`Memory.Write<T>(resolve, value, expect)` and `Memory.WriteBytes(resolve, bytes)` are available through `PluginContext.Memory`
and `GameController.Memory` (also in the ExileCore2 layer). The framework itself never writes. Every write counts towards the input limit (see "Input Limiter").

`resolve` follows the pointers to the address and is run twice right before writing, so do the lookup inside it:

    var result = Memory.Write<float>(
        () => { var owner = Memory.ReadPointer(rootAddress); return owner == 0 ? 0 : owner + fieldOffset; },
        newValue,
        expect: current => current is > 0f and < 100f);

The write is refused unless both lookups agree, the whole range is committed and writable, and `expect` (optional)
accepts the current value. The `WriteResult` says which check failed. No check can guarantee the game will not crash.
Changes are to the client's copy only, so values the server owns are not changed on the server.

## Auto Flask
`plugins/AutoFlask` ("Auto Flask", off until enabled) presses the life or mana flask key when that pool, not counting
reserved, drops below the set percentage. It waits while the flask's effect is running or charges are short. With "Queue recovery" on, it uses the flask again
after the least time between uses, as long as the recovery still waiting plus one more use fits in the pool. Amount and
duration are worked out from RePoE data, the flask's mods and the character's stats (not item quality); the status line
shows them (the flask's own value, and with the character's bonuses if that differs). It pauses
in towns, hideouts, when dead and (optionally) while chat is open. The status line says why nothing is happening.
Set the keys to match the game (default 1 and 2). It needs the Input Limiter plugin.

## Threat Warnings
`plugins/ThreatWarnings` circles and labels nearby enemy monsters with dangerous modifiers (on death, volatiles,
beacons, storms and the like) and hazard objects, and keeps a warning for 4 seconds where a monster with a death effect
died. Circle size is a setting, not the effect's real size. It only reads and draws. A temporary diagnostic log,
`data/ThreatWarnings.log`, lists effect objects and rare monster modifiers. **Record Movement Data** (temporary) writes
raw movement data for you and the three nearest monsters to `data/Movement.log` for 15 seconds, so that monster
destinations can be located. Own rules; ideas from ThreatSense.

## Input Limiter

No plugin key press, click or memory write happens unless the game is the focused window.

Every interaction with the game goes through one sender in Core (`InputControl`): plugin key presses and clicks,
plugin memory writes, and, for counting, your own key presses, mouse clicks and wheel notches (also from
auto-clickers). The **Input Limiter** plugin sets the limit:

- **Actions per Second** (default 10) covers everything within any one second.
- Your input goes first. Plugins get what is left, and never the part **kept free for you** (default 2). Your input is
  only held back during a temporary limit.
- A "too many actions" kick is read from the game's `logs/Client.txt` (English client). The busiest second of the five
  before it decides who caused it. If plugins made at least half, the actions per second drop by one. Otherwise your
  input is limited for a while (default 5 a second for 45 s; 30 to 60 s). A warning shows the counts, and the menu can
  undo the change. If nothing was counted, you are only warned.
- Plugins move the mouse as a hand would: a slight curve, slow at both ends, longer for longer distances, ending at a
  slightly different point each time. Moving is not counted; a click is. Only one movement runs at a time. It stops as
  soon as you move or click the mouse, and none starts until your mouse has rested for 0.3 s, while a mouse button is
  held or, for a click, while Shift, Ctrl or Alt is held. **Test Mouse Movement** shows it without clicking.
- Esc, Tab, Shift, Ctrl, Alt and the Windows keys are never held back.
- Windows can silently remove an input hook that answered too slowly, so the hooks are reinstalled every 2 seconds.
- With the plugin off or not loaded, your input passes untouched and plugin actions and memory writes are refused
  (`WriteResult.Limited`).

## Offline Tests
Run the zero-dependency verification suite (`tests/Poe2Overlay.Tests`) to check the `Marshal.OffsetOf` struct assertions, `RePoEData` loading and O(1) name lookups, `OffsetStore` / `SettingsStore` round-trips (including `.bak` recovery and `.corrupt` fallback), `LogBuffer`, `PluginStorage` concurrency, `PluginLoader` fault isolation/diagnostics/capabilities, and collectible sibling assembly resolution:
    dotnet run --project tests/Poe2Overlay.Tests -c Release

## Plugin data folder
Plugin settings and logs (for example `BuffList.json`) live in `data/` at the project root, not in the build output, so rebuilding
or deleting `bin/` never touches them. The Host finds the project root by walking up from the executable. To use another folder,
pass `--data <path>` or set the `POE2OVERLAY_DATA` environment variable. If no project root is found (for example a copied
build folder), it falls back to a `data` folder next to the executable.

Settings are saved by a background thread, so a slow disk does not pause updates or drawing. Saves still waiting are
written before the program exits. While the performance log is on, each file written is listed in it with the time
taken and the names of the settings that changed.

## Update and patch checks

At startup the Host compares the downloaded RePoE files and `data/schema/_Core.gql` with their online copies, and checks both GameHelper repositories for new `GameOffsets` commits. It only notifies. The first check records the current commits without reporting them, so run `scripts/compare-offsets.ps1` once to see existing differences. Type `updates` to check again, `updates seen` to accept the new commits, or start with `--no-update-check` to skip.

`scripts/update-all.ps1` runs every other `.ps1` script in `scripts/` (currently the offset comparison and the schema and
RePoE downloads), including ones added later, and lists any that failed.

`compare-offsets.ps1` writes `docs/offset-diff.txt` and changes no source. When the running game no longer matches the build recorded by `stamp`, the Host warns and runs `verify` once your character can be read.

## Plugin gate

Plugins are not loaded until `verify` has passed with no failures for the current game build, `offsets.json` and `GameOffsets.dll`. The Host runs `verify` once your character can be read; after a fix, type `verify` again. A pass is stored in `data/verified-build.txt` and loads the plugins. Reloading changed offsets while the Host runs unloads the plugins until `verify` passes again. Only the most recent pass is remembered; reloading that exact version loads them again. Skipped checks do not count as failures. Source and GameHelper update notices do not lock anything. To skip the gate once, start with `--no-plugin-gate`; to remove it, set `RequireVerifiedBuild` to false in `Program.cs`.

## Stash Search
`plugins/StashSearch` ("Stash Search", off until enabled) searches the items in your stash tabs. It only reads. Open
its page in the settings window and type; every word must appear in the item's name, base type, path, rarity, mod ids
or affix names. Unique items can also be found by name, worked out from their art (`data/repoe/uniques.json`); uniques
that share art show both names. It does not search the stat text shown on an item, or rare item names. Each result gives the
tab's position in the stash (counted from the first tab, worked out from the inventory id; tab folders are untested),
column and row. Only tabs viewed in game are known, and guild stash tabs are not in the
game's list of your inventories. By
default 12x12 and 24x24 tabs are searched; turn on **Include other inventories** if a tab is missing. For the guild stash, open each tab, sub-tab and page you want searched (the game loads each one only when opened,
and forgets them when you change area) and press **Find guild stash tabs**. This scans memory for inventories outside your
own list, so it may also include ones that are not guild tabs; results describe each by its size, most common item names and item count.
The page shows how long the scan took. Press it again after opening more tabs or pages. **Show totals** lists how many of each
item there are, among the matches or, with nothing typed, in every viewed tab.

**Show Values** (on by default) adds each result's value from poe.ninja, for the league chosen on the Settings tab, and a
total: of the matches or, with nothing typed, of every viewed tab, split into guild scan tabs and your own tabs. With
totals on, the most valuable items come first. Items with no price (rare and magic items among them) add nothing, and a
unique that could be one of several counts at its lowest value. The guild total covers only the tabs and pages opened
since the last area change and picked up by **Find guild stash tabs**. Nothing is read unless the page is open with
something typed, or totals or values switched on.

## Leagues and prices

Choose the **League** on the **Settings** tab. It applies to every plugin. **Current challenge league** follows
poe.ninja's newest league; **Standard** and the other listed leagues can be chosen instead. The list is downloaded from
poe.ninja while the Settings tab is open. After a change, a new league's prices arrive over a few minutes.

One price client (`src/Poe2Overlay.Core/Pricing/PriceService.cs`) serves all plugins: `PriceService.Shared`. A plugin
calls `Use()` each tick while it needs prices and reads `Prices`, which are in Exalted Orbs.

Prices follow poe.ninja's rules (https://poe.ninja/docs/api): one request at a time at least 5 s apart, no more than 40
an hour, each category at most hourly, cached on disk with conditional requests, and only while needed. Set **Contact
for poe.ninja** (Settings tab) to how they can reach you. Every request is logged in `poeninja.log` under
`data/plugin-storage/PoeNinja/`. A refusal (403, 429 or 503) is logged with its headers, message and recent request
counts; requests then stop (5 minutes, doubling to 4 hours, or longer if the server asks) and are spaced further apart.
poe.ninja also asks desktop apps to go through their own server; this program calls it directly.

## Item Overlay

`plugins/ItemOverlay` ("Item Overlay", off until enabled) draws what is known about items. It only reads. It replaces
the Drop alert and Perfect rolls plugins and takes over their settings the first time it runs. Its settings are grouped
in sections that open when clicked. **Use poe.ninja Prices** switches all values on or off. Price displays follow
NinjaPricer (https://github.com/exCore2/NinjaPricer).

Values are written as `ex`, `c` or `d`. Green, pink and orange on purple mark values from 20, 50 and 500 ex; the limits
and colours are under **Price Boxes and Value Colours**. Priced: currency and other stackables (the whole stack), uniques,
uncut gems and Lineage gems. Rare and magic items have no price. An unidentified unique's value is an estimate by name
and base type, since its rolls are unknown.

A saved price list that cannot be read is deleted, logged in `poeninja.log` and downloaded again when next due; the
other lists are still used.

Prices are downloaded one list at a time, at most 40 requests an hour, so changing **League** several times in an hour
can leave some lists waiting. The price status on the Settings and Item Overlay pages says how many have arrived. An item
whose list is missing, or that has no listing in that league, has no price box. Only the chosen league's lists are
requested; lists saved earlier for other leagues stay on disk and are not refreshed.

### Stash and inventory

- **Price Boxes**: the value on each priced item, at the bottom (or the top), on a background just larger than the text.
  Its size follows the item's slot, so it is smaller in a quad tab; **Price Box Size** sets it for a normal slot. Quad tabs show none unless **Price Boxes in Quad Tabs** (under **Stash**) is on. `~` marks an item that
  could be one of several uniques; the lowest value is shown. Inventory boxes can include equipped items.
  **Hide Prices on Scrolled-out Items** (under **Stash**, on by default) leaves out the box and star of an item scrolled
  out of a list, such as in the guild stash's Gem tab. The value panel still counts it.
- **Value Panel** (Stash): the total of what the left panel shows, in Exalted, Divine and Chaos Orbs, with the most
  valuable entries. Only the open tab counts. It sits in the top left corner of the game window; turn on
  **Move Value Panel** to place it with **Panel X** and **Panel Y**.
- **Value Panel** (Inventory): the total of the items you carry, while the inventory is open.
- **Hovered item**: a popup with the value, value of each in a stack, possible unique names and the change over 7 days.

Open the inventory once after starting the Host: the field that links a panel element to its item is found from the
items you carry, and the plugin's settings show how many items are seen. Each item's place comes from the game, so no
layout per stash tab type is needed.

### Other windows

**Price Items in Other Windows** (under **Other Windows**) draws price boxes, stars and the value popup on items in
Ritual rewards, merchant, trade and other windows, found in the same way as in the panels. Windows that show only a kind
of item, not a real item (the Currency Exchange may be one), are not expected to work. Worn gear and flasks shown on the
screen are left alone. A newly opened window can take a second or two to be noticed.

**Record Window Items** is for testing a window that shows no prices: with it open, press the button, then send
`data/plugin-storage/Item Overlay/window-items.txt`. The game data pauses for a few seconds while it searches.

### Ground drops

Drops are labelled by rarity, currency and gem category, with alerts. **Show Item Name** puts the name on the label;
with it off, **Always Name Watched and Valuable Items** keeps the name on those (valuable: at least **Minimum Value**, or
**Valuable from** when no minimum is set). A label with nothing left to say is not drawn. Uniques are named from their art
(`data/repoe/uniques.json`), so unidentified ones are named too, and uniques that share art show both names.

A watched item gets an alert, a line from your character and, while it is off screen, a label at the screen edge.
**Watch All Uniques** watches every unique. **Watched Items** adds any item at all, currency and equipment included, by
name or part of a name, separated by commas; turn **Watch All Uniques** off to watch only the list. List other items by
the name on their label (the base name for rare and magic items). A part of a name matches everything containing it, so
`Orb` matches every orb. With a list, a unique that cannot be named counts as watched.

Only items the game has loaded around you can be seen at first. With **Remember Watched Items**, a watched item keeps
its label (marked "remembered") and line after you walk too far for the game to keep it loaded. It is forgotten on an
area change, or when it is missing while you are within **Forget Distance** of it, so one that someone else picked up
stays marked until then.

It replaces Loot Highlighter. On its first run it takes over that plugin's settings if only Loot Highlighter was
labelling drops; otherwise your Item Overlay choices stay, and it takes only the drop level, distance and maximum
distance settings still at their defaults.

**Show Value** adds values to labels. Set **Minimum Value** (for example `1ex`, `5c`, `1d` or `1div`) to watch priced
items by value: stackables at or above it are watched (the whole stack counts), and uniques below it are not. A unique
with no price stays watched, and **Watched Items** always are. With **Alert on Currency Drops** on, currency priced
below **Minimum Value** does not alert; currency without a price still does, and so do **Watched Items**.

Uncut gems (**Show Uncut Gems**) and Lineage support gems (**Show Lineage Gems**) are their own categories, apart from
currency. A Lineage gem is only recognised once it has a price.

### Perfect rolls

A gold star in the bottom right corner of an identified unique with best rolls, sized to the item slots it is in
(**Star Size (% of a Slot)**); a price box along the bottom shifts left or shrinks to make room for it. Every explicit roll that can vary must be at
the end of its range that is best for the player, using `data/repoe/mods.json`: the higher value except for stats such
as costs, charges used, requirements and damage taken (`plugins/ItemOverlay/RollDirection.cs`). **Show on equipped
items** turns the star on equipped items, flasks and charms included, on or off. Implicit mods are not judged. The temporary **Test Star on Uniques** switch stars every identified
unique.

## Window scaling

Everything the overlay draws keeps the same share of the game window when it is resized or changes resolution. Settings
in pixels are values at the reference size, which is taken from the game's monitor the first time and can be changed in
the Settings tab (set to 0 to take it again). Panel positions follow the window's width and height; sizes follow its
height. The **Scale panels** switch covers plugin drawings; the settings window has its own switch and shrinks to half
size at most. Scaled text uses Consolas at the new size. With `--gdi`, text keeps its normal size.

In a plugin, wrap a fixed panel in `using var hud = Graphics.Hud(origin);` and anything placed from game data in
`using var scaled = Graphics.At(point);`. Call `MeasureText` inside that scope, or boxes come out the wrong size. ImGui text and spacing made during `Render` scale by themselves. Window sizes,
positions and draw-list calls a plugin passes to ImGui directly do not: multiply them by
`HudScale.Ratio(ImGui.GetIO().DisplaySize)`.

## Core timings and unused reads

The Diagnostics tab and the `plugins` console command show the time since the last reset (hours:minutes:seconds) and the last, average and peak time of the framework's own reads on the
tick thread: camera and UI, entities (with the count) and the slower reads. Reads made while drawing are not included.
"Reset timings" starts the averages, peaks and elapsed time again, and shows each old peak as "previous max". The timings also reset themselves at 999:59:59. Gear changes are read in the background; a read of 50 ms or more is noted in the performance log. Reloading or unloading plugins also forgets which data was asked for, so it is only
read again once something requests it.

Terrain is read in the background after a load, so `GameController.Terrain` stays null a little longer. The performance
log shows how long each terrain read took, and breaks a slow "Slow reads" line into its parts.

## Performance log (temporary)

Slow work by the program or a plugin is written to `data/performance.log` with its likely cause: 50 ms or more on the
tick thread, or 16 ms or more for a plugin's drawing. Each source gets at most one line per 10 seconds, with a count
of the ones skipped. The cause is an estimate. Server lag is not measured, but a busy PC can slow any entry. Set
`LogSpikes` to false in the Host's `Program.cs` to turn it off.

## Debug console
    verify                pass/fail check of the main reads; each run is appended to docs/verify-history.txt
    state                 game state, area, entity counts, area-change counter
    player                local player entity, its components, and vitals
    buffs                 local player buffs and debuffs, with type and source
    ebuffs [hexaddr]      buffs of the hovered entity (or one by address)
    stats [max]           player stat key/value pairs
    skills [raw|dump <name>] local player Actor.ActiveSkills and cooldown buckets (raw: record ids; dump: one skill's bytes)
    glory [hexid]         test read of each skill's current Glory (unverified layout, see docs/glory-notes.md)
mods [hexaddr]        BaseItemType, granted skills and decoded mods on hovered entity (or by address)
    baseprobe <hexaddr>   locate an item's BaseItemTypes row (used to check the offset after a patch)
    plugins [reload|resetall|reset <name>] list loaded plugins, metadata, timings, and fault/disabled state (reload, reset all, or re-enable one)
    reloadoffsets         reload config/offsets.json at runtime without restarting
    serverdata            local player ServerData, inventories, and items (with RePoE, stack, charges)
    inventory [id]        same as serverdata, optionally filtered to one inventory id
    inspect <mode>        live component checks: worlditems | shrines | portals | actor | monoliths | doors
    uihover [sec]         scan InGameState for UI-hover candidates while hovering an inventory item or loot label
    repoe [area|item|buff <id>]  inspect loaded offline RePoE PoE2 data
    entities [max]        awake entities with metadata path and component count
    heapscan              legacy heap scan for Life component objects
    unique [hexaddr]      field diff between one heapscan hit and the others
    read <hexaddr> <type> typed reads (int, uint, long, float, ptr, str16, str8)
    base                  module base and size
    stamp [version]       record the running game's version and module size in offsets.json (only works once the player reads correctly)

## After a game patch
1. Run `state`. If it says the signature is outdated, update the pattern in `signatures.GameStates` and re-run.
2. Run `player`. The status line names the first failing hop; fix that struct in `offsets.json`.
3. Once everything reads correctly, type `stamp`. It writes `gameVersion` and `moduleSize` into both `config/offsets.json` and the build copy, and the Host then warns at startup when the game's module size no longer matches (a likely patch). Restart the Host to pick the values up.

## What you must supply
The values in `config/offsets.json` come from observing a live client (debugger or ReClass) and from published
layouts; they are unverified until you have run `state` and `player` against your own client.
