# Task Registry

| Task ID | Description | Assigned agent | Dependencies | Status | Completion notes |
|---|---|---|---|---|---|
| SETUP-001 | Establish orchestration pipeline, agents, documentation structure and registers | Main session (orchestrator) | — | Done (static) | Agents: `.claude/agents/` (6). Documentation created. No gameplay changed. Not tested. |
| AUDIT-001 | Priority Zero: static audit of `Assets/Scripts/**` and Animator/prefab references | Main session (orchestrator) | SETUP-001 | Done (static) | Plan in `Documentation/REFACTOR_PLAN_PRIORITY_ZERO.md`. No code changed. Awaiting owner approval. |
| REFACTOR-P1 | Centralise Animator parameter hashes (`PlayerAnimatorParams`) | unity-engineer (proposed) | AUDIT-001, approval | Planned | — |
| REFACTOR-P2 | Move Editor-only code out of runtime scripts | unity-engineer (proposed) | AUDIT-001, approval | Planned | — |
| REFACTOR-P3 | Split `PlayerAttackEffects` (trails, impact VFX, hit feel) | unity-engineer (proposed) | P1 | Planned | No serialised field renames. |
| REFACTOR-P4 | Extract `MeleeHitDetector` from `PlayerMeleeCombo` | unity-engineer (proposed) | P1, P2 | Planned | — |
| REFACTOR-P5 | Split `EnemyChaser` death presentation | unity-engineer (proposed) | approval for prefab change | Planned | Prefab data remap needed. |
| REFACTOR-P6 | Extract `PcCursorLock` from `PlayerInputHandler` | unity-engineer (proposed) | AUDIT-001, approval | Planned | — |
| REFACTOR-P7 | Decide on `HitStop` static singleton | Owner decision | — | Open | — |
| REFACTOR-P8 | Magic numbers to serialised fields or constants | unity-engineer (proposed) | approval | Planned | — |
| REFACTOR-P9 | Unused public members | Owner decision | — | Open | Not deleted. |
| REFACTOR-P10 | `ClosestPoint` on non-convex colliders | Technical reviewer | collider check | Open | Verify collider types first. |
| INVESTIGATE-R1 | Confirm play prefab/scene and Animator controller (`Jammo_Player.prefab` uses `AnimatorController_Jamo`, which lacks script parameters) | Owner confirmation | — | Open | Blocks any Animator fix. |
| FIX-TURRET-001 | Turret hurtbox (and solid collider, health bar, detection origin) centred on the visible turret | unity-engineer (edits), main session (diagnosis, review) | — | Done (static) | Model offset (2,0,-1.5) removed in `Turret.prefab`; Demo scene root moved to (598, 0, 450.5) so the turret does not move; stale overrides removed; builder updated. Not tested. Logged ACT-004. |
| FIX-TURRET-002 | Re-placed scene Turret: hurtbox and health bar beside the mesh | unity-engineer (edit), main session (diagnosis, review) | FIX-TURRET-001 | Done (static) | Cause: Editor never reimported the fixed `Turret.prefab` (Auto Refresh off). Instance root moved to (594.8, 0, 447.7), stale HealthBarCanvas overrides removed. Owner must Refresh/Reimport. Logged ACT-005. |
| REMOVE-TURRET-001 | Remove Turret prefab and scene instance (parked; owner will return to it) | unity-engineer (removal), main session (review) | — | Done (static) | Backup with GUID in `Documentation/backups/turret_removed_20261120/`. Scripts, model, materials, TurretProjectile, SFX and builder kept. Supersedes FIX-TURRET-001/002 scene work. Logged ACT-006. |
| FEAT-PAUSE-001 | Pause menu (Resume / Main Menu / Quit) and XInput + SDL/generic joystick input | ideation-visualizer (spec), unity-engineer (build), main session (review) | — | Done (static) | Spec `Documentation/Specs/PAUSE_MENU_AND_CONTROLLERS_SPEC.md`. New `PauseMenu.cs`, `JoystickUIBindings.cs`; edits to `PlayerInputHandler`, `HitStop`, `TitleScreen`; one new `PauseMenu` object in Demo.unity. Escape now pauses. Not compiled or tested (Editor open). Logged ACT-007, GFR-001, UI-001, NAV-003. |
| FIX-INPUT-001 | Camera on right stick and attack on X (left face) for generic HID gamepads (owner's GameSir Nova Lite over Bluetooth) | worker (edits), main session (diagnosis, review) | FEAT-PAUSE-001 | Done (static) | Added Joystick z/rz look, button4 attack, button14 sprint, button12 pause, UI trigger/button2. Button numbers follow Android HID convention, unconfirmed. Logged ACT-008. |
| TUNE-COMBO-001 | Shorter combo delays, stronger attack knockback | worker (scene edits), main session (values, review) | — | Done (static) | PlayerMeleeCombo in Demo.unity: speeds 1.35/1.3/1.4, chain 0.65/0.52/0.6, restartCooldown 0.15, knockback H 7.5/10/16, V 0/3.5/7.5. Backup in Documentation/backups/combo_tuning_20261120. Logged ACT-009. |
| LEVEL-WILD-001 | Grassy wilderness combat level (4 encounters, spikes / falling rocks / sweeper, level end) | ideation-visualizer (spec), unity-engineer (scripts, builder, batch build), main session (review) | FEAT-PAUSE-001 | Done (static) | `Assets/Scenes/Wilderness.unity` built by `WildernessLevelBuilder`; V1-V14 PASS; title Play -> Wilderness. Not play-tested. Logged ACT-010, GFR-002, NAV-004; UI log entry pending (UI_Changes_Log.docx was open in Word). |

Status values: `Planned`, `In progress`, `Done (static)`, `Done (verified by owner)`, `Reverted`.
