# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-24. Based on GitHub commit `4505e79`.

## Last finished changes

- Checked in game: Diagnostics timings; terrain signature scans use their own lock (no `lock:` lines, no slow gear
  compare). The temporary `lock:` and `memory:` timing lines are kept for now.
- Checked in game: the area shows correctly after changing characters; "Close when the game closes" works.
- Not yet checked: graphics device recovery after a driver reset (see `docs/later.md`).
- Owner requirement: never attach to a new or second game instance without a restart of the Host, whatever the settings.

- `AGENTS.md`: added "Files from the built copy" (ask for files that are created or updated outside the source copy).
- Latest `verify` baseline: 2026-12-23 19:58, 11 of 11 passed (from the built copy's `docs/verify-history.txt`).

- Added `data/stat_names.json` (30201 names) from the owner's latest GameHelper2 zip (`GameStats.cs`; key = Stats.dat row + 1;
  "+", "-", "%" in ids are spelled positive_, negative_, percentage). Regenerate after a patch. In-game check pending.
- Same zip: no `GameOffsets` field or signature differences.

- Unverified Glory tracking info from Discord is saved in `docs/glory-notes.md`. The read-only console
  command `glory` tests it; in-game check pending.

- Owner requirement: in-game testing is very limited. Prefer fixes and changes that need none, beyond at most looking at
  overlay visuals.

- Settings saving: a held file is retried, and an interrupted save is recovered (`SettingsStore.cs`, with offline tests;
  owner's tests passed 2026-12-24).

- Plugin loading: a plugin that fails to start is closed, and no longer hides the others in its DLL
  (`PluginLoader.cs`, with offline tests; owner's tests passed 2026-12-24).

- Temporary testing plugins: duplicate functions condensed, one owner each (`docs/temporary-plugins.md`). `ApiDemo`
  removed; compatibility demos draw nothing; monster counts moved to Monster overlay, item drop level to Loot
  highlighter, area name to Status panel. Checked in game.

- Known friendlies (`KnownFriendlies.cs`, `Entity.IsKnownFriendly`) are hidden on Monster overlay and Map overlay.
  Checked in game. The swarm cannot be targeted. The reaction-byte friendliness test is still unconfirmed.

- Input Limiter and shared sender added: `src/Poe2Overlay.Core/Interaction/`, `plugins/InputLimiter/`, a write gate in
  `MemoryReader` (`WriteResult.Limited`), `Program.cs`, `Poe2Overlay.slnx`, offline tests. Kicks are read from
  `logs/Client.txt`. Owner's tests passed (0 failed, 2026-12-24); the settings page shows it is
  counting and watching the log. A real kick is not yet seen (`docs/later.md`).
- Input hooks are now reinstalled every 2 s (`InputControl.cs`), because Windows can remove them silently. Owner's
  Client.txt confirms the log line layout the watcher expects (checked against other disconnect lines).
- Limiter checked in game with a fake kick line: warning, console line and temporary limit work (the first attempt
  showed nothing; cause unknown).
- Entity buff log: file writes moved off the update thread and monster scans limited to 10 ms per update, after
  128 to 757 ms stalls in `performance.log`.

## Next task (chosen by the owner, 2026-12-24; not started)

A new hybrid map plugin combining ExileCore2's Radar (https://github.com/exCore2/Radar) and MinimapIcons
(https://github.com/exCore2/MinimapIcons).

- Radar (read at 8e228df): walkable map layout, and paths to named targets on the large map and in the world.
- MinimapIcons (read at 25b8c9b): map icons for monsters, chests, shrines, NPCs, players and other entities.
- First compare both, and `MapOverlay` and `TerrainOverlay` here, function by function; then follow the temporary-plugin
  rules in `AGENTS.md`, including the "To remove" table.
- Neither repository had a license file: write our own code from their behavior, and do not copy their code or data
  files (such as Radar's `targets.json`). This repository is public.
- It only reads and draws, so it sends no input. Keep in-game checking to looking at the map.
- Only skimmed so far; check what the compatibility layer and Core already provide before planning.

## Before the next task

- Ask for `data/performance.log` (see `docs/later.md`).
- Ask which delivered zips are applied. The latest code change is the Entity buff log one
  (`Poe2Overlay-bufflog-fix.zip`); the GitHub copy may not have it or the Input Limiter.

## Next steps

1. Game patch of 2026-12-23 (build-20261223-022830, module size 0x5406000): `AreaInstance.AreaLevel` moved from
   0xCC to 0xD0. Checked in game: `verify` passes 11 of 11 and the value matches the game's Monster Level (26 in G2_6,
   where the area table says 21). `AreaHash` unchanged. `AtlasNode` and area level offsets match
   Gordin/GameHelper2 179a0a0 (signatures identical; MordWraith not yet updated). A Discord post reports Stats.dat and Animation.dat row shifts.
2. Per-frame drawing: reviewed and closed (120 FPS held; no change needed).
3. General performance, compatibility and bug fixes (not specific plugins, see `docs/later.md`).
4. GameHelper2 layer lacks GameHelper2's namespaces and static `Core`. Ask which plugins to port first.
5. ExileCore2 layer now matches ExileCore2.dll: HP and mana percentages exclude reserved amounts; `IsPeaceful` covers
   towns and hideouts (hideout = area id starting with `Hideout`; matches the area data; in-game check in `docs/later.md`).
