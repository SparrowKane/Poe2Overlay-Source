# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-24 (owner's break). Delivered as `Poe2Overlay-handoff.zip` (only this file and `docs/later.md`).

## Where things stand

- GitHub `ef70cc8` has everything up to and including `Poe2Overlay-flask-clean.zip`.
- Applied locally (the owner ran them) but not on GitHub at this time: `Poe2Overlay-threat-warnings.zip`,
  `-threat-warnings-fix.zip` and `-stash-probe.zip` (`plugins/ThreatWarnings/`, `plugins/StashProbe/`,
  `Poe2Overlay.slnx`, `README.md`). Ask whether the owner has uploaded them before editing.
- Threat warnings: own rules from RePoE mod ids (ThreatSense and DangerousEffects have no license file); effect radius
  is not read. The owner is playing with its log on; in-game feedback and `data/ThreatWarnings.log` are still to come.
- Stash probe, result of the owner's run (2026-12-24, 14:44 to 14:51): when the left panel opened, inventory 165
  (12x12, 5 items: Stocky Mitts, Jade Amulet, Stoic Sceptre among them) appeared, then 166, 167 and 168 (12x12, 0 items)
  about 0.5 to 1.5 s apart, which looks like one per tab clicked. Later openings added and changed nothing. So
  character stash tabs very likely show up in the server data inventories once viewed (not yet matched against what the
  tabs really hold). The log does not say whether the guild stash was opened; ask. Fallback for reading the open tab:
  the UI tree, as GameHelper2's LootValue does (no license file).
- Map plugin: steps 1 and 2 done, drawings confirmed accurate, a colour per route. Azmerian Spirit labels still wait
  for their paths from `data/AreaMap.log`. The repository's `data/targets.json` is for reference only.
- Auto flask: confirmed working, chat pause fixed, amounts verified (mana 226 includes a belt's 37%), queue verified.
  The owner dropped ReAgent-style rules for now.

## Next task

Stash access. Confirm with the owner whether 165 to 168 match their tabs and whether the guild stash was opened, then
ask what they want to do with it (search, pricing, totals). Remove `plugins/StashProbe` once answered.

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
