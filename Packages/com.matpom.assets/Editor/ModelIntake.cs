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
            public int renderers, meshes, clips, lodGroups, missingMaterials;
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

        static Report Inspect(string path, string prefab, string guid, string hash, ModelImporter importer, GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            var meshAssets = new HashSet<Mesh>();
            var bounds = renderers.Length == 0 ? new Bounds() : renderers[0].bounds;
            int missing = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                var renderer = renderers[i];
                if (i > 0) bounds.Encapsulate(renderer.bounds);
                var materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                    if (materials[m] == null) missing++;
                if (renderer is SkinnedMeshRenderer skinned && skinned.sharedMesh != null)
                    meshAssets.Add(skinned.sharedMesh);
            }
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
                if (filters[i].sharedMesh != null) meshAssets.Add(filters[i].sharedMesh);
            var clips = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Where(x => !x.name.StartsWith("__preview__", StringComparison.Ordinal)).ToArray();
            var warnings = new List<string> { "Verify physical scale, forward axis, pivots, licensing and visual appearance." };
            if (missing > 0) warnings.Add("Missing material references.");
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
                lodGroups = lods, missingMaterials = missing, triangleIndices = indices,
                configuredScale = importer.globalScale, usesFileScale = importer.useFileScale,
                boundsCenter = bounds.center, boundsSize = bounds.size,
                clipNames = clips.Select(clip => clip.name).OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                warnings = warnings.ToArray()
            };
        }
    }
}
