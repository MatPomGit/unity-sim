using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;

namespace MatPom.Landscape.Editor.Tests
{
    public sealed class LandscapeTests
    {
        LandscapePreset preset;
        [SetUp] public void Setup() => preset = ScriptableObject.CreateInstance<LandscapePreset>();
        [TearDown] public void TearDown() => Object.DestroyImmediate(preset);

        [TestCase(LandscapeStyle.Rolling)]
        [TestCase(LandscapeStyle.Hills)]
        [TestCase(LandscapeStyle.Plateau)]
        public void SharedEdgesRemainSeamlessAndDeterministic(LandscapeStyle style)
        {
            preset.style = style;
            preset.heightResolution = 129;
            var left = LandscapeBuilder.Heightmap(preset, 0, 0);
            var right = LandscapeBuilder.Heightmap(preset, 1, 0);
            var top = LandscapeBuilder.Heightmap(preset, 0, 1);
            var replay = LandscapeBuilder.Heightmap(preset, 0, 0);
            for (int i = 0; i < 129; i++)
            for (int j = 0; j < 129; j++)
            {
                Assert.That(left[i,j], Is.InRange(0f, 1f));
                Assert.AreEqual(left[i,j], replay[i,j]);
                if (j == 0) Assert.AreEqual(left[i,128], right[i,0]);
                if (i == 0) Assert.AreEqual(left[128,j], top[0,j]);
            }
        }

        [Test]
        public void TerrainModulesAreRegisteredInConsumer()
        {
            var names = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()
                .Select(package => package.name).ToArray();
            Assert.Contains("com.unity.modules.terrain", names);
            Assert.Contains("com.unity.modules.terrainphysics", names);
        }

        [Test]
        public void ScatterRejectsNonPersistentAndNonVisualPrefabs()
        {
            string path = "Assets/VisualPrefabTest-" + System.Guid.NewGuid().ToString("N") + ".prefab";
            var obj = new GameObject("Decorative Object");
            try
            {
                Assert.IsFalse(LandscapeBuilder.IsVisualPrefab(obj));
                obj.AddComponent<MeshFilter>();
                obj.AddComponent<MeshRenderer>();
                var prefab = PrefabUtility.SaveAsPrefabAsset(obj, path);
                Assert.IsTrue(LandscapeBuilder.IsVisualPrefab(prefab));
                obj.AddComponent<BoxCollider>();
                prefab = PrefabUtility.SaveAsPrefabAsset(obj, path);
                Assert.IsFalse(LandscapeBuilder.IsVisualPrefab(prefab));
            }
            finally
            {
                Object.DestroyImmediate(obj);
                AssetDatabase.DeleteAsset(path);
            }
        }

        [Test]
        public void DemoProducesSceneAndReusableAssets()
        {
            if (!Shader.Find("Universal Render Pipeline/Lit") ||
                !Shader.Find("Universal Render Pipeline/Terrain/Lit")) Assert.Ignore("URP required.");
            var original = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string temporaryScene = "Assets/LandscapeTest-" + System.Guid.NewGuid().ToString("N") + ".unity";
            bool temporarySave = string.IsNullOrEmpty(original.path);
            string folder = null;
            try
            {
                if (temporarySave)
                {
                    Assert.IsTrue(Application.isBatchMode, "Save the active scene before running this test interactively.");
                    Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(original, temporaryScene));
                }
                string scene = LandscapeBuilder.GenerateDemo();
                folder = scene.Substring(0, scene.LastIndexOf('/'));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(scene));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<TerrainLayer>(folder + "/Meadow.terrainlayer"));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<TerrainLayer>(folder + "/Earth.terrainlayer"));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Mesh>(folder + "/DecorativePath.asset"));
                Assert.IsTrue(LandscapeBuilder.IsVisualPrefab(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/DemoTree.prefab")));
                // Verify actual saved terrain data for the four decorative tiles, not only the analytic function.
                var tiles = new TerrainData[2, 2];
                for (int x = 0; x < 2; x++) for (int z = 0; z < 2; z++)
                {
                    tiles[x, z] = AssetDatabase.LoadAssetAtPath<TerrainData>(folder + $"/Terrain-{x}-{z}.asset");
                    Assert.IsNotNull(tiles[x, z]);
                    Assert.AreEqual(2, tiles[x, z].alphamapLayers);
                }
                for (int i = 0; i < 2; i++)
                {
                    CheckSavedEdge(tiles[0, i], tiles[1, i], true);
                    CheckSavedEdge(tiles[i, 0], tiles[i, 1], false);
                }
            }
            finally
            {
                if (folder != null) AssetDatabase.DeleteAsset(folder);
                if (temporarySave && AssetDatabase.LoadAssetAtPath<SceneAsset>(temporaryScene))
                {
                    UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                        UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                        UnityEditor.SceneManagement.NewSceneMode.Single);
                    AssetDatabase.DeleteAsset(temporaryScene);
                }
            }
        }

        static void CheckSavedEdge(TerrainData a, TerrainData b, bool horizontal)
        {
            int n = a.heightmapResolution;
            Assert.AreEqual(n, b.heightmapResolution);
            var ha = a.GetHeights(horizontal ? n - 1 : 0, horizontal ? 0 : n - 1, horizontal ? 1 : n, horizontal ? n : 1);
            var hb = b.GetHeights(0, 0, horizontal ? 1 : n, horizontal ? n : 1);
            for (int i = 0; i < n; i++)
                Assert.That(ha[horizontal ? i : 0, horizontal ? 0 : i], Is.EqualTo(hb[horizontal ? i : 0, horizontal ? 0 : i]).Within(0.00004f));
            n = a.alphamapResolution;
            Assert.AreEqual(n, b.alphamapResolution);
            var wa = a.GetAlphamaps(horizontal ? n - 1 : 0, horizontal ? 0 : n - 1, horizontal ? 1 : n, horizontal ? n : 1);
            var wb = b.GetAlphamaps(0, 0, horizontal ? 1 : n, horizontal ? n : 1);
            for (int i = 0; i < n; i++) for (int layer = 0; layer < a.alphamapLayers; layer++)
                Assert.That(wa[horizontal ? i : 0, horizontal ? 0 : i, layer],
                    Is.EqualTo(wb[horizontal ? i : 0, horizontal ? 0 : i, layer]).Within(1f / 255f));
        }

        [Test]
        public void RejectsExcessResolutionAndMissingPrefab()
        {
            preset.heightResolution = 4097;
            Assert.Throws<System.ArgumentException>(() => LandscapeBuilder.Validate(preset));
            preset.heightResolution = 129;
            preset.vegetationCount = 1;
            Assert.Throws<System.ArgumentException>(() => LandscapeBuilder.Validate(preset));
        }
    }
}
