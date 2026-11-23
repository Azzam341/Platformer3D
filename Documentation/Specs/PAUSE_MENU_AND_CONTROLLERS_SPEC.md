# Spec: Pause Menu + XInput / SDL (Joystick) Controller Support

Unity 6000.5.0f1, Input System 1.19.0, uGUI + TMP, URP. Request: "make xinput and sdlcontroller input avalible, also make pause manu with resume, main menu and quit options".
Constraints: no Play Mode/MCP testing (user tests); Editor open, Auto Refresh off (user presses Ctrl+R after edits). Scene footprint = ONE new GameObject in `Assets/Scenes/Demo.unity`, no new prefab.

## Decisions
1. Pause toggle: Keyboard Escape (also Android back), Gamepad Start, Joystick/SDL `start`, plus an on-screen pause button only while touch controls are active. Escape no longer just unlocks the cursor. Pausing frees the cursor; resuming re-locks it (PC).
2. Bindings stay in `PlayerInputHandler`: new `PausePressed` edge flag, read every frame even while gameplay input is disabled; new `SetPaused(bool)` gate, independent of `SetInputEnabled` (death), so neither clobbers the other.
3. Pause = `Time.timeScale = 0` + `AudioListener.pause = true`. HitStop cannot restore time while paused (see Flow).
4. Main Menu: restore timeScale/audio, load scene `TitleScreen`. Quit: same as `TitleScreen.Quit()` (Editor stops play, else `Application.Quit()`), hidden on WebGL.
5. Cancel while paused (Escape, Start, gamepad B / UI Cancel) = Resume.
6. Controllers: `<Gamepad>` gets D-pad Move; every gameplay action gets a `<Joystick>` fallback. uGUI for joysticks via a runtime clone of the EventSystem module's actions asset with joystick bindings added.

## State / flow
```
            Pause trigger (Esc | Start | Joy start | touch button)
 [Playing] ----------------------------------------------> [Paused]
     ^   (also from Playing-but-Dead)                         |
     |  Resume btn | Submit on Resume | Cancel (Esc/Start/B)  |
     +-------------------------------------------------------+
                                                              | Main Menu btn
                                                              v
                      [TitleScreen scene loaded] (timeScale=1, audio on, HitStop.Cancel)
                                                              | Quit btn (from Paused)
                                                              v
                              Application.Quit / stop Play Mode (Editor)
```
Enter Paused (in order): `HitStop.Cancel()` -> `savedScale = Time.timeScale` -> `Time.timeScale=0` -> `AudioListener.pause=true` -> `HitStop.Suspended=true` -> `input.SetPaused(true)` -> show overlay, select Resume.
Leave Paused: hide overlay -> `HitStop.Suspended=false` -> `Time.timeScale=savedScale` -> `AudioListener.pause=false` -> `input.SetPaused(false)`.
- **Dead player:** pause opens normally. `SetPaused(false)` re-applies cursor lock / touch UI ONLY if `InputEnabled` is true; a dead player (`SetInputEnabled(false)`) stays unlocked, touch controls hidden, gameplay input off. Main Menu is the way out.
- **HitStop:** entering pause calls `HitStop.Cancel()` (restores the pre-hitstop scale so `savedScale` is clean). Add `static bool Suspended` to `HitStop`; `Play()` returns early while true; `End()` never writes `Time.timeScale` while true. A hitstop therefore can never un-freeze a pause or leave scale 0 after resume.
- **Same-frame guard:** pause opens on frame N and UI Cancel (Esc/B) fires the same frame. PauseMenu evaluates Cancel only if it was already paused at the start of the frame, and resumes at most once per frame (`Time.frameCount` guard).
- Pause does not exist on the TitleScreen scene (component only in Demo).

## Pause screen layout (Canvas 1920x1080 reference, ScaleWithScreenSize, match 0.5)
```
+-----------------------------------------------------------+  Overlay: stretch (0,0)-(1,1), black a=0.6
| [II] (touch only)                                         |  Touch pause btn: anchor/pivot (0,1),
|                                                           |  pos (40,-40), size 110x110
|                       P A U S E D                         |  Title: anchor (.5,.5), pos (0,200),
|                                                           |  size 800x120, TMP 96, white
|                    [   Resume    ]  <- preselected        |  Resume    pos (0,  60) size 420x96
|                    [  Main Menu  ]                        |  Main Menu pos (0, -60) size 420x96
|                    [    Quit     ]  (hidden on WebGL)     |  Quit      pos (0,-180) size 420x96
+-----------------------------------------------------------+
```
Style = TitleScreen: TMP font `LiberationSans SDF` (guid `8f586378b4e144a9851e7b34d9b748ee`), button label TMP 48 white; button ColorBlock normal (0.18,0.52,0.78), highlighted/selected (0.26,0.66,0.95), pressed (0.12,0.38,0.6). Gap 24 (TitleScreen's two-button menu is 420x216). Navigation: Automatic (vertical), so it still works when Quit is hidden.

Mobile button placement (from Demo.unity): HUD health bar is top-RIGHT (anchor 1,1, pos -40,-40, 380x38); joystick bottom-left (250,250, 390x390); sprint bottom-left (520,110); jump/attack bottom-right; LookArea covers x 0.4..1 of the screen. Top-left is free of all of them and outside LookArea. The pause canvas (sorting 200) sits above MobileControls (sorting 100), so it takes the touch first.
Button visible only if `input.MobileControlsActive && !paused`. Unlike MobileInputUI it stays visible when the player is dead (touch UI is hidden then, but pause must stay reachable). Inset by `Screen.safeArea` (same approach as `MobileInputUI.ApplySafeArea`).

## Runtime hierarchy (built in `PauseMenu.Awake`)
```
PauseMenu (scene GameObject)                  <- the only scene change
 \- PauseCanvas   Canvas(Overlay, sortingOrder 200) CanvasScaler GraphicRaycaster
     |- PauseButton (touch)  Image Button -> Label TMP "II"
     \- Overlay     Image(black .6)   [active only while paused]
         |- Title      TMP "PAUSED"
         |- ResumeBtn  Image Button -> Label TMP "Resume"
         |- MenuBtn    Image Button -> Label TMP "Main Menu"
         \- QuitBtn    Image Button -> Label TMP "Quit"
```
### Scene GameObject `PauseMenu` (Demo.unity, root, active)
| Component | Field | Value |
|---|---|---|
| Transform | | identity |
| `PauseMenu` (new) | `input` | ref to scene `PlayerInputHandler` (fallback `FindFirstObjectByType`) |
| | `titleScene` | `TitleScreen` |
| | `font` | TMP asset guid `8f586378b4e144a9851e7b34d9b748ee`, fileID 11400000 |
| | `overlayColor` | (0,0,0,0.6) |
| | `buttonNormal / Highlighted / Pressed` | (0.18,0.52,0.78) / (0.26,0.66,0.95) / (0.12,0.38,0.6) |
| | `titleSize` / `buttonLabelSize` | 96 / 48 |
| | `buttonSize` / `buttonGap` | (420,96) / 24 |
| | `canvasSortingOrder` | 200 |
| | `touchButtonSize` / `touchButtonMargin` | 110 / 40 |

## Device and binding table
| Action | Keyboard / Mouse | Gamepad (XInput, DS4, etc.) | Joystick (SDL on Linux, generic HID) | Touch |
|---|---|---|---|---|
| Move | WASD, arrows | leftStick + **dpad (new)** | `<Joystick>/stick`, `<Joystick>/hat` | VirtualJoystick |
| Look | Mouse delta (cursor locked) | rightStick | 2DVector composite from `rotateX` (left/right) and `rotateY` (Up uses `invert`, clamp 0..1; Down clamp 0..1) | LookArea |
| Jump | Space | buttonSouth | `a`, `trigger` | JumpButton |
| Sprint | LeftShift | leftStickPress | `thumbLeft` | SprintButton |
| Attack | J, left click (cursor locked) | buttonWest | `x` | AttackButton |
| Pause / Resume | Escape (Android back too) | **start (new)** | **`start` (new)** | **PauseButton (new)** |
| UI Navigate | arrows/WASD (module default) | dpad/leftStick (default) | **`hat`, `stick` (clone)** | tap |
| UI Submit | Enter/Space (default) | buttonSouth (default) | **`a`, `trigger` (clone)** | tap |
| UI Cancel (= Resume) | Escape (default) | buttonEast (default) | **`b` (clone)** | n/a |

Processors: Vector2 sticks `stickDeadzone(min=0.2,max=0.925)`; look axes `axisDeadzone(min=0.2)`. XInput needs no new class: `XInputControllerWindows` derives from `Gamepad` (`windowsGamepadBackendHint: 0` = XInput already).
EventSystem hook: new static helper `JoystickUIBindings.Apply(InputSystemUIInputModule)` does `clone = Object.Instantiate(module.actionsAsset)`, adds the joystick bindings above to `UI/Navigate`, `UI/Submit`, `UI/Cancel`, then `module.actionsAsset = clone`. Called from `PauseMenu.Awake` and `TitleScreen.Awake` (title needs joystick nav too). Idempotent; destroy clone in OnDestroy.

## Interaction table
| Event | Source | Listener | Result |
|---|---|---|---|
| Esc / Start / Joy start | `PlayerInputHandler.pauseAction` | `PauseMenu.Update` reads `input.PausePressed` | Playing -> Pause(); Paused -> Resume() |
| Touch pause tapped | `PauseButton.onClick` | `PauseMenu` | Pause() |
| Pause() | `PauseMenu` | `HitStop` | `Cancel()` then `Suspended=true` |
| Pause() | `PauseMenu` | `PlayerInputHandler` | `SetPaused(true)`: ClearOutputs, cursor free, `mobileInputUI.SetVisible(false)`; Update skips gameplay and `UpdateCursor` (no click re-lock while paused) |
| Pause() | `PauseMenu` | `EventSystem` | `SetSelectedGameObject(ResumeBtn)` |
| Cancel while paused | module cancel action | `PauseMenu` polls `WasPressedThisFrame` | Resume() (once per frame) |
| Resume() | `PauseMenu` | `HitStop`, time, audio | `Suspended=false`, `timeScale=savedScale`, `AudioListener.pause=false` |
| Resume() | `PauseMenu` | `PlayerInputHandler` | `SetPaused(false)`; if `InputEnabled`: `appliedModeValid=false` (re-lock cursor / show touch UI); else stays unlocked |
| Player dies (`PlayerHealth.Died`) | `PlayerController.HandleDeath` | `PlayerInputHandler.SetInputEnabled(false)` | gameplay off; `PausePressed` still read; pause still opens |
| Main Menu clicked | `MenuBtn` | `PauseMenu` | `HitStop.Cancel`, `Suspended=false`, `timeScale=1`, `AudioListener.pause=false`, `SceneManager.LoadScene(titleScene)` |
| Quit clicked | `QuitBtn` | `PauseMenu` | Editor: `isPlaying=false`; else `Application.Quit()` |
| `PauseMenu` disabled/destroyed while paused | Unity | `PauseMenu` | restore timeScale, audio, `Suspended=false` |
| hat / `a` / `b` while paused | cloned UI actions | `InputSystemUIInputModule` | navigate / submit / cancel buttons |
| Touch UI visibility | `PlayerInputHandler` | `MobileInputUI.SetVisible` | hidden while paused or dead; PauseButton unaffected by death |

## Files
- CREATE `Assets/Scripts/UI/PauseMenu.cs` (+ `.meta` with a fixed GUID, since Auto Refresh is off): runtime UI build, state machine, time/audio/HitStop handling, menu actions.
- CREATE `Assets/Scripts/Input/JoystickUIBindings.cs` (+ `.meta`): clones the module actions asset and adds joystick bindings.
- MODIFY `Assets/Scripts/Input/PlayerInputHandler.cs`: add `pauseAction`, `PausePressed`, `SetPaused(bool)`; `<Gamepad>/dpad` on Move; all `<Joystick>` bindings; remove `unlockCursorAction`; gate Update and `UpdateCursor` on paused; `SetInputEnabled(true)` must not lock cursor or show touch UI while paused.
- MODIFY `Assets/Scripts/Combat/HitStop.cs`: `static bool Suspended`, honoured by `Play` and `End`.
- MODIFY `Assets/Scripts/UI/TitleScreen.cs`: one line in `Awake` calling `JoystickUIBindings.Apply`.
- MODIFY `Assets/Scenes/Demo.unity`: append one `PauseMenu` GameObject (Transform + PauseMenu). Nothing else. Save from the Editor only after the user has refreshed (Auto Refresh is off).

## Acceptance checklist (static)
- [ ] `PlayerInputHandler`: `<Gamepad>/dpad` on Move; `<Joystick>` bindings for Move/Look/Jump/Sprint/Attack/Pause per the table; pause action on Esc, Gamepad start, Joystick start; enabled/disabled/disposed like the other actions.
- [ ] `PausePressed` computed before any early return and true for one frame only; `SetPaused` is separate from `inputEnabled`.
- [ ] No cursor re-lock or mouse attack while paused; Esc no longer only unlocks the cursor.
- [ ] `HitStop.Suspended` checked in `Play` and `End`; PauseMenu calls `HitStop.Cancel()` before saving the scale.
- [ ] Resume never calls `SetInputEnabled(true)`; a dead player stays input-disabled after Resume.
- [ ] Main Menu and Quit restore `timeScale=1`/audio and match `TitleScreen.Quit()`; Quit hidden on `RuntimePlatform.WebGLPlayer`.
- [ ] Layout and style values match this spec; font GUID `8f586378b4e144a9851e7b34d9b748ee`; Resume preselected.
- [ ] Touch PauseButton only when `MobileControlsActive`; top-left; no overlap with listed MobileControls/HUD rects.
- [ ] Demo.unity diff is exactly one GameObject + its two components; script GUIDs match the `.meta` files; build indices TitleScreen 0, Demo 1 unchanged.
- [ ] `JoystickUIBindings` clones (never mutates the package asset) and is idempotent.
- [ ] `PlayerSettings.runInBackground` unchanged (0).

## Manual test (user)
- Keyboard/mouse: Esc pauses, cursor free, world and audio frozen; Esc again or Resume re-locks the cursor and mouse-look works; clicking Resume does not also attack.
- XInput pad: D-pad moves; Start pauses; D-pad/stick navigates, A selects, B resumes.
- SDL / generic pad: stick/hat move, right stick looks, `a` jumps, `x` attacks, `start` pauses, hat + `a`/`b` operate the menu.
- Pause during a hitstop: nothing resumes while paused; after Resume, time is normal.
- Die, then Esc: menu opens; Resume leaves you frozen and unlocked; Main Menu works.
- Main Menu then Play again: movement, audio and time normal. Quit closes the player.
- Touch (Android): button top-left, back button toggles pause, no overlap with health bar or controls.

## Assumptions
- SDL layout names are as given (`stick` Y-up, `rotateY` raw up negative). Generic Windows DirectInput pads may expose different axes/buttons, so they are best effort.
- Assigning `module.actionsAsset` at runtime in Awake is supported in Input System 1.19. If not, add the bindings to the module's existing `InputActionReference` actions instead.
- PauseButton reuses `MobileControlsActive` and stays visible when the player is dead.
- No confirmation dialog for Main Menu / Quit (not requested).
- Android back arrives as `<Keyboard>/escape`.
- Losing window focus does not auto-pause (out of scope).

## Needs user decision
None.
