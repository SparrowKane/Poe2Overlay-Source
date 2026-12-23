# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-23. Based on GitHub commit `8c12d4f`.

## Last finished changes

Not yet on GitHub as of that commit. The owner confirmed in game that changed offsets unload the plugins and restored offsets load them again.
Test project results have not been reported.

- Plugin gate: reloading changed offsets now unloads plugins until `verify` passes again
  (`PluginGate.cs`, Host `Program.cs`, two new tests).
- Reloading the most recently verified offsets now loads the plugins again automatically.
  Only one verified version is remembered.
- `GameOffsets.csproj`: a new git commit alone should no longer change the DLL and relock the gate.
- Removed the outdated "Plugins will still run" patch warning text.
- Core read timings in the Diagnostics tab and the `plugins` command.
- Reload or unload of plugins now stops reads that only the old plugins asked for.
- `AGENTS.md`: check listed changes before editing; keep `docs/later.md`.
- `README.md` and `AGENTS.md`: delivery rules (including when to mention deleting or rebuilding),
  memory-write review rule, this file.
- Reviewed crash risks: no calls to the memory write functions were found outside their definitions,
  so no new `verify` checks were added.
- Performance log (`Diagnostics/SpikeLog.cs`, temporary).
- Overlay and game size now use the game window's client area, fixing offset drawing in windowed mode.
- Entity events now fire for a new entity at a reused address; offset reload waits for the current tick.

In game before these last changes, the owner saw overlays working after a plugin reload; core timings were low
(75 entities: 1.55 ms), with one-off peaks of 154 ms (slow reads) and 218 ms (Map overlay tick).

## Next steps

1. Rebuild and check alignment in windowed and borderless mode.
2. Play for a while, then review `data/performance.log`.
3. Continue the compatibility and bug review.
4. Upload the updated local copy to GitHub.
