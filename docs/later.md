# To come back to

Things the owner has mentioned returning to (see `AGENTS.md`).

- Work on specific plugins. The current focus is general performance, compatibility, functionality and bug fixes.
- The performance log (`LogSpikes` in the Host's `Program.cs`) is wanted at least temporarily.
- The plugin gate is there "for now" and may be removed later (`RequireVerifiedBuild` in the Host's `Program.cs`).
- Test graphics device recovery with `dxcap -forcetdr` (administrator prompt, needs Windows' Graphics Tools). The owner could not run it on 2026-12-23.
- In a hideout, run `state` and check that the `WorldArea` id starts with `Hideout` (used by `IsHideout` and `IsPeaceful`). No hideout access on 2026-12-23.
- Check the console's `glory` command in game (current Glory against the skill icons; see `docs/glory-notes.md`). Required Glory can be added once that works. The owner could not test it on 2026-12-23.

## Ideas

The owner's ideas, not yet implemented. Do not start one until the owner asks.

- **Input Limiter** plugin, needed before any plugin interacts with the game. It limits the total interactions
  passed to the game within any one second: mouse, keyboard, and anything a plugin sends to the game directly
  (memory writes included), all plugins together. Default 10 per second; the owner can change it.
  The limit is enforced by one shared sender in Core that every such interaction goes through; the Input Limiter plugin's setting
  controls what that limit is. Finish both before starting any plugin that may send input to, or otherwise act on,
  the game (see `AGENTS.md`). The framework sends no mouse or keyboard input today.
  The owner's own key presses and mouse clicks count towards the limit too.
  The owner's presses and clicks take priority over plugin actions: plugins get only what is left of the limit, and
  the owner's input is not blocked, except as below.
  If possible, handle forced disconnects for too many actions:
  - Caused by the owner's input (for example an auto-clicker clicking too fast): warn that this was the cause, and
    limit the owner's input as well for a short time (30 to 60 seconds). The temporary limit is a setting in the
    Input Limiter.
  - Caused by plugin actions: say so, and lower the allowed actions setting by one automatically.
  To check first: whether the program can tell a forced disconnect for too many actions from other disconnects. The
  cause may have to be worked out from the actions counted just before it.
  Design note: count only input that reaches the game window, and catch every press (a Windows input hook rather
  than checking key state now and then).
- **Character build guides**: see whether a build from a guide site (Mobalytics.gg, Maxroll.gg) can be read and shown
  in game, for example highlighting the passive nodes to take, or scoring how closely an equipped item matches the
  guide's required or recommended one (a percentage or similar).
  Possible overlay: the build's skills, each with its intended support gems, and next to each support the minimum
  "Uncut Support Gem" level it needs, for example in brackets.
  Starting point (web search 2026-12-23, not yet verified): the game has its own Build Planner that loads `.build`
  files (JSON) from `Documents\My Games\Path of Exile 2\BuildPlanner`, and both sites offer them. The game already
  shows passive hints from these, so check what it covers first. Item scoring depends on how much item detail the
  build data holds.
