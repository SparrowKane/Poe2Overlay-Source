# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-24. Delivered as `Poe2Overlay-handoff.zip` (notes only). Work is paused here at the owner's request.

## Start here

1. GitHub was at `0677e5f` when work paused. It lacks everything delivered since, in this order: `-stash-search`,
   `-update-all`, `-tab-position`, `-totals-guild-scan`, `-guild-search` and this handoff. The owner applied and ran
   them locally. Before changing code, check whether GitHub has been updated; if not, ask the owner to upload it or
   send the changed files. Do not build on the old copy.
2. Changed since `0677e5f`: `AGENTS.md`, `Poe2Overlay.slnx`, `README.md`, `docs/handoff.md`, `docs/later.md`,
   `plugins/StashSearch/` (new), `plugins/StashProbe/` (removed), `scripts/update-all.ps1` (new),
   `ServerDataReader.cs`, `MemoryReader.cs`, the Host's `Program.cs`, and the owner's stamped `config/offsets.json`
   (`build-20261224-041714`; do not overwrite it with an older copy).

## Where things stand

- Stash search: character tabs work. Ids follow tab position, not the tab (tab "1" was 165 first and 167 third), so
  results say "Tab position N" (id - 164), confirmed after moving the tab. Tab folders are untested.
- Guild stash: **Find guild stash tabs** works. It found 18 inventories outside the player's list; 301 items in 19 tabs
  were searched. `Straw Sandals unique` found one match (24x24, column 23, row 23) and `ruby` found 30, all in one
  24x24. The owner did not say whether columns and rows match the game; ask.
- That 24x24 is guild tab "4", 12th of 16 guild tabs (it holds the named uniques and jewels). Results call it "Found tab
  17": the numbers are address order, not tab position, and may differ between scans.
- 18 found is more than the 16 guild tabs, so some are not separate tabs (special tabs may use several inventories, or
  there are old copies). Not yet known which.
- Unique items match by base name only: Luminous Pace (Straw Sandals), Splinterheart (Recurve Bow), Calgyra's Arc
  (Ornate Buckler), Wings of Caelyn (Rusted Greathelm), Lochtonial Caress (Tempered Mitts) are in tab "4".
- Totals (**Show totals**): delivered, not yet confirmed against in-game stack counts.
- Performance log of 2026-12-24 to 19:09: no slow plugin or core lines from searching. Each scan took about 30 seconds
  and wrote hundreds of `memory: one read of 4194304 bytes` lines (about 33 ms each, on the scan's own thread).
- Tab names are not read. The owner cannot rename tabs for now but can set affinities (Currency, Delirium, Essence,
  Fragment, Waystone, Breach, Unique, Flask, Gem, Augment, Expedition, Ritual, Abyss, Relics).
- Threat warnings: own rules from RePoE mod ids; effect radius is not read. The log received covers only town.
- Map plugin: steps 1 and 2 done. No Azmerian Spirit entries in `AreaMap.log` yet, so their labels wait.
- Auto flask: confirmed working. The owner dropped ReAgent-style rules for now.
- `scripts/update-all.ps1`: confirmed working.

## Next task

Ask the owner what to do next. Open stash items, suggested order: confirm positions and totals; shorten the scan and
keep its reads out of the performance log; name or group guild results better; remove `invscan`; unique item names;
tab names; pricing.

## Earlier state still worth knowing

- Latest `verify` baseline: 2026-12-23 19:58, 11 of 11 passed. Ask for the built copy's `docs/verify-history.txt`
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
