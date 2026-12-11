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
            "CombatIdle", "WalkForward", "WalkBack", "StrafeLeft", "StrafeRight"
        };

        /// <summary>Clips that also get a left/right mirrored copy named "Clip_Mirror".</summary>
        static readonly HashSet<string> Mirrored = new HashSet<string> { "StandDodge" };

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

        static ModelImporterClipAnimation Configure(ModelImporterClipAnimation source, string name, bool mirror)
        {
            return new ModelImporterClipAnimation
            {
                name = name,
                takeName = source.takeName,
                firstFrame = source.firstFrame,
                lastFrame = source.lastFrame,
                loopTime = Looping.Contains(name),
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
