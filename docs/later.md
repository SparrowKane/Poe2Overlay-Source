# To come back to

Things the owner has mentioned returning to (see `AGENTS.md`).

- Always at the top of the list: general performance, compatibility, functionality and bug fixes.
- Threat Warnings: ask for `data/ThreatWarnings.log`, tune the rules, add boss aids, then remove the log.
- Stash Search: check unique item names in game.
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
- Look into adding controller support (owner, 2026-12-24). The controller layout puts some panels elsewhere in the UI.

- Remind the owner: after meeting an Azmerian Spirit, send `data/AreaMap.log` (needed for spirit labels).

- Remove the temporary **Test star on uniques** switch in Item Overlay once the equipped toggle and the
  perfect-roll judging have been checked in game.

## Approved plugin work

Approved by the owner (2026-12-25). Follow "One plugin per kind of function" in `AGENTS.md`. References:
ExileCore2 and GameHelper2 (links in `AGENTS.md`).

No input needed:

- Main quest route: find the quest flags (the preferred method) once the quest tracker fallback is in. See
  `docs/handoff.md`.
- Atlas overlay: first version names and highlights maps. Still wanted from GameHelper2's Atlas2 and ExileCore2's
  ExileMaps: hiding completed maps, map content and routes (needs the node state from `atlas-nodes.txt`).
- ExpeditionIcons (exCore2): first version is in Area Map. Still wanted: what each marker holds, relic ratings, and
  the explosion radius and placement help. Its source opens (`ExpeditionIcons.cs`, `Icons.cs`): a marker's contents come
  from its `Animated` base entity and minimap icon name.
- WhereAreYouGoing (where monsters aim and walk): preferably part of Threat Warnings. First check that monster
  destinations can be read.
- On hold (owner cannot test, 2026-12-25): Currency Exchange prices in Item Overlay, with GameHelper2's LootValue as a
  reference. A `window-items.txt` recorded with the exchange open would help.
- HealthBars: first version is in Monster Overlay (text icons). Compare with WhatsAHealthBar
  (https://github.com/ParogDev/WhatsAHealthBar) for anything still wanted.

Send input, so the input sender and Input Limiter come first (see Ground rules in `AGENTS.md`):

- Input sender: mouse movement is in. Still to add when a plugin needs it: clicks with Ctrl or Shift held (moving
  items), and a shared check that an action is valid before it is sent.
- PickIt: pick up items by rules.
- Automatic skill use, with ReAgent as a reference: conditions such as casting a buff skill when its buff is missing,
  or using a skill when a set number of monsters is nearby, optionally only counting those at, above or below a chosen
  rarity, and other conditions of that kind. Check what Auto Flask shares with it before building. It needs built-in
  checks so it never tries an invalid action, such as a skill that is on cooldown or not available.

## In-game checks

Come back to these when no changes or recommended work are pending (see `AGENTS.md`).

- Area Map rooms: on entering an area, `data/AreaMap.log` shows a room count above 0, room places (such as "Rust" in
  The Red Vale or Areagne's Hut in The Grelwood) are where they should be, and the orange line leads to obelisks that
  have not loaded yet.
- Area Map, **Main Quest Route**: the orange line leads the right way for each Act 1 main quest and objective; send the
  objective wording and `data/AreaMap.log` where it is missing or wrong.
- Area Map, **Main Quest Route** in Act 2: the line leads the right way, above all to Rathbreaker, Azarian, the
  Ancient Seals, Zalmarath and Rudja, and from The Dreadnought's Wake; send the objective wording and
  `data/AreaMap.log` where it is missing or wrong.
- Area Map, **Main Quest Route**: with several main quests showing, the line finishes what is in the current area
  first; Desert Map objectives lead back to the Caravan; in Valley of the Titans it moves on from each Ancient Seal
  walked up to, and the seals are still right after they are activated.
- Item Overlay ground drops: a remembered watched item still shows once, not twice, when you go away and come back.
- Entity Overlay: labels and ids still show on the closest entities.
- Item Overlay prices: values still show for each league chosen, and `poeninja.log` has no `discarded` lines.
- Area Map: route lines differ clearly from the wall colour; rewards stay labelled after a place has been on screen.
- Settings window: labels are in title case, hand-drawn buttons included.
- Item Overlay: no price boxes in the quad tab; **Price Boxes in Quad Tabs** turns them on. Normal and special stash
  tabs still show them.
- Item Overlay star (**Test Star on Uniques**): bottom right of the item, not overlapped by the price box.
- Item Overlay: no `rolls of` lines in the console.
- (Owner cannot test the Atlas at present.) Atlas Overlay: names sit on the right nodes and follow when dragging and zooming. Press **Record Atlas Nodes** and
  send `atlas-nodes.txt`, noting a few maps that are completed, open and locked.
- (Owner cannot test expeditions at present.) Area Map, expedition: markers, relics and the detonator appear in the right places; relic modifiers show
  `+` or `-` correctly; send `data/AreaMap.log` after an encounter.
- (Owner will do this later.) Monster Overlay: ignite, chill, freeze, shock, poison, bleed, exposure, armour break and curses show the right icon.
  For a missing one, send `data/EntityBuffs.txt` taken while a monster has the effect.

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
