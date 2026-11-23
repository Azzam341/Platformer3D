# Priority Zero — Codebase Audit and Refactoring Plan

Status: **PROPOSED — awaiting owner approval. No code changed.**
Date: 2026-11-20. Scope: `Assets/Scripts/**` (30 runtime scripts, ~3,570 lines), `Assets/Editor/AndroidBuilder.cs`, and the Animator/prefab/scene references.
Method: static reading only. Nothing was run, played or tested.

## 1. Audit summary

The core is in good shape. Health/damage (`IDamageable`, `DamageInfo`, `Health`, `DamageSource`), the player state machine, the Input System facade (`PlayerInputHandler`), and the `KnockbackMotion` shared value type already follow the standards. The problems are concentrated in four large scripts that each own several responsibilities, plus some Animator and reference risks.

| # | File | Lines | Problem |
|---|---|---|---|
| A1 | `Combat/PlayerAttackEffects.cs` | 365 | Mixes bone trail construction, impact particle construction, hit-feel dispatch (hitstop + camera shake) and trail/particle runtime. Also defines 4 nested serialisable settings classes. |
| A2 | `Combat/PlayerMeleeCombo.cs` | 342 | Combo state machine, hit detection (`OverlapSphere`), Animator I/O, and an Editor-only transition-offset sync (`SyncTransitionOffsets`) inside a runtime class. |
| A3 | `Enemy/EnemyChaser.cs` | 258 | AI (detect/chase/stun), locomotion + gravity, animation speed, and death presentation (flip, shrink) in one class. |
| A4 | `Input/PlayerInputHandler.cs` | 292 | Bindings, camera-look mapping, mobile mapping, and PC cursor lock/relock in one class. |
| A5 | `Player/PlayerAnimation.cs` + `PlayerMeleeCombo.cs` | — | Animator parameter names are strings/hashes scattered in two scripts (`Speed`, `Grounded`, `VerticalSpeed`, `Jump`, `State`, `Hovering`, `Dead`, `Attack`, `ComboStep`, `AttackSpeed`). |
| A6 | `Player/PlayerAnimation.cs` | 74 | `HasParameter()` calls `animator.parameters`, which allocates an array, on every state change. The comment about `OnEnable` ordering is also inaccurate (Awake always precedes OnEnable on the same component). |
| A7 | `Combat/HitStop.cs` | 79 | Static singleton (`instance`, static `Play`/`Cancel`) with a hidden global runner object. Works, but is global mutable state. |
| A8 | `Combat/PlayerAttackEffects.cs` `TrailStyle` | — | Public field named `enabled` on a serialisable class. Hides the `enabled` concept and is confusing next to MonoBehaviour. |

Other observations (lower priority):

- **Magic numbers:** `EnemyChaser` (`-2f` grounded stick, `1e-3f`, `0.01f`, `180f` flip), `PlayerAttackEffects` (`0.05f` trail grace, `0.3f` minimum flash, `0.02f` min vertex distance), `PlayerMeleeCombo` (`0.01f` min duration), `PlayerKnockback` and `PlayerJump` (ok, already serialised).
- **Scene-wide lookups in Awake** (`FindAnyObjectByType`): `PlayerController` (input, fallback), `ThirdPersonCamera` (input), `PlayerAttackEffects` (camera rig), `EnemyChaser` (target fallback). They are fallbacks only, but the standards prefer serialised references. Low risk.
- **Unused public members** (candidates only; not deleted, since the safety rules forbid removing functionality without approval): `Health.Heal`, `HitStop.Cancel`, `KnockbackMotion.UpwardSpeed`, `PlayerMovement.Velocity`, `PlayerMeleeCombo.GetAttack/AttackCount/IsHitWindowActive/InputBuffered/CurrentPhase/GetHitRadiusWorld`, `PlayerHoverState.HoverTimeUsed/DescentSpeed`, `PlayerStateMachine.PreviousState/TimeInState`, `AndroidBuilder.BuildApkDeferred`.
- **Editor-only code in runtime assemblies:** `PlayerMeleeCombo.SyncTransitionOffsets` (`#if UNITY_EDITOR`) and `MobileButton`/`VirtualJoystick.DeferLayout` (`EditorApplication.delayCall`). They compile out of builds, but they belong in an Editor folder or a `CustomEditor`.
- **`ClosestPoint` on possibly non-convex colliders:** `DamageSource` (trigger enter/stay) and `PlayerMeleeCombo.DetectHits`. Unity only supports `ClosestPoint` on convex colliders, so a MeshCollider trigger or hazard will warn or misbehave. Risk depends on the collider types used in scenes; not yet checked.
- **Positive findings to keep:** `PlayerController` is an orchestrator of ~150 lines, which is acceptable. `KnockbackMotion` is a reusable composition component. `DamageInfo` is the single hit contract. `TrailStyle`/`PlayerAttackEffects.CreateTrail` is shared by attack and hover trails.

## 2. Reference and Animator risks found by static inspection (do not change without approval)

- **R1 — Two Animator controllers, one set of parameters.** `Animations/Player/PlayerAnimator.controller` (guid `ae163320…`) defines `Speed, Grounded, VerticalSpeed, Jump, State, Hovering, Attack, ComboStep, AttackSpeed` and matches the scripts. It is referenced only by `Scenes/Demo.unity`.
  `Jammo-Character/Animations/AnimatorController_Jamo.controller` (guid `535d2475…`) defines only a Blend Tree with `angry/dead/happy/normal` and `*Status` parameters. It is referenced by `Jammo-Character/Prefabs/Jammo_Player.prefab`. That prefab's scripts (`m_Script` guids `bbb6cae…`, `caa9f16…`) need checking. **If it is the player prefab used in play, the scripts' parameters will be silently ignored.** Needs owner confirmation of which prefab/scene is the real play path.
- **R2 — `Demo.unity` vs. `JammoScene.unity`.** `Demo.unity` contains a PlayerController-bearing object wired to `PlayerAnimator`. `JammoScene.unity` has 39 instances of the Jammo prefab. The "real" play scene is not confirmed from files alone.
- **R3 — Enemy prefab.** `Prefabs/EnemyWalker.prefab` uses `EnemyWalker.controller`. Its parameters were not checked against `EnemyChaser` (which sets only `animator.speed`, so no parameter risk).

## 3. Proposed refactoring (ordered by priority)

Principle: incremental. Keep every public name that serialised references or other scripts use. Add new components beside existing ones and move code into them; do not rename classes or fields in the first pass.

**P1 — Animator parameter centralisation (low risk, high value).**
- New `Assets/Scripts/Animation/PlayerAnimatorParams.cs`: `public static class PlayerAnimatorParams` with `static readonly int` hashes for all ten parameters.
- `PlayerAnimation` and `PlayerMeleeCombo` use it. Remove the duplicate hashes.
- Also replace the `HasParameter` per-call scan with a one-time cached check in `Awake`, and fix the inaccurate comment.
- Files: 3 (1 new). Serialised references: none change. Risk: none for behaviour.

**P2 — Move Editor-only code out of runtime (low risk).**
- Move `SyncTransitionOffsets` into an `Assets/Scripts/Editor/PlayerMeleeComboEditor.cs` custom inspector (`OnInspectorGUI`/`OnValidate` equivalent). Keep the `Undo`/`SetDirty` logic identical.
- Move the `DeferLayout` helpers for `MobileButton`/`VirtualJoystick` into their own Editor-side hook, or leave with a clear `#if UNITY_EDITOR` comment. Owner decides.
- Files: 3. Risk: the sync must still run when the Inspector changes; verify the custom editor calls it.

**P3 — Split `PlayerAttackEffects` (medium risk).**
- Keep `PlayerAttackEffects` as the public component (same serialised fields) and delegate: `PlayerAttackTrails` (trail construction and emission, uses `TrailStyle`), `PlayerImpactVfx` (sparks/ring/flash emission), and hit-feel dispatch on `PlayerMeleeCombo.HitLanded`.
- `HoverTrails` continues to use `PlayerAttackEffects.CreateTrail` / `ApplyTrailStyle`, so those become static helpers on the new `PlayerAttackTrails`, with forwarding methods left on `PlayerAttackEffects`.
- Files: 4–5. Risk: serialised field names must stay; `AttackVfx` must stay nested or its `[Serializable]` layout must match prefab data. **Do not move serialised classes without checking prefab YAML.**
- Rename `TrailStyle.enabled` only after checking prefab data (A8 — **deferred** to a separate approval, as it changes serialised fields).

**P4 — Split `PlayerMeleeCombo` (medium risk).**
- Extract hit detection into `MeleeHitDetector` (`OverlapSphere` + `Hurtbox` filter + `hitThisSwing`). The combo calls it. Public events and `ComboAttack` stay where they are.
- Remove the Editor code (done in P2).
- Files: 2–3. Risk: `hitLayers`, `hitThisSwing` semantics must stay identical (one landed hit per target per swing). Verify the `ClosestPoint` change separately (see §4).

**P5 — Split `EnemyChaser` (medium risk).**
- Extract `EnemyDeathPresentation` (flip, lie, shrink, `SetDamageSourcesEnabled`). Serialised fields `model`, `flipPivotHeight`, `flipDuration`, `lieDuration`, `deathDuration` move with it; the existing serialised data on `EnemyWalker.prefab` must be remapped, which is a prefab edit. **Requires explicit approval of the prefab change.**
- Alternative with no prefab change: keep the fields on `EnemyChaser` and move only the logic into a static helper. Lower value; recommended only if the prefab change is refused.

**P6 — Split `PlayerInputHandler` (low–medium risk).**
- Extract `PcCursorLock` (static cursor lock/relock, `unlockCursorAction`, `relockCursorAction`, `lockCursorOnStart`, `relockCursorOnClick`). `PlayerInputHandler` keeps the same public properties.
- Files: 2. Risk: cursor-lock ordering with `attackMouseAction` (both use left mouse) must be preserved.

**P7 — Global singleton (`HitStop`, A7) (low priority).**
- Decision for owner: keep it (it is a justified global time effect with a clear cleanup path), or replace with an injected reference from `PlayerAttackEffects`. Recommended: keep, and document the reason in the class summary.

**P8 — Magic numbers and comments (low risk).**
- Move the constants listed in §1 into `[SerializeField]` with `Tooltip`, or into named `const` fields where they are not tuning values.
- Do not touch values that are already serialised with non-default prefab data.

**P9 — Unused members (A-list in §1).**
- **Not deleted.** Listed for owner decision. The safety rules forbid deleting functionality without approval; these are public API, possibly hooks for future respawn/pickup code.

**P10 — `ClosestPoint` safety (verify first).**
- Inspect collider types on player, enemy, `Hurtbox` and hazard objects in `Demo.unity`/`EnemyWalker.prefab` (static YAML). If any non-convex MeshCollider is a trigger or target, replace `ClosestPoint` with `Physics.ClosestPoint`-free logic (e.g. the hit sphere centre, or `Collider.bounds.ClosestPoint`), since the value only feeds the `DamageInfo.Point` used for VFX and knockback direction.
- No change until the collider check is reported.

## 4. Preserve (must not change)

- `IDamageable`, `DamageInfo`, `Health` public API and events (`Damaged`, `Healed`, `Died`, `InvulnerabilityChanged`).
- `PlayerStateMachine` states and `StateChanged` event.
- `PlayerInputHandler` public properties (`MoveInput`, `CameraInput`, `JumpPressed/Held/Released`, `SprintHeld`, `AttackPressed`).
- `ComboAttack` field names and the `ComboStep`/`Attack`/`AttackSpeed` Animator contract.
- All serialised field names on prefabs and scenes (unless a prefab edit is approved).

## 5. Manual Unity operations (expected)

- **P2 only:** verify the new custom inspector in the Editor, once implemented.
- **P5 with prefab remap:** only if approved. Would require reassigning serialised fields on `Prefabs/EnemyWalker.prefab` in the Inspector, with exact steps recorded in `Unity_Navigation_Guide.docx`.
- **R1:** owner to confirm which player prefab/scene is used in play before any Animator change.

## 6. What the owner should test after each phase

Testing is the owner's. Suggested checks, to be run by you in Play Mode:

- P1: walk, sprint, jump, hover and the three-hit combo still animate.
- P3: attack trails and hover trails still appear; hit sparks and camera shake still fire on hits.
- P4: each combo hit damages an enemy once per swing.
- P5: enemy chases, takes knockback, flips and disappears on death.
- P6: Escape unlocks the cursor and a click relocks it; left-click still attacks while locked.

## 7. Decisions needed from the owner

1. Approve phases P1, P2, P8 (low risk) to start now?
2. Approve P3, P4, P6 (medium risk, no prefab changes) to start after that?
3. P5 and A8 change serialised data on prefabs. Approve, or keep them out of scope?
4. Which prefab and scene is the real play path (R1/R2)? This decides whether an Animator fix is needed first.
5. P7 (HitStop singleton): keep or replace?
6. P9: which unused members, if any, should be removed?

Nothing in this plan has been implemented.
