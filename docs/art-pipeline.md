# Fighter art: models, rigs and animations

All character art is original and was generated with Meshy (text to 3D, auto-rig, animation library).

| File | What it is |
| --- | --- |
| `Assets/Art/Characters/IlLeone/IlLeone.fbx` | Il Leone: walnut-and-brass clockwork duelist with a gear mane. Rigged, 1.9 m. |
| `Assets/Art/Characters/TrainingAutomaton/TrainingAutomaton.fbx` | Pine training automaton with straw padding. Rigged, 1.8 m. |
| `Assets/Art/Props/LeoneSword.fbx` | Arming sword with a gear cross-guard. Grip at the origin, blade along +Y, 0.95 m. |
| `Assets/Art/Characters/IlLeone/Animations/IlLeone@<Clip>.fbx` | 25 clips, skeleton only (the mesh was stripped to keep them small). |

## How it plays in Unity

- `Assets/Editor/FighterArtImporter.cs` sets every file under `Assets/Art/Characters` to **Humanoid** on first import, so clips made on Il Leone's rig retarget to any fighter. Root motion is ignored: the combat code places the fighters.
- Meshy embeds its textures in the FBX, which Unity does not wire into the materials on its own. The same importer extracts them once to a `Textures` folder beside each model (`*_normal` files become normal maps) and re-imports the model so the materials pick them up. The extracted textures are committed; delete a `Textures` folder to extract again.
- `Assets/Editor/FighterAssetBuilder.cs` builds `Assets/Resources/Fighters/IlLeone.asset` and `TrainingAutomaton.asset` (a `FighterMoveset`) the first time the project opens. Rebuild with **Machina > Build Fighter Assets**. Rebuilding resets any hand tuning.
- `FighterView` uses the moveset when it exists and falls back to the primitive placeholders when it does not.
- `FighterAnimator` has no Animator Controller. Each frame it picks a clip and a time from the Fighter's state, frame in state, attack and stance. Attacks hit their `Impact` point exactly on the combat core's impact frame, and a rollback re-sim lands on the same pose.

## Clip mapping (right-handed sword)

| Combat state | Clip | Notes |
| --- | --- | --- |
| Guard left / top / right | MechLightRight @0.24 / MechGuardTop / MechGuardRight | held poses; left guard is the cocked start of the light left |
| Light left / top / right | MechLightRight / MechLightTop / MechLightLeft | heavy mech clips (Meshy text-to-motion); its left/right labels were swapped, so measured direction wins |
| Heavy left / top / right | MechHeavyLeft / MechLightTop (slower) / MechHeavyRight | |
| Counter (unblockable) | MechCounter | |
| Block / parry reaction | Block1 / Block3 | |
| Dodge left / right / back / forward | StandDodge (mirrored) / StandDodge / StepBack / RollDodge | |
| Hit / parried stagger / guard break / defeated | HitReaction / HitReactionWaist / HitReaction (slow) / KnockDown | |
| Locked-on footwork (legs only) | WalkForward / WalkBack / GuardStrafeLeft (+ mirrored for right) | GuardStrafeLeft made with Meshy text-to-motion, trimmed to its steady part |
| Free movement (full body) | MechIdle / MechWalk / MechRun (sprint = MechRun faster) | heavy flat-footed mech clips from Meshy text-to-motion, blended by ground speed; Shift sprints |

Start, Impact and End were measured from each clip's sword-hand speed. Tune them in the moveset asset's inspector. Sword-arm clips are never mirrored, because mirroring would move the sword into the left hand.

## Known gaps

- No dedicated feint clip: a feint blends back into guard.
- No clip has the sword on the left side as a guard, so the left guard reuses the cocked pose from ChargedSlash.
- The training automaton holds the same sword as Il Leone.
- The model is auto-turned to face forward from its feet. If it still faces backwards, set `ModelYaw` to 180. If the sword sits wrong in the hand, adjust `WeaponOffset` and `WeaponEuler`.

## Meshy task IDs (to rerun or retexture)

- Il Leone: preview `01a263b1-91da-732a-82c2-aa4029237c84`, refine `01a263b4-0976-71f6-8723-6b37fa52122a`, rig `01a263b5-0c24-743c-87ad-1152a76bc640`
- Training automaton: preview `01a263b1-9fe0-776d-8d01-89d33ce0b253`, refine `01a263b4-163a-7496-9b07-3f65f8988b2a`, rig `01a263b5-2216-7009-8829-086b95a93831`
- Sword: preview `01a263b1-ad35-732a-8840-30ad82e07411`, refine `01a263b4-2346-7572-a72e-fd9036f137d6`
- Animation library action IDs: 89, 21, 20, 9, 10, 4, 97, 219, 240, 242, 221, 237, 128, 138, 139, 140, 147, 149, 156, 158, 404, 178, 171, 187, 344
