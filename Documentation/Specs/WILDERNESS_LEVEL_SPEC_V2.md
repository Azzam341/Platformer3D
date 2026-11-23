# Wilderness Level Spec V2 (teaching sequence, pits and water)

Builds on `WILDERNESS_LEVEL_SPEC.md` (v1, kept as history). Same scene `Assets/Scenes/Wilderness.unity`, same builder `Assets/Editor/WildernessLevelBuilder.cs`. Anything not mentioned here stays as in v1: hazards `HazardBase`/`SpikePatch`/`FallingRockZone`/`RotatingSweeper`, `LevelEnd`, `EncounterGroup`, dressing recipes and materials, DamageSource rules, validation V1-V14 (modified in Section 7). Coordinates are world metres, +Z up in the map, yaw 0 = +Z. No game code here, pseudo-code only.

Owner direction: introduce one thing at a time, slowly: plain path, water, spikes, water+spikes, pits, pit+falling rocks, sweeper; enemies interleaved the same way. Deep water and pits cost health and return the player to the bank. No respawn on death (pause then Main Menu) stays.

## 1. Move math (the fairness yardstick)

Flat jump airtime about 0.66 s (rise 0.38 s at gravity 25, fall 0.28 s at 45). Walk jump reach 2.6 m, sprint jump 5.0 m. **Rule: required gap (edge to edge) is at most 75% of the reach of the move being taught: 1.95 m for a walk jump.** Hover: `maxHoverDuration` is 0 in the scene (no cap), descent 1.5 m/s, `hoverAirControl` 0.85, so airtime from a jump is about 0.38 + 1.2 = 1.6 s: reach about 6.3 m at walk, about 11.9 m at sprint (upper bound). v2 has NO hover-required gap (advanced, optional). Hover can skip the 1.2/1.5/1.9 m gaps and the 10.5 m pond (accepted as skill, A3); every pit that must be a bridge is at least 14 m wide (above sprint-hover 11.9 m), so a bridge cannot be skipped.

## 2. Teaching sequence

Each beat: one new idea, safe intro, variation, then combination. Rests (R) have an anchor, no enemy within 15 m, no hazard within 8 m.

| # | Beat | New idea | Safe intro, then variation | Why here |
|---|---|---|---|---|
| B0 | Start (0,-72) | Controls | Open flat area, log toy `Log_Start`, no threats | Orientation |
| B1 | Plain path | Follow the trail | 25 m dirt trail, signpost, nothing happens | Nothing to fear before the first lesson |
| B2 | Walker 1 | One chaser | Single walker on a flat, cover-free disc, no hazards | Combat is taught on plain ground before terrain can punish |
| B3 | Water I | Deep water costs health | Stream 1.2 m (46% of reach), fall damage reduced to 10; then stream 1.9 m (73%), damage 20 | Smallest possible jump first; the first mistake is cheap |
| B4 | Water II | Stepping stones, logs | Pond 11.4 m wide, two lanes: stones lane (3 stones, 1.5 m edge gaps), log+stone lane (log 6.5 m, then 1 stone). Gaps 58% | Same jump, now chained and with footing choice |
| B5 | Spikes | Timed floor | Single patch in the open 12 m corridor (bypassable), then a 6 m wide gorge with two full-width gates at 10 m spacing, phases 0 and 2.5 s | Hazard introduced alone on plain ground, then forced timing |
| B6 | Walkers 2 | Two chasers | 2 walkers on plain ground, no hazards inside | Revisit combat after a hazard, still no pits |
| B7 | Water + spikes | Combine | Lake 9.8 m, island 6x5 m with a spike plate (knockback 0), two 1.9 m jumps. Lanes 1.0 m either side of the plate | Both lessons known, so combining is fair |
| B8 | Pits I | Pit = water without the splash | Pit 1.5 m (damage 10), 8.5 m slab, pit 1.9 m | Re-teach "fall and return" for a new look, cheap |
| B9 | Swooper 1 | Aerial dive | v1 Encounter 3 reused, 1 swooper (`activeCount` 1), open sky, 48+ m from any pit or water | Taught in the safest possible place |
| B10 | Knock-in lake | Water is a weapon | Lake behind 2 walkers; knock them in with melee, or they fall in by themselves | Only after the player knows water and walkers |
| B11 | Bridge | Narrow crossing | Plain plank bridge over a 14 m pit, no hazards | Pit that cannot be jumped |
| B12 | Rockfall I | Timed drops | Bridge 14 m, one rock slot, period 6 s, green lamp shows the safe start | Rock timing alone, with a helper |
| B13 | Rockfall II | Rhythm | Bridge 16 m, three slots, period 9 s, lamp OFF | Reads markers by itself |
| B14 | Sweeper | Rotating bar | v1 `C3_SweeperTeach` corridor, 22 m from the nearest pit | Last new hazard |
| B15 | Final arena | Everything except pits | v1 Final arena unchanged in content (3 walkers, 2 swoopers, spikes, rock zones, sweeper), no FallZone inside | Mastery without a new rule |
| B16 | LevelEnd | | v1 clearing | |

Estimated time: walking about 830 m is 3 min, combat 5 min, hazards and retries 2 min: about 10 min. Rests with a one-use `HealPickup` (25 HP): H1 (66,3), H2 (-22,58), H3 (84,119), H4 (40,168), H5 (8,168). The level has no healing otherwise (Health.Heal exists, nothing calls it).

## 3. Layout

Terrain: origin (-110, 0, -30), size 220 x 24 x 240 (X -110..110, Z -30..210). Serpentine of four 12 m wide rows (floor), 55 m apart, joined by turn corridors at x=+-88, rows separated by raised cliff ridge (v1 border rule). Heightmap 1025, holes resolution 1024 (about 0.22 m cells). Floor Y rises 6.0 at start to 12.0 at end by arc length; every FallZone has 20 m of exactly flat route on both sides (flat core rule).

```
 z=165  R4 <--W--  [END]-FinalArena-Sweeper--PB3==PB2==PB1--<--+
                                                               |
 z=110  R3 -->E--  P1 P2 -SwooperArena--  R  KI(lake)------>---+
          +----<--(-88)                                        |
 z=55   R2 <--W--  WS(island)-W2arena--Gorge(2 gates)-Spk1-<---+   (turn x=+88)
          |
 z=0    R1 -->E--  Start-W1arena--S1 S2 Pond------------>------+
```

Route polyline (x,z): P0 (-72,0) start; (-45,0); (80,0); (88,10); (88,45); (80,55); (-80,55); (-88,65); (-88,100); (-80,110); (30,110); (42,121); (74,121); (88,112); (88,155); (88,165) turn arrives; (84,165); (-16,165) Final entrance; (-64,165) Final exit; (-72,165); (-82,165) LevelEnd.

Areas:

| Area | Centre (x,z) | R | Content |
|---|---|---|---|
| Start | (-72,0) | 12 | none |
| W1 (B2) | (-24,0) | 14 | walker E1_W (-12,5) yaw 250 (26 m from entrance (-38,0)) |
| Water I (B3) | S1 x 14.0-15.2, S2 x 24.0-25.9 | route | FallZones across full width |
| Pond (B4) | x 44.0-55.4 | route | stones lane z=+2.5, log lane z=-2.5 |
| Spikes (B5) | Spk1 (62,55); gorge x 56..30 (6 m wide) | | Gates `Gate_A` x 48 (phase 0), `Gate_B` x 38 (2.5 s). Each gate = two 3x3 patches at z 53.5 and 56.5. Damage 12, knockback 6 |
| W2 (B6) | (4,55) | 15 | walkers (-2,62) yaw 70, (-4,46) yaw 100 (entrance (19,55): 21.4, 23.6 m; A-B 16.1) |
| WS (B7) | lake x -34.0..-43.8, island x -35.9..-41.9 z 52.5..57.5 | | plate `WS_Spike` (-38.9,55), damage 10, knockback 0 |
| Pits I (B8) | P1 x -62.0..-60.5, P2 x -52.0..-50.1, slab -60.5..-52 | route | |
| Swooper 1 (B9) | (-8,110) | 18 | swooper hover at (0,118) (27 m from entrance (-26,110)); slot B off |
| KI lake (B10) | arena (54,110) R24; lake centre (62,106) rx 9 rz 8 (z 98..114); route skirts the north shore z=121 | | walkers K_A (50,104) yaw 90, K_B (50,114) yaw 90 (entrance (30,110): 20.2, 20.4 m; A-B 10.0). Cover rocks none |
| PB1 (B11) | pit x 80..66 z=165 | | plain bridge 2.0 m wide |
| PB2 (B12) | pit x 58..44 | | `BridgeRockfall` 1 slot |
| PB3 (B13) | pit x 36..20 | | `BridgeRockfall` 3 slots |
| Sweeper (B14) | hub (-2? see rule) (6,165) | | `C3_SweeperTeach` armLength 3.0, speed 30, corridor 12 m |
| Final (B15) | (-40,165) R24 | 24 | v1 Final slots transformed (dx,dz) -> (-40-dz, 165+dx), yaw -> yaw-90. Entrance (-16,165) |
| LevelEnd | (-82,165) | 10 | v1 clearing, trigger box centred on it; beacon at (-90,165) |

(Sweeper hub is at (6,165): 14 m from PB3's near edge x=20, minimum 12 m.) Slabs between pits: PB1/PB2 8 m, PB2/PB3 8 m; slab x 88..80 and 20..8 host anchors.

v1 dressing rules apply (3 m keep-out from route, cover rocks outside spawn lanes, no collidable props on the bridge or over a pit, density table). New dressing: reeds and flat lily pads (no collider) on water banks, 0.3 m non-colliding rock lip around pits (hides hole-cell jaggedness). Remove v1 Encounter 1/2 arenas, hazards and cover (replaced by W1, W2, KI); v1 Encounter 3 becomes B9; v1 C1 spike teach becomes Spk1.

## 4. New systems

### 4.1 Terrain pits and water basins (builder)
- Pit: `TerrainData.SetHoles` over the rectangle (pit width along route x full corridor width + blend, extending into the cliff wall so there is no flank). TerrainCollider honours holes. Under each hole a generated mesh `PitVoid` (inward-facing box, 16 m deep, extends 0.4 m beyond the hole under the terrain to hide seams), material `WL_PitWall` Unlit, vertex colour from #2A2A33 at the rim to black at -8 m, black floor at -16 m. No global fog change. 14 m+ wide rim stones are non-colliding. It reads as bottomless because the walls fade to black before any floor is visible.
- Water: heightmap basin carved 2.4 m below bank with 70 degree banks (not climbable, slopeLimit 45), basin floor painted Rock tinted teal. Surface: subdivided plane (4x4) at bank Y - 0.55, material `WL_Water` URP/Lit Transparent, base #3FA7D6 alpha 0.72, smoothness 0.9, tileable ripple texture `WaterRipple.png` generated 128 px. `WaterSurface` component scrolls UV (0.04, 0.02)/s (cost negligible). Bank edge strip painted Dirt 0.8 m.
- Colour language: water blue with surface, pits black with warm rim. Never a surface on a pit, never a void under water.

### 4.2 FallZone (`Assets/Scripts/Hazards/FallZone.cs`, extends `HazardBase` for gizmos only)
Trigger BoxCollider volumes (kinematic, `isTrigger`) covering the basin or hole. Water trigger top = surface - 0.9 m (player sinks to the chest first); pit trigger top = bank - 3.0 m (about 0.37 s of falling). Trigger bottom 6 m below top. Crossing structures (stones, logs, decks) have their top at bank level, so standing on them never overlaps the trigger.

Player timeline (unscaled where noted):
```
t=0.00 enter trigger  -> TakeDamage(playerDamage, ignoreIFrames:true); SetInputEnabled(false);
                         water: splash prefab at (x, surface, z) + splash clip; pit: whoosh clip fading out;
                         camera Shake(0.15, 0.2); ScreenFader out 0.25 s
t=sinkDelay (0.45 water / 0.30 pit): if Health.IsDead -> stop (normal death flow, no teleport)
                         else TeleportTo(anchor.spawnPoint, anchor.yaw) ; camera snap ; fade in 0.3 s
t=inputLock (0.6)     -> SetInputEnabled(true)   (the 1.0 s I-frame started at t=0 covers until t=1.0)
re-entry guard while busy.
```
Enemy: `Health.Kill()` (bypasses I-frames), splash/whoosh, `enemyCleanupDelay` 1.5 s then deactivate. Anything else (Rigidbody, projectile): `SetActive(false)` after 0.5 s. Swooper cannot touch (25 m rule).
Fields (defaults): `kind` Pit|Water, `playerDamage` 20 (S1 and P1 instances: 10), `ignoreIFrames` true, `sinkDelay` water 0.45 / pit 0.30, `fadeOut` 0.25, `fadeIn` 0.3, `inputLock` 0.6, `anchors` RespawnAnchor[] (entry bank, exit bank), `splashPrefab`, `splashClip`, `enemyKill` true, `enemyCleanupDelay` 1.5, `surface` Transform (water only).

### 4.3 Respawn anchors (`Assets/Scripts/Level/RespawnAnchor.cs`)
Explicit anchors on solid flat ground, trigger box 6x4x6 plus a `spawnPoint` child and `yaw` (route direction). Player entering marks it active with a time stamp (cyan ring #7FE8FF brightens once, soft chime). On a fall the zone returns the player to the most recently activated anchor **among its own `anchors`**, or `anchors[0]` if none.
Why not "last grounded position": it would pick a stone, plank, island rim or a deck under the next rock; it fails after hover or knockback; and it can sit in a hazard footprint. Explicit anchors are always safe, clear of edges by at least 3 m and checked at build time. Walking back over a bank re-activates the exit anchor, so backtracking falls return correctly. Bridges, stones, logs and the island have no anchors; falling from them returns to the nearest bank anchor of that zone. Shared slabs share one anchor.

Anchors (entry/exit per zone): S1 A1 (8,0), A2 (19.6,0); S2 A2, A3 (34,0); Pond A3, A4 (62,0); WS A5 (-26,55), A6 (-52,55); P1 A7 (-72,110), A8 (-56,110); P2 A8, A9 (-42,110); KI lake A10 (36,115), A11 (84,116); PB1 A12 (84,165), A13 (62,165); PB2 A13, A14 (40,165); PB3 A14, A15 (14,165).

### 4.4 Bridge rockfall: new `BridgeRockfall : HazardBase` (`Assets/Scripts/Hazards/BridgeRockfall.cs`)
Chosen over extending `FallingRockZone`: the zone picks random points, stops at the ground and leaves rubble; the bridge needs a deterministic pattern with guaranteed safe windows and rocks that continue into the pit. Extending would add modes and risk the working v1 zones. Reuses `DamageSource` (EventOnly), marker prefab, boulder mesh, dust VFX and the same warning rules.
Per slot timeline: Warning 1.5 s (flat red ring #FF3B1F on the deck at slot position, radius 1.6, inner fill 0..1, charge sound) -> Fall 0.45 s (boulder from 20 m above to deck) -> Impact (one OverlapSphere radius 1.6 at deck+0.5, each hit `DealDamage`, dust+splinters, deck dips 0.05 m, thud) -> Continue 0.5 s through the deck into the pit, fading out below -8 m (no rubble, no collider on the boulder).
Knock-off: direction is sideways. Pseudo: `damageSource.transform.position = impact - bridgeNormal*side*1.0` where `side = sign(player lateral offset)` (default +1), so the standard direction (target - source) pushes the player across the 2 m deck.
Pattern (deterministic, all times from the start of the cycle, cycle starts when the player enters `activationRange` 40 m plus `firstDelay` 2.0 s):

| Bridge | Length | Slots (s from entry bank, impact time) | Period | Lamp |
|---|---|---|---|---|
| PB2 | 14 | (7.0, 0.0) | 6.0 s | ON |
| PB3 | 16 | (8.0, 0.0), (2.7, 1.5), (13.3, 3.0) | 9.0 s | OFF |

Fairness: simulating a walker at 4 m/s with half-window (1.6 + 0.35)/4 = 0.49 s, the safe start window is **5.0 s of 6 s (PB2)** and **5.2 s of 9 s (PB3, starts 1.3..6.5 s after the first impact)**; requirement at least 3.0 s at walk. Slot impact radius never reaches a bank (nearest edge 1.1 m on the deck). Fields: `length` 14, `bridgeWidth` 2.0, `period` 9.0, `slots[] {s, impactTime}`, `warningDuration` 1.5 (min 1.0), `fallDuration` 0.45, `dropHeight` 20, `impactRadius` 1.6, `damage` 10, `knockOffSpeed` 6, `contactInterval` 1.0, `firstDelay` 2.0, `showLamp` true, `designSpeed` 4.0, refs `damageSource`, `markers[]`, `boulder`, `startLamp` (green when a walker starting now is safe, amber last 0.8 s, red else), `dustPrefab`, `warningClip`, `impactClip`.

### 4.5 Crossings (static, generated)
- Stepping stone: 8-sided cylinder r 0.9, flat top at bank Y, BoxCollider 1.6 x 0.6 x 1.6. Centre spacing = 1.8 + edge gap (1.5) = 3.3 m. Pond lane N stones x = 46.4, 49.7, 53.0 (z +2.5), bank edges x=44.0 and 55.4.
- Log: visual cylinder dia 1.1, 6.5 m long; walkable BoxCollider 0.9 wide on top at bank Y. Pond lane S: log x 44.0..50.5 (z -2.5), then stone at x 52.9, then far bank (1.5 m gaps).
- Deck/bridge: BoxCollider 2.0 wide, deck top at bank Y, visual planks 0.2 m, posts every 4 m without colliders, no rails.
- WS island: flat top at bank Y, BoxCollider, 6 x 5 m.

## 5. Enemy and hazard rules for v2
- Spacing rules from v1 stay (same-encounter at least 10 m, walkers at least 18 m from the entrance, swoopers at least 23 m, enemy at least 20 m from the previous arena exit).
- Walkers must be at least 25 m (XZ) from any FallZone except the listed knock-in walkers K_A, K_B. Swoopers at least 25 m from every FallZone (swooper at (0,118) is 53 m from the lake). Final enemies are over 70 m from PB3.
- Hazards within 8 m of a FallZone have knockback 0 (WS plate), except BridgeRockfall which knocks off by design.
- Every hazard keeps warning before damage; `BridgeRockfall` windows as in 4.4; no hazard chains with another within 0.5 s.
- Knock-in design: K_A sits 3 m from the water edge on the player's approach side; the water is behind the walker as seen from the entrance, so a player who holds ground and melees pushes it in. K_B is 12 m from the water (control). Walkers that charge across the lake die by themselves: accepted and intended.

## 6. Player, camera, health changes (minimal, exact)
1. `Health.cs`: add `public void Kill()` (if dead return; `currentHealth = 0`; `Die()`), and an overload `TakeDamage(DamageInfo damage, bool ignoreIFrames)` where the existing method calls it with false; ignoring means skipping the `isInvulnerable` check only. `EnemyHealth` and `PlayerHealth` inherit it.
2. `PlayerController.cs`: add `public void TeleportTo(Vector3 position, float yawDegrees)`:
```
characterController.enabled = false;
transform.SetPositionAndRotation(position, Quaternion.Euler(0, yawDegrees, 0));
Movement.ResetVelocity(); Hover?.ForceStop(); Knockback?.ClearKnockback();
characterController.enabled = true;
cameraTransform.GetComponent<ThirdPersonCamera>()?.SnapToTarget(yawDegrees);
```
   Engineer verifies `Jump` holds no vertical state that survives (add a reset only if it does).
3. `PlayerKnockback.cs`: `knockback.Clear()` is currently called inside `OnDisable`; add a public `ClearKnockback()` wrapper.
4. `ThirdPersonCamera.cs`: add `public void SnapToTarget(float yawDegrees)`: `yaw = smoothYaw = yawDegrees; pitch = smoothPitch = startPitch; yawVelocity = pitchVelocity = 0; focus = target.position + targetOffset; focusVelocity = Vector3.zero;`
5. No changes to `PlayerInputHandler` (`SetInputEnabled` exists), `HitStop`, `DamageSource`, `PauseMenu`.

## 7. Builder and validation changes

Builder: rebuild `Level` with terrain holes, basins, water meshes, `PitVoid`, crossings, anchors, FallZones, rests and pickups; apply the Section 3 coordinates (v1 may nudge up to 1 m and logs it). Keep GUIDs; scene and build settings as in v1.

| Check | Change |
|---|---|
| V1 placement | add anchors, FallZones, bridges; terrain raycast for banks/slabs; holes/basins excluded |
| V2 flatness | skip basin and hole interior; require flat slabs (under 5 deg) 20 m each side of every FallZone |
| V3 slope, V4 clearance | skip route samples inside FallZone volumes; check the structures (deck, stones, logs) separately: flat and unobstructed |
| V5, V10, V12 | unchanged; V12 ignores bridge posts |
| V6 enemy spacing | new coordinates; add the 25 m from FallZone rule except `knockInWalker` slots |
| V7 lanes | casts ignore FallZone triggers |
| V8 swooper | unchanged; add N7 |
| V9 hazards | keep; add N8; gorge gate patches may touch gorge walls; `Spk1` bypass at least 1.5 m |
| V11 containment | flood fill treats holes and basins as non-walkable; must not reach terrain edge |
| V13 wiring | add: every FallZone has at least 2 anchors; `LevelEnd`, anchors, builder asset lists |
| V14 counts | walkers 1 + 2 + 2 + 3, swoopers 1 + 2 |

New checks:
- **N1 gap rule**: for every crossing, edge-to-edge gaps along each lane (raycast every 0.1 m) are at most 1.95 m for jump zones; bridged pits at least 14 m.
- **N2 anchors**: each FallZone has an anchor on entry and exit bank; anchor on solid ground, slope under 5 deg, at least 3 m clear of any hole, basin or zone edge (16 downward rays), at most 14 m from the zone edge, at least 4 m from hazard footprints, yaw along the route.
- **N3 coverage**: every hole cell and every basin cell below bank - 0.5 m is inside a FallZone trigger (0.5 m grid); no FallZone trigger overlaps walkable ground, stones, logs or decks (they sit above its top).
- **N4 mandatory crossing**: a flood fill with holes, basins and FallZones blocked cannot reach `LevelEnd`; adding the listed crossings and gaps of at most 1.95 m makes it reachable; no hole is narrower than 14 m except the listed jump gaps.
- **N5 bridge clearance**: no collidable dressing within 1 m of a deck or within 3 m of a rock slot above it; no crown over the pit.
- **N6 rockfall windows**: simulate walk 4 m/s and sprint 7.5 m/s over a full period at 0.02 s step; safe start window at least 3.0 s at walk; warning at least 1.0 s; no two impacts within 1.0 s; slot radius stays off banks.
- **N7 enemy separation** per Section 5; every knock-in walker is 2.5-6 m from water with the water on the far side from the entrance; K_A and K_B listed.
- **N8 knockback**: hazards within 8 m of a FallZone have knockback 0 except `BridgeRockfall`.
- **N9 readability**: water surface Y = bank - 0.55 +- 0.02, water trigger top = surface - 0.9, pit trigger top = bank - 3.0, every pit has `PitVoid`, every basin has a `WL_Water` surface.
- **N10 order**: arc length of first walker < first water < first spikes < first water+spikes < first pit < first bridge < first rockfall < first sweeper; no hazard type appears before its intro.
- **N11 rests**: R1 (4,0), A4, A5, A9, A11 and A14 slabs are at least 12 m long, with no hazard within 8 m and no enemy within 15 m (except none); five `HealPickup` positions on valid ground.

## 8. Files

New:
- `Assets/Scripts/Hazards/FallZone.cs`: pit and water kill/return trigger.
- `Assets/Scripts/Hazards/BridgeRockfall.cs`: deterministic bridge rock pattern.
- `Assets/Scripts/Level/RespawnAnchor.cs`: explicit safe return points.
- `Assets/Scripts/Level/HealPickup.cs`: one-use heal (calls `Health.Heal`).
- `Assets/Scripts/Level/ScreenFader.cs`: runtime unscaled fade (optional, falls back to no fade).
- `Assets/Scripts/Level/WaterSurface.cs`: UV scroll.
- `Assets/Level/Wilderness/` : `WaterRipple.png`, `WL_Water`, `WL_PitWall`, `PitVoid` and crossing meshes, `Assets/Prefabs/VFX/WaterSplash.prefab` (generated).

Modified: `Assets/Editor/WildernessLevelBuilder.cs` (full v2 layout and checks), `Assets/Scenes/Wilderness.unity` (rebuilt), `Assets/Scripts/Combat/Health.cs`, `Assets/Scripts/Player/PlayerController.cs`, `Assets/Scripts/Player/PlayerKnockback.cs`, `Assets/Scripts/Camera/ThirdPersonCamera.cs` (Section 6 only).

Scene hierarchy additions under `Level`: `Terrain`, `Water/` (surfaces), `Pits/` (PitVoid), `FallZones/` (S1, S2, Pond, WS, P1, P2, KI, PB1, PB2, PB3), `Anchors/` (A1..A15), `Crossings/` (stones, logs, decks, island), `Rests/` (pickups), `Hazards/` (Spk1, Gate_A, Gate_B, WS_Spike, PB2_Rockfall, PB3_Rockfall, C3_SweeperTeach, Final*), `EnemySpawns/` (Enc_W1, Enc_W2, Enc_Swoop, Enc_KnockIn, Final).

## 9. Acceptance checklist (static)
- [ ] Builder log shows V1-V14 and N1-N11 PASS, batch mode, `runInBackground` restored to 0.
- [ ] Section 6 changes are exactly the five listed; no other player or camera edit.
- [ ] All damage still goes through `DamageSource`/`Health.TakeDamage`; fall damage only via the new overload.
- [ ] Every FallZone has two anchors with the Section 4.3 coordinates; every hole and basin covered.
- [ ] `BridgeRockfall` has a serialized field with the stated default for each field in 4.4; PB2 lamp on, PB3 off.
- [ ] Beat order in the scene follows Section 2; `EncounterGroup` slot counts: W1 1, W2 2, Swoop 1, KnockIn 2, Final 3+2.
- [ ] Demo.unity, v1 spec, `LevelEnd` and `PauseMenu` unchanged.

## 10. Manual walkthrough (owner, in walk order)
1. Start and plain path are calm. 2. W1: one walker, easy to circle. 3. S1 (1.2 m): jump; if you fall, lose 10, return to A1 with a quick fade. 4. S2 (1.9 m) then pond: stones and the log lane both work; water looks like water, you sink to the chest before the reset. 5. Spk1 warns before it hits; gorge gates cannot be bypassed and are timeable. 6. W2: two walkers. 7. WS island: both jumps work, the plate is avoidable, no knockback into water. 8. P1/P2: pits look bottomless, you return to the slab. 9. Swooper: one dive, no pit anywhere near. 10. KI lake: melee knocks a walker into the lake; walkers that cross it die. 11. PB1 plain bridge, then PB2 with lamp: one rock per 6 s, knocked off means pit fall and return to A13/A14. 12. PB3 without lamp: rhythm readable. 13. Sweeper, then Final arena fair as v1. 14. Level Complete and Main Menu work; heal pickups work once; death still pauses to the menu.

## 11. Assumptions
- A1: `DamageInfo` has an `Amount` field; `DamageSource` uses its own transform position as the knockback origin (verify, otherwise pass the point in `DamageInfo`).
- A2: `PlayerJump` keeps no state that `PlayerMovement.ResetVelocity` fails to clear.
- A3: Hover skipping the jump gaps and pond is acceptable play; bridge pits are 14 m+.
- A4: Enemies stop chasing outside their detection range (so a fall zone is not entered by swoopers from afar); not verified.
- A5: Water splash and fall whoosh reuse existing Kenney/enemy clips with pitch change; no new audio import.
- A6: Terrain holes with a 1024 hole resolution are acceptable on the Android build.
- A7: Decision made (not blocking): five one-use `HealPickup` rests because there is no healing and falls cost 10-20; the owner may delete them in the Inspector.

## 12. Needs user decision
None.
