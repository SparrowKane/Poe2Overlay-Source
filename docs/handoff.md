# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-25. Delivered as `Poe2Overlay-equipped-toggle.zip`. The session stopped here.

## Start here

1. **Next task, chosen by the owner: stash pricing** (see "Next task" below). No code for it has been written yet.
2. Perfect rolls: new **Show on equipped items** toggle (`-equipped-toggle`), not yet checked in game. To check it, turn
   on **Test star on uniques** and switch the toggle with the inventory open.
   Confirmed (owner): star shape, size and position are fine; stash search totals are accurate, including split stacks.
   Still unconfirmed: whether the right items are judged perfect (the owner has no perfect-roll unique yet).
3. The owner's built copy `config/offsets.json` (`build-20261224-041714`) is newer than the source copy in
   `gameVersion` only.
4. The owner's `verify-history.txt`, sent separately (latest run 2026-12-24 20:06, no failures), is newer than the source
   copy's.
5. Owner's rule for perfect rolls: whatever is best for the player (most benefit, least detriment). Niche builds that
   want the opposite are left for now. The owner agreed to keep conversions, life costs and trap duration as higher is
   better.

## Drop alert: checked in game

Confirmed (owner): unique names, lines, remembered labels, clearing on pickup, values on currency, uniques, uncut gems
and Lineage gems, watched non-unique items with **Watch all uniques** off, and no currency alert below **Minimum value**.
All 42 names in the owner's `UncutGems` price file match the game data. Ordinary support gems (such as Armour Explosion)
have no price and are shown by rarity; the owner assumes they cannot be traded, so no change is wanted.

## Where things stand

- Stash search: character tabs work. Ids follow tab position, not the tab (tab "1" was 165 first and 167 third), so
  results say "Tab position N" (id - 164), confirmed after moving the tab. Tab folders are untested.
- Guild stash: **Find guild stash tabs** works. It found 18 inventories outside the player's list; 301 items in 19 tabs
  were searched. `Straw Sandals unique` found one match (24x24, column 23, row 23) and `ruby` found 30, all in one
  24x24. Columns and rows look accurate (owner).
- Owner says the tab display shows the proper tab name, "4". Tab names are not read by the code; if it matters, ask for
  the exact result line.
- Guild tabs, sub-tabs and pages are each a separate inventory, loaded only when opened (owner test: Currency + Waystone
  tier I page 1 gave 2; opening page 2 or tier II gave 3). After an area change a scan found 0 until they were opened
  again. Waystone tab: tiers 1-16, 6 pages of 12x8 each. Fragment tab: Fragments, Tablets, Trials.
- Found results are labelled by size, two most common item names and item count (memory order changed between scans:
  "Found tab 17" later read 21). Seen working in game.
- Unique names come from RenderItem art and `data/repoe/uniques.json`; confirmed in game (Dionadair). A unique with no match
  is logged with its art path (`[stashsearch] no unique name`). Test items: Luminous Pace (Straw Sandals), Splinterheart (Recurve Bow), Calgyra's Arc
  (Ornate Buckler), Wings of Caelyn (Rusted Greathelm), Lochtonial Caress (Tempered Mitts) are in tab "4".
- Totals (**Show totals**): counts confirmed accurate (owner), including split stacks; updates after a short delay.
- Guild scan: about 30 s before, 7.4 to 9.5 s now. Stutter during a scan not reported either way.
- `invscan` command removed.
- Tab names are not read. The owner cannot rename tabs for now but can set affinities (Currency, Delirium, Essence,
  Fragment, Waystone, Breach, Unique, Flask, Gem, Augment, Expedition, Ritual, Abyss, Relics).
- Threat warnings: own rules from RePoE mod ids; effect radius is not read. The log received covers only town.
- Map plugin: steps 1 and 2 done. No Azmerian Spirit entries in `AreaMap.log` yet, so their labels wait.
- Auto flask: confirmed working. The owner dropped ReAgent-style rules for now.
- `scripts/update-all.ps1`: confirmed working.

## Next task

**Stash pricing** (owner, 2026-12-25): put poe.ninja values on Stash search results and totals. Exact display is not
agreed yet, so propose it and ask before building.

- Prices and the rate-limited client are in `plugins/DropAlert/PoeNinja.cs`. Stash search must share those prices and
  request limits, not run a second client; how to share them is open.
- Priced so far (see `README.md`): currency and stackables, uniques (estimates when unidentified), uncut gems and
  Lineage gems. Rare and magic items have no price.
- Only tabs viewed in game (and guild tabs found by the scan) are known, so any total value covers those only.

## Earlier state still worth knowing

- Latest `verify` in the history file: 2026-12-24 17:31, 11 of 11 passed; owner reports later runs pass too. Ask for the built copy's `docs/verify-history.txt`
  before relying on it.
- `data/stat_names.json` comes from GameHelper2's `GameStats.cs`; regenerate after a patch.
- `docs/glory-notes.md` holds unverified Glory tracking notes (console command `glory`).
- Owner requirements: in-game testing is very limited; never attach to a new or second game instance without a restart
  of the Host; usable objects are labelled until used (not ordinary chests); checkpoints only while not active; no
  plugin input or memory writes unless the game is focused.
- Input Limiter: tests passed and checked with a fake kick line; a real kick not yet seen.
- The temporary `lock:` and `memory:` timing lines in the performance log are kept for now.

## Older notes and open items

1. Game patch of 2026-12-23 (build-20261223-022830, module size 0x5406000): `AreaInstance.AreaLevel` moved from
   0xCC to 0xD0. Checked in game: `verify` passes 11 of 11 and the value matches the game's Monster Level (26 in G2_6,
   where the area table says 21). `AreaHash` unchanged. `AtlasNode` and area level offsets match
   Gordin/GameHelper2 179a0a0 (signatures identical; MordWraith not yet updated). A Discord post reports Stats.dat and Animation.dat row shifts.
2. Per-frame drawing: reviewed and closed (120 FPS held; no change needed).
3. General performance, compatibility and bug fixes (not specific plugins, see `docs/later.md`).
4. GameHelper2 layer lacks GameHelper2's namespaces and static `Core`. Ask which plugins to port first.
5. ExileCore2 layer now matches ExileCore2.dll: HP and mana percentages exclude reserved amounts; `IsPeaceful` covers
   towns and hideouts (hideout = area id starting with `Hideout`; matches the area data; in-game check in `docs/later.md`).
