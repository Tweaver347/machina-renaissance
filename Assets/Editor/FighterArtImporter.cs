using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Machina.EditorTools
{
    /// <summary>
    /// Import settings for the Meshy-generated fighters under Assets/Art/Characters, applied the
    /// first time a file is imported (change them by hand afterwards and they stick):
    /// - every model and clip is Humanoid, so clips made on Il Leone's rig play on any fighter;
    /// - "Name@Clip.fbx" files are animation-only, one clip named after the part after '@';
    /// - root motion is left out: the combat code places fighters, clips only pose them.
    /// </summary>
    public sealed class FighterArtImporter : AssetPostprocessor
    {
        const string Root = "Assets/Art/Characters/";

        static readonly HashSet<string> Looping = new HashSet<string>
        {
            "CombatIdle", "WalkForward", "WalkBack", "StrafeLeft", "StrafeRight",
            "RelaxedIdle", "Walk", "Run", "Sprint", "GuardStrafeLeft",
            "MechIdle", "MechWalk", "MechRun"
        };

        /// <summary>Part of a clip to keep, as fractions of its length (cuts a start-up and stop).</summary>
        static readonly Dictionary<string, Vector2> Trim = new Dictionary<string, Vector2>
        {
            { "GuardStrafeLeft", new Vector2(0.225f, 0.84f) },
            // Mech locomotion (Meshy text-to-motion): ranges where the pose loops cleanly.
            { "MechIdle", new Vector2(0.151f, 0.975f) },
            { "MechWalk", new Vector2(0.151f, 0.807f) },
            { "MechRun", new Vector2(0.286f, 0.899f) },
        };

        /// <summary>Clips that also get a left/right mirrored copy named "Clip_Mirror".</summary>
        static readonly HashSet<string> Mirrored = new HashSet<string> { "StandDodge", "GuardStrafeLeft" };

        static bool IsFighterArt(string path) { return path.StartsWith(Root) && path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase); }
        static bool IsClipFile(string path) { return Path.GetFileNameWithoutExtension(path).Contains("@"); }

        void OnPreprocessModel()
        {
            if (!IsFighterArt(assetPath) || !assetImporter.importSettingsMissing) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importCameras = false;
            mi.importLights = false;
            if (IsClipFile(assetPath))
            {
                mi.importAnimation = true;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importBlendShapes = false;
            }
            else
            {
                mi.importAnimation = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            }
        }

        /// <summary>Textures extracted from the models: Meshy names its normal maps "*_normal".</summary>
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Art/") || !assetPath.Contains("/Textures/") || !assetImporter.importSettingsMissing) return;
            if (Path.GetFileNameWithoutExtension(assetPath).EndsWith("_normal"))
                ((TextureImporter)assetImporter).textureType = TextureImporterType.NormalMap;
        }

        void OnPreprocessAnimation()
        {
            if (!IsFighterArt(assetPath) || !IsClipFile(assetPath) || !assetImporter.importSettingsMissing) return;
            var mi = (ModelImporter)assetImporter;
            var defaults = mi.defaultClipAnimations;
            if (defaults == null || defaults.Length == 0) return;

            string clipName = Path.GetFileNameWithoutExtension(assetPath).Split('@')[1];
            var clips = new List<ModelImporterClipAnimation> { Configure(defaults[0], clipName, false) };
            if (Mirrored.Contains(clipName)) clips.Add(Configure(defaults[0], clipName + "_Mirror", true));
            mi.clipAnimations = clips.ToArray();
        }

        /// <summary>
        /// Meshy embeds its textures in the FBX, and Unity leaves embedded textures out of the
        /// imported materials (they come in plain white) until they are extracted. The first time
        /// a model under Assets/Art imports, extract them to a Textures folder beside it; the
        /// re-import that follows finds them there by name and hooks them into the materials.
        /// </summary>
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            foreach (var path in imported)
            {
                if (!path.StartsWith("Assets/Art/") || !path.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase) || IsClipFile(path)) continue;
                string dir = Path.GetDirectoryName(path).Replace('\\', '/') + "/Textures";
                if (AssetDatabase.IsValidFolder(dir)) continue;
                string model = path;
                EditorApplication.delayCall += () => ExtractTextures(model, dir);
            }
        }

        static void ExtractTextures(string model, string dir)
        {
            if (AssetDatabase.IsValidFolder(dir)) return;
            var mi = AssetImporter.GetAtPath(model) as ModelImporter;
            if (mi == null) return;
            string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, "Textures");
            if (!mi.ExtractTextures(dir))
            {
                Debug.LogWarning("No embedded textures to extract from " + model);
                return;
            }
            AssetDatabase.Refresh();
            AssetDatabase.ImportAsset(model, ImportAssetOptions.ForceUpdate);
            Debug.Log("Extracted the embedded textures of " + model + " to " + dir);
        }

        static ModelImporterClipAnimation Configure(ModelImporterClipAnimation source, string name, bool mirror)
        {
            string baseName = mirror ? name.Replace("_Mirror", "") : name;
            float first = source.firstFrame, last = source.lastFrame;
            Vector2 trim;
            if (Trim.TryGetValue(baseName, out trim))
            {
                float len = last - first;
                last = first + len * trim.y;
                first = first + len * trim.x;
            }
            bool loop = Looping.Contains(baseName);
            return new ModelImporterClipAnimation
            {
                name = name,
                takeName = source.takeName,
                firstFrame = Mathf.Round(first),
                lastFrame = Mathf.Round(last),
                loopTime = loop,
                loopPose = loop,
                // Bake turning and height into the pose; let sideways travel go to root motion,
                // which the fighters ignore (applyRootMotion is off).
                lockRootRotation = true,
                keepOriginalOrientation = true,
                lockRootHeightY = true,
                keepOriginalPositionY = true,
                lockRootPositionXZ = false,
                mirror = mirror,
            };
        }
    }
}
