# Notes for AI assistants and other helpers

This folder is the project root. See `README.md` for how the project works.

**Before changing offsets or memory reads, or when something breaks after a game patch, read
`docs/verify-history.txt`.** It holds the results of the console's `verify` command; the latest run with no failures
is the known good state. After such a change, ask for a new `verify` run in game and compare.

References used by this project:

- https://github.com/exApiTools/ExileApi-Compiled
- https://github.com/Gordin/GameHelper2
- https://github.com/MordWraith/Gamehelper
- https://raw.githubusercontent.com/poe-tool-dev/dat-schema/refs/heads/main/dat-schema/poe2/_Core.gql
