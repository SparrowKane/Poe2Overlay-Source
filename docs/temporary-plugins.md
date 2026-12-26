# Temporary testing plugins

The plugins that existed on 2026-12-23. The rules for replacing them are in `AGENTS.md`. Plugins made after that
date are not added unless the owner says so.

| Folder | Name in game | Functions |
| --- | --- | --- |
| `BuffList` | Buff List | Player buff, debuff and flask list with count and timers; hide and rename lists; low-time and new-type alerts; effect name and type logs. |
| `EntityBuffLog` | Entity Buff Log | Logs monster and hovered entity effects to a file; dump hotkey for the hovered entity's buffs and stats; status line. |
| `EntityOverlay` | Entity Overlay | Entity path labels and markers, hovered frame, UI debug frames, status line, diagnostics text and file. |
| `ExileCore2Demo` | ExileCore2 demo | Porting template and layer load check. Draws nothing. |
| `GameHelper2Demo` | GameHelper2 Demo | Porting template and layer load check. Draws nothing. |
| `GrantedSkillsOverlay` | Granted Skills | Panel of skills granted by equipped items, with levels. |
| `MinionTracker` | Minion Tracker | Active minions and deployed entities by skill; alert when the count drops. |
| `MonsterOverlay` | Monster Overlay | Monster life and energy shield bars, status icons and names by rarity; rare and unique proximity alerts; monster counts. |
| `SamplePlugin` | Status Panel | Character name and level, life, mana and energy shield bars, area name, level and hash, entity counts. |
| `TerrainOverlay` | Terrain Overlay | Walkable grid around the character, with a cell and height readout. |
| `XpBar` | XP Bar | Experience bar and numbers, XP per hour, time to level, session XP and reset. |

## To remove

Functions now covered by a hybrid plugin.

| Temporary plugin | Function | Covered by | Whole plugin? |
| --- | --- | --- | --- |
| None at present | | | |

## Retired

`LootHighlighter` (into Item Overlay) and `MapOverlay` (into Area Map), 2026-12-25, at the owner's request.
