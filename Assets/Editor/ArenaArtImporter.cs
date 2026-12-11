using System.IO;
using UnityEditor;
using UnityEngine;

namespace Machina.EditorTools
{
    /// <summary>
    /// Import settings for the free arena art under Assets/Resources/Arena (Poly Haven, CC0),
    /// applied the first time each file is imported:
    /// - props are static meshes: no animation, cameras or lights; materials keep the FBX
    ///   material names, which ArenaArt uses to pick texture sets at runtime;
    /// - "*_normal" textures are normal maps; "*_ms" (metallic/smoothness) and "*_ao" are linear data;
    /// - the sky .hdr is a single equirectangular texture without mipmaps.
    /// </summary>
    public sealed class ArenaArtImporter : AssetPostprocessor
    {
        const string Root = "Assets/Resources/Arena/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Root) || !assetImporter.importSettingsMissing) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialName = ModelImporterMaterialName.BasedOnMaterialName;
            mi.addCollider = false;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Root) || !assetImporter.importSettingsMissing) return;
            var ti = (TextureImporter)assetImporter;
            string name = Path.GetFileNameWithoutExtension(assetPath);

            if (assetPath.StartsWith(Root + "Sky/"))
            {
                ti.mipmapEnabled = false;
                ti.wrapModeU = TextureWrapMode.Repeat;
                ti.wrapModeV = TextureWrapMode.Clamp;
                ti.maxTextureSize = 4096;
                ti.textureCompression = TextureImporterCompression.CompressedHQ;
                return;
            }

            if (name.EndsWith("_normal")) ti.textureType = TextureImporterType.NormalMap;
            else if (name.EndsWith("_ms") || name.EndsWith("_ao")) ti.sRGBTexture = false;
            ti.anisoLevel = 4;
        }
    }
}
