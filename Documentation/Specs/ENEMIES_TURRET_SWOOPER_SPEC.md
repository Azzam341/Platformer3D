# Spec: Turret and Flying Swooper (task ENEMY-002-SPEC)

Source of truth for parameters, ranges, defaults, file layout: `Documentation/Specs/ENEMIES_TURRET_SWOOPER_BRIEF.md`. This file adds diagrams, per-state tables, edge cases and checklists only. Nothing here changes the brief. Names follow existing code (`Health`, `EnemyHealth`, `DamageSource.DealDamage(Component)`, `EnemyChaser` Awake lookup pattern).

Notation: `T` = `EnemyTargetSensor`. "Valid target" = `T.HasValidTarget`. "Engaged" = state is not Idle.

## 1. Turret state machine

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Tracking: T.InDetection(pos, false) i.e. HorizontalDistance <= detectionRadius AND valid target
    Tracking --> Idle: NOT T.InDetection(pos, true) i.e. distance > loseRadius, or target invalid
    Tracking --> Telegraph: distance <= maxFiringRange AND angle(yawForward, toTarget) <= aimTolerance AND (LoS OR !requireLineOfSight)
    Telegraph --> Firing: telegraphTimer >= telegraphDuration (commits, ignores range/LoS)
    Firing --> Cooldown: shotsFired == burstShotCount (cooldown starts right after last shot)
    Cooldown --> Tracking: cooldownTimer >= burstCooldown AND T.InDetection(pos, true)
    Cooldown --> Idle: cooldownTimer >= burstCooldown AND NOT T.InDetection(pos, true)
    Idle --> Dead: Health.Died
    Tracking --> Dead: Health.Died
    Telegraph --> Dead: Health.Died
    Firing --> Dead: Health.Died
    Cooldown --> Dead: Health.Died
    Dead --> [*]
```

## 2. Swooper state machine

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Hovering: T.InDetection(pos, false) AND valid target
    Hovering --> Idle: NOT T.InDetection(pos, true) or target invalid (flies home first, Idle on arrival)
    Hovering --> Telegraph: valid target AND attackCooldown elapsed (from last landing or first detection) AND recoveryDuration elapsed (from end of TakingOff)
    Telegraph --> Swooping: telegraphTimer >= telegraphDuration (commits, ignores range)
    Swooping --> Landing: CollisionFlags.Below OR grounded OR CollisionFlags.Sides/Above OR travelled > distToTarget + landingDistance OR timeout (path+landingDistance)/swoopSpeed + 0.5 s
    Landing --> Resting: grounded AND landingImpactTime elapsed since touchdown
    Landing --> Resting: fall safety (not grounded after 4 s OR y < home.y - 30) -> teleport to home ground first
    Resting --> TakingOff: restDuration elapsed since touchdown (hits never shorten/extend)
    TakingOff --> Hovering: feet >= takeOffHeight above rest ground point (recovery timer starts)
    Idle --> Dead: Health.Died
    Hovering --> Dead: Health.Died
    Telegraph --> Dead: Health.Died
    Swooping --> Dead: Health.Died
    Landing --> Dead: Health.Died
    Resting --> Dead: Health.Died
    TakingOff --> Dead: Health.Died
    Dead --> [*]: grounded, then EnemyDeathSequence finishes
```

## 3. Attack cycle timelines (defaults)

Turret: detect, track (variable), then fixed part below.

```mermaid
sequenceDiagram
    participant P as Player
    participant T as Turret
    Note over T: Idle
    P->>T: enters detectionRadius (14 m)
    T->>T: Tracking at 60 deg/s, light amber
    Note over P,T: Safe: approach, strafe, break LoS. Aim not yet within 8 deg or range > 12 m
    T->>T: Telegraph 0.6 s, red pulse, rotation x0.15
    Note over P: Dodge window A: leave firing line (turret can barely re-aim)
    T-->>P: shot 1 (t=0.00)
    T-->>P: shot 2 (t=0.22)
    T-->>P: shot 3 (t=0.44)
    Note over P: Projectile flight at 12 m = 1.1 s. Sidestep each. Only 1st hit damages if all land (player i-frames 1.0 s)
    T->>T: Cooldown 2.2 s, light blue-grey, rotation x0.5
    Note over P: Attack window: ~16 m sprint covered. Melee turret (80 HP) safely
    T->>T: Tracking again (cycle ~3.2 s + re-aim time)
```

Swooper: after landing = rest 2.8 (incl. 0.3 impact) + take-off ~1.0 (4 m at 4 m/s) + hover. `attackCooldown` = 6 s from touchdown (lead resolution 7), so hover ≈ 2.2 s ≥ recovery 1.2 s. First attack after detection waits `recoveryDuration` only.

```mermaid
sequenceDiagram
    participant P as Player
    participant S as Swooper
    S->>S: Hovering 4 m up, 3.5 m offset, follows at 4.5 m/s
    S->>S: Telegraph 0.75 s (stops, rises/shakes, red pulse, screech)
    Note over P: Dodge window: sprint away. Dive target locks at END of telegraph, so move after it ends to fool, or keep moving
    S->>P: Swoop ~0.45 s at 12 m/s, hitbox ON (1 hit max, 15 dmg)
    Note over P: Dodge window: be off the locked ground point (radius 0.7 m)
    S->>S: Landing 0.3 s, dust, thud, hitbox OFF
    Note over P,S: Attack window opens at touchdown
    S->>S: Resting 2.8 s from touchdown (vulnerable, 45 HP, full combo fits)
    S->>S: TakingOff ~1.0 s (still hittable if within reach)
    S->>S: Hovering recovery 1.2 s, then next Telegraph
```

## 4. Component interaction

```mermaid
flowchart LR
    subgraph Turret
      TC[TurretController] -- StateChanged(prev,next) --> TP[TurretPresentation]
      TC -- Fire request per shot --> TW[TurretWeapon]
      TW -- Fired event --> TP
      TC -- Begin/End --> TG[EnemyTelegraph]
    end
    subgraph Swooper
      SC[SwooperController] -- StateChanged(prev,next) --> SP[SwooperPresentation]
      SC -- enables/disables collider --> HB[Hitbox DamageSource Contact]
      SC -- Begin/End --> TG2[EnemyTelegraph]
    end
    TW -- Instantiate + Launch --> EP[EnemyProjectile]
    EP -- DealDamage(hit.collider) --> DS[DamageSource EventOnly]
    DS --> PH[PlayerHealth]
    HB -- OnTriggerEnter, Player tag --> PH
    EH[EnemyHealth] -- Damaged --> HF[EnemyHitFlash]
    EH -- Damaged --> HBar[HealthBar]
    EH -- Died --> DSq[EnemyDeathSequence]
    EH -- Died --> TC
    EH -- Died --> SC
    HR[Hurtbox trigger] -- player melee --> EH
    SC -- grounded only --> KM[KnockbackMotion]
```

| Event | Source | Listener | Result |
|---|---|---|---|
| StateChanged(prev,next) | Turret/SwooperController | Presentation | Light/animator/sfx/VFX per section 5 |
| Fired | TurretWeapon | TurretPresentation | Muzzle flash, recoil, shot sfx |
| Damaged | EnemyHealth | EnemyHitFlash, HealthBar | 0.1 s white flash, bar update |
| Died | EnemyHealth | Controller, EnemyDeathSequence | Controller -> Dead; sequence disables DamageSource and Hurtbox colliders, burst, shrink, SetActive(false) |

## 5. Per-state tables

Rule: controllers do no Animator/audio/particle work. "Presentation cue" is done by the presentation component on `StateChanged`.

### Turret (no Animator; procedural yaw/recoil. Animator state: n/a)

| State | Entry actions | Per-frame | Exit | Damage | Vulnerable | Presentation cue |
|---|---|---|---|---|---|---|
| Idle | none | Yaw returns to rest at rotationSpeed*0.5; poll detection | detection -> Tracking | none | yes | Light green |
| Tracking | none | Yaw toward target at rotationSpeed; pitch clamp +-maxPitch; check fire conditions | see diagram | none | yes | Light amber; detect sfx on Idle->Tracking |
| Telegraph | Lock pitch to aim-point height; `EnemyTelegraph.Begin(telegraphDuration)` | Yaw at rotationSpeed*0.15; timer | timer -> Firing; Died | none | yes | Red pulse, charge sfx |
| Firing | shotsFired=0; fire shot 1 immediately | Yaw at *0.15; fire next every delayBetweenShots; each shot = muzzle forward + pitch lock + random cone projectileSpread | 3rd shot fired -> Cooldown | Projectile only (10 dmg) | yes | Per shot: muzzle flash, recoil, shot sfx, trail |
| Cooldown | `EnemyTelegraph.End()` | Yaw at rotationSpeed*0.5; timer | timer -> Tracking/Idle | none | yes | Light blue-grey, optional vent |
| Dead | Stop all; no further shots | none | final | none (DamageSources disabled) | n/a | Burst + shrink (EnemyDeathSequence) |

### Swooper (Animator state names are serialized strings, crossfade via `CrossFadeInFixedTime`, only if `HasState`)

| State / Animator name | Entry actions | Per-frame | Exit | Hitbox collider | Vulnerable | Presentation cue |
|---|---|---|---|---|---|---|
| Idle / `Idle` | Hold home+hoverHeight | Position hold (bob is presentation-only) | detection | off | yes | Idle pose |
| Hovering / `Hover` | Start recovery timer if from TakingOff | SmoothDamp to hover point, cap hoverMoveSpeed; face target (yaw) | ready -> Telegraph | off | yes | Flap loop; screech + amber on first detect |
| Telegraph / `Telegraph` | Velocity -> 0; `EnemyTelegraph.Begin` | Face target; timer | timer -> Swooping | off | yes | Rise + shake, red pulse, screech |
| Swooping / `Swoop` | Lock swoopTarget = target feet; fix direction; enable hitbox collider | `controller.Move(dir*swoopSpeed*dt)`; check end conditions | see diagram | ON (15 dmg, knockback 9, max 1 hit) | yes | Tilt into dive, whoosh, trail |
| Landing / `Land` | Hitbox collider off; gravity -25 | Fall to ground; on touchdown raise impact event, start landingImpactTime | impact time -> Resting | off | yes | Dust burst, thud |
| Resting / `Rest` | none | Gravity; knockback allowed; rest timer | timer -> TakingOff | off | yes (main window) | Grounded pose, optional slow tint pulse |
| TakingOff / `TakeOff` | Record rest ground y | Rise at takeOffSpeed | feet >= takeOffHeight -> Hovering | off | yes | Flap burst sfx |
| Dead / `Death` | Hitbox off; stop logic | Gravity until grounded | final | off | n/a | Fall, burst, shrink |

## 6. Edge cases

| Case | Expected behaviour |
|---|---|
| Player dies mid-attack | Turret: finishes committed telegraph/burst (projectiles harmlessly miss or hit a dead Health), then Cooldown -> Idle since target invalid. Swooper: finishes the committed swoop, lands, rests, takes off, then Hovering -> Idle -> home. No errors. |
| Player leaves range during telegraph | Both commit: turret fires its burst along the locked line; swooper dives to the locked point. Afterwards normal lose-target rules. |
| Player jumps over turret | Pitch clamps at +-maxPitch (30 deg); turret keeps yaw. If shot direction cannot reach the player, projectiles fly past; no special case. |
| Swoop target on ledge edge | Target is the ground point at lock time; dive path ends at `Below`/`Sides` contact or after +landingDistance, whichever first. Lands wherever it ends. |
| Swoop target over a pit | Travelled > distToTarget + landingDistance -> Landing, falls straight down. Fall safety: not grounded after 4 s or y < home.y - 30 -> teleport to home ground, then Resting. |
| Swooper dive hits a wall | `CollisionFlags.Sides` -> Landing (falls). Hitbox off immediately on leaving Swooping. |
| Swooper killed mid-air | Dead: hitbox off, gravity to ground, then death sequence. Any state. |
| Swooper hit while resting | Damage, flash, health bar, knockback while grounded. Rest timer unchanged. |
| Player stands under hovering swooper | Hover point is target feet + up*4 + 3.5 m horizontal offset. It keeps the offset and dives as normal. No damage while hovering (hitbox off). |
| Overlapping projectiles / swoops | Each `DamageSource` deals at most once per hit; `PlayerHealth` i-frames (1.0 s) decide the rest. Projectiles are consumed on impact even if i-frames absorb the damage. Projectiles ignore owner colliders but are stopped by other enemies' solid colliders. |
| Target missing (no PlayerHealth) | Sensor `HasValidTarget` false forever: both stay Idle, no exceptions, one warning log from Awake only. |
| Turret/swooper dies with projectiles in flight | Projectiles continue until hit or lifetime expiry (A5). |

## 7. Acceptance checklist

Static (code reviewer):
- [ ] Only new files from the brief's layout exist; no existing script modified (`git status` shows only new files).
- [ ] Controllers contain no `Animator`, `AudioSource`, `ParticleSystem` references; expose `CurrentState` and `event Action<State, State> StateChanged`.
- [ ] Player is found once in the sensor `Init` (Awake), never in Update; no `GetInstanceID` (use `GetEntityId`); no Unity objects in field initializers.
- [ ] All Inspector fields match brief names, `[Range]` limits and defaults; `loseRadius >= detectionRadius` enforced in `OnValidate`.
- [ ] Every state in section 1 and 2 transitions exactly as labelled; Telegraph cannot be cancelled by range loss, only by Died.
- [ ] Swooper hitbox collider is disabled by default, enabled only in Swooping, disabled on every exit including Died; `contactInterval >= 1`.
- [ ] `Physics.IgnoreCollision` between swooper CharacterController and all player-root colliders in Awake.
- [ ] `EnemyProjectile` uses `SphereCast`, `QueryTriggerInteraction.Ignore`, skips `ownerRoot`, calls `DealDamage(hit.collider)`, always `Destroy`s on hit and lifetime.
- [ ] `SwooperPresentation` checks `animator.HasState` before `CrossFadeInFixedTime`; empty name keeps current state.
- [ ] Death: `EnemyDeathSequence` disables DamageSources and Hurtbox colliders; swooper is not shrunk before grounded.
- [ ] Prefab hierarchies match the brief; `HealthBar.healthSource` repointed; tag `Enemy` on roots.

Manual play-test (user):
- [ ] Turret turns slowly toward the player at about 14 m, goes amber then red for 0.6 s, then 3 shots 0.22 s apart, then 2.2 s quiet.
- [ ] Sprint circling at 4 m outpaces turret aim; strafing a telegraphed burst avoids all shots.
- [ ] One projectile hit costs 10 HP and knocks back; hits during i-frames do not stack.
- [ ] Turret ignores player beyond 18 m; no shots beyond 12 m or when a wall blocks line of sight.
- [ ] Swooper hovers about 4 m up, red pulse 0.75 s, dive about 0.45 s, 15 dmg once per dive.
- [ ] Swooper lands with dust, rests about 2.8 s; a 3-hit melee combo kills or nearly kills (45 HP); hits do not shorten rest.
- [ ] Swooper takes off, hovers at least 1.2 s before the next telegraph.
- [ ] Killing each enemy in any state shows burst + shrink, no errors, no lingering damage.
- [ ] Swooper diving at a wall or over a pit recovers without getting stuck.
- [ ] Console clean (no warnings/errors) during the above. `runInBackground` restored after any test.

## 8. Assumptions

- A1: Turret detection is radius-only; line of sight is checked only for firing (brief says LoS in fire conditions, silent for detection).
- A2: Swooper Telegraph, like the turret's, commits and ignores range loss (brief states this only for the turret).
- A3: `restDuration` (2.8 s) includes the `landingImpactTime` (0.3 s) because it counts "from touchdown"; so Resting state lasts 2.5 s after the 0.3 s Landing impact. Engineer may instead treat them as additive (3.1 s) only if the lead says so.
- A4: Turret shot 1 fires on Firing entry (t=0 after telegraph); cooldown starts when the last shot fires.
- A5: In-flight projectiles outlive their turret.
- A6: Superseded by lead resolution 4 in the brief (turret aborts at once; swooper finishes an in-flight swoop, then stands down).
- A7: Turret pitch locks at telegraph start, per brief; yaw is still live at the slowed rate.

## Needs user decision

(none)
