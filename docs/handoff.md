# Handoff

Current state of the work, for the next session. Updated with every delivery (see `AGENTS.md`).

Last updated: 2026-12-23. Based on GitHub commit `25bf7ee`, which holds all earlier changes, tested by the owner.

## Last finished changes

Delivered as a zip, not yet built or tested:

- ExileCore2 layer: components are looked up again when an entity's components change; common ExileCore2 names added.

## Next steps

1. Compatibility review, rest: the GameHelper2 layer does not have GameHelper2's namespaces or static `Core`, so its
   plugins need edits to compile. Ask which plugins the owner wants to port before widening either layer.
2. Unchecked: whether values such as `HPPercentage` and `IsPeaceful` (towns only here) behave as in ExileCore2.
