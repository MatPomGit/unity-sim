using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using NUnit.Framework;

namespace MatPom.Assets.Editor.Tests
{
    public sealed class ModelIntakeTests
    {
        [TestCase(0, 0, "REVIEW")]
        [TestCase(3, 0, "STATIC_CANDIDATE")]
        [TestCase(3, 2, "ANIMATED")]
        public void CategoryIsConservative(int renderers, int clips, string category)
        {
            Assert.AreEqual(category, ModelIntake.SuggestCategory(renderers, clips));
        }

        [Test]
        public void ImportedNeutralTriangleProducesOneVersionWithoutChangingSource()
        {
            string folder = "Assets/ModelIntakeTest-" + Guid.NewGuid().ToString("N");
            string source = folder + "/triangle.obj";
            string guid = null;
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            try
            {
                const string geometry = "o Triangle\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
                File.WriteAllText(source, geometry);
                AssetDatabase.ImportAsset(source, ImportAssetOptions.ForceSynchronousImport);
                guid = AssetDatabase.AssetPathToGUID(source);
                string hash = AssetDatabase.GetAssetDependencyHash(source).ToString();
                string output = ModelIntake.Output + "/" + guid + "/" + hash + "-v2";
                Assert.IsTrue(ModelIntake.Prepare(source));
                Assert.IsFalse(ModelIntake.Prepare(source));
                Assert.AreEqual(geometry, File.ReadAllText(source));
                Assert.AreEqual(hash, AssetDatabase.GetAssetDependencyHash(source).ToString());
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(output + "/Model.prefab");
                Assert.IsNotNull(prefab);
                Assert.AreEqual(Vector3.one, prefab.transform.localScale);
                Assert.AreEqual(1, prefab.transform.childCount);
                var report = JsonUtility.FromJson<ModelIntake.Report>(File.ReadAllText(output + "/intake.json"));
                Assert.AreEqual(guid, report.sourceGuid);
                Assert.AreEqual(AssetDatabase.GetAssetDependencyHash(output + "/Model.prefab").ToString(), report.prefabDependencyHash);
                Assert.AreEqual(2, report.schema);
                Assert.AreEqual(64, report.sourceSha256.Length);
                Assert.AreEqual(64, report.prefabSha256.Length);
                Assert.IsTrue(File.Exists(output + "/intake.sha256.txt"));
                // A seemingly irrelevant edit must still be detected.
                report.warnings = new[] { "changed" };
                File.WriteAllText(output + "/intake.json", JsonUtility.ToJson(report));
                Assert.Throws<IOException>(() => ModelIntake.Prepare(source));
                Assert.AreEqual("STATIC_CANDIDATE", report.suggestedCategory);
                Assert.Greater(report.renderers, 0);
                Assert.AreEqual(3L, report.triangleIndices);
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid)) AssetDatabase.DeleteAsset(ModelIntake.Output + "/" + guid);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        // Original neutral planar ornaments: distinct polygon side counts, no external assets.
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(5)]
        [TestCase(6)]
        [TestCase(8)]
        public void OriginalOrnamentIntakePreservesSourceAndLegacyRevision(int sides)
        {
            string folder = "Assets/ModelIntakeTest-" + Guid.NewGuid().ToString("N");
            string source = folder + "/ornament.obj";
            string guid = null;
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            try
            {
                var geometry = new System.Text.StringBuilder("o Ornament\n");
                for (int i = 0; i < sides; i++)
                {
                    double angle = 2 * Math.PI * i / sides;
                    geometry.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                        "v {0:F6} {1:F6} 0\n", Math.Cos(angle), Math.Sin(angle));
                }
                for (int i = 2; i < sides; i++) geometry.Append($"f 1 {i} {i + 1}\n");
                File.WriteAllText(source, geometry.ToString());
                byte[] original = File.ReadAllBytes(source);
                AssetDatabase.ImportAsset(source, ImportAssetOptions.ForceSynchronousImport);
                guid = AssetDatabase.AssetPathToGUID(source);
                string hash = AssetDatabase.GetAssetDependencyHash(source).ToString();
                string legacy = ModelIntake.Output + "/" + guid + "/" + hash;
                Directory.CreateDirectory(legacy);
                File.WriteAllText(legacy + "/intake.json", "legacy evidence");
                AssetDatabase.Refresh();
                Assert.IsTrue(ModelIntake.Prepare(source));
                Assert.IsFalse(ModelIntake.Prepare(source));
                string result = legacy + "-v2";
                var report = JsonUtility.FromJson<ModelIntake.Report>(File.ReadAllText(result + "/intake.json"));
                Assert.AreEqual(3L * (sides - 2), report.triangleIndices);
                Assert.Greater(report.boundsSize.x, 0f);
                Assert.Greater(report.boundsSize.y, 0f);
                CollectionAssert.AreEqual(original, File.ReadAllBytes(source));
                Assert.AreEqual("legacy evidence", File.ReadAllText(legacy + "/intake.json"));
                File.Delete(result + "/intake.sha256.txt");
                Assert.Throws<IOException>(() => ModelIntake.Prepare(source));
                Assert.IsTrue(File.Exists(result + "/Model.prefab"));
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid)) AssetDatabase.DeleteAsset(ModelIntake.Output + "/" + guid);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void DemoProducesReusablePrefabAndNeverOverwritesSource()
        {
            var folder = ModelIntake.Inbox + "/Test-" + Guid.NewGuid().ToString("N");
            var source = folder + "/Plinth.obj";
            string guid = null;
            try
            {
                var prefabPath = ModelIntake.PrepareDemoAsset(folder);
                guid = AssetDatabase.AssetPathToGUID(source);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.IsNotNull(prefab);
                Assert.Greater(prefab.GetComponentsInChildren<Renderer>(true).Length, 0);
                Assert.AreEqual(prefabPath, ModelIntake.PrepareDemoAsset(folder));
                var edited = File.ReadAllText(source) + "\n# edited\n";
                File.WriteAllText(source, edited);
                Assert.Throws<IOException>(() => ModelIntake.PrepareDemoAsset(folder));
                Assert.AreEqual(edited, File.ReadAllText(source));
                Assert.Throws<ArgumentException>(() => ModelIntake.PrepareDemoAsset("Assets/Other"));
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid)) AssetDatabase.DeleteAsset(ModelIntake.Output + "/" + guid);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void RejectsNonModelPaths()
        {
            Assert.Throws<ArgumentException>(() => ModelIntake.Prepare("Packages/non-model.prefab"));
            Assert.Throws<ArgumentException>(() => ModelIntake.Prepare("Assets/nonexistent.fbx"));
            Assert.IsEmpty(ModelIntake.FindModels(new[] { "Packages/non-model.fbx", "Assets/nonexistent.fbx" }));
        }
    }
}
