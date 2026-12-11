using System.Collections.Generic;
using System.IO;
using System.Linq;
using Machina.Game;
using UnityEditor;
using UnityEngine;

namespace Machina.EditorTools
{
    /// <summary>
    /// Creates the FighterMoveset assets that FighterView loads from Resources/Fighters. Runs by
    /// itself the first time the project opens with the art present; Machina > Build Fighter
    /// Assets rebuilds them (and resets any hand tuning in them).
    /// </summary>
    [InitializeOnLoad]
    public static class FighterAssetBuilder
    {
        /// <summary>Bump when the clip mapping changes so existing assets rebuild on the next open.</summary>
        const int Version = 6;
        const string OutDir = "Assets/Resources/Fighters";
        const string ClipDir = "Assets/Art/Characters/IlLeone/Animations";
        const string LeoneModel = "Assets/Art/Characters/IlLeone/IlLeone.fbx";
        const string DummyModel = "Assets/Art/Characters/TrainingAutomaton/TrainingAutomaton.fbx";
        const string Sword = "Assets/Art/Props/LeoneSword.fbx";

        static FighterAssetBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (!File.Exists(LeoneModel)) return;
                var existing = AssetDatabase.LoadAssetAtPath<FighterMoveset>(OutDir + "/IlLeone.asset");
                if (existing != null && existing.BuildVersion >= Version) return;
                var clips = LoadClips();
                // Wait until the newest clips have imported; the next reload tries again.
                if (clips.ContainsKey("MechHeavyRight") && clips.ContainsKey("GuardStrafeLeft_Mirror")) Build();
            };
        }

        [MenuItem("Machina/Build Fighter Assets")]
        public static void Build()
        {
            var clips = LoadClips();
            if (clips.Count == 0)
            {
                Debug.LogWarning("No fighter clips found in " + ClipDir + ". Let the FBX files finish importing, then run Machina > Build Fighter Assets.");
                return;
            }
            if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(OutDir)) AssetDatabase.CreateFolder("Assets/Resources", "Fighters");

            var sword = AssetDatabase.LoadAssetAtPath<GameObject>(Sword);
            Save(Make(clips, AssetDatabase.LoadAssetAtPath<GameObject>(LeoneModel), sword, 1.9f), OutDir + "/IlLeone.asset");
            Save(Make(clips, AssetDatabase.LoadAssetAtPath<GameObject>(DummyModel), sword, 1.8f), OutDir + "/TrainingAutomaton.asset");
            AssetDatabase.SaveAssets();
            Debug.Log("Built fighter movesets in " + OutDir + " from " + clips.Count + " clips.");
        }

        static Dictionary<string, AnimationClip> LoadClips()
        {
            var result = new Dictionary<string, AnimationClip>();
            if (!AssetDatabase.IsValidFolder(ClipDir)) return result;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ClipDir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>())
                    if (!clip.name.StartsWith("__preview__")) result[clip.name] = clip;
            }
            return result;
        }

        static void Save(FighterMoveset set, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<FighterMoveset>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(set, existing);
                existing.name = Path.GetFileNameWithoutExtension(path); // CopySerialized copies the blank name too
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(set);
            }
            else AssetDatabase.CreateAsset(set, path);
        }

        static Move M(Dictionary<string, AnimationClip> clips, string name, float start = 0f, float impact = 0.5f, float end = 1f, float hold = -1f, float speed = 1f)
        {
            AnimationClip clip;
            if (!clips.TryGetValue(name, out clip)) Debug.LogWarning("Fighter clip missing: " + name);
            return new Move { Clip = clip, Start = start, Impact = impact, End = end, HoldPose = hold, Speed = speed };
        }

        /// <summary>
        /// Clip choices and timings were measured from the clips' sword-hand paths: Start skips
        /// anticipation, Impact is where the hand moves fastest, Hold is the pose used as a guard.
        /// </summary>
        static FighterMoveset Make(Dictionary<string, AnimationClip> c, GameObject model, GameObject weapon, float height)
        {
            var s = ScriptableObject.CreateInstance<FighterMoveset>();
            s.BuildVersion = Version;
            s.ModelPrefab = model;
            s.WeaponPrefab = weapon;
            s.TargetHeight = height;

            s.Idle = M(c, "CombatIdle");
            // Heavy mech sword work made with Meshy text-to-motion. Each generated clip holds
            // several swings; Start/Impact/End pick the one measured to come from that side.
            s.GuardLeft = M(c, "MechLightRight", hold: 0.24f);     // blade cocked on the left
            s.GuardTop = M(c, "MechGuardTop", hold: 0.5f);         // blade raised overhead
            s.GuardRight = M(c, "MechGuardRight", hold: 0.5f);     // blade out on the right

            s.LightLeft = M(c, "MechLightRight", start: 0.24f, impact: 0.45f, end: 0.65f);  // left to right
            s.LightTop = M(c, "MechLightTop", start: 0.12f, impact: 0.28f, end: 0.45f);
            s.LightRight = M(c, "MechLightLeft", start: 0.08f, impact: 0.27f, end: 0.55f);  // right to left
            s.HeavyLeft = M(c, "MechHeavyLeft", start: 0.29f, impact: 0.47f, end: 0.63f);
            s.HeavyTop = M(c, "MechLightTop", start: 0.05f, impact: 0.28f, end: 0.5f);     // same chop, slower windup
            s.HeavyRight = M(c, "MechHeavyRight", start: 0.4f, impact: 0.52f, end: 0.7f);
            s.Counter = M(c, "MechCounter", start: 0.08f, impact: 0.24f, end: 0.55f);

            s.Block = M(c, "Block1", start: 0.2f, end: 0.45f, speed: 1.5f);
            s.Parry = M(c, "Block3", start: 0.15f, end: 0.6f, speed: 1.2f);
            s.DodgeLeft = M(c, "StandDodge_Mirror", start: 0.09f, end: 0.65f);
            s.DodgeRight = M(c, "StandDodge", start: 0.09f, end: 0.65f);
            s.DodgeBack = M(c, "StepBack", start: 0.12f, end: 0.68f);
            s.DodgeForward = M(c, "RollDodge", start: 0.25f, end: 0.96f);

            s.HitReact = M(c, "HitReaction", end: 0.65f, speed: 1.2f);
            s.ParriedStagger = M(c, "HitReactionWaist");
            s.GuardBreak = M(c, "HitReaction", speed: 0.8f);
            s.Knockdown = M(c, "KnockDown");

            s.WalkForward = M(c, "WalkForward");
            s.WalkBack = M(c, "WalkBack");
            s.WalkLeft = M(c, "GuardStrafeLeft");          // generated with Meshy text-to-motion
            s.WalkRight = M(c, "GuardStrafeLeft_Mirror");  // legs only, so mirroring is safe
            s.WalkSpeed = 1f;

            // Heavy, flat-footed mech locomotion made with Meshy text-to-motion. Speed is the
            // clip's playback rate (its step cadence); the Free*Speed values are the ground
            // speeds where each clip takes over and must match DuelDirector's.
            s.FreeIdle = M(c, "MechIdle");
            s.FreeWalk = M(c, "MechWalk", speed: 3.4f);    // clip root motion 0.29 m/s: feet match 1 m/s
            s.FreeRun = M(c, "MechRun", speed: 2.8f);      // clip root motion 1.06 m/s: feet match 3 m/s
            s.FreeSprint = M(c, "MechRun", speed: 3.8f);   // 4 m/s of stride at 4.5 m/s: slight slide, still heavy
            s.FreeWalkSpeed = 1f;
            s.FreeRunSpeed = 3f;
            s.FreeSprintSpeed = 4.5f;
            s.StrideRate = 1f;
            return s;
        }
    }
}
