# Platformer3D — Project Architecture

Concise reference for agents. Update when architecture changes. Last updated: 2026-11-20 (pipeline setup; no gameplay changes).

## Unity and packages

- Unity Editor: 6000.5.0f1 (`ProjectSettings/ProjectVersion.txt`).
- Render pipeline: Universal RP 17.5.0.
- Input: Input System 1.19.0 (`Assets/InputSystem_Actions.inputactions`).
- Cinemachine 2.10.7, AI Navigation 2.0.13, TextMeshPro, Timeline 1.8.12, Visual Scripting 1.9.11, Test Framework 1.7.0 (installed, not used by the pipeline).
- Full list: `Packages/manifest.json`.

## Folder structure (`Assets/`)

| Folder | Contents |
|---|---|
| `Scenes/` | `Demo.unity`, `TitleScreen.unity` |
| `Jammo-Character/` | Player character package: `Animations/`, `Files/`, `Materials/`, `Models/`, `Prefabs/` (`Jammo_Player.prefab`), `Scenes/` (`JammoScene.unity`), `Scripts/`, `Textures/` |
| `Animations/Player/` | `PlayerAnimator.controller` |
| `Models/` | `Jammo_LowPoly.fbx`, `EnemyWalker/` (`Robot_bug.fbx`, `EnemyWalker.controller`, `RobotBug_VertexColor.mat`) |
| `Prefabs/` | `EnemyWalker.prefab` |
| `Scripts/` | Gameplay code (see below) |
| `Editor/`, `Scripts/Editor/` | Editor helpers (`ReadOnlyDrawer.cs`) |
| `WalkerEnemy/` | Source `.blend` files for the walker enemy (not integrated) |
| `Level/`, `Resources/`, `Settings/`, `Shaders/`, `Textures/`, `VFX/`, `Level/`, `TextMesh Pro/`, `TutorialInfo/` | Level, data, shaders, textures, effects, UI fonts, tutorial material |

Documentation folder: `Documentation/` (this folder). The pre-existing `Docs/Platformer3D_Documentation.docx` is a legacy file. It is preserved untouched.

## Scripts (`Assets/Scripts/`)

| Area | Script | Responsibility |
|---|---|---|
| Player | `PlayerController` | Top-level player coordinator |
| Player | `PlayerStateMachine` (`PlayerState`, `PlayerStateContext`) | State machine for player states |
| Player | `PlayerMovement`, `PlayerJump`, `PlayerHoverState`, `PlayerKnockback` | Movement and states |
| Player | `PlayerAnimation` | Drives Animator parameters |
| Player | `HoverTrails` | Hover trail visuals |
| Combat | `Health` (abstract), `IHealth`, `PlayerHealth`, `EnemyHealth` | Health |
| Combat | `IDamageable`, `DamageSource`, `DamageInfo`, `Hurtbox` | Damage pipeline |
| Combat | `PlayerMeleeCombo` (`ComboAttack`, `Phase`) | Melee combo |
| Combat | `PlayerAttackEffects`, `AttackVfx`, `TrailStyle`, `ImpactSettings`, `HitFeelSettings` | Attack feedback |
| Combat | `PlayerDamageFeedback`, `HitStop`, `KnockbackMotion` | Damage feedback |
| Enemy | `EnemyChaser` | Enemy behaviour (state enum `State`) |
| Input | `PlayerInputHandler`, `TrackedPointer` | Input System entry point |
| Input (mobile) | `MobileInputUI`, `MobileButton`, `VirtualJoystick`, `TouchLookArea` | On-screen controls |
| Camera | `ThirdPersonCamera` | Third-person camera |
| UI | `HealthBar`, `Billboard`, `TitleScreen` | HUD and title screen |
| Utility | `ReadOnlyAttribute` | Inspector attribute |

## Input architecture

- `PlayerInputHandler` is the single gameplay input source. Mobile UI feeds into the same handler.
- Mobile controls are switched via `MobileControlsMode`. Sprint behaviour is set by `SprintMode`.

## Animation architecture

- Player: `Assets/Animations/Player/PlayerAnimator.controller`, driven by `PlayerAnimation`.
- Jammo character: `Assets/Jammo-Character/Animations/AnimatorController_Jamo.controller`.
- Enemy walker: `Assets/Models/EnemyWalker/EnemyWalker.controller`, used by `EnemyWalker.prefab`.
- Enemy walker FBX constraints (from memory): `globalScale 0.008`, vertex-colour material, Walk take only.

## Scene and prefab relationships

- `Demo.unity` and `JammoScene.unity` hold gameplay. `TitleScreen.unity` is the entry scene.
- `Jammo_Player.prefab` is the player prefab. `EnemyWalker.prefab` is the enemy prefab.
- Scene and prefab contents are not indexed here yet. Add entries when a task touches them.

## Naming conventions

- Scripts: PascalCase, one primary class per file, named after the class.
- Folders: PascalCase under `Assets/Scripts/<Area>/`.
- Animator parameters: must match names used in the script that sets them.

## Important constraints

- Do not use Unity MCP. All changes are through code and project files.
- Blender MCP is allowed for Blender-only work (inspecting `.blend` models, preparing them, exporting FBX). It is not Unity access. Preserve original `.blend` files. Status: not connected in the session as of 2026-11-20; check before relying on it.
- Do not run tests or enter Play Mode (owner tests manually).
- Restore `PlayerSettings.runInBackground` after any editor test run (memory note).
- No commits unless the user asks.
- No purchases without approval. Music selection belongs to the user.

## Known reference risks (from AUDIT-001, unconfirmed)

- `Animations/Player/PlayerAnimator.controller` defines the parameters the scripts use. It is referenced only by `Scenes/Demo.unity`.
- `Jammo-Character/Animations/AnimatorController_Jamo.controller` is referenced by `Jammo-Character/Prefabs/Jammo_Player.prefab`. It lacks the script parameters (`Speed`, `Grounded`, `State`, `Attack`, `ComboStep`, ...). If that prefab is the play path, animation won't respond. Confirm before changing.
- Full audit and refactoring plan: `Documentation/REFACTOR_PLAN_PRIORITY_ZERO.md`.

## Pipeline

See `CLAUDE.md` for the working agreement. Agents live in `.claude/agents/`:

| Agent | Model | Effort |
|---|---|---|
| project-lead | claude-opus-5-5 | max |
| ideation-visualizer | claude-sonnet-5-5 | medium |
| unity-engineer | claude-sonnet-5-5 | high |
| asset-acquisition | claude-sonnet-5-5 | medium |
| technical-reviewer | claude-sonnet-5-5 | medium |
| worker | claude-haiku-5-5 | low |
