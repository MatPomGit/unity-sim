using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MatPom.Assets.Editor
{
    // Non-destructive intake for imported visual assets; no simulation or automatic rigging.
    public static class ModelIntake
    {
        public const string Inbox = "Assets/ModelInbox";
        public const string Output = "Assets/PreparedModels";

        [Serializable]
        public sealed class Report
        {
            public int schema = 2;
            public string sourcePath, sourceGuid, dependencyHash, suggestedCategory;
            public string prefabPath, prefabDependencyHash, sourceSha256, prefabSha256;
            public int renderers, meshes, clips, lodGroups, missingMaterials, texturedMaterials, nonUrpMaterials;
            public long triangleIndices;
            public float configuredScale;
            public bool usesFileScale;
            public Vector3 boundsCenter, boundsSize;
            public string[] clipNames, warnings;
        }

        [MenuItem("Tools/Assets/Prepare Selection")]
        public static void PrepareSelection()
        {
            Run(Selection.objects.Select(AssetDatabase.GetAssetPath));
        }

        [MenuItem("Tools/Assets/Prepare Inbox")]
        public static void PrepareInbox()
        {
            EnsureFolder(Inbox);
            Run(new[] { Inbox });
        }


        // Original neutral decorative plinth, supplied as OBJ to exercise real importer.
        const string DemoGeometry = "o StudioPlinth\n" +
            "v -0.5 0 -0.5\nv 0.5 0 -0.5\nv 0.5 0 0.5\nv -0.5 0 0.5\n" +
            "v -0.42 0.35 -0.42\nv 0.42 0.35 -0.42\nv 0.42 0.35 0.42\nv -0.42 0.35 0.42\n" +
            "f 1 2 3\nf 1 3 4\nf 5 7 6\nf 5 8 7\n" +
            "f 1 5 6\nf 1 6 2\nf 2 6 7\nf 2 7 3\n" +
            "f 3 7 8\nf 3 8 4\nf 4 8 5\nf 4 5 1\n";

        [MenuItem("Tools/Assets/Prepare Demo")]
        public static void PrepareDemo()
        {
            Debug.Log("[Asset Demo] " + PrepareDemoAsset());
        }

        public static string PrepareDemoAsset(string demoFolder = Inbox + "/MatPomDemo")
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare the demo in Edit Mode.");
            if (string.IsNullOrEmpty(demoFolder) || !demoFolder.StartsWith(Inbox + "/", StringComparison.Ordinal) ||
                demoFolder.Split('/').Any(s => string.IsNullOrEmpty(s) || s == "." || s == "..") ||
                demoFolder.Contains("\\"))
                throw new ArgumentException("Choose a local demo folder under Assets/ModelInbox.");
            EnsureFolder(demoFolder);
            var source = demoFolder + "/Plinth.obj";
            if (!File.Exists(source))
            {
                using (var stream = new FileStream(source, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(stream)) writer.Write(DemoGeometry);
            }
            else if (!string.Equals(File.ReadAllText(source), DemoGeometry, StringComparison.Ordinal))
                throw new IOException("Demo source differs; choose another folder without overwriting.");
            AssetDatabase.ImportAsset(source, ImportAssetOptions.ForceSynchronousImport);
            Prepare(source);
            var guid = AssetDatabase.AssetPathToGUID(source);
            var hash = AssetDatabase.GetAssetDependencyHash(source).ToString();
            return VersionFolder(guid, hash) + "/Model.prefab";
        }

        public static string[] FindModels(IEnumerable<string> paths)
        {
            var candidates = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path) || !path.StartsWith("Assets/", StringComparison.Ordinal)) continue;
                if (AssetDatabase.IsValidFolder(path))
                {
                    foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { path }))
                        candidates.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
                else candidates.Add(path);
            }
            return candidates.Where(path => AssetImporter.GetAtPath(path) is ModelImporter)
                .OrderBy(path => path, StringComparer.Ordinal).ToArray();
        }

        static void Run(IEnumerable<string> paths)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare models in Edit Mode.");
            int prepared = 0, skipped = 0, failed = 0;
            foreach (var path in FindModels(paths))
            {
                try { if (Prepare(path)) prepared++; else skipped++; }
                catch (Exception ex) { failed++; Debug.LogError("[Asset Intake] " + path + ": " + ex.Message); }
            }
            Debug.Log($"[Asset Intake] Prepared: {prepared}; existing: {skipped}; failed: {failed}.");
            if (Application.isBatchMode && failed != 0)
                throw new InvalidOperationException("Model intake failed for one or more files.");
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))))
                throw new IOException("Cannot create asset folder " + path);
        }

        public static string SuggestCategory(int renderers, int clips)
        {
            if (renderers == 0) return "REVIEW";
            return clips > 0 ? "ANIMATED" : "STATIC_CANDIDATE";
        }

        // Preserve schema-1 output, even for an unchanged model. New reports use a separate revision.
        static string VersionFolder(string guid, string hash) => Output + "/" + guid + "/" + hash + "-v2";

        static string HashBytes(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static void WriteNew(string path, string value)
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream);
            writer.WriteLine(value);
        }

        public static bool Prepare(string sourcePath)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                string.IsNullOrEmpty(sourcePath) || !sourcePath.StartsWith("Assets/", StringComparison.Ordinal) ||
                !(AssetImporter.GetAtPath(sourcePath) is ModelImporter importer))
                throw new ArgumentException("Select an imported 3D model under Assets in Edit Mode.");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (!model) throw new InvalidDataException("Model asset has no GameObject.");
            string guid = AssetDatabase.AssetPathToGUID(sourcePath);
            string hash = AssetDatabase.GetAssetDependencyHash(sourcePath).ToString();
            if (string.IsNullOrEmpty(guid)) throw new InvalidDataException("Model has no asset GUID.");
            string sourceSha = HashFile(sourcePath);
            string folder = VersionFolder(guid, hash);
            string prefabPath = folder + "/Model.prefab";
            string reportPath = folder + "/intake.json";
            string checksumPath = folder + "/intake.sha256.txt";
            bool prefabExists = File.Exists(prefabPath), reportExists = File.Exists(reportPath), checksumExists = File.Exists(checksumPath);
            if (prefabExists || reportExists || checksumExists)
            {
                if (prefabExists && reportExists && checksumExists &&
                    AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null)
                {
                    var snapshot = File.ReadAllBytes(reportPath);
                    if (HashBytes(snapshot) != File.ReadAllText(checksumPath).Trim())
                        throw new IOException("Modified intake report; inspect without overwriting: " + folder);
                    var existing = JsonUtility.FromJson<Report>(Encoding.UTF8.GetString(snapshot));
                    if (existing != null && existing.schema == 2 && existing.sourceGuid == guid &&
                        existing.sourceSha256 == sourceSha && existing.prefabSha256 == HashFile(prefabPath) &&
                        existing.dependencyHash == hash && existing.prefabPath == prefabPath &&
                        !string.IsNullOrEmpty(existing.prefabDependencyHash) &&
                        existing.prefabDependencyHash == AssetDatabase.GetAssetDependencyHash(prefabPath).ToString())
                        return false;
                }
                throw new IOException("Partial or modified output; inspect without overwriting: " + folder);
            }

            var scene = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = new GameObject("PreparedModel");
                SceneManager.MoveGameObjectToScene(root, scene);
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
                if (!visual) throw new InvalidDataException("Cannot instantiate imported model.");
                visual.transform.SetParent(root.transform, false);
                // Preserve the model's hierarchy, local transforms, clips, and materials.
                var report = Inspect(sourcePath, prefabPath, guid, hash, importer, root);
                if (report.renderers == 0)
                    throw new InvalidDataException("Model has no renderers; no prefab created.");
                EnsureFolder(folder);
                if (File.Exists(prefabPath) || File.Exists(reportPath) || File.Exists(checksumPath))
                    throw new IOException("Output appeared while preparing the model.");
                if (!PrefabUtility.SaveAsPrefabAsset(root, prefabPath))
                    throw new IOException("Cannot save wrapper prefab.");
                if (HashFile(sourcePath) != sourceSha || AssetDatabase.GetAssetDependencyHash(sourcePath).ToString() != hash)
                    throw new IOException("Source changed during intake; inspect the partial output.");
                report.sourceSha256 = sourceSha;
                report.prefabSha256 = HashFile(prefabPath);
                report.prefabDependencyHash = AssetDatabase.GetAssetDependencyHash(prefabPath).ToString();
                WriteNew(reportPath, JsonUtility.ToJson(report, true));
                WriteNew(checksumPath, HashFile(reportPath));
                AssetDatabase.ImportAsset(reportPath);
                AssetDatabase.ImportAsset(checksumPath);
                return true;
            }
            finally
            {
                try { if (root) UnityEngine.Object.DestroyImmediate(root); }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
        }

        [Serializable]
        public sealed class VehicleReadinessReport
        {
            public string rootName, vehicleTypeHint;
            public int renderers, materialSlots, missingMaterials, nonUrpMaterials;
            public int texturedMaterials, materialsMissingBaseTexture, materialsMissingNormalMap;
            public Vector3 boundsCenter, boundsSize;
            public float bottomOffsetY;
            public bool scaleLooksValid, groundedPivot, hasCameraAnchor, isReady;
            public int passedChecks, totalChecks;
            public string[] wheelCandidates, trackCandidates, turretCandidates, barrelCandidates;
            public string[] warnings, recommendations;
        }

        static readonly string[] WheelKeywords = { "wheel", "kolo", "koło", "tire", "tyre", "rim", "felg", "bogie", "roller", "sprocket", "idler" };
        static readonly string[] TrackKeywords = { "track", "tread", "gasienic", "gąsienic", "caterpillar" };
        static readonly string[] TurretKeywords = { "turret", "wieza", "wieża" };
        static readonly string[] BarrelKeywords = { "barrel", "lufa", "cannon", "dzialo", "działo" };

        static bool ContainsAnyKeyword(string value, string[] keywords)
        {
            if (string.IsNullOrEmpty(value)) return false;
            string lower = value.ToLowerInvariant();
            for (int i = 0; i < keywords.Length; i++)
                if (lower.Contains(keywords[i])) return true;
            return false;
        }

        static bool HasTexture(Material material, string propertyName)
            => material.HasProperty(propertyName) && material.GetTexture(propertyName) != null;

        [MenuItem("Tools/Assets/Inspect Vehicle Readiness")]
        public static void InspectSelectedVehicle()
        {
            var selected = Selection.activeGameObject;
            if (!selected)
            {
                Debug.LogWarning("[Vehicle Readiness] Select a vehicle GameObject or prefab.");
                return;
            }
            var report = InspectVehicle(selected);
            Debug.Log("[Vehicle Readiness] " + JsonUtility.ToJson(report, true));
        }

        /// <summary>Inspect a vehicle hierarchy (car, truck, tank) against Studio standards without mutating assets.</summary>
        public static VehicleReadinessReport InspectVehicle(GameObject root)
        {
            if (!root) throw new ArgumentNullException(nameof(root));
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var uniqueMaterials = new HashSet<Material>();
            var bounds = renderers.Length == 0 ? new Bounds(root.transform.position, Vector3.zero) : renderers[0].bounds;
            int slots = 0, missing = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (i > 0) bounds.Encapsulate(renderer.bounds);
                var materials = renderer.sharedMaterials;
                slots += materials.Length;
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] == null) missing++;
                    else uniqueMaterials.Add(materials[m]);
                }
            }

            int nonUrp = 0, textured = 0, missingBase = 0, missingNormal = 0;
            foreach (var material in uniqueMaterials)
            {
                bool isUrp = material.shader != null &&
                    material.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal);
                if (!isUrp) nonUrp++;
                bool hasBase = HasTexture(material, "_BaseMap") || HasTexture(material, "_MainTex");
                if (hasBase) textured++;
                else missingBase++;
                if (!HasTexture(material, "_BumpMap")) missingNormal++;
            }

            var wheels = new List<string>();
            var tracks = new List<string>();
            var turrets = new List<string>();
            var barrels = new List<string>();
            bool hasCameraAnchor = false;
            var transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                var tr = transforms[i];
                if (tr == root.transform) continue;
                string name = tr.name;
                if (ContainsAnyKeyword(name, WheelKeywords)) wheels.Add(name);
                if (ContainsAnyKeyword(name, TrackKeywords)) tracks.Add(name);
                if (ContainsAnyKeyword(name, TurretKeywords)) turrets.Add(name);
                if (ContainsAnyKeyword(name, BarrelKeywords)) barrels.Add(name);
                if (!hasCameraAnchor && name.IndexOf("cameraanchor", StringComparison.OrdinalIgnoreCase) >= 0)
                    hasCameraAnchor = true;
            }

            float maxDim = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            float bottomOffsetY = bounds.min.y - root.transform.position.y;
            bool scaleValid = renderers.Length > 0 && maxDim >= 0.8f && maxDim <= 30f;
            bool grounded = renderers.Length > 0 && Mathf.Abs(bottomOffsetY) <= 0.15f;
            bool hasMovingParts = wheels.Count > 0 || tracks.Count > 0;
            string typeHint = tracks.Count > 0 ? "TRACKED_VEHICLE" :
                wheels.Count > 0 ? "WHEELED_VEHICLE" : "STATIC_OR_UNRIGGED";

            var warnings = new List<string>();
            var recommendations = new List<string>();
            if (renderers.Length == 0)
            {
                warnings.Add("No Renderer components found.");
                recommendations.Add("Verify that mesh sub-objects were imported correctly.");
            }
            if (missing > 0)
            {
                warnings.Add($"Missing material references: {missing}.");
                recommendations.Add("Assign valid materials to all renderer slots before placing the vehicle in a study scene.");
            }
            if (nonUrp > 0)
            {
                warnings.Add($"Non-URP materials detected: {nonUrp} (incompatible with Unity 7).");
                recommendations.Add("Convert or assign Universal Render Pipeline/Lit materials.");
            }
            if (missingBase > 0)
            {
                warnings.Add($"Materials without base texture (_BaseMap/_MainTex): {missingBase}.");
                recommendations.Add("Assign albedo/base color textures or confirm intentional flat-color material.");
            }
            if (uniqueMaterials.Count > 0 && missingNormal == uniqueMaterials.Count)
                warnings.Add("No material uses a normal map (_BumpMap).");
            if (renderers.Length > 0 && !scaleValid)
            {
                warnings.Add($"Suspicious vehicle dimensions: {bounds.size.x:F2} x {bounds.size.y:F2} x {bounds.size.z:F2} m.");
                if (maxDim > 30f) recommendations.Add("Scale looks oversized (e.g. cm imported as m): test ModelImporter.globalScale = 0.01.");
                else recommendations.Add("Scale looks too small: verify unit conversion and ModelImporter.globalScale.");
            }
            if (renderers.Length > 0 && !grounded)
            {
                warnings.Add($"Pivot vertical offset from ground bounds: {bottomOffsetY:F3} m.");
                recommendations.Add("Align the root pivot with the bottom of wheels/tracks (y = 0) so the vehicle sits on terrain.");
            }
            if (!hasMovingParts)
            {
                warnings.Add("No wheel or track pivot candidates found in hierarchy.");
                recommendations.Add("Separate moving wheels/tracks into named child pivots (e.g. Wheel_FL, Track_L) for animation/VehicleChoreography.");
            }
            if (!hasCameraAnchor)
                recommendations.Add("Add a CameraAnchor child transform to follow the StudioVehicleStudy convention.");

            int passed = 0;
            const int total = 6;
            if (renderers.Length > 0) passed++;
            if (missing == 0) passed++;
            if (nonUrp == 0 && uniqueMaterials.Count > 0) passed++;
            if (textured > 0) passed++;
            if (scaleValid) passed++;
            if (grounded && hasMovingParts) passed++;

            return new VehicleReadinessReport
            {
                rootName = root.name,
                vehicleTypeHint = typeHint,
                renderers = renderers.Length,
                materialSlots = slots,
                missingMaterials = missing,
                nonUrpMaterials = nonUrp,
                texturedMaterials = textured,
                materialsMissingBaseTexture = missingBase,
                materialsMissingNormalMap = missingNormal,
                boundsCenter = bounds.center,
                boundsSize = bounds.size,
                bottomOffsetY = bottomOffsetY,
                scaleLooksValid = scaleValid,
                groundedPivot = grounded,
                hasCameraAnchor = hasCameraAnchor,
                isReady = passed == total,
                passedChecks = passed,
                totalChecks = total,
                wheelCandidates = wheels.ToArray(),
                trackCandidates = tracks.ToArray(),
                turretCandidates = turrets.ToArray(),
                barrelCandidates = barrels.ToArray(),
                warnings = warnings.ToArray(),
                recommendations = recommendations.ToArray()
            };
        }

        static Report Inspect(string path, string prefab, string guid, string hash, ModelImporter importer, GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var meshAssets = new HashSet<Mesh>();
            var uniqueMaterials = new HashSet<Material>();
            var bounds = renderers.Length == 0 ? new Bounds() : renderers[0].bounds;
            int missing = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (i > 0) bounds.Encapsulate(renderer.bounds);
                var materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] == null) missing++;
                    else uniqueMaterials.Add(materials[m]);
                }
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                    meshAssets.Add(skinned.sharedMesh);
            }
            int nonUrp = 0, textured = 0;
            foreach (var material in uniqueMaterials)
            {
                if (material.shader == null || !material.shader.name.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal))
                    nonUrp++;
                if (HasTexture(material, "_BaseMap") || HasTexture(material, "_MainTex"))
                    textured++;
            }
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
                if (filters[i].sharedMesh != null) meshAssets.Add(filters[i].sharedMesh);
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(x => !x.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
            var warnings = new List<string> { "Verify physical scale, forward axis, pivots, licensing and visual appearance." };
            if (missing > 0) warnings.Add("Missing material references.");
            if (nonUrp > 0) warnings.Add($"Non-URP materials detected: {nonUrp} (review before Unity 7 upgrade).");
            int lods = root.GetComponentsInChildren<LODGroup>(true).Length;
            if (lods == 0) warnings.Add("No authored LODGroup; review distant-shot performance.");
            if (clips.Length == 0) warnings.Add("No imported clips; review animation needs and visual variants.");
            long indices = 0;
            foreach (var mesh in meshAssets)
                for (int i = 0; i < mesh.subMeshCount; i++)
                    if (mesh.GetTopology(i) == MeshTopology.Triangles) indices += (long)mesh.GetIndexCount(i);
            return new Report
            {
                sourcePath = path, sourceGuid = guid, dependencyHash = hash, prefabPath = prefab,
                suggestedCategory = SuggestCategory(renderers.Length, clips.Length),
                renderers = renderers.Length, meshes = meshAssets.Count, clips = clips.Length,
                lodGroups = lods, missingMaterials = missing, texturedMaterials = textured, nonUrpMaterials = nonUrp,
                triangleIndices = indices,
                configuredScale = importer.globalScale, usesFileScale = importer.useFileScale,
                boundsCenter = bounds.center, boundsSize = bounds.size,
                clipNames = clips.Select(clip => clip.name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                warnings = warnings.ToArray()
            };
        }
    }
}
