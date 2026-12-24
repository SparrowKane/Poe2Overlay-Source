# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-23. Based on GitHub commit `7a4fc08`.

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
  owner's test run pending).

- Plugin loading: a plugin that fails to start is closed, and no longer hides the others in its DLL
  (`PluginLoader.cs`, with offline tests; owner's test run pending).

- Temporary testing plugins: duplicate functions condensed, one owner each (`docs/temporary-plugins.md`). `ApiDemo`
  removed; compatibility demos draw nothing; monster counts moved to Monster overlay, item drop level to Loot
  highlighter, area name to Status panel. Checked in game.

- Known friendlies (`KnownFriendlies.cs`, `Entity.IsKnownFriendly`) are hidden on Monster overlay and Map overlay.
  Checked in game. The swarm cannot be targeted. The reaction-byte friendliness test is still unconfirmed.

- Added ideas to `docs/later.md` (Input Limiter, character build guides) and the input rule to `AGENTS.md`.
  The limit covers all interactions, memory writes by plugins and the owner's own presses included.
  Added owner priority and forced-disconnect handling to the Input Limiter idea.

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
