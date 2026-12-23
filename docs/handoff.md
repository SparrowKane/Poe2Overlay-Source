# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-23. Based on GitHub commit `a5a6ce4`, which holds all earlier changes.

## Last finished changes

Delivered as zips, not yet on GitHub:

- Panels and the settings window scale with the game window. The owner confirmed both in game.
- Since that check: map and target labels, bars and markers scale too (`Graphics.At`), plugin ImGui text and spacing
  scale (`Api/ImGuiScale.cs`), and the font is loaded at the scaled size (Consolas).

The owner then found mostly correct results, except the ExileCore2 demo box being smaller than its text (it measured
before scaling). Fixed, not yet checked in game.

Test project results have not been reported.

## Next steps

1. Rebuild and check all drawings and text sharpness in a small window and in windowed fullscreen.
2. Once the display work is settled, get the data folder files (see `docs/later.md`).
3. Continue the compatibility and bug review.
