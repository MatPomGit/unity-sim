using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.SceneTemplate;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MatPom.Cinematic.Editor
{
    public sealed class StudioWindow : EditorWindow
    {
        [SerializeField] CinematicProfiles profiles;
        [SerializeField] SceneTemplateAsset template;
        [SerializeField] RenderQueue queue;
        [SerializeField] CinematicMode mode;
        [SerializeField] Camera lensCamera;
        [SerializeField] Volume lensVolume;
        [SerializeField] LensLook lensLook;
        [SerializeField] List<string> montageReceipts = new List<string>();
        static Process encoder;
        static Task<string> encoderOutput, encoderError;
        static string montageStatus = "";
        Vector2 scroll;
        QualityScope preview;
        string preflightSummary = "";
        bool preflightValid;

        [MenuItem("Tools/Cinematic/Studio")]
        public static void Open() => GetWindow<StudioWindow>("Cinematic Studio");

        void OnEnable() => EditorApplication.playModeStateChanged += OnPlayMode;
        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Restore();
        }
        void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode) Restore();
            Repaint();
        }
        void Restore() { preview?.Dispose(); preview = null; }
        void OnInspectorUpdate()
        {
            if (encoder != null && encoder.HasExited && encoderOutput.IsCompleted && encoderError.IsCompleted)
            {
                bool success = encoder.ExitCode == 0;
                var report = success ? encoderOutput : encoderError;
                string result = report.Status == TaskStatus.RanToCompletion ? report.Result : "See Console or recordings.";
                montageStatus = (success ? "Finished: " : "Encoding failed: ") + result.Trim();
                if (montageStatus.Length > 1200) montageStatus = montageStatus.Substring(montageStatus.Length - 1200);
                encoder.Dispose();
                encoder = null;
            }
            Repaint();
        }

        // ProcessStartInfo.Arguments uses quoted arguments, not a command shell.
        public static string QuoteEncoderArgument(string value)
        {
            var result = new System.Text.StringBuilder("\"");
            int slashes = 0;
            foreach (char ch in value)
            {
                if (ch == '\\') { slashes++; continue; }
                result.Append('\\', ch == '"' ? slashes * 2 + 1 : slashes);
                slashes = 0;
                result.Append(ch);
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        public static string ReceiptSelection(string path, string root)
        {
            string full = Path.GetFullPath(path);
            string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var comparison = Application.platform == RuntimePlatform.WindowsEditor
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!full.StartsWith(prefix, comparison) || Path.GetFileName(full) != "receipt.json" || !File.Exists(full))
                throw new ArgumentException("Choose a receipt.json inside renders/.");
            return full;
        }

        void DrawMontage()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Montage", EditorStyles.boldLabel);
            string project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string script = Path.Combine(project, "scripts", "encode_video.py");
            using (new EditorGUI.DisabledScope(encoder != null || QueueRunner.Running || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                for (int i = 0; i < montageReceipts.Count; i++)
                {
                    using var row = new EditorGUILayout.HorizontalScope();
                    string path = montageReceipts[i];
                    EditorGUILayout.LabelField(new GUIContent($"{i + 1}. {Path.GetRelativePath(QueueRunner.OutputRoot, path)}", path));
                    using (new EditorGUI.DisabledScope(i == 0))
                        if (GUILayout.Button("Up", GUILayout.Width(38)))
                        {
                            (montageReceipts[i - 1], montageReceipts[i]) = (montageReceipts[i], montageReceipts[i - 1]);
                            break;
                        }
                    using (new EditorGUI.DisabledScope(i == montageReceipts.Count - 1))
                        if (GUILayout.Button("Down", GUILayout.Width(48)))
                        {
                            (montageReceipts[i + 1], montageReceipts[i]) = (montageReceipts[i], montageReceipts[i + 1]);
                            break;
                        }
                    if (GUILayout.Button("Remove", GUILayout.Width(65))) { montageReceipts.RemoveAt(i); break; }
                }
                if (GUILayout.Button("Add completed clip")) RunMontage(() =>
                {
                    Directory.CreateDirectory(QueueRunner.OutputRoot);
                    string path = EditorUtility.OpenFilePanel("Select completed shot receipt", QueueRunner.OutputRoot, "json");
                    if (path != "") montageReceipts.Add(ReceiptSelection(path, QueueRunner.OutputRoot));
                });
                using (new EditorGUI.DisabledScope(montageReceipts.Count == 0 || !File.Exists(script)))
                    if (GUILayout.Button("Encode selected clips to MP4")) RunMontage(() =>
                    {
                        var receipts = montageReceipts.Select(path => ReceiptSelection(path, QueueRunner.OutputRoot));
                        var args = new[] {script, "--root", QueueRunner.OutputRoot, "--ffmpeg", "ffmpeg", "--"}.Concat(receipts);
                        var start = new ProcessStartInfo
                        {
                            FileName = Application.platform == RuntimePlatform.WindowsEditor ? "py.exe" : "python3",
                            Arguments = string.Join(" ", args.Select(QuoteEncoderArgument)),
                            WorkingDirectory = project,
                            UseShellExecute = false,
                            CreateNoWindow = true,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true
                        };
                        encoder = Process.Start(start) ?? throw new InvalidOperationException("Could not start Python.");
                        encoderOutput = encoder.StandardOutput.ReadToEndAsync();
                        encoderError = encoder.StandardError.ReadToEndAsync();
                        montageStatus = "Encoding locally. Original PNG frames remain unchanged.";
                    });
            }
            if (!File.Exists(script)) EditorGUILayout.HelpBox("The local Studio encoder script is unavailable.", MessageType.Info);
            if (montageStatus != "") EditorGUILayout.HelpBox(montageStatus, MessageType.Info);
        }

        static void RunMontage(Action action)
        {
            try { action(); }
            catch (Exception ex) { montageStatus = ex.Message; Debug.LogException(ex); }
        }

        void OnGUI()
        {
            using var scrolling = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = scrolling.scrollPosition;
            EditorGUILayout.LabelField("Preview", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(QueueRunner.Running || EditorApplication.isPlayingOrWillChangePlaymode))
            {
                profiles = (CinematicProfiles)EditorGUILayout.ObjectField("Profiles", profiles, typeof(CinematicProfiles), false);
                mode = (CinematicMode)EditorGUILayout.EnumPopup("Quality", mode);
                if (GUILayout.Button("Apply preview")) Run(() => { Restore(); preview = QualityScope.Apply(profiles, mode); });
                if (GUILayout.Button("Restore")) Restore();

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Camera optics", EditorStyles.boldLabel);
                lensCamera = (Camera)EditorGUILayout.ObjectField("Camera", lensCamera, typeof(Camera), true);
                lensVolume = (Volume)EditorGUILayout.ObjectField("Volume", lensVolume, typeof(Volume), true);
                lensLook = (LensLook)EditorGUILayout.EnumPopup("Look", lensLook);
                if (GUILayout.Button("Apply lens and create volume copy")) Run(ApplyOptics);
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Scene templates", EditorStyles.boldLabel);
                template = (SceneTemplateAsset)EditorGUILayout.ObjectField("Template", template, typeof(SceneTemplateAsset), false);
                if (GUILayout.Button("Create scene from template")) Run(() =>
                {
                    if (!template) throw new ArgumentException("Select a scene template.");
                    Restore();
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                    var path = EditorUtility.SaveFilePanelInProject("New cinematic scene", "Scene", "unity", "Choose a new scene path.");
                    if (path == "") return;
                    if (System.IO.File.Exists(path)) throw new InvalidOperationException("Choose a new file, not an existing scene.");
                    SceneTemplateService.Instantiate(template, false, path);
                });

                EditorGUILayout.Space();
                EditorGUILayout.LabelField("Render queue", EditorStyles.boldLabel);
                queue = (RenderQueue)EditorGUILayout.ObjectField("Queue", queue, typeof(RenderQueue), false);
                if (GUILayout.Button("Check queue")) Run(() =>
                {
                    Restore();
                    var report = QueueValidation.Preflight(queue);
                    report.Log();
                    preflightValid = report.Valid;
                    preflightSummary = $"{report.errors.Count} errors, {report.warnings.Count} warnings. See Console.";
                });
                if (preflightSummary != "") EditorGUILayout.HelpBox(preflightSummary, preflightValid ? MessageType.Info : MessageType.Error);
                if (GUILayout.Button("Render / resume")) Run(() => { Restore(); QueueRunner.Start(queue); });

            }
            using (new EditorGUI.DisabledScope(!QueueRunner.Running))
                if (GUILayout.Button("Stop")) QueueRunner.Stop();
            if (GUILayout.Button("Open recordings"))
            {
                System.IO.Directory.CreateDirectory(QueueRunner.OutputRoot);
                EditorUtility.RevealInFinder(QueueRunner.OutputRoot);
            }
            EditorGUILayout.HelpBox(QueueRunner.Status, MessageType.Info);
            DrawMontage();
        }

        void ApplyOptics()
        {
            if (!lensCamera || lensCamera.orthographic || !lensVolume ||
                EditorUtility.IsPersistent(lensCamera) || EditorUtility.IsPersistent(lensVolume) ||
                lensCamera.gameObject.scene != lensVolume.gameObject.scene || lensVolume.HasInstantiatedProfile())
                throw new InvalidOperationException("Select a perspective camera and a volume in the same scene using a shared profile.");
            if (!lensCamera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                throw new InvalidOperationException("Select a URP camera with Additional Camera Data.");
            if (!lensVolume.isGlobal || !lensVolume.isActiveAndEnabled || lensVolume.weight <= 0f ||
                (data.volumeLayerMask.value & (1 << lensVolume.gameObject.layer)) == 0)
                throw new InvalidOperationException("Select an enabled global volume visible to this camera.");
            var path = EditorUtility.SaveFilePanelInProject("Save independent lens profile", "Lens-" + lensLook, "asset", "Choose a new asset.");
            if (string.IsNullOrEmpty(path)) return;
            Restore();
            var copy = CameraOptics.CreateProfileCopy(lensVolume.sharedProfile, path, lensLook);
            Undo.RecordObjects(new UnityEngine.Object[] { lensCamera, lensVolume, data }, "Apply camera optics");
            CameraOptics.ApplyLens(lensCamera, lensLook);
            lensVolume.sharedProfile = copy;
            data.renderPostProcessing = true;
            EditorSceneManager.MarkSceneDirty(lensCamera.gameObject.scene);
        }

        static void Run(Action action)
        {
            try { action(); } catch (Exception ex) { Debug.LogException(ex); }
        }
    }
}
