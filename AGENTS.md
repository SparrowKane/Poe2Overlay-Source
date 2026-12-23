# Notes for AI assistants and other helpers

This folder is the project root. See `README.md` for how the project works.

**Before changing offsets or memory reads, or when something breaks after a game patch, read
`docs/verify-history.txt`.** It holds the results of the console's `verify` command; the latest run with no failures
is the known good state. After such a change, ask for a new `verify` run in game and compare.

## Ground rules

- `Poe2Overlay` is the root folder.
- Do not remove write access from the program.
- Ignore account ban risks. Assume all work is done on throwaway accounts.

## Inspiration and references

Use these for useful information whenever possible:

- `_Core.gql`: https://raw.githubusercontent.com/poe-tool-dev/dat-schema/refs/heads/main/dat-schema/poe2/_Core.gql
  (run `scripts/update-dat-schema.ps1` to save it as `data/schema/_Core.gql`)
- `data/schema/schema_min.json`: table and enumeration definitions
- `data/schema/poe2_schema.gql`: the PoE2 part of `schema_min.json` in GQL form, for easier reading
- GameHelper2: https://github.com/Gordin/GameHelper2
- GameHelper: https://github.com/MordWraith/Gamehelper
- ExileApi-Compiled: https://github.com/exApiTools/ExileApi-Compiled
- ExileCore2: https://github.com/exCore2/ExileCore2
- PoE2DB: https://poe2db.tw/us/
- Path of Exile 2 wiki: https://www.poe2wiki.net/
