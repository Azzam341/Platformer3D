# Platformer3D Task Registry

Restarted 2026-12-05 at baseline commit `4e80ae8` (the earlier `Documentation/` registry is only on branch `backup/before-rollback-293eae9`).
Plan: `Docs/Feature_Audit_and_Plan.md`. Word logs: `Docs/Platformer3D_Documentation.docx` (features, DEV-xxx), `Docs/UI_Editor_Changes_Log.docx` (UI-xxx).

Status labels: Planned · In Progress · Implemented – Awaiting User Testing · User Verified · Needs Revision.

| Task | Phase | Title | Status | Log entries |
|---|---|---|---|---|
| AUDIT-001 | 0 | Feature audit and development plan | Implemented – Awaiting User Testing | DEV-001 |
| P1-STATE | 1 | Game state management (GameStateManager) | Implemented – Awaiting User Testing | DEV-002, UI-003 |
| P1-SCENES | 1 | Scene transitions with fade and global reset (SceneLoader, LevelSession) | Implemented – Awaiting User Testing | DEV-003 |
| P1-PAUSE | 1 | Pause menu, controls panel, confirmations, touch pause button | Implemented – Awaiting User Testing | DEV-004, UI-001, UI-004, UI-006, UI-009 |
| P1-DEATH | 1 | Player death pose fallback, Game Over, Retry | Implemented – Awaiting User Testing | DEV-005, UI-007 |
| P1-VICTORY | 1 | Level goal and results screen | Implemented – Awaiting User Testing | DEV-006, UI-002, UI-005 |
| P1-INPUT | 1 | Pause/back inputs, joystick (HID) menu submit and gameplay bindings | Implemented – Awaiting User Testing | UI-008, UI-010 |
| P1-TOOLS | 1 | GameFlowBuilder editor tooling | Implemented – Awaiting User Testing | UI-011 |
| LEVEL-SCIFI | — | SciFiFacility level (3D Scifi Kit): environment, energy barriers, encounters, objective UI, gated exit, fall recovery (large-room layout replaced by LEVEL-ROOMS; systems reused) | Implemented – Awaiting User Testing | DEV-008..DEV-016, UI-012..UI-025 |
| KIT-URP | — | 3D Scifi Kit converted to URP; Android/WebGL texture caps | Implemented – Awaiting User Testing | UI-012, UI-013, DEV-015 |
| FIX-TOUCH-PAUSE | 1 | Touch pause button moved top-left (was over the health bar) | Implemented – Awaiting User Testing | UI-024 |
| ADD-TUTORIAL | — | Device-adaptive tutorial prompts (SciFiFacility) | Implemented – Awaiting User Testing | DEV-017, UI-033 |
| ADD-ESCAPE | — | Half-open light door and white-out escape ending; results subtitle | Implemented – Awaiting User Testing | DEV-018, UI-031, UI-032, UI-034..UI-037 |
| ADD-SFX | — | Gameplay sound effects (player, combat, enemies, barriers) | Implemented – Awaiting User Testing | DEV-019, UI-026..UI-029 |
| ADD-COMBO | — | Faster second combo hit | Implemented – Awaiting User Testing | DEV-020, UI-030 |
| ADD-TOOLS | — | SciFiFacilityAdditions tooling, builder update | Implemented – Awaiting User Testing | UI-038, DEV-021 |
| LEVEL-ROOMS | — | SciFiFacility revised: progressive rooms (room order kept; sizes and coordinates replaced by LAB-ENV) (movement, jump/hover, first enemy, combo, combined, locked arena 1, traversal+combat, locked arena 2, escape); room-based tutorial | Implemented – Awaiting User Testing | DEV-022..DEV-024, UI-039..UI-048 |
| LAB-ENV | — | SciFiFacility as an enclosed laboratory: huge rooms, ceilings, lab dressing, lighting, no skybox | Implemented – Awaiting User Testing | DEV-030, UI-049..UI-054, UI-060, UI-061 |
| LIVES | — | Lives system (3), HUD counter, respawn fade, Game Over after the last life (SciFiFacility + Demo) | Implemented – Awaiting User Testing | DEV-025, DEV-026, UI-058, UI-059 |
| CHECKPOINTS | — | Room checkpoints with no-bypass progression; encounter / enemy / barrier reset on respawn | Implemented – Awaiting User Testing | DEV-027, DEV-028, UI-055 |
| FALL-HAZARDS | — | Red skull hazard markers, 10% fall damage, first-time warning | Implemented – Awaiting User Testing | DEV-029, UI-056, UI-057 |
| DEMO-SPRINT | — | Demo: toggle-to-sprint on touch (Android) only | Implemented – Awaiting User Testing | DEV-032, UI-063 |
| DEMO-GUN | — | Demo: punch/gun mode switch (RMB / Y / MODE), shooting + aiming, upper-body pistol layer, pooled laser projectiles, crosshair, HUD | Implemented – Awaiting User Testing | DEV-033..DEV-035, DEV-037, UI-064..UI-070 |
| DEMO-BLASTER-MODEL | — | Demo: blaster model (self-made from primitives, owner's request; Asset Store package not imported), pistol locomotion pack, aim camera, cylinder bolt with punch/hover-style effects | Implemented – Awaiting User Testing | DEV-038..DEV-042, UI-071..UI-076 |
| BAT-ENEMY | — | Bat enemy prefab: perch / patrol, arc swoop, grounded punch window, circling; stand-in low-poly model, procedural animation, sounds; Demo test bats; Polytope URP 17 shaders | Implemented – Awaiting User Testing | DEV-043..DEV-045, UI-077..UI-081 |
| TURRET-ENEMY | — | Cannon turret: 360° vision with line of sight, idle sweep, 3-shell bursts + 1.5 s delay, pooled shells (ObjectPool), Kenney model restored; IEncounterEnemy refactor; Demo test turret | Implemented – Awaiting User Testing | DEV-046, DEV-048..DEV-050, UI-082..UI-086 |
| LEVEL-FOREST | — | ForestEscape level after the lab: lab exit → forest trail → walker clearing → river crossing (rafts) → meadow → rapids (walkers + rafts) → bat glade → rocky ascent (bats + ledges) → cliff bridge → turret ridge → gorge bridge (turret + bridge) → waterfall pool (turret + rafts) → pine grove (walkers + bat) → rock canyon (walkers + turret) → cave-mouth arena (all three) → cave, about 640 m; gun drawn from the start; MovingPlatform rafts; walker ledge avoidance; encounter prerequisite; forest ambience; trees, rocks, cliffs and mountains from the Jermesa 'Mountain Terrain rocks and tree' pack; Unity Terrain with CC0 HD textures and detail grass; plank bridges; HDRI sky; invisible boundary walls; ForestEscapeBuilder | Implemented – Awaiting User Testing | DEV-051, DEV-053..DEV-056, DEV-058..DEV-066, UI-087, UI-098..UI-101, UI-104..UI-118 |
| LEVEL-LINK | — | SciFiFacility's Next Level loads ForestEscape; ForestEscape added to the build list | Implemented – Awaiting User Testing | DEV-057, UI-102, UI-103 |
| STORY-CH01-INTRO | — | Chapter 01 opening story as an animated comic (reusable comic system: ComicSequence, ComicPlayer, cue types, skip/replay; storyboard 'The Last One'; synchronised sound-effect words; StoryIntroDirector hand-over into ForestEscape; gun as a story unlock via GameProgress; story sounds, fonts, effect textures; preview scene). 24 comic illustrations staged with the game's own models and inked by comic_stylize.py (Unity AI unavailable) | Implemented – Awaiting User Testing | DEV-067..DEV-071, UI-119..UI-122 |
| P2-MENU | 2 | Main menu (New Game, Continue, Settings, Credits, Quit) | Planned | |
| P2-SETTINGS | 2 | Settings: graphics, audio, controls, gameplay; persistence; Restore Defaults | Planned | |
| P2-INPUT | 2 | Move input to InputSystem_Actions; keyboard rebinding | Planned | |
| P3-COMBAT | 3 | Aerial and downward attacks, combat and damage feedback | Planned | |
| P4-ENEMIES | 4 | Shared enemy framework, walker attack, turret, flyer | Planned | |
| STORY-FLOW-CH01 | — | Full game flow: title Play opens the lab; Chapter 01 comic split in two (part 1 up to the robot waking, dissolving into the lab; part 2 after the lab's exit, dissolving into the forest); lab exit goes straight on to the forest; comics play on every new run, not on Retry/Restart | Implemented – Awaiting User Testing | DEV-072, UI-123 |
| TITLE-3D | — | 3D title screen: broken pod 06 with a bank of monitors showing robot schematics (half plating, half machinery) and lab readouts; camera drifting on an arc; menu Play / Controls / Quit with a controls panel | Implemented – Awaiting User Testing | DEV-073, UI-124 |
| SETTINGS-NAME | — | Game renamed UNIT 06 (v0.2.0); settings menu (graphics, audio with GameMixer, controls, gameplay) on the title and in the pause menu; Android APK Builds/Android/Unit06.apk built (192 MB, 0 errors) | Implemented – Awaiting User Testing | DEV-074, DEV-075, UI-125 |
| P5-PROGRESS | 5 | Pickups, checkpoints, save system, progression | Planned | |
| P6-PRESENT | 6 | HUD, tutorial, audio system, VFX, accessibility | Planned | |
| P7-PLATFORM | 7 | PC / Android / WebGL pass, final static inspection | Planned | |
