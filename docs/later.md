# To come back to

Things the owner has mentioned returning to (see `AGENTS.md`).

- Work on specific plugins. The current focus is general performance, compatibility, functionality and bug fixes.
- The performance log (`LogSpikes` in the Host's `Program.cs`) is wanted at least temporarily.
- The plugin gate is there "for now" and may be removed later (`RequireVerifiedBuild` in the Host's `Program.cs`).
- Test graphics device recovery with `dxcap -forcetdr` (administrator prompt, needs Windows' Graphics Tools). The owner could not run it on 2026-12-23.
- In a hideout, run `state` and check that the `WorldArea` id starts with `Hideout` (used by `IsHideout` and `IsPeaceful`). No hideout access on 2026-12-23.
- Check the console's `glory` command in game (current Glory against the skill icons; see `docs/glory-notes.md`). Required Glory can be added once that works. The owner could not test it on 2026-12-23.
