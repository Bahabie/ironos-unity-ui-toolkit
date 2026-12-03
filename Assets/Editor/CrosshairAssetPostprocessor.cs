using UnityEngine;
using UnityEditor;

namespace IronLegacy.Editor
{
    /// <summary>
    /// AssetPostprocessor ensuring Crosshair textures conform strictly to anti-aliased micro-dot requirements:
    /// - textureType: Sprite (2D and UI) [8]
    /// - filterMode: Bilinear [1]
    /// - mipmapEnabled: false [0]
    /// - alphaIsTransparency: true [1]
    /// - textureCompression: Uncompressed [0]
    /// </summary>
    public class CrosshairAssetPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (assetPath.Contains("Crosshair_Circle_AA") || assetPath.Contains("Crosshair_Default") || assetPath.Contains("Crosshair_Interact"))
            {
                TextureImporter importer = (TextureImporter)assetImporter;
                bool modified = false;

                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    modified = true;
                }

                if (importer.filterMode != FilterMode.Bilinear)
                {
                    importer.filterMode = FilterMode.Bilinear;
                    modified = true;
                }

                if (importer.mipmapEnabled)
                {
                    importer.mipmapEnabled = false;
                    modified = true;
                }

                if (!importer.alphaIsTransparency)
                {
                    importer.alphaIsTransparency = true;
                    modified = true;
                }

                TextureImporterPlatformSettings defaultSettings = importer.GetDefaultPlatformTextureSettings();
                if (defaultSettings.textureCompression != TextureImporterCompression.Uncompressed)
                {
                    defaultSettings.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SetPlatformTextureSettings(defaultSettings);
                    modified = true;
                }

                if (modified)
                {
                    Debug.Log($"[CrosshairAssetPostprocessor] Applied anti-aliased micro-dot import settings to {assetPath}");
                }
            }
        }
    }

    /// <summary>
    /// Verification and auto-reimport runner for HUD Crosshair sprites.
    /// </summary>
    [InitializeOnLoad]
    public static class CrosshairImporterVerifier
    {
        static CrosshairImporterVerifier()
        {
            EditorApplication.delayCall += VerifyAndForceImport;
        }

        [MenuItem("Iron Legacy/Verify & Reimport Crosshair Sprites")]
        public static void VerifyAndForceImport()
        {
            string[] paths = new string[]
            {
                "Assets/Scripts/UI/IronOS/Icons/Crosshair_Circle_AA.png",
                "Assets/Scripts/UI/IronOS/Icons/Crosshair_Default.png",
                "Assets/Scripts/UI/IronOS/Icons/Crosshair_Interact.png"
            };

            foreach (string path in paths)
            {
                if (System.IO.File.Exists(path))
                {
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                    if (importer != null)
                    {
                        Debug.Log($"[CrosshairVerifier] Verified {path}: Type={importer.textureType}, Filter={importer.filterMode}, Mipmaps={importer.mipmapEnabled}, AlphaIsTransparency={importer.alphaIsTransparency}");
                    }
                }
            }

            VerifySceneCrosshair();
        }

        [MenuItem("Iron Legacy/Verify Scene Crosshair Setup")]
        public static void VerifySceneCrosshair()
        {
            var images = Object.FindObjectsByType<UnityEngine.UI.Image>(FindObjectsInactive.Include);
            foreach (var img in images)
            {
                if (img != null && img.gameObject.name == "Crosshair")
                {
                    RectTransform rt = img.rectTransform;
                    Debug.Log($"[CrosshairVerifier] Crosshair UI element found in scene: sizeDelta={rt.sizeDelta}, rot={rt.localEulerAngles}, sprite={(img.sprite != null ? img.sprite.name : "null")}, raycastTarget={img.raycastTarget}, color={img.color}");
                }
            }
        }
    }
}
