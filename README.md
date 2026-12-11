# Machina Renaissance

Third-person melee fighting game from Thomas's college design doc: wooden Renaissance
Automata fighting in coliseum arenas. This repository starts with an **offline combat
prototype**: Il Leone (da Vinci's Automaton) against a training dummy, with placeholder art.

## Open the prototype

1. Install a Unity 6 LTS editor through Unity Hub (Unity 6.3 LTS or newer).
2. Unity Hub > **Add** > **Add project from disk** > pick this folder. If Hub asks which editor
   to use, pick your Unity 6 version. The first import takes a few minutes.
3. Press **Play** in any scene, even the empty default one. The main menu builds itself at
   runtime (`GameBootstrap`): Il Leone idling in the coliseum, with a column of parchment
   buttons. **Training** starts the duel; the other modes from the design doc are locked
   placeholders. To skip the menu while iterating on combat, add a `DuelDirector` component
   to any object in the scene.
4. If Unity asks to enable the new Input System backend and restart, say yes. The prototype
   works with either the old Input Manager or the Input System package.

## Controls (from the GDD control table)

| Mouse and keyboard | Gamepad | Action |
|---|---|---|
| Tab or middle click | Right stick click | Lock on / release (attacking or blocking also locks on) |
| Mouse (free) | Right stick (free) | Look around while not locked on; WASD runs relative to the camera, Left Shift (left stick click) sprints |
| Hold Left Alt (locked) | | Look around without changing stance |
| Scroll wheel | | Zoom the camera |
| Mouse flick or arrow keys (locked) | D-pad or right stick (locked) | Change stance (left, top, right) |
| Left click | Right bumper | Light attack |
| Hold left click | Right trigger | Heavy attack |
| Right click (hold) | Left bumper | Block. Tap just before impact to parry |
| Q | B | Cancel a heavy early (feint) |
| Space + A / D / S | A + left stick | Dodge left / right / back |
| W + Space | A + stick forward | Dash forward |
| WASD | Left stick | Move (strafe around the dummy while locked on) |
| F2 | | Parry timing cue on or off |
| 1 / 2 / 3 | | Dummy mode: Passive, Blocker, Attacker |
| R | | Reset both fighters |
| F1 | | Show or hide the controls panel |
| Esc | | Pause menu: Resume, Restart, Main Menu |

## What to try

- **Stances and block**: in Attacker mode (3) the dummy's attack direction lights up red over
  it. Move your guard to the same side and hold right click: you take 15% chip damage.
- **Parry**: tap right click in the last 200 ms before a heavy lands (150 ms for a light), with
  your guard on the right side. No damage, and the dummy is stunned.
- **Dodge-counter**: right after a parry, dodge toward the side the attack came from (back for a
  top attack). It turns into an unblockable counter for 30 damage.
- **Feint**: in Blocker mode (2) the dummy reads your attack direction after 250 ms. Start a
  heavy, switch direction before it locks (300 ms before impact) or cancel it with Q.
- **Combo**: Light, Light, Heavy (LLH) in quick succession. The heavy gets +50% damage only if
  both lights landed. Try it in Passive mode (1), then against Blocker mode.
- **Stamina**: run it to 0 and you are Wound Down for 2 s: slower attacks, no dodge, and your
  next block breaks.

## Code layout

| Folder | What lives there |
|---|---|
| `Assets/Scripts/Combat` | The combat rules (`Machina.Combat` assembly). Pure C#, no UnityEngine, whole numbers only, stepped one 60 fps frame at a time with one input struct per player. This is the part that moves into a deterministic rollback simulation (Photon Quantum 3) later. |
| `Assets/Scripts/Game` | Unity side: input, movement, camera, placeholder visuals and the HUD. It only feeds input in and shows results. |
| `Assets/Tests/EditMode` | NUnit tests for every combat rule. Run them in **Window > General > Test Runner > EditMode**. |

All tuning numbers are in `CombatConfig.cs`, taken from *Combat design addendum v1*. Most are
guesses meant to be tuned in playtests.
