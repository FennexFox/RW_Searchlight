# Optics

Full explanation: `Source/README.md`. This lists what breaks when only one side is changed.

## Coupled copies

- Cone and falloff: `BeamPose` (`ConeShare`, `LitPart`, `Falloff`, `FadeFrom`/`FadeTo`), `Shaders/DS_BeamLight.glsl`, `Tests/BeamShadeReader.cs`. Constants are repeated by hand in all three.
- Shadow edges: sampled light (`BeamShadowGeometry`, `BeamGrid`) and drawn shade (`BeamShade`) follow one rule. Allowed differences are listed in the source guide and enforced by `Tests/Geometry/DrawnShadeTests.cs`.

## Separate questions, separate code

- Detection, alerts, manual targets: `BeamField.Clear`, `ClearRetainedRay`. Walls always block. The tower needs only an unroofed hostile in range.
- Where light goes: `BeamField.LightReaches`. Used only for candidate visibility and the sweep editor preview.
- Walls: turret rays end (`BeamGrid.Trace`), tower rays continue (`BeamGrid.TraceOver`).
- Lamp height: `Building_Searchlight.TurretLampHeight` / `TowerLampHeight` drive light. `AimHeightCells` drives only tilt speed. `DrawnHeadOffset` moves only the light drawn in the air.

## State

- `LightingIntegration` holds the only published light values, read by `GlowGrid` patches under a lock. New readers outside the simulation need the same lock.
- `LightingIntegration.withoutSearchlights` makes the glow patch skip this mod's light on the current thread. `AddedGlow` (suppression) and `LitMoveSpeed` (walking speed of hostiles) set it. Restore the previous value in `finally` or a finalizer, never plain `false`, because the uses can nest. A new patch that adds searchlight light must respect it too, or both effects are wrong.
- Failed patches: beams draw, nothing is lit, one logged error. Keep that path working.
- Overlapping beams: sampled light takes the maximum, the picture adds.
- `BeamShadowField` collects casters lazily after the aim moves. `ShadowCasters` must notice posture changes without movement.
- Shade goes to the GPU in a buffer because the engine makes a new texture for every texture change.
- Meshes and textures are created only in the main-thread draw call.
