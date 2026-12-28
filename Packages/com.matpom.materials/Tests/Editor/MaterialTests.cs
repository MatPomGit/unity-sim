using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using System.IO;

namespace MatPom.Materials.Editor.Tests
{
    public sealed class MaterialTests
    {
        [Test]
        public void InvalidScalarOrUnsavedMapIsRejected()
        {
            var p = ScriptableObject.CreateInstance<MaterialPreset>();
            var texture = new Texture2D(4,4);
            try
            {
                p.metallic = float.NaN;
                Assert.Throws<System.ArgumentException>(() => MaterialBuilder.Validate(p));
                p.metallic = 0;
                p.baseMap = texture;
                Assert.Throws<System.ArgumentException>(() => MaterialBuilder.Validate(p));
            }
            finally { Object.DestroyImmediate(texture); Object.DestroyImmediate(p); }
        }

        [Test]
        public void TextureWarningDoesNotChangeSourceImportSettings()
        {
            string path = "Assets/MaterialMapTest-" + System.Guid.NewGuid().ToString("N") + ".png";
            var p = ScriptableObject.CreateInstance<MaterialPreset>();
            var texture = new Texture2D(4,4);
            try
            {
                File.WriteAllBytes(path, texture.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.sRGBTexture = true;
                importer.textureType = TextureImporterType.Default;
                importer.SaveAndReimport();
                p.metallicGlossMap = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                p.normalMap = p.metallicGlossMap;
                string hash = AssetDatabase.GetAssetDependencyHash(path).ToString();
                var warnings = MaterialBuilder.TextureWarnings(p);
                Assert.IsTrue(System.Array.Exists(warnings, x => x.StartsWith("Metallic")));
                Assert.IsTrue(System.Array.Exists(warnings, x => x.StartsWith("Normal")));
                Assert.AreEqual(hash, AssetDatabase.GetAssetDependencyHash(path).ToString());
            }
            finally
            {
                Object.DestroyImmediate(texture); Object.DestroyImmediate(p);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void ColorAndDataSlotsUseOnlyMatchingImportSpace()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader || !shader.isSupported) Assert.Ignore("Graphics-capable URP required.");
            string path = "Assets/MaterialColorSpace-" + System.Guid.NewGuid().ToString("N") + ".png";
            var preset = ScriptableObject.CreateInstance<MaterialPreset>();
            var pixels = new Texture2D(4, 4);
            Material color = null, data = null;
            try
            {
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.SaveAndReimport();
                preset.baseMap = preset.metallicGlossMap = preset.occlusionMap = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                string hash = AssetDatabase.GetAssetDependencyHash(path).ToString();
                color = MaterialBuilder.CreateMaterial(preset);
                Assert.AreEqual(preset.baseMap, color.GetTexture("_BaseMap"));
                Assert.IsFalse(color.IsKeywordEnabled("_METALLICSPECGLOSSMAP"));
                Assert.IsFalse(color.IsKeywordEnabled("_OCCLUSIONMAP"));
                Assert.AreEqual(hash, AssetDatabase.GetAssetDependencyHash(path).ToString());

                importer.sRGBTexture = false;
                importer.SaveAndReimport();
                preset.baseMap = preset.metallicGlossMap = preset.occlusionMap = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                hash = AssetDatabase.GetAssetDependencyHash(path).ToString();
                data = MaterialBuilder.CreateMaterial(preset);
                Assert.AreNotEqual(preset.baseMap, data.GetTexture("_BaseMap"));
                Assert.AreEqual(preset.metallicGlossMap, data.GetTexture("_MetallicGlossMap"));
                Assert.AreEqual(preset.occlusionMap, data.GetTexture("_OcclusionMap"));
                Assert.IsTrue(data.IsKeywordEnabled("_METALLICSPECGLOSSMAP"));
                Assert.IsTrue(data.IsKeywordEnabled("_OCCLUSIONMAP"));
                Assert.AreEqual(hash, AssetDatabase.GetAssetDependencyHash(path).ToString());
            }
            finally
            {
                if (color) Object.DestroyImmediate(color);
                if (data) Object.DestroyImmediate(data);
                Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(preset);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void DemoProducesReusableDeterministicMaterialsWithoutOverwrite()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader || !shader.isSupported) Assert.Ignore("Graphics-capable URP required.");
            var original = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string temporaryScene = "Assets/MaterialTest-" + System.Guid.NewGuid().ToString("N") + ".unity";
            bool temporarySave = string.IsNullOrEmpty(original.path);
            string first = null, second = null;
            try
            {
                if (temporarySave)
                {
                    Assert.IsTrue(Application.isBatchMode, "Save the active scene before running this test interactively.");
                    Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(original, temporaryScene));
                }
                first = Path.GetDirectoryName(MaterialBuilder.GenerateDemo()).Replace('\\', '/');
                second = Path.GetDirectoryName(MaterialBuilder.GenerateDemo()).Replace('\\', '/');
                Assert.AreNotEqual(first, second);
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(first + "/Palette.unity"));
                for (int i = 1; i <= 6; i++)
                {
                    var a = AssetDatabase.LoadAssetAtPath<Texture2D>(first + $"/Base-{i:00}.asset");
                    var b = AssetDatabase.LoadAssetAtPath<Texture2D>(second + $"/Base-{i:00}.asset");
                    Assert.IsNotNull(a); Assert.IsNotNull(b);
                    Assert.AreEqual(128, a.width); Assert.AreEqual(128, a.height);
                    Assert.IsTrue(a.isDataSRGB); Assert.AreEqual(TextureWrapMode.Repeat, a.wrapMode);
                    Assert.Greater(a.mipmapCount, 1);
                    CollectionAssert.AreEqual(a.GetPixels32(), b.GetPixels32());
                    var material = AssetDatabase.LoadAssetAtPath<Material>(first + $"/Material-{i:00}.mat");
                    var preset = AssetDatabase.LoadAssetAtPath<MaterialPreset>(first + $"/Preset-{i:00}.asset");
                    Assert.IsNotNull(material); Assert.IsNotNull(preset);
                    Assert.AreEqual(a, material.GetTexture("_BaseMap"));
                    Assert.AreEqual(a, preset.baseMap);
                }
            }
            finally
            {
                if (first != null) AssetDatabase.DeleteAsset(first);
                if (second != null) AssetDatabase.DeleteAsset(second);
                if (temporarySave && AssetDatabase.LoadAssetAtPath<SceneAsset>(temporaryScene))
                {
                    UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                        UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                        UnityEditor.SceneManagement.NewSceneMode.Single);
                    AssetDatabase.DeleteAsset(temporaryScene);
                }
            }
        }

        [Test]
        public void OpaquePresetPreservesAuthorValues()
        {
            var p = ScriptableObject.CreateInstance<MaterialPreset>();
            if (!Shader.Find("Universal Render Pipeline/Lit"))
            {
                Object.DestroyImmediate(p); Assert.Ignore("URP required.");
            }
            Material material = null;
            try
            {
                p.baseColor = new Color(0.2f, 0.4f, 0.6f, 0.4f);
                p.metallic = 0.7f; p.smoothness = 0.8f;
                material = MaterialBuilder.CreateMaterial(p);
                Assert.AreEqual(0, material.GetFloat("_Surface"));
                Assert.AreEqual(1, material.GetFloat("_ZWrite"));
                Assert.AreEqual(p.metallic, material.GetFloat("_Metallic"));
                Assert.AreEqual(p.smoothness, material.GetFloat("_Smoothness"));
                Assert.AreEqual(1, material.GetColor("_BaseColor").a);
                Assert.AreEqual(0.4f, p.baseColor.a);
                Assert.IsFalse(material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"));
            }
            finally
            {
                if (material) Object.DestroyImmediate(material);
                Object.DestroyImmediate(p);
            }
        }
    }
}
