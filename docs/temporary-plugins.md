# Temporary testing plugins

The plugins that existed on 2026-12-23. The rules for replacing them are in `AGENTS.md`. Plugins made after that
date are not added here.

| Folder | Name in game | Functions |
| --- | --- | --- |
| `ApiDemo` | API demo | Player life bar. |
| `BuffList` | Buff list | Player buff, debuff and flask list with timers; hide and rename lists; low-time alerts. |
| `EntityBuffLog` | Entity buff log | Logs monster effects to a file; dump hotkey for the hovered entity's buffs and stats. |
| `EntityOverlay` | Entity overlay | Entity labels and markers, item names and drop level, hovered frame, UI debug frames, status line, diagnostics file. |
| `ExileCore2Demo` | ExileCore2 demo | Example for the ExileCore2 layer: monster and rarity counts, player vitals panel. |
| `GameHelper2Demo` | GameHelper2 demo | Example for the GameHelper2 layer: area name, entity count, player vitals, buff count. |
| `GrantedSkillsOverlay` | Granted skills | Panel of skills granted by equipped items, with levels. |
| `LootHighlighter` | Loot highlighter | Ground drop labels by rarity and currency, with distance; drop alerts. |
| `MapOverlay` | Map overlay | Walls and living monsters on the large map. |
| `MinionTracker` | Minion tracker | Active minions and deployed entities by skill; alert when the count drops. |
| `MonsterOverlay` | Monster overlay | Monster life bars by rarity; rare and unique proximity alerts. |
| `SamplePlugin` | Status panel | Character name and level, life, mana and energy shield bars, area level and hash, entity count. |
| `TerrainOverlay` | Terrain overlay | Walkable grid around the character. |
| `XpBar` | XP bar | Experience bar, XP per hour, time to level, session XP and reset. |

## To remove

Functions now covered by a hybrid plugin. Nothing yet.

| Temporary plugin | Function | Covered by | Whole plugin? |
| --- | --- | --- | --- |
