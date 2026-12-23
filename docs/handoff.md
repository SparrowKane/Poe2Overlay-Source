# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-23. Based on GitHub commit `68bddd1`, which holds all earlier changes except those below.

## Last finished changes

Delivered as zips, not yet on GitHub:

- Background settings saving, background map walls, and no more adding of the two stat lists. Tested by the owner.
- Newer, not yet built or tested: terrain is read in the background (`Api/GameController.cs`), and the performance log
  times each terrain read and the parts of "Slow reads".

## Next steps

1. Check the map after loads, and `performance.log` for `terrain:` and `Slow reads` lines.
2. Compatibility review of the ExileCore2 and GameHelper2 layers: missing members and differing behaviour.
