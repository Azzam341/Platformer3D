# Wilderness Level Spec (build-ready)

Target: Unity 6000.5.0f1, URP 17.5, Input System, uGUI/TMP. New scene `Assets/Scenes/Wilderness.unity`, built procedurally by `Assets/Editor/WildernessLevelBuilder.cs`. No game-code in this document; pseudo-code only. Coordinates are world metres, +Z is "forward" along the route, yaw 0 = facing +Z, yaw 90 = facing +X. All Y values are sampled from the terrain by the builder (listed heights are the flat arena floor).

## 1. Layout

Terrain: origin (-60, 0, -20), size 120 x 24 x 320 m (X -60..60, Z -20..300). Route length ~295 m. Expected playthrough 4-7 min.

```
  z  x=-60 ... +60  (col 5 m, row 10 m)   w walker  s swooper  ^ spikes  R rock zone  X sweeper
 280 |          ..L.          |   L = LevelEnd clearing
 260 |          :::           |
 250 |        ..w.. s         |   FINAL ARENA (largest)
 240 |      ..R.^.R..         |
 230 |      ..w.X..w..        |
 220 |      ..^....^.         |
 200 |          :X:           |   corridor C3 (teach sweeper)
 170 |          .s..s.        |   ENCOUNTER 3 (open sky)
 160 |          .......       |
 150 |          ......        |
 120 |          ::            |   corridor C2
 110 |        ..w..           |   ENCOUNTER 2
 100 |       .^.R^w.          |
  90 |        .....           |
  70 |          ::^           |   corridor C1 (teach spikes)
  50 |           w..w         |   ENCOUNTER 1
  40 |          ......        |
  0  |          ..P.          |   START (P = player, faces +Z)
```
(Schematic only; the tables below are authoritative.)

Route polyline (centreline of the path), with floor heights Y0 (arena floors are flat at that height):

| # | Waypoint (x,z) | Meaning |
|---|---|---|
| P0 | (0,-4) | Player start, yaw 0, Y = ground + 0.05 |
| P1 | (0,14) | Start area exit |
| P2 | (4,26) | Encounter 1 entrance |
| P3 | (6,40) | Encounter 1 centre |
| P4 | (6,54) | Encounter 1 exit |
| P5 | (-2,70) | C1 mid (teach spike patch) |
| P6 | (-8,82) | Encounter 2 entrance |
| P7 | (-8,98) | Encounter 2 centre |
| P8 | (-8,114) | Encounter 2 exit |
| P9 | (-2,128) | C2 mid |
| P10 | (4,142) | Encounter 3 entrance |
| P11 | (6,160) | Encounter 3 centre |
| P12 | (6,178) | Encounter 3 exit |
| P13 | (0,194) | C3 mid |
| P14 | (-6,208) | Final entrance (C3 end) |
| P15 | (-6,230) | Final centre |
| P16 | (-6,254) | Final exit |
| P17 | (-2,264) | Approach to clearing |
| P18 | (0,278) | LevelEnd centre |

Areas:

| Area | Centre (x,z) | Radius | Floor Y | Enemies (default) |
|---|---|---|---|---|
| Starting Area | (0,0) | 12 | 6.0 | none |
| Encounter 1 | (6,40) | 15 | 6.5 | 2 walkers (slot for 3rd) |
| Encounter 2 | (-8,98) | 16 | 8.0 | 3 walkers + hazards |
| Encounter 3 | (6,160) | 18 | 7.0 | 2 swoopers |
| Final Arena | (-6,230) | 24 | 9.0 | 3 walkers + 2 swoopers + hazards |
| LevelEnd | (0,278) | 10 | 11.0 | none |

Corridors C1 (P4..P6), C2 (P8..P10), C3 (P12..P14): painted path 4 m wide, walkable floor 12 m wide. Gaps from last enemy of one arena to the first enemy of the next are over 28 m (Section 3).

## 2. Terrain

Player facts used: CharacterController radius 0.35, height 1.7, slopeLimit 45, stepOffset 0.3; jump 1.8 m; walk 4, sprint 7.5 m/s; EnemyWalker slopeLimit 50, stepOffset 0.3; Swooper slopeLimit 45.

- `Terrain` GameObject, `TerrainData` saved to `Assets/Level/Wilderness/WildernessTerrain.asset`. heightmapResolution 513 (mobile friendly, Android build exists), alphamap resolution 512, pixelError 8, basemap distance 120.
- Height pipeline (builder, deterministic seed `20261120`):
  1. Base = 6 m plus Perlin hills (amplitude 2.5 m, wavelengths 25 and 45 m).
  2. Route profile: floor height interpolated by arc length between area floor heights with smoothstep.
  3. Flat core: within 0.85 R of each arena centre, and within 3 m of the route centreline, height = profile exactly (max micro-noise 0.1 m; slope under 5 deg).
  4. Blend zone: 0.85 R to R+4 m (arenas) and 3 to 9 m from the centreline (corridors) lerps from flat to rolling hills. Slope in the blend zone must stay at or under 20 deg.
  5. Border: where distance to the "playable mask" (arena radius + 4, or corridor 9 m) exceeds 0, add `10 m * smoothstep(0, 8, d)`. The peak gradient is about 60 deg, over the 45 deg limit, so it cannot be climbed. Add 6 m of extra rise at the terrain edge.
- Max overall route climb Y 6.0 to 11.0; any corridor slope is under 5 deg.
- Terrain layers (generated 256 px PNGs in `Assets/Level/Wilderness/Textures/`, tile 6 x 6 m, no normal map): Grass #6FA843 (+-6% noise), Dirt #A9825A, Rock #7D8087.
- Painting: Dirt = `1 - smoothstep(1.8, 2.8, distToRoute)` with +-0.4 m edge noise, along the whole polyline (so each arena has a trail through it, not a dirt floor). Rock = slope over 35 deg. Everything else Grass.
- Backstop colliders: none invisible inside the playable area. A `BorderCliffs` ring of rock props sits on the cliff tops.

## 3. Areas

All distances "from entrance" are measured to the arena entrance point (the P in the route table). Enemy detection: walker 15 m, swooper 16 m.

### 3.0 Starting Area (safe)
Intent: orientation, test jump/hover/attack in peace. Open view of the first signpost and the dirt trail leading north.
- No enemies, no hazards. Dressing: 8 trees ring at R 11-16, 6 rocks (2 large, 4 small), 10 bushes, a small log `Log_Start` beside the trail at (5,6) as a jump toy.
- Props: `SignPost_Start` (-3.5, 16) pointing +Z.

### 3.1 Encounter 1: open dodge arena (teaches: chase, spacing, melee)
Entrance P2 (4,26). Arena is a clean flat disc with cover only at the lateral sides.

| Slot | Position (x,z) | Yaw | From entrance | Default |
|---|---|---|---|---|
| E1_Walker_A | (-2,46) | 163 | 20.9 m | on |
| E1_Walker_B | (14,48) | 204 | 24.2 m | on |
| E1_Walker_C | (6,55) | 184 | 29.0 m | off (count 2) |

Spacing: A-B 16.1, A-C 12.0, B-C 10.6 (min 10). Aggro starts when the player is ~7 m inside the arena.
- Cover (3 rocks, height 1.0-1.6 m, rounded, collider = sphere): (-8,36), (19,38), (0,52), all outside spawn lanes (rule in Section 5).
- Flow: first walker aggros, the second joins a few seconds later because of the spread; the arena allows circling.
- Knobs: `activeCount` 2 or 3, walker `moveSpeed`/`detectionRange` on the prefab instance.

### 3.2 Encounter 2: hazards plus walkers (teaches: positioning)
Entrance P6 (-8,82); Teach hazard `C1_SpikeTeach` in C1 at (0,68).

| Slot | Position | Yaw | From entrance | Default |
|---|---|---|---|---|
| E2_Walker_A | (-18,100) | 151 | 20.6 m | on |
| E2_Walker_B | (0,102) | 202 | 21.5 m | on |
| E2_Walker_C | (-9,111) | 178 | 29.0 m | on |

Spacing: A-B 18.4, A-C 14.2, B-C 12.7. Nearest E1 enemy slot (E1_C z 55) to E2 entrance: 28 m; E2 spawns are over 40 m from every E1 spawn.
- Hazards: `E2_Spike_A` (-15,95), `E2_Spike_B` (-1,96), `E2_RockZone` centre (-8,104) radius 5.5. The route line x=-8 stays hazard-free (spikes 7 m to each side); hazards bracket the left and right escape lanes and the back of the arena.
- Cover: 3 rocks at (-22,90), (6,92), (-1,110).
- Flow: walkers pull the player sideways; spikes and the falling rock zone punish standing or kiting on a hazard tile.

### 3.3 Encounter 3: swoopers, open sky (teaches: vertical threat, dodging a dive)
Entrance P10 (4,142). No collidable object or crown above 3 m inside r <= 0.9 R (16.2 m). Place Swooper root at ground + 4.0 m (hover height; copy the Demo Swooper instance's offset convention).

| Slot | Position | Yaw | From entrance | Default |
|---|---|---|---|---|
| E3_Swooper_A | (-1,165) | 168 | 23.5 m | on |
| E3_Swooper_B | (14,168) | 201 | 27.9 m | on |

Spacing A-B 15.3. Swoopers dive on a 6 s cooldown, so two give an alternating rhythm. Cover: 4 low rocks (1.2-2.0 m) at (-4,152), (16,154), (-6,172), (20,170) as dive-dodge screens. No hazards (the sky threat is the lesson).
Knobs: `activeCount` 1-2; swooper `hoverHeight`, `attackCooldown`, `swoopSpeed` on prefab instance.

### 3.4 Final Arena (hardest)
Entrance P14 (-6,208); first enemy over 28 m away.

| Slot | Position | Yaw | From entrance |
|---|---|---|---|
| F_Walker_A | (-18,232) | 155 | 28.6 |
| F_Walker_B | (6,234) | 203 | 30.5 |
| F_Walker_C | (-6,246) | 180 | 40.0 |
| F_Swooper_A (hover) | (-20,244) | 160 | 40.5 |
| F_Swooper_B (hover) | (10,246) | 202 | 41.8 |

Spacing: walkers 12.2/18.4/17.0; swoopers to nearest walker 12.2 and 12.6 (min 10). E3 swoopers (z up to 168) are over 60 m from these.
- Hazards: `F_Spike_A` (-18,222), `F_Spike_B` (6,222), `F_Spike_C` (-6,238), `F_RockZone_A` (-16,238) r 5, `F_RockZone_B` (4,240) r 5, `F_Sweeper` hub (-6,226).
- Cover: 5 rocks (1.2-2.0 m) at (-24,226), (12,226), (-22,214), (10,214), (-12,252).
- Flow: walkers arrive first while hazards cycle; swoopers join from the back; the sweeper makes the middle risky. Fighting near the edges is safe but cramped by cover.
- Knobs: `activeCount` per group, all hazard fields (Section 4).

### 3.5 Ending Area
Clearing (0,278) r 10, Y 11.0. Dressing: 6-rock stone circle at r 5 around the centre (no collider on the 3 front rocks so the entrance stays open), pillar beacon (see Section 5). LevelEnd trigger at the centre. No enemies. The nearest enemy spawn is over 33 m away.

## 4. Hazards

Shared rules (all types):
- Damage goes through `DamageSource` (target tag "Player", so enemies are unaffected). `contactInterval` is at least `PlayerHealth` I-frame duration (1.0 s; `Health.IFrameDuration`).
- A hazard always starts in Idle, and cycling begins only when the player is inside `activationRange` (default 40 m). This avoids hidden desync and unfair first hits.
- Warning durations have a hard floor in OnValidate (spikes 0.8 s, rocks 1.0 s); defaults are 1.2 s and 1.5 s.
- A hazard never fills more than 50% of a 12 m corridor, and never sits on the painted path of an arena entrance/exit. Hazard edges are at least 4 m from each other and 5 m from enemy spawns; phases are offset so two hazards do not strike within 0.5 s of each other.
- Hazard colours are saturated (orange #FF5A1F, yellow #E8B923) against the desaturated scenery, which is why they read.
- All hazard colliders are triggers or absent: no hazard blocks walkers, camera or player movement. Hazards do not damage enemies (assumption A5).
- Warning pulse: reuse `EnemyTelegraph` (emission pulse via MaterialPropertyBlock). Audio via a small 3D AudioSource inside the hazard base class. If `EnemyTelegraph` proves tied to `EnemySfx`, the engineer assigns `sfx` null and plays warning audio from the hazard instead.

New scripts, all under `Assets/Scripts/Hazards/` (namespace-free like the project):
- `HazardBase.cs`: abstract; fields `activationRange` 40, `phaseOffset` 0 s, `playerTag` "Player"; helpers: find player, `PlaySfx(clip, vol)`, range gizmo.
- `SpikePatch.cs`, `FallingRockZone.cs`, `RotatingSweeper.cs`.

### 4.1 SpikePatch (periodic spikes)
Timeline: Idle 2.0 s (spikes retracted, plate dull #3B3F46) -> Warning 1.2 s (spike tips peek 0.12 m, plate emission pulses orange #FF5A1F, pulse speeds up toward the end, tick sound) -> Active 0.8 s (spikes snap up in 0.08 s to 0.7 m; DamageSource enabled) -> Cooldown 1.0 s (retract 0.35 s; DamageSource disabled) -> Idle. Period 5.0 s.
Visual: base plate cube 3 x 0.08 x 3, 5 x 5 spikes (generated cone r 0.12, h 0.7, colour #D9DDE3). Trigger BoxCollider 3 x 1.2 x 3 at y +0.6.
Fields (defaults): `idleDuration` 2.0, `warningDuration` 1.2 (min 0.8), `activeDuration` 0.8, `cooldownDuration` 1.0, `phaseOffset` 0, `damage` 12, `knockback` 6, `contactInterval` 1.0, `spikeHeight` 0.7, `warningPeekHeight` 0.12, `riseTime` 0.08, `retractTime` 0.35, refs `spikeRoot`, `damageSource`, `telegraph`, `warningClip` (turret_charge), `activeClip` (projectile_impact).
Fairness: DamageSource is only enabled in Active, so a player standing on it in Warning has 1.2 s to leave; a player still inside when Active begins is hit once. Walking across during Idle is safe.
Instances: `C1_SpikeTeach` (0,68) alone and `phaseOffset` 0; `E2_Spike_A` 0 s, `E2_Spike_B` 2.5 s; `F_Spike_A` 0 s, `F_Spike_B` 2.5 s, `F_Spike_C` 1.25 s.

### 4.2 FallingRockZone (warning, then falling rock)
Timeline: Idle random 2.5-4.0 s -> Warning 1.5 s (a flat red ring marker #FF3B1F, alpha 0.35, radius `impactRadius`, with an inner fill growing 0 to 1, plus a charge sound at 0.7 pitch) -> Fall 0.35 s (boulder #8A6F5A from 12 m above to the ground) -> Impact (one `Physics.OverlapSphere`; every hit goes through `damageSource.DealDamage(collider)`; `Enemy_LandingDust` VFX; `swooper_land_thud` SFX) -> Rubble 0.6 s (boulder sinks, no collider) -> Cooldown 1.0 s.
Target point: random inside `zoneRadius` (seeded RNG), at least `minPointSpacing` 3 m from the previous point, always marked before it falls. It never targets the player directly, so at 1.5 s and walk 4 m/s the player can clear 1.8 m easily.
Fields (defaults): `zoneRadius` 5.5, `idleMin` 2.5, `idleMax` 4.0, `warningDuration` 1.5 (min 1.0), `fallDuration` 0.35, `rubbleDuration` 0.6, `cooldownDuration` 1.0, `impactRadius` 1.8, `dropHeight` 12, `damage` 18, `knockback` 8, `minPointSpacing` 3, `seed` 0 (0 = random), `groundMask`, `targetLayers`, refs `damageSource` (EventOnly), `marker`, `boulder`, `dustVfx`, `warningClip`, `impactClip`.
Instances: `E2_RockZone` (-8,104) r 5.5; `F_RockZone_A` (-16,238) r 5 `phaseOffset` 0; `F_RockZone_B` (4,240) r 5 `phaseOffset` 1.5.

### 4.3 RotatingSweeper (rotating obstacle)
Mechanic: a low bar rotates around a hub. Players jump it (jump 1.8 m vs bar top 0.7 m) or time their pass; motion is its own telegraph, and it spins up over 1.5 s when the player enters range.
Visual: hub cylinder r 0.5, h 0.9 (no collider, emissive pulsing ring), bar of 6 alternating yellow #E8B923 / dark #1F1F24 segments, emission 0.8. Bar centre height 0.45 m. Trigger BoxCollider (2 x armLength) x 0.5 x 0.5 on a kinematic Rigidbody, moved by `MovePosition/MoveRotation` in FixedUpdate. DamageSource Contact, always enabled.
Fields (defaults): `armLength` 4.5 (each side), `barThickness` 0.5, `barHeight` 0.45, `angularSpeed` 35 deg/s (tip 2.75 m/s), `direction` +1/-1, `spinUpTime` 1.5, `startAngle` 0, `damage` 10, `knockback` 8, `contactInterval` 1.0, refs `bar`, `damageSource`.
Instances: `C3_SweeperTeach` (-3,200) `armLength` 3.0, `angularSpeed` 30 (leaves at least 2.5 m bypass each side within the 12 m corridor); `F_Sweeper` (-6,226) default values, direction -1.

## 5. Environment dressing

Generated meshes (`Assets/Level/Wilderness/Meshes/`): `LowPolyCone` (8 sides, r 1, h 1), `LowPolySphere` (ico, 1 subdivision, 80 tris), `GrassTuft` (3 crossed blades), `SpikeCone` for hazards. Materials (`Assets/Level/Wilderness/Materials/WL_*.mat`, URP/Lit, smoothness 0.1, metallic 0), all flat colour:

| Name | Hex | Name | Hex |
|---|---|---|---|
| Trunk | #7A5230 | Crown A | #3E8E4B |
| Crown B | #5DAA55 | Pine | #2F6F4A |
| Bush | #4C9A45 | Rock Light | #9A9EA6 |
| Rock Dark | #6F737C | Grass tuft | #7DBB4A |
| Flower | #F2D04B / #F4F1E6 / #E87A9C | Wood (signs, log) | #8A5E3B |
| Hazard warn | #FF5A1F (emission 3.0) | Beacon | #7FE8FF (emission 2.5) |

Existing `Assets/Level/Materials` (Stone, Pillar...) are not needed and are not touched.

Recipes (random scale and yaw from the seeded RNG; rocks sink 20% into the ground):
- PineTree: Cylinder trunk (0.4 x 1.1 x 0.4, 2.2 m) plus 3 `LowPolyCone` tiers (r 1.6/h 1.8 at y 2.2, r 1.2/h 1.6 at 3.4, r 0.8/h 1.4 at 4.5). Scale 0.8-1.4. CapsuleCollider on the trunk only (r 0.25).
- RoundTree: trunk (0.45 x 1.0 x 0.45) plus sphere crowns r 1.7 at y 3.2, r 1.2 at (+-0.9, 2.8, +-0.5), r 1.0 at (0, 4.2, 0.4). Colour A/B mix. Trunk collider only.
- Rock: `LowPolySphere` scaled (1.4, 0.9, 1.2) x size 0.6-2.2, random rotation, 1-3 per cluster. SphereCollider (rounded so CharacterControllers slide).
- Bush: 3-4 spheres r 0.5-0.8 in a 1.2 m cluster. No collider.
- Tufts, flowers (5 per cluster, 0.1 m heads), pebbles (0.1-0.2 m): no collider, no shadows, combined into one mesh per 40 m chunk.
- Log (1.6 x 0.35), signposts (cylinder + cube arrow at each arena entrance, 3.5 m off the path), cliff-top rock walls (6-10 m stretched spheres with colliders) and a dense pine tree line (2.5 m spacing) along the border only.

Density per 100 m2 of dressing zone (trees / rocks / bushes / tufts / flowers):
Start 1.2 / 1.0 / 1.5 / 25 / 4; E1 0.6 / 0.8 / 1.0 / 20 / 3; E2 0.6 / 1.0 / 0.8 / 15 / 2; E3 0.3 / 0.5 / 0.5 / 18 / 3; Final 0.5 / 1.0 / 0.5 / 12 / 2; corridors 2.0 / 1.0 / 2.0 / 20 / 3. Budget: at most 450 trees, 300 rocks, 250 bushes, 1200 tufts, 250k triangles total; at most 1 draw per tuft chunk.

Keep-out rules (builder enforces by rejection sampling):
- Collidable dressing: at least 3.0 m + crown radius from the route centreline (so the camera's 4.5 m follow distance is not blocked and crowns do not hang over the path).
- No collidable dressing inside r <= 0.8 R of any arena, except the listed cover rocks.
- Cover rocks: outside every spawn lane (2 m wide capsule from each spawn to the entrance and to the arena centre), at least 2 m from hazard footprints, at least 4 m from spawns.
- Encounter 3 and Final: nothing above 3 m (including crowns) inside r <= 0.9 R.
- Hazard footprints: nothing within 1 m (even non-collidable).
- Terrain trees/rocks never replace the clear border band between playable mask and cliff.
- LevelEnd: beacon pillar (cylinder r 0.25, h 8, emission, no collider) at (0,285) plus a point light, visible from the Final exit.

## 6. LevelEnd

`Assets/Scripts/Level/LevelEnd.cs` on `LevelEnd` with a trigger BoxCollider 8 x 4 x 8 at (0, ground+2, 278).
- On player enter (tag "Player"), once: wait `showDelay` 0.8 s, then show a runtime-built overlay (same approach and colours as `PauseMenu`): TMP "LEVEL COMPLETE" and two buttons, "Main Menu" and "Play Again".
- Freeze like PauseMenu: `PlayerInputHandler.SetPaused(true)`, `Time.timeScale = 0`, `AudioListener.pause = true`, `HitStop.Cancel(); HitStop.Suspended = true`. Disable the scene's `PauseMenu` component so Escape cannot overlap. Restore these before loading a scene.
- Main Menu loads `titleScene`; Play Again reloads the active scene.
- Fields: `playerTag` "Player", `titleScene` "TitleScreen", `showDelay` 0.8, `message`, `canvasSortingOrder` 200, `completeClip` (optional, any Kenney clip), `font` (optional TMP font).
- Do not edit `PauseMenu.cs`; duplicate the small UI construction (accepted duplication, see assumption A7).

## 7. Hierarchy

```
Wilderness (scene)
  Main Camera (ThirdPersonCamera), Directional Light, Global Volume,
  Player (PlayerController + existing components), PlayerInput (PlayerInputHandler),
  EventSystem, MobileControls, HUD, PauseMenu        <- kept from Demo
  Level                                              <- builder rebuilds this root
    Terrain                         Terrain, TerrainCollider (WildernessTerrain.asset)
    Environment
      Trees / Rocks / Bushes / Details / Props / BorderCliffs   (each with per-area child groups)
    StartingArea                    Marker, PlayerStart, SignPost_Start, Log_Start
    Encounter_01                    ArenaMarker (centre, radius), Entrance, Exit, Cover_01..03
    Encounter_02                    same + Cover_01..03
    Encounter_03                    same + Cover_01..04
    FinalArena                      same + Cover_01..05
    Hazards
      Corridors   C1_SpikeTeach (SpikePatch), C3_SweeperTeach (RotatingSweeper)
      Encounter_02  E2_Spike_A, E2_Spike_B, E2_RockZone
      FinalArena    F_Spike_A..C, F_RockZone_A, F_RockZone_B, F_Sweeper
         each hazard: root(HazardBase subclass) > Visual, Trigger (Collider, DamageSource, optional EnemyTelegraph, AudioSource)
    EnemySpawns
      Enc1 (EncounterGroup)  E1_Walker_A, E1_Walker_B, E1_Walker_C   (EnemyWalker.prefab instances)
      Enc2 (EncounterGroup)  E2_Walker_A..C
      Enc3 (EncounterGroup)  E3_Swooper_A, E3_Swooper_B              (Swooper.prefab instances)
      Final (EncounterGroup) F_Walker_A..C, F_Swooper_A, F_Swooper_B
    LevelEnd                        LevelEnd, BoxCollider (trigger), Beacon, StoneCircle
```
Player at (0, ground+0.05, -4), rotation yaw 0; Main Camera set behind it (yaw 0).

## 8. New files

| Path | Purpose |
|---|---|
| `Assets/Scripts/Hazards/HazardBase.cs`, `SpikePatch.cs`, `FallingRockZone.cs`, `RotatingSweeper.cs` | Section 4 |
| `Assets/Scripts/Level/LevelEnd.cs` | Section 6 |
| `Assets/Scripts/Level/EncounterGroup.cs` | Justified helper: `activeCount` (int) activates the first N child slots in Awake and deactivates the rest, so the owner changes enemy counts in the Inspector without deleting objects; draws gizmos (arena radius, entrance, detection rings 15/16 m). No gameplay logic. |
| `Assets/Editor/WildernessLevelBuilder.cs` | Builder and validator |
| `Assets/Level/Wilderness/` | `Materials/`, `Textures/`, `Meshes/`, `WildernessTerrain.asset` (+ TerrainLayers) |

Builder behaviour: menu `Tools/Platformer3D/Build Wilderness Level` and `public static void BuildFromBatch()` (calls `EditorApplication.Exit(1)` if any validation fails). Steps: if `Wilderness.unity` is missing, copy `Demo.unity` to it; open it; delete `Terrain`, `ObstacleCourse` and all enemy instances; destroy `Level` and rebuild it; overwrite generated assets in place (keep GUIDs); position Player; save scene; set `Wilderness` as build index 2 (TitleScreen 0, Demo 1); set `gameScene` to "Wilderness" on the `TitleScreen` component in `TitleScreen.unity`; save. Do not touch Demo.unity. If a batch run changes `PlayerSettings.runInBackground`, restore 0.

## 9. Build-time validation (log `[Wilderness] PASS/FAIL name`)

| # | Check | Pass criteria |
|---|---|---|
| V1 | Placement | Every spawn, hazard, player start and LevelEnd raycasts onto terrain within 0.15 m of its Y and inside X -55..55, Z -15..295 |
| V2 | Arena flatness | 64 samples inside 0.85 R per arena: slope under 5 deg |
| V3 | Route slope | Samples every 1 m (+-2 m lateral): slope 20 deg or less, mean 12 deg or less |
| V4 | Route clearance | CapsuleCast (r 0.5, h 1.8) along the polyline every 0.5 m at lateral offsets -1.5/0/+1.5: no hit except terrain |
| V5 | Corridor width | Side raycasts 3 m each way from every centreline sample: no collider |
| V6 | Enemy spacing | Same-encounter pairs at least 10 m; spawns in different encounters at least 25 m (measured 28+ m); walkers at least 18 m, swoopers at least 23 m from their entrance; every enemy at least 20 m from player start and from the previous arena exit |
| V7 | Enemy lanes | CapsuleCast (r 0.5) from each spawn to the arena centre and to the entrance: no non-terrain hit |
| V8 | Swooper clearance | Upward SphereCast r 0.7 for 10 m and 8 horizontal casts of 4 m at the spawn: no hit; ray down hits terrain within 12 m; no crown renderer above 3 m inside 0.9 R of E3/Final |
| V9 | Hazards | On terrain, slope under 8 deg; at least 5 m from spawns; edges at least 4 m from each other and 8 m from entrances; corridor hazards cover at most 50% of width; timings meet floors; `contactInterval` at least 1.0; every `DamageSource` target tag is "Player" |
| V10 | Keep-out | No collidable dressing within 3 m of centreline; none inside hazard footprints or spawn lanes |
| V11 | Containment | Flood fill over the heightmap (1 m stride, slope 45 deg or less) from the player start never reaches within 4 m of the terrain edge |
| V12 | Camera | SphereCast r 0.25 backwards 4.5 m from every route sample at y+1.8: warn if it hits a non-terrain collider; fail above 2% of samples |
| V13 | Wiring | No missing scripts; PauseMenu and LevelEnd present; build settings [TitleScreen, Demo, Wilderness]; TitleScreen `gameScene` = "Wilderness" |
| V14 | Counts and budget | Default enemies: walkers 2 + 3 + 3, swoopers 2 + 2; dressing budget from Section 5 |

## 10. Checklists

Static acceptance (engineer/lead):
- [ ] Hierarchy matches Section 7; Demo.unity unchanged; Wilderness.unity added to build settings at index 2.
- [ ] Title Play loads Wilderness.
- [ ] Hazard scripts only damage through `DamageSource`; no new damage system.
- [ ] Every hazard field in Section 4 is serialized with the stated default and tooltip.
- [ ] `EncounterGroup.activeCount` changes enemy counts without deleting objects.
- [ ] Builder is re-runnable and V1-V14 pass in a batch-mode log.
- [ ] No code outside the listed new files was modified (except the TitleScreen scene field).

Manual play-test (owner), in walk order:
1. Spawn at start, facing the trail, camera behind, nothing aggros.
2. Walk north; no tree blocks the camera on the path.
3. Enter Encounter 1; only the nearer walker aggros first; there is room to circle.
4. Cross C1: the spike plate pulses and warns before hurting; a bypass exists.
5. Encounter 2: spikes and rock markers are readable; no hit without a visible warning.
6. C2 then Encounter 3: swoopers dive with their telegraph and no fly-in surprise; sky is clear.
7. C3 sweeper: jumpable and passable; Final arena is clearly harder but fair.
8. Walkers never get stuck on cover; no one falls off the edges; nothing escapes the border.
9. Reach the clearing: beacon visible; Level Complete shows; Main Menu works; Play Again reloads.
10. Frame rate feels fine on the Android build.

## 11. Assumptions

- A1: The Player GameObject is tagged "Player" (EnemyChaser finds it by tag; DamageSource targets it).
- A2: The Swooper starts at hover height if spawned 4 m above ground; the engineer copies the Demo Swooper's offset convention.
- A3: `EnemyTelegraph` can be used on hazards by assigning its renderers; if it needs `EnemySfx`, hazards play audio themselves.
- A4: Kinematic Rigidbody + trigger BoxCollider reliably raises OnTriggerStay for the player CharacterController.
- A5: Hazards do not hurt enemies.
- A6: Default URP Terrain Lit material is acceptable; the URP asset provides it.
- A7: Duplicating `PauseMenu` UI construction in `LevelEnd` is acceptable because `PauseMenu.cs` must not change.
- A8: Hand-picked coordinates are authoritative; the builder may nudge positions up to 1 m to satisfy validation but must log it.
- A9: Future only: checkpoints are not included (no respawn exists).

## 12. Needs user decision

None.
