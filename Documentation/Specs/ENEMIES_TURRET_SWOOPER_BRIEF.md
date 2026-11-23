# Lead Brief — Turret and Flying Swooper enemies (task ENEMY-002)

Author: main session (project lead). Date: 2026-11-20. Status: approved design, single source of truth.
Agents must not redesign this. Report deviations instead.

## Scope

Add exactly two enemy types: **Turret** and **Flying Swooper**. No third enemy, no unrelated features.
Do not modify existing gameplay scripts (`EnemyChaser`, player scripts, `Health`, `DamageSource`, ...).
Exception: none planned. If a change to an existing script becomes necessary, stop and report it to the lead.

## Existing systems to reuse (read these, do not duplicate)

| System | File | How the new enemies use it |
|---|---|---|
| Health, I-frames, death events | `Assets/Scripts/Combat/Health.cs`, `EnemyHealth.cs` | Both enemies have `EnemyHealth`. Subscribe to `Damaged`, `Died`. |
| Damage dealing | `Assets/Scripts/Combat/DamageSource.cs` | Projectile: `DamageSource` in `EventOnly` mode, `DealDamage(Component)`. Swooper: child hitbox `DamageSource` in `Contact` mode whose **collider** is enabled only during the swoop. |
| Damage data | `Assets/Scripts/Combat/IDamageable.cs` (`DamageInfo`) | Unchanged. |
| Melee hit area | `Assets/Scripts/Combat/Hurtbox.cs` | Trigger child so the player's `PlayerMeleeCombo` can hit the enemy. |
| Knockback | `Assets/Scripts/Combat/KnockbackMotion.cs` | Swooper only, applied while grounded (Landing/Resting). Turret is immune (stationary). |
| Enemy health bar | `HealthBarCanvas` child of `Assets/Prefabs/EnemyWalker.prefab` (`HealthBar` + `Billboard`) | Copy that child into the new prefabs; repoint `HealthBar.healthSource`. |
| Player lookup | `EnemyChaser.Awake` pattern: `FindAnyObjectByType<PlayerHealth>()` once in Awake | Same pattern inside the shared sensor. Never in Update. |
| VFX materials | `Assets/VFX/VFX_Particle.mat`, `Assets/VFX/VFX_Trail.mat` | Particle and trail visuals. |

Facts: player walk 4 m/s, sprint 7.5 m/s, jump height 1.8 m, gravity -25 (`PlayerMovement`, `PlayerJump`).
Player is tagged `Player`, uses a `CharacterController`, root holds `PlayerHealth` (i-frames default 1.0 s).
Walker contact damage is 10, walker health 60. Tag `Enemy` exists (scene instances of walkers use it).
Unity 6000.5.0f1, URP 17.5. In 6000.5 use `GetEntityId`, not `GetInstanceID`.
Never create Unity objects (e.g. `MaterialPropertyBlock`) in field initializers; create them in Awake.

## Script layout (new files only)

```
Assets/Scripts/Enemy/Shared/
  EnemyTargetSensor.cs    [Serializable] plain class: target resolve/validity/distance/line of sight
  EnemyTelegraph.cs       component: pulses emissive colour (MaterialPropertyBlock) + optional Light + optional AudioClip
  EnemyHitFlash.cs        component: flashes renderers on Health.Damaged
  EnemyDeathSequence.cs   component: on Health.Died disable DamageSources/Hurtboxes, burst VFX, shrink, deactivate
  EnemySfx.cs             component: thin AudioSource wrapper, Play(clip) null-safe with pitch jitter
Assets/Scripts/Combat/
  EnemyProjectile.cs      straight-flying projectile, SphereCast hit test, uses DamageSource (EventOnly)
Assets/Scripts/Enemy/Turret/
  TurretController.cs     state machine + rotation + firing decisions (logic only)
  TurretWeapon.cs         spawns projectiles from muzzle with spread; raises Fired event
  TurretPresentation.cs   status light colours, recoil, muzzle flash, telegraph, sfx (visual/audio only)
Assets/Scripts/Enemy/Swooper/
  SwooperController.cs    state machine + flight/dive/landing movement (logic only)
  SwooperPresentation.cs  Animator crossfades per state, procedural flap/tilt fallback, dust, telegraph, sfx
Assets/Editor/
  EnemyPrefabBuilder.cs   batch-mode builder: materials, VFX prefabs, projectile, Turret, Swooper prefabs, Demo placement
```

Rule: controllers contain no Animator/audio/particle code. They expose `CurrentState`, `event Action<State, State> StateChanged` (previous, next) and small read-only properties. Presentation components subscribe.

## Shared pieces

**EnemyTargetSensor** (serializable field inside each controller):
- `target` (Transform, optional; empty = `PlayerHealth` found once in `Init(owner)` from Awake).
- `detectionRadius`, `loseRadius` (≥ detection, enforced in `Validate()` called from `OnValidate`).
- `aimHeight` (aim point = target.position + up * aimHeight, default 0.9).
- `requireLineOfSight` (bool), `obstacleMask` (LayerMask, default Default layer only).
- API: `bool HasValidTarget` (exists, active, not dead), `float HorizontalDistance(Vector3 from)`, `Vector3 AimPoint`, `bool InDetection(Vector3 from, bool alreadyEngaged)` (uses lose radius when engaged = hysteresis), `bool HasLineOfSight(Vector3 eye)` (Raycast eye→AimPoint against obstacleMask, ignoring triggers and the target's own colliders).

**EnemyProjectile**: requires `DamageSource` (EventOnly). `Launch(Vector3 position, Vector3 direction, float speed, float damage, float knockback, float lifetime, GameObject ownerRoot)`. Moves in `Update` by `speed*dt`; before moving, `Physics.SphereCast` from current position along the step (radius = serialized `hitRadius` 0.15, mask = `hitMask`, `QueryTriggerInteraction.Ignore`). Skip colliders under `ownerRoot`. On hit: `damageSource.DealDamage(hit.collider)` (DamageSource already filters to tag Player), spawn optional `impactVfx` prefab, `Destroy(gameObject)`. Lifetime expiry: destroy. No pooling in this task (known limitation, low volume).

**EnemyDeathSequence**: on `Died`: disable every `DamageSource` and every `Hurtbox` collider in children, spawn optional `deathVfx` prefab at `vfxAnchor`, wait `delayBeforeShrink`, shrink `transform` scale to 0 over `shrinkDuration`, then `SetActive(false)`. Public `ResetSequence()` restores scale and colliders.

**EnemyHitFlash**: on `Damaged`, sets `_BaseColor`/`_EmissionColor` override via MaterialPropertyBlock on assigned renderers (auto-collect child renderers except ParticleSystemRenderer/TrailRenderer and except the health bar canvas) for `flashDuration` (0.1 s), colour white. Must also work with `Platformer/Vertex Color Lit` (just set both properties; missing properties are ignored).

**EnemyTelegraph**: `Begin(float duration)`, `End()`. Lerps emission colour of assigned renderers between `idleColor` and `warningColor` at `pulseFrequency`, scales a `Light` intensity, optional `warningClip` played once on Begin through `EnemySfx`.

## Turret

States: `Idle → Tracking → Telegraph → Firing → Cooldown → (Tracking | Idle)`, any → `Dead`.

- Idle: player not detected. Head slowly returns to rest yaw (rotationSpeed * 0.5).
- Tracking: yaw pivot rotates toward target at `rotationSpeed` (°/s, `Quaternion.RotateTowards` on the horizontal plane; optional pitch pivot clamped to ±`maxPitch`). Fire when ALL: distance ≤ `maxFiringRange`, angle(yaw forward, target dir) ≤ `aimTolerance`, line of sight (if required). Lose target beyond lose radius → Idle.
- Telegraph (`telegraphDuration`): rotation slowed to `rotationSpeed * attackTrackingMultiplier`; EnemyTelegraph pulses red. Cannot be cancelled by the player leaving range (commits), but cancelled by death.
- Firing: `burstShotCount` shots, `delayBetweenShots` apart. Each shot direction = current muzzle yaw forward, pitched toward the target aim point height at telegraph start (locked), plus random cone of `projectileSpread` degrees. Rotation still slowed by the multiplier → no perfect tracking.
- Cooldown (`burstCooldown`): no firing; rotation at `rotationSpeed * cooldownTrackingMultiplier` (default 0.5); presentation dims light / vents. Then Tracking (or Idle if lost).
- Dead: stops everything; EnemyDeathSequence handles visuals.

Turret parameters (Inspector, `[Range]`, grouped Detection / Rotation / Attack / Projectile / Recovery):

| Field | Range | Default | Reasoning |
|---|---|---|---|
| detectionRadius | 3–40 | 14 | Larger than firing range so the player sees it turn first |
| loseRadius | 3–50 | 18 | Hysteresis |
| maxFiringRange | 2–40 | 12 | |
| rotationSpeed (°/s) | 10–360 | 60 | Sprint circling at 4 m ≈107°/s outruns it; at 10 m ≈43°/s it keeps up |
| attackTrackingMultiplier | 0–1 | 0.15 | Near-locked aim while telegraphing/firing |
| cooldownTrackingMultiplier | 0–1 | 0.5 | |
| aimTolerance (°) | 1–45 | 8 | |
| maxPitch (°) | 0–60 | 30 | |
| telegraphDuration (s) | 0.1–2 | 0.6 | |
| burstShotCount | 1–10 | 3 | |
| delayBetweenShots (s) | 0.05–1 | 0.22 | |
| burstCooldown (s) | 0.3–6 | 2.2 | Sprinting covers ~16 m: clear approach window |
| projectileSpeed (m/s) | 2–40 | 11 | 12 m ≈ 1.1 s flight: dodgeable by sidestep |
| projectileDamage | 1–100 | 10 | Matches walker contact damage |
| projectileKnockback (m/s) | 0–20 | 6 | |
| projectileLifetime (s) | 0.5–10 | 3 | |
| projectileSpread (°) | 0–15 | 3 | |
| requireLineOfSight | bool | true | |
| health (EnemyHealth.maxHealth) | | 80 | Tougher than walker, stationary |
| EnemyHealth.iFrameDuration | | 0.25 | |

Turret hierarchy (built by EnemyPrefabBuilder):
```
Turret (root, tag Enemy)  EnemyHealth, TurretController, TurretWeapon, TurretPresentation,
                          EnemyHitFlash, EnemyDeathSequence, EnemySfx(+AudioSource 3D), CapsuleCollider (solid base)
├─ Model                  base mesh (static)
│  └─ YawPivot            rotates (yaw)
│     └─ PitchPivot       optional pitch
│        ├─ Head/Barrel   gun mesh (recoil target)
│        ├─ Muzzle        projectile spawn, +Z forward
│        └─ StatusLight   Light (telegraph / state colour)
├─ Hurtbox                trigger CapsuleCollider + kinematic Rigidbody + Hurtbox
└─ HealthBarCanvas        copied from EnemyWalker.prefab
```

## Flying Swooper

States: `Idle, Hovering, Telegraph, Swooping, Landing, Resting, TakingOff, Dead`.

```
Idle --player within detection--> Hovering
Hovering --cooldown ready & recovery done & target valid--> Telegraph
Telegraph --telegraphDuration elapsed--> Swooping   (target point locked HERE, at swoop start)
Swooping --ground contact / wall hit / passed target+landingDistance--> Landing
Landing --touchdown impact time (landingImpactTime) elapsed--> Resting
Resting --restDuration elapsed (counted from touchdown)--> TakingOff
TakingOff --reached takeOffHeight above ground--> Hovering (recovery timer starts)
Hovering/Idle --target lost or dead--> return home, Idle
any --Died--> Dead (falls with gravity to the ground, then EnemyDeathSequence)
```

Movement: root has a `CharacterController` (radius 0.4, height 0.8, center y 0.4). No gravity while flying.
At Awake, `Physics.IgnoreCollision` between this CharacterController and every collider under the player root,
so a dive never "lands" on the player's capsule. Damage comes only from the hitbox.

- Idle: hold position at home (spawn) point + hoverHeight above ground below home; gentle bob is presentation-only.
- Hovering: desired point = target feet + up*hoverHeight + horizontal offset of `hoverDistance` on the side the swooper currently is. Move toward it with `SmoothDamp`-style velocity capped at `hoverMoveSpeed`. Face the target (yaw only). Attack readiness: `attackCooldown` counts from the previous landing (and from first detection); `recoveryDuration` is the minimum hover time after take-off. Both must be satisfied.
- Telegraph: stop moving (velocity → 0 quickly), face target, EnemyTelegraph pulse + presentation shake/rise. Lasts `telegraphDuration`.
- Swooping: at state entry lock `swoopTarget` = target feet position (ground). Direction fixed = normalize(swoopTarget - position). Move at `swoopSpeed` along that direction with `controller.Move`. No steering. Hitbox collider enabled only in this state; `DamageSource` (Contact, damage = swoopDamage) — at most one hit per swoop (contactInterval ≥ 1). End conditions: `CollisionFlags.Below` or grounded → Landing; `CollisionFlags.Sides/Above` → Landing (falls); travelled distance > distance-to-target + `landingDistance` → Landing (falls straight down); safety timeout = (path length + landingDistance)/swoopSpeed + 0.5 s → Landing.
- Landing: gravity -25 until grounded (fall safety: if not grounded after 4 s or y < home.y - 30 → kill via health/teleport home; choose teleport to home ground + Resting). On touchdown: impact event for dust, timer `landingImpactTime`.
- Resting: grounded, gravity applied, no attacks, no movement except knockback (KnockbackMotion while Landing/Resting). Damage accepted normally. Hits do NOT shorten or end the rest.
- TakingOff: rise vertically at `takeOffSpeed` until feet are `takeOffHeight` above the ground point it rested on, then Hovering.
- Dead: hitbox off, gravity until grounded, EnemyDeathSequence shrink.

Swooper parameters (grouped Detection / Hover / Attack / Swoop / Landing & Rest / Take-off / Recovery):

| Field | Range | Default | Reasoning |
|---|---|---|---|
| detectionRadius | 3–40 | 16 | |
| loseRadius | 3–60 | 24 | |
| hoverHeight (m above target feet) | 1.5–10 | 4 | Above jump height 1.8 so it can't be hit casually |
| hoverMoveSpeed (m/s) | 0.5–15 | 4.5 | Keeps up with walking (4), sprint (7.5) escapes |
| hoverDistance (m, horizontal) | 0–10 | 3.5 | Dive angle ~50° |
| attackCooldown (s, from last landing) | 0.5–15 | 6 | See resolution 7 |
| recoveryDuration (s, min hover after take-off) | 0–5 | 1.2 | No immediate repeat attacks |
| telegraphDuration (s) | 0.2–2 | 0.75 | |
| swoopSpeed (m/s) | 3–30 | 12 | ~5.3 m dive ≈ 0.45 s |
| swoopDamage | 1–100 | 15 | Bigger than a projectile: slower, readable |
| swoopKnockback (m/s) | 0–20 | 9 | |
| collisionRadius (m) | 0.2–2 | 0.7 | Hitbox SphereCollider radius |
| landingDistance (m, max overshoot past locked target) | 0–6 | 2 | |
| landingImpactTime (s) | 0–1 | 0.3 | |
| restDuration (s, vulnerable) | 0.5–8 | 2.8 | Enough for a full 3-hit combo plus approach |
| takeOffSpeed (m/s) | 0.5–15 | 4 | |
| takeOffHeight (m) | 0.5–10 | 4 | |
| gravity | -80 – -5 | -25 | Same as player |
| health (EnemyHealth.maxHealth) | | 45 | Low health: punishable during rest |
| EnemyHealth.iFrameDuration | | 0.25 | |

Swooper hierarchy:
```
Swooper (root, tag Enemy)  CharacterController, EnemyHealth, SwooperController, SwooperPresentation,
                           EnemyHitFlash, EnemyDeathSequence, EnemySfx(+AudioSource 3D)
├─ Model                   visual (animated FBX or primitive fallback); Animator here if any
├─ Hitbox                  SphereCollider trigger (radius = collisionRadius, collider disabled by default),
│                          kinematic Rigidbody, DamageSource (Contact, targetTag Player)
├─ Hurtbox                 trigger CapsuleCollider + kinematic Rigidbody + Hurtbox
└─ HealthBarCanvas         copied from EnemyWalker.prefab
```

## Presentation (visual feedback requirements)

| Event | Turret | Swooper |
|---|---|---|
| Detect player | Status light green→amber, detect sfx | Screech sfx, eyes/emission amber |
| Tracking/hovering | Amber light, head turning visibly slow | Flap loop, faces player |
| Telegraph | Red pulsing light + emission (EnemyTelegraph), charge sfx | Rises slightly + shakes, red pulse, screech |
| Each shot / swoop | Muzzle flash particle, barrel recoil, shot sfx, projectile with trail | Dive pose (tilt toward direction), whoosh sfx, trail |
| Cooldown / landing | Light dims to blue-grey, vent particle optional | Dust burst on touchdown, thud sfx |
| Resting (swooper) | — | Grounded idle anim/pose, slow pulsing "vulnerable" tint optional |
| Take-off (swooper) | — | Flap burst sfx, upward motion |
| Damage | EnemyHitFlash + health bar | EnemyHitFlash + health bar (+knockback if grounded) |
| Death | EnemyDeathSequence burst + shrink | Falls, burst + shrink |

Animator (Swooper only): `SwooperPresentation` maps each controller state to an Animator **state name** (serialized string per state, empty = keep current) and calls `animator.CrossFadeInFixedTime(name, fade)` on `StateChanged`. No Animator parameters or transitions required, so controllers stay simple. If no Animator/clip exists, procedural fallback: wing transforms (optional) flap around local Z at `flapFrequency`, body pitches into the dive.
Verify `animator.HasState(0, Animator.StringToHash(name))` before crossfading.

## Assets

- Folders: `Assets/Models/Turret/`, `Assets/Models/Swooper/` (matches existing `Assets/Models/EnemyWalker/`), `Assets/Prefabs/` (enemy prefabs), `Assets/Prefabs/VFX/`, `Assets/Prefabs/Projectiles/`, `Assets/Audio/SFX/Enemies/`, `Assets/Materials/Enemies/`.
- Source priority as in `.claude/agents/asset-acquisition.md`. Free only. Licence checked.
- Fallback if no suitable model: builder constructs a primitive-based model (turret: cylinder base + box head + cylinder barrel; swooper: capsule body + two flattened wing cubes, procedural flap). Report it as a fallback, not as final art.
- Music: none.

## Scene placement

`EnemyPrefabBuilder` places one Turret and one Swooper in `Assets/Scenes/Demo.unity` (only if no object with that name exists), grounded via `Terrain.activeTerrain.SampleHeight` or a downward raycast:
- Turret at (596, ground, 452), facing +Z.
- Swooper home at (613, ground, 463).
Existing walkers are around (600–605, 460–464); player starts at (605, 0, 456); obstacle course at (610, 0, 452). Adjust a few metres if a position overlaps a collider, and report final positions.

## Process rules (all agents)

- No Unity MCP. No Play Mode, no Test Runner, no simulated input, no gameplay launch. The user tests.
- Unity batch mode allowed for asset processing only, Editor closed. Unity: `C:\Program Files\Unity\Hub\Editor\6000.5.0f1\Editor\Unity.exe`.
- Don't modify unrelated files. No commits.
- Report every Unity change with manual-reproduction steps.

## Lead resolutions (after ideation review, 2026-11-20)

These override anything above that conflicts. Spec assumptions A1–A7 in `ENEMIES_TURRET_SWOOPER_SPEC.md` are accepted except where changed here.

1. **Rest window** — `restDuration` is counted from touchdown and INCLUDES `landingImpactTime`. Vulnerable from touchdown to take-off start (2.8 s default).
2. **Swooper telegraph commits** — once Telegraph starts it always proceeds to Swooping, unless the swooper dies or the target becomes invalid (dead/destroyed/inactive) → then Hovering (and then Idle via the normal lost-target rule).
3. **Turret detection** — radius only. Line of sight is only a firing condition.
4. **Player death** — Turret: abort Telegraph/Firing immediately (no shots at a dead player) → Idle. Swooper: a swoop already in flight finishes (Landing → Resting → TakingOff), then returns home to Idle; no new Telegraph.
5. **Turret burst timing** — shot 1 on Firing entry; shots every `delayBetweenShots`; Cooldown begins right after the last shot.
6. **Fall safety teleport** — teleport to the home ground point, stay in Landing, and let the normal touchdown fire (dust/thud, impact timer).
7. **Swooper cooldown semantics** — `attackCooldown` counts from the previous swoop's touchdown; `recoveryDuration` is the minimum hover time after take-off. First attack after detection waits `recoveryDuration` only. **Default `attackCooldown` changed from 5 to 6** so it actually adds hover time at defaults (6 − (2.8 + ~1.0) ≈ 2.2 s hover).
8. **One hit per burst** — with the player's 1.0 s i-frames at most one projectile per burst lands. Intended (fair); documented as tuning note.
9. **Swooper hitbox** — the controller disables the hitbox collider on every exit from Swooping, including Died.
