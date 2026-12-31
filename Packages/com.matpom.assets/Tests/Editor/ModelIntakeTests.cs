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

        [Test]
        public void VehicleReadinessRecognizesTrackedTankWithUrpTexturesAndPivot()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader) Assert.Ignore("URP Lit shader required.");
            var root = new GameObject("Tank");
            var tex = new Texture2D(2, 2);
            var mat = new Material(shader);
            mat.SetTexture("_BaseMap", tex);
            try
            {
                var hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hull.name = "Hull";
                hull.transform.SetParent(root.transform, false);
                hull.transform.localPosition = new Vector3(0f, 1f, 0f);
                hull.transform.localScale = new Vector3(3f, 2f, 6f);
                hull.GetComponent<Renderer>().sharedMaterial = mat;

                foreach (string name in new[] { "Track_L", "Track_R", "Wheel_01", "Turret", "Barrel", "CameraAnchor" })
                {
                    var child = new GameObject(name);
                    child.transform.SetParent(root.transform, false);
                }

                var report = ModelIntake.InspectVehicle(root);
                Assert.AreEqual("TRACKED_VEHICLE", report.vehicleTypeHint);
                Assert.AreEqual(2, report.trackCandidates.Length);
                Assert.AreEqual(1, report.wheelCandidates.Length);
                Assert.AreEqual(1, report.turretCandidates.Length);
                Assert.AreEqual(1, report.barrelCandidates.Length);
                Assert.IsTrue(report.hasCameraAnchor);
                Assert.IsTrue(report.scaleLooksValid);
                Assert.IsTrue(report.groundedPivot);
                Assert.AreEqual(0, report.missingMaterials);
                Assert.AreEqual(0, report.nonUrpMaterials);
                Assert.AreEqual(1, report.texturedMaterials);
                Assert.IsTrue(report.isReady);
                Assert.AreEqual(report.totalChecks, report.passedChecks);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(mat);
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        [Test]
        public void VehicleReadinessFlagsScaleMissingMaterialFloatingPivotAndNoMovingParts()
        {
            var root = new GameObject("UnriggedOversized");
            try
            {
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.name = "Body";
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = new Vector3(0f, 25f, 0f);
                body.transform.localScale = new Vector3(50f, 20f, 100f);
                body.GetComponent<Renderer>().sharedMaterial = null;

                var report = ModelIntake.InspectVehicle(root);
                Assert.AreEqual("STATIC_OR_UNRIGGED", report.vehicleTypeHint);
                Assert.IsFalse(report.scaleLooksValid);
                Assert.IsFalse(report.groundedPivot);
                Assert.AreEqual(1, report.missingMaterials);
                Assert.IsFalse(report.isReady);
                Assert.IsNotEmpty(report.warnings);
                Assert.IsNotEmpty(report.recommendations);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void VehicleReadinessClassifiesWheeledVehicle()
        {
            var root = new GameObject("Truck");
            try
            {
                foreach (string name in new[] { "Wheel_FL", "Wheel_FR", "Wheel_RL", "Wheel_RR" })
                {
                    var wheel = new GameObject(name);
                    wheel.transform.SetParent(root.transform, false);
                }

                var report = ModelIntake.InspectVehicle(root);
                Assert.AreEqual("WHEELED_VEHICLE", report.vehicleTypeHint);
                Assert.AreEqual(4, report.wheelCandidates.Length);
                Assert.IsEmpty(report.trackCandidates);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
