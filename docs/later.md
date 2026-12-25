# To come back to

Things the owner has mentioned returning to (see `AGENTS.md`).

- Always at the top of the list: general performance, compatibility, functionality and bug fixes.
- Threat Warnings: ask for `data/ThreatWarnings.log`, tune the rules, add boss aids, then remove the log.
- Stash Search: check unique item names in game.
- Item Overlay price boxes are unreadable in the quad tab, above all on 1x1 items (owner, 2026-12-25). They must not be
  wider or taller than the item's slot. Options: remove them there, or switch them off for now. Held for the next set of
  changes after this one.
- Item Overlay star: move it from the centre right to the bottom right of the item (owner, 2026-12-25). Held for the next
  set of changes, together with the price boxes so the two do not collide.
- Stash tab names (not read yet). The owner cannot rename tabs for now; a distinctive name would help find them in
  memory. Tab affinities can be changed, if useful.
- Item Overlay, later from NinjaPricer: sound alerts by value; switches to skip pricing by
  item type; matching the league to the character. Prices in the Currency Exchange, if the other-window search misses it.
- Check whether GGG has added PoE2 stash access to its web API (PoE1 only as of 2026-12-24). The owner's goal is full
  guild stash information, including its total value, without opening each tab. No caching of viewed tabs for now.
- Item Overlay ground values: a baseline compared with the league's overall economy, if useful; the minimum is set by
  hand for now. Perfect rolls judging awaits a perfect-roll unique.
- Check what information can be accessed for the Currency Exchange and for player shop tabs.
- Like HighlightedItems (PoE1 ExileApi): move all inventory items into the stash tab being viewed, with a toggle to
  ignore any chosen inventory slot; if possible also into the guild stash tab being viewed. It sends input, so it goes
  through the shared sender and Input Limiter. Several moves from one key press breaks GGG's one-action rule.
- Porting or adapting ExileCore2 plugins, as well as GameHelper2 ones, into new hybrid plugins for this project.
- In-game checks below are skipped for now (owner, 2026-12-24).
- The performance log (`LogSpikes` in the Host's `Program.cs`) is wanted at least temporarily.
- The plugin gate is there "for now" and may be removed later (`RequireVerifiedBuild` in the Host's `Program.cs`).
- Test graphics device recovery with `dxcap -forcetdr` (administrator prompt, needs Windows' Graphics Tools). The owner could not run it on 2026-12-23.
- In a hideout, run `state` and check that the `WorldArea` id starts with `Hideout` (used by `IsHideout` and `IsPeaceful`). No hideout access on 2026-12-23.
- Check the console's `glory` command in game (current Glory against the skill icons; see `docs/glory-notes.md`). Required Glory can be added once that works. The owner could not test it on 2026-12-23.
- Input Limiter in game: the settings page says it is counting input and watching the game log; the kick line is in the PoE2 `logs/Client.txt` (seen so far only in PoE1 reports); after a real kick, the warning counts look right.
- Plugin candidates suggested after the map plugin, not yet approved: HealthBars
  against Monster Overlay; PickIt (the sender cannot move the mouse).

- Look into adding controller support (owner, 2026-12-24). The controller layout puts some panels elsewhere in the UI.

- Remind the owner: after meeting an Azmerian Spirit, send `data/AreaMap.log` (needed for spirit labels).

- Remove the temporary **Test star on uniques** switch in Item Overlay once the equipped toggle and the
  perfect-roll judging have been checked in game.

## Ideas

The owner's ideas, not yet implemented. Do not start one until the owner asks.

- **Character build guides**: see whether a build from a guide site (Mobalytics.gg, Maxroll.gg) can be read and shown
  in game, for example highlighting the passive nodes to take, or scoring how closely an equipped item matches the
  guide's required or recommended one (a percentage or similar).
  Possible overlay: the build's skills, each with its intended support gems, and next to each support the minimum
  "Uncut Support Gem" level it needs, for example in brackets.
  Starting point (web search 2026-12-23, not yet verified): the game has its own Build Planner that loads `.build`
  files (JSON) from `Documents\My Games\Path of Exile 2\BuildPlanner`, and both sites offer them. The game already
  shows passive hints from these, so check what it covers first. Item scoring depends on how much item detail the
  build data holds.
- **Damage conversion in item comparisons** (only if build item comparison is ever started): work out whether converting
  damage taken, such as physical to fire, cold or lightning, gives more or less effective health for the character.
  Usually better, but not with high armour or physical damage reduction and low resistances.
