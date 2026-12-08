# Platformer3D: Feature Audit and Development Plan

Baseline: `main` at commit `4e80ae8` (working tree clean, 1 untracked item).
Scope: the brief pasted on 2026-12-05. No implementation has started.

## 1. Baseline inspection

| Area | What exists | Notes |
|---|---|---|
| Build scenes | `TitleScreen`, `Demo` | Only two scenes in Build Settings. |
| Player | `PlayerController`, `PlayerStateMachine` (Idle, Walking, Sprinting, Jumping, Falling, Landing, Hovering, Dead), `PlayerMovement`, `PlayerJump`, `PlayerHoverState`, `PlayerKnockback`, `PlayerAnimation`, `HoverTrails` | `PlayerController.Revive()` exists but nothing calls it. |
| Combat | `PlayerMeleeCombo` (3-hit combo, hit windows, chain points), `HitStop`, `PlayerAttackEffects` (camera shake and sparks), `DamageSource`, `Hurtbox`, `KnockbackMotion` | Ground combo only. No aerial or downward attack. |
| Health | `Health` (base, max HP, I-frames, `Died` event), `PlayerHealth`, `EnemyHealth`, `PlayerDamageFeedback` | Shared component. Death does not trigger a menu or restart. |
| Enemies | `EnemyChaser` (Idle, Chasing, Stunned, Dead) | Only enemy type. No attack state (it only chases; contact damage path to confirm during implementation). |
| Input | `PlayerInputHandler` (Input System actions built in code), `VirtualJoystick`, `MobileButton`, `MobileInputUI`, `TouchLookArea`, `TrackedPointer` | Keyboard: WASD, Space, LeftShift, J, Esc (unlock cursor). Gamepad and touch mapped. No rebinding. |
| Camera | `ThirdPersonCamera` | Has look sensitivity. No collision or clipping check found. |
| UI | `TitleScreen`, `HealthBar`, `Billboard` | No pause, settings, game-over, HUD or results UI. |
| Animation | `PlayerAnimator.controller`, `Jammo_Player.prefab` with Jammo clips | Clips available: Idle, Walking, Running, Jump, Jumping2, Hover, Hard Landing, Falling To Landing, Punch, Kick, Uppercut, Victory Idle, Fist Pump, Standing. **No death clip.** `Dead` parameter is set only if defined. |
| Audio | None | No audio files in the project, no AudioMixer, no audio sources wired. |
| ScriptableObjects | None | Tuning is all serialized fields on components. |
| Prefabs | `Jammo_Player.prefab`, `EnemyWalker.prefab`, `Level/ObstacleCourse.prefab` | No pickup, checkpoint, turret or flyer prefabs. |
| Persistence | None | No PlayerPrefs or save file code. |
| Docs | `Docs/Platformer3D_Documentation.docx`, `Docs/Game_Overview.pdf` | Two Word logs required by the brief do not exist at this commit. The append tool (`Documentation/tools/append_docx_entry.py`) is only in the rolled-back commit. |

### Architectural issues found

1. **No game-state owner.** Nothing manages Playing, Paused, Dead, Victory and Transitioning states. Pause and Game Over need a single `GameStateManager`.
2. **Time scale is controlled by HitStop only.** Pausing will conflict with hit-stop. The pause system must own `Time.timeScale` and HitStop must respect it.
3. **Input is built in code, not from the `.inputactions` asset.** `InputSystem_Actions.inputactions` exists in the project but is not used by `PlayerInputHandler`. Rebinding (requested) needs one source of truth.
4. **Cursor handling is split** between `PlayerInputHandler` (lock on click, unlock on Esc) and `TitleScreen`. A cursor service is needed for menus.
5. **Death is terminal with no exit.** `PlayerStateMachine` treats Dead as terminal, so Retry must re-enter Idle through a single restart path.
6. **Scene names are in several places.** `TitleScreen` serializes `gameScene = "Demo"`, and Build Settings lists the scenes separately. Scene names should come from one config.
7. **Scene-change cleanup** is not centralized. Health, enemies, hit-stop, particles and time scale have to be reset on every load.

## 2. Feature audit table

Status key: **Exists** (works as coded, untested by the agent), **Partial** (code present, not wired to a feature), **Missing**.

| Feature | Current Status | Required Changes | Dependencies | Priority |
|---|---|---|---|---|
| Scene flow (Title → Menu → Game → Result) | Partial: Title → Demo only | Main menu scene, `SceneLoader` with transition, scene list in Build Settings | GameState, cursor service | Critical |
| Game state manager (Playing, Paused, Dead, Victory) | Missing | New `GameStateManager`, owns time scale and input gating | None | Critical |
| Pause menu (Esc, gamepad Start, mobile button) | Missing (code was in the rolled-back `PauseMenu.cs`, recoverable from branch `backup/before-rollback-293eae9`) | Pause UI, input gating, HitStop coordination | GameStateManager, input | Critical |
| Death and Game Over screen | Missing (Dead state exists, no UI) | Game Over UI, input lock, enemy attack stop | GameStateManager, Health | Critical |
| Retry and restart without app reload | Missing | Restart path that resets Health, enemies, combat, timescale, effects | SceneLoader, reset interface | Critical |
| Victory and results screen | Missing | Level-end trigger, stats collection, results UI | GameStateManager, stats | High |
| Checkpoints | Missing | Checkpoint trigger, respawn point, state snapshot | Restart path, save | High |
| Settings: graphics | Missing | Resolution, fullscreen, quality, VSync, FPS cap; hide unsupported on Android and WebGL | Settings persistence | High |
| Settings: audio | Missing (no audio at all) | AudioMixer, master/music/SFX/UI groups, sliders | Audio assets, persistence | High |
| Settings: controls and rebinding | Missing | Rebinding UI on the Input System asset, reference panel | Input refactor | High |
| Settings: gameplay (sensitivity, invert, shake) | Partial (sensitivity exists in ThirdPersonCamera) | Expose invert and shake toggle; settings UI | Persistence | Medium |
| Settings persistence | Missing | PlayerPrefs-based `SettingsStore` with versioned keys, defaults, Restore Defaults | None | High |
| Credits | Missing | Credits scene or panel | Scene flow | Low |
| Loading or transition screen | Missing | Fade transition in `SceneLoader` | Scene flow | High |
| Aerial attack | Missing (ground combo only) | New attack state, hitbox, animation fallback (use Punch or Kick clip, documented) | PlayerMeleeCombo, state machine | High |
| Downward attack and bounce | Missing | Falling attack detection, bounce config, impact effect | Aerial attack | Medium |
| Combat feedback (hit sounds, damage numbers) | Partial (shake and sparks exist; no sound) | Hit sound hooks, optional damage numbers | Audio | Medium |
| Combat tuning exposure | Partial (most values serialized) | Move remaining hardcoded values to serialized fields | None | Medium |
| Player damage feedback (flash, sound) | Partial (`PlayerDamageFeedback` exists) | Invulnerability flash, damage sound | Audio | High |
| Health pickups | Missing | Pickup prefab, trigger, heal with cap, effect | Prefab work | High |
| Max-health upgrades | Missing | Pickup and Health max update | Pickups | Low |
| Robot walker attack | Partial (chase and stun exist; attack not confirmed) | Attack state with telegraph and recovery | Shared enemy framework | High |
| Shared enemy framework | Missing (only `EnemyChaser`) | Base enemy class using Health, stun, knockback, death | None | High |
| Turret enemy | Missing | Turret prefab, aim, burst fire, projectile, telegraph | Enemy framework, projectile pool | Medium |
| Flying enemy | Missing | Hover, detect, swoop, recovery | Enemy framework | Medium |
| Enemy death reliability (fires once) | Partial (`Died` event exists) | Guard against double-trigger | None | High |
| Enemy health bars (face camera, hide) | Partial (`HealthBar`, `Billboard` exist) | Hide rules, instant update | None | Low |
| HUD (health, objective, count) | Partial (health bar only) | HUD canvas, objective text, pickup count | Pickups, progression | High |
| Tutorial prompts | Missing | Contextual prompt triggers, dismiss, remember completion | Save, HUD | Medium |
| Audio system (player, enemy, UI, music) | Missing | Import licensed clips, AudioSource setup, mixer routing | Mixer, assets | High |
| Visual polish (landing dust, death FX) | Partial (hover trails and hit sparks exist) | Landing dust, death particles | Existing VFX | Medium |
| Camera collision and clipping | Missing | Raycast pull-in, smoothing | None | Medium |
| Accessibility (subtitles, colour-independent feedback) | Missing | Settings and HUD changes | Settings, HUD | Medium |
| Save system (progress, settings, times) | Missing | Versioned JSON save, separate from gameplay | Persistence | High |
| Level completion and progression | Missing | Completion trigger, completed-level record | Save, results | High |
| Mobile: pause button and layout | Partial (joystick, look, jump, sprint, attack exist) | Pause button, layout check for overlaps | Pause | Critical |
| WebGL: no quit, focus loss handling | Partial (Quit hidden on WebGL) | Focus-loss pause, cursor fallback | Pause | High |
| Word logs (UI changes, features) | Missing at this commit | Recreate append tool, backup docx, create two logs | None | High |


## 3. Missing assets

| Need | Status | Plan |
|---|---|---|
| Death animation | Missing | Use `Hard Landing` or a Jammo fall/death clip if one exists; otherwise a documented fallback (ragdoll-style fall or flip). Do not reuse an unrelated attack clip silently. |
| Aerial attack animation | Missing | Use Kick or Punch clip with an airborne flag. Document as a fallback. |
| Turret and flyer models | Missing | Not in this commit. The Kenney SpaceKit turret and Quaternius Bat, plus the Kenney SFX, were added in the rolled-back commit (`SourceAssets/`), so they can be restored from `backup/before-rollback-293eae9`. |
| Sound effects | Missing (no audio at all) | Use the Kenney SFX from the backup branch (`SourceAssets/Kenney_SFX`) or new CC0 sources. Needs your approval for any paid asset. |
| Music | Missing | Free CC0 track (for example Pixabay). Needs your approval of the track. |
| UI icons and fonts | Partial (TextMesh Pro present) | Use existing fonts. |

## 4. Proposed architecture

- **`GameStateManager`** (single owner): states Boot, Menu, Playing, Paused, Dead, Victory, Transitioning. Sets `Time.timeScale`, cursor lock, and input gating. Events: `StateChanged`.
- **`SceneLoader`**: async load with fade, resets via a `IResettable` interface implemented by Health, enemies, HitStop, effects.
- **`SettingsStore`**: versioned PlayerPrefs with defaults; `SettingsApplier` applies graphics, audio and input on change.
- **`SaveData`**: versioned JSON file in persistent data path, separate from gameplay; holds settings, progression and times.
- **`IResettable`** and **`IAttackable`**: small interfaces; no manager singletons beyond the game state manager.
- **Enemy framework**: `EnemyBase` (Health, stun, knockback, death guard), with `WalkerEnemy`, `TurretEnemy`, `FlyerEnemy` as subclasses. Existing `EnemyChaser` migrated in place, not rewritten.
- **Audio**: one `AudioMixer` with Master, Music, SFX, UI groups; a `SfxPlayer` helper for one-shot playback with pooling.
- **Input**: move to one `InputSystem_Actions` source for keyboard, gamepad and touch bindings. Rebinding UI reads and writes overrides.

## 5. Phase plan

| Phase | Contents | Gate |
|---|---|---|
| 1. Essential loop | GameStateManager, SceneLoader, pause menu, game over, retry, victory screen skeleton, mobile pause button | You test pause, death and retry on PC and Android. |
| 2. Menus and settings | Main menu, settings (graphics, audio, controls, gameplay), SettingsStore, gamepad navigation | You confirm settings persist across restarts. |
| 3. Gameplay and combat | Aerial and downward attacks, combat feedback, player damage feedback, landing polish | You confirm combat feel. |
| 4. Enemies | Shared enemy framework, walker attack, turret, flyer | You confirm each enemy. |
| 5. Progression | Pickups, checkpoints, completion, save, results | You confirm save and results. |
| 6. Presentation | HUD, tutorial, audio system, VFX, accessibility | You confirm audio and HUD. |
| 7. Platform and final | PC, Android, WebGL pass; aspect ratio; static inspection | You confirm each platform. |

## 6. Decisions needed from you

1. **Recover pause menu code or rebuild?** The pause menu from the rolled-back commit can be restored from `backup/before-rollback-293eae9`. Recommendation: restore and adapt it.
2. **Audio source.** No audio exists. Recommendation: Kenney and CC0 sources from the backup branch first, then Pixabay for music. Confirm the sources are acceptable.
3. **Word logs.** The brief requires two Word logs. Recommendation: recreate the append tool from the backup branch, then create both logs in `Docs/`.
4. **Input source of truth.** Recommendation: move `PlayerInputHandler` to the existing `InputSystem_Actions.inputactions` asset so rebinding works.

## 7. Next step

Phase 1 is ready to start once decisions 1 to 4 are confirmed (defaults above are acceptable if you say so).
