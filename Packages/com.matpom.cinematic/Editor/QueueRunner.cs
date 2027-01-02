using System;
using System.IO;
using System.Text;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Input;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

[assembly: InternalsVisibleTo("MatPom.Cinematic.Editor.Tests")]

namespace MatPom.Cinematic.Editor
{
    // One fresh Play session per shot. On resume, skip only verified receipts.
    [InitializeOnLoad]
    public static class QueueRunner
    {
        const string Key = "MatPom.Cinematic.Queue.";
        static RecorderController controller;
        static RecorderControllerSettings controllerSettings;
        static ImageRecorderSettings imageSettings;
        static QualityScope quality;
        static PlayableDirector director;
        static int readyFrame;
        static Stopwatch timingClock;
        static ShotTiming shotTiming;

        [Serializable]
        internal sealed class ShotTiming
        {
            public int schema = 1;
            public string fingerprint, attemptId, shotId, mode, sceneGuid, sceneHash, profilesHash, environmentHash, receiptSha256;
            public string unityVersion, graphicsDevice, graphicsApi, graphicsDriver, operatingSystem, processor;
            public int graphicsMemoryCapacityMB, frames, width, height, fps, warmupFrames;
            public double warmupMilliseconds, recorderSetupMilliseconds, captureMilliseconds;
        }

        // The sidecar is independent of receipt schema and is never overwritten.
        internal static void WriteTiming(string directory, ShotTiming timing)
        {
            if (timing == null || string.IsNullOrEmpty(timing.fingerprint) ||
                timing.frames < 1 || timing.captureMilliseconds <= 0 ||
                double.IsNaN(timing.captureMilliseconds) || double.IsInfinity(timing.captureMilliseconds))
                throw new ArgumentException("Invalid capture timing.");
            using (var sha = SHA256.Create())
            using (var receipt = File.OpenRead(Path.Combine(directory, "receipt.json")))
                timing.receiptSha256 = BitConverter.ToString(sha.ComputeHash(receipt)).Replace("-", "").ToLowerInvariant();
            using var stream = new FileStream(Path.Combine(directory, "timing.json"), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            writer.Write(JsonUtility.ToJson(timing, true));
        }

        // Collection and serialization are best effort; never abort a valid render for telemetry.
        internal static void TryCollectTiming(Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                timingClock = null;
                shotTiming = null;
                Debug.LogWarning("[Cinematic] Timing collection unavailable: " + ex.Message);
            }
        }

        static void SaveCompletedTiming()
        {
            try
            {
                var timing = JsonUtility.FromJson<ShotTiming>(Get("timing"));
                if (timing == null || timing.fingerprint != Get("fingerprint") ||
                    timing.attemptId != Path.GetFileName(Get("attempt")))
                    throw new InvalidDataException("Capture timing unavailable or stale.");
                WriteTiming(Get("attempt"), timing);
            }
            catch (Exception ex)
            {
                // A failed optional benchmark report must not invalidate sealed PNGs.
                Debug.LogWarning("[Cinematic] Timing report unavailable: " + ex.Message);
            }
        }
        static string Get(string name) => SessionState.GetString(Key + name, "");
        static void Set(string name, string value) => SessionState.SetString(Key + name, value);
        static int Index { get => SessionState.GetInt(Key + "index", 0); set => SessionState.SetInt(Key + "index", value); }
        public static bool Running => Get("queue") != "";
        public static string Status => Get("status");
        public static string OutputRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "renders"));
        static RenderQueue Queue => AssetDatabase.LoadAssetAtPath<RenderQueue>(Get("queue"));

        [Serializable] class SavedScene { public string path; public bool isLoaded, isActive; }
        [Serializable] class SavedScenes { public SavedScene[] scenes; }

        static QueueRunner()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.update += Tick;
            // A recompile during capture must not silently restart a live recording.
            if (Running && (Get("phase") == "capturing" || Get("phase") == "warming"))
                EditorApplication.delayCall += () => Abort("Capture interrupted by script reload.");
        }

        public static void Start(RenderQueue queue)
        {
            if (Running || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play mode before starting a queue.");
            QueueValidation.CheckConfiguration(queue).ThrowIfInvalid();
            var path = AssetDatabase.GetAssetPath(queue);
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            // Choosing Don't Save in Unity's prompt does not authorize discarding user edits.
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save all modified scenes before rendering.");
            var preflight = QueueValidation.Preflight(queue);
            preflight.Log();
            preflight.ThrowIfInvalid();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            if (setup.Any(scene => string.IsNullOrEmpty(scene.path)))
                throw new InvalidOperationException("Save all open scenes before rendering.");
            AssetDatabase.SaveAssets();
            Set("scenes", JsonUtility.ToJson(new SavedScenes { scenes = setup.Select(s => new SavedScene { path = s.path, isActive = s.isActive, isLoaded = s.isLoaded }).ToArray() }));
            Set("queue", path);
            Set("queueHash", AssetDatabase.GetAssetDependencyHash(path).ToString());
            Set("queueSignature", QueueSignature(queue));
            Set("phase", "next");
            Index = 0;
            Next();
        }

        static RenderQueue CurrentQueue()
        {
            var queue = Queue;
            if (!queue || AssetDatabase.GetAssetDependencyHash(Get("queue")).ToString() != Get("queueHash") ||
                QueueSignature(queue) != Get("queueSignature"))
                throw new InvalidOperationException("Queue or referenced assets changed during rendering.");
            return queue;
        }

        static string QueueSignature(RenderQueue queue)
            => queue.shots == null ? "" : Hash128.Compute(string.Join("\n", queue.shots.Select(s =>
                s == null ? "(missing)" : ShotSignature(queue, s)))).ToString();

        static string ShotSignature(RenderQueue queue, RenderShot shot)
            => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shot.scene)) + "|" +
                AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(queue.profiles)) + "|" +
                AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(queue.profiles ? queue.profiles.Get(shot.mode) : null)) + "|" +
                shot.id + "|" + shot.mode + "|" + shot.frames + "|" + shot.fps + "|" +
                shot.width + "|" + shot.height + "|" + shot.warmupFrames;

        static RenderShot CurrentShot(RenderQueue queue)
        {
            if (queue.shots == null || Index >= queue.shots.Length || queue.shots[Index] == null ||
                ShotSignature(queue, queue.shots[Index]) != Get("shotSignature"))
                throw new InvalidOperationException("Shot settings changed during rendering.");
            return queue.shots[Index];
        }

        // A package can change without changing its manifest or resolved dependency graph.
        // Include authored source and metadata, not documentation or test fixtures.
        public static string EmbeddedSourceFingerprint(string packagesRoot)
        {
            var root = Path.GetFullPath(packagesRoot);
            using (var sha = SHA256.Create())
            {
                var files = Directory.GetDirectories(root, "com.matpom.*")
                    .SelectMany(package => Directory.GetFiles(package, "*", SearchOption.AllDirectories)
                        .Where(file => {
                            string relative = file.Substring(package.Length + 1).Replace('\\', '/');
                            return relative == "package.json" || relative == "package.json.meta" ||
                                relative.StartsWith("Runtime/", StringComparison.Ordinal) ||
                                relative.StartsWith("Editor/", StringComparison.Ordinal) ||
                                relative == "Runtime.meta" || relative == "Editor.meta";
                        }))
                    .OrderBy(file => file, StringComparer.Ordinal);
                return Hash128.Compute(string.Join("\n", files.Select(file => {
                    using var stream = File.OpenRead(file);
                    return file.Substring(root.Length + 1).Replace('\\', '/') + "|" +
                        Convert.ToBase64String(sha.ComputeHash(stream));
                }))).ToString();
            }
        }

        static string EnvironmentFingerprint()
        {
            // Shared project and package state across shots in one queue pass.
            var settingsPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "ProjectSettings"));
            var settings = string.Join("|", Directory.GetFiles(settingsPath, "*.asset").OrderBy(x => x)
                .Select(x => Hash128.Compute(File.ReadAllText(x)).ToString()));
            var manifest = File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "manifest.json")));
            var lockPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Packages", "packages-lock.json"));
            return Application.unityVersion + "|" + SystemInfo.graphicsDeviceType + "|" +
                SystemInfo.graphicsDeviceName + "|" + SystemInfo.graphicsDeviceVersion + "|" +
                SystemInfo.operatingSystem + "|" + settings + "|" + manifest + "|" +
                (File.Exists(lockPath) ? File.ReadAllText(lockPath) : "") + "|" +
                EmbeddedSourceFingerprint(Path.GetDirectoryName(lockPath)) + "|";
        }

        static string Fingerprint(RenderQueue queue, RenderShot shot)
            => Fingerprint(EnvironmentFingerprint(), AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(queue.profiles)).ToString(), shot);

        static string Fingerprint(string environmentPrefix, string profileHash, RenderShot shot)
        {
            // Preserve exact field ordering so existing shot receipts remain resumable.
            string scenePath = AssetDatabase.GetAssetPath(shot.scene);
            return Hash128.Compute(environmentPrefix +
                AssetDatabase.GetAssetDependencyHash(scenePath) + "|" +
                profileHash + "|" +
                shot.id + "|" + AssetDatabase.AssetPathToGUID(scenePath) + "|" +
                shot.mode + "|" + shot.frames + "|" + shot.fps + "|" + shot.width + "|" + shot.height +
                "|" + shot.warmupFrames + "|recorder-5.1.8|v2").ToString();
        }

        static void Next()
        {
            if (!Running) return;
            try
            {
                var queue = CurrentQueue();
                string envPrefix = Index < queue.shots.Length ? EnvironmentFingerprint() : null;
                string profileHash = Index < queue.shots.Length ? AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(queue.profiles)).ToString() : null;
                while (Index < queue.shots.Length)
                {
                    var shot = queue.shots[Index];
                    var fingerprint = Fingerprint(envPrefix, profileHash, shot);
                    var root = Path.Combine(OutputRoot, AssetDatabase.AssetPathToGUID(Get("queue")), shot.id, fingerprint);
                    Directory.CreateDirectory(root);
                    if (Directory.GetDirectories(root, "attempt-*").Any(dir =>
                        FrameSequence.Verify(dir, fingerprint, shot.frames, shot.width, shot.height, shot.fps)))
                    {
                        Index++;
                        continue;
                    }
                    var attempt = Path.Combine(root, "attempt-" + Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(attempt);
                    Set("attempt", attempt);
                    TryCollectTiming(() =>
                    {
                        Set("timing", "");
                        Set("timingEnvironment", Path.GetFileName(attempt) + "|" + Hash128.Compute(envPrefix));
                    });
                    Set("fingerprint", fingerprint);
                    Set("shotSignature", ShotSignature(queue, shot));
                    Set("status", "Rendering " + shot.id);
                    Set("phase", "starting");
                    EditorSceneManager.OpenScene(AssetDatabase.GetAssetPath(shot.scene), OpenSceneMode.Single);
                    EditorApplication.EnterPlaymode();
                    return;
                }
                Finish("Queue complete.");
            }
            catch (Exception ex) { Abort(ex.Message); }
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (!Running) return;
            if (change == PlayModeStateChange.EnteredPlayMode && Get("phase") == "starting")
            {
                try { BeginCapture(); } catch (Exception ex) { Abort(ex.Message); }
            }
            else if (change == PlayModeStateChange.ExitingPlayMode)
            {
                if (Get("phase") != "verify" && Get("phase") != "aborted")
                {
                    Set("phase", "aborted");
                    Set("status", "Capture stopped before completion.");
                }
                if (!Cleanup())
                {
                    Set("phase", "aborted");
                    Set("status", "Recorder or quality cleanup failed; attempt not sealed.");
                }
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                if (Get("phase") == "verify")
                {
                    try
                    {
                        var queue = CurrentQueue();
                        var shot = CurrentShot(queue);
                        if (Fingerprint(queue, shot) != Get("fingerprint"))
                            throw new InvalidOperationException("Shot dependencies changed during recording; result not sealed.");
                        FrameSequence.Seal(Get("attempt"), Get("fingerprint"), shot.frames, shot.width, shot.height, shot.fps);
                        SaveCompletedTiming();
                        Index++;
                        Set("phase", "next");
                        EditorApplication.delayCall += Next;
                    }
                    catch (Exception ex) { Finish("Verification failed: " + ex.Message); }
                }
                else Finish(Get("status"));
            }
        }

        static void BeginCapture()
        {
            var queue = CurrentQueue();
            var shot = CurrentShot(queue);
            var activeScene = SceneManager.GetActiveScene();
            if (activeScene.path != AssetDatabase.GetAssetPath(shot.scene))
                throw new InvalidOperationException("Unexpected active scene after entering Play Mode.");
            QueueValidation.CheckScene(activeScene, shot).ThrowIfInvalid();
            if (!Camera.main || Camera.main.gameObject.scene != activeScene ||
                UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)
                    .Count(c => c.enabled && c.CompareTag("MainCamera")) != 1)
                throw new InvalidOperationException("The active MainCamera changed after scene load.");
            quality = QualityScope.Apply(queue.profiles, shot.mode);
            var directors = activeScene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<PlayableDirector>(true))
                .Where(d => d.enabled && d.gameObject.activeInHierarchy);
            director = directors.SingleOrDefault();
            if (director)
            {
                director.timeUpdateMode = DirectorUpdateMode.GameTime;
                director.time = 0;
                director.Evaluate();
                director.Pause();
            }
            TryCollectTiming(() =>
            {
                string attemptId = Path.GetFileName(Get("attempt"));
                string context = Get("timingEnvironment");
                if (!context.StartsWith(attemptId + "|", StringComparison.Ordinal))
                    throw new InvalidDataException("Timing environment unavailable or stale.");
                string scenePath = AssetDatabase.GetAssetPath(shot.scene);
                shotTiming = new ShotTiming
                {
                    fingerprint = Get("fingerprint"), attemptId = attemptId, shotId = shot.id, mode = shot.mode.ToString(),
                    sceneGuid = AssetDatabase.AssetPathToGUID(scenePath),
                    sceneHash = AssetDatabase.GetAssetDependencyHash(scenePath).ToString(),
                    profilesHash = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(queue.profiles)).ToString(),
                    environmentHash = context.Substring(attemptId.Length + 1),
                    unityVersion = Application.unityVersion, graphicsDevice = SystemInfo.graphicsDeviceName,
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(), graphicsDriver = SystemInfo.graphicsDeviceVersion,
                    graphicsMemoryCapacityMB = SystemInfo.graphicsMemorySize, operatingSystem = SystemInfo.operatingSystem,
                    processor = SystemInfo.processorType, frames = shot.frames, width = shot.width, height = shot.height,
                    fps = shot.fps, warmupFrames = shot.warmupFrames
                };
                timingClock = Stopwatch.StartNew();
            });
            readyFrame = Time.frameCount + shot.warmupFrames;
            Set("phase", "warming");
        }

        // A Recorder wildcard is a template, not a filesystem path segment.
        internal static string FrameOutputTemplate(string attempt)
            => Path.Combine(attempt, "frame_").Replace('\\', '/') + DefaultWildcard.Frame;

        static void StartRecorder()
        {
            var shot = CurrentShot(CurrentQueue());
            TryCollectTiming(() =>
            {
                if (shotTiming == null || timingClock == null) return;
                shotTiming.warmupMilliseconds = timingClock.Elapsed.TotalMilliseconds;
                timingClock.Restart();
            });
            if (director)
            {
                director.time = 0;
                director.Evaluate();
            }
            imageSettings = ScriptableObject.CreateInstance<ImageRecorderSettings>();
            imageSettings.Enabled = true;
            imageSettings.OutputFormat = ImageRecorderSettings.ImageRecorderOutputFormat.PNG;
            imageSettings.CaptureAlpha = false;
            imageSettings.OutputFile = FrameOutputTemplate(Get("attempt"));
            imageSettings.imageInputSettings = new GameViewInputSettings
            {
                OutputWidth = shot.width, OutputHeight = shot.height
            };
            controllerSettings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            controllerSettings.FrameRate = shot.fps;
            controllerSettings.FrameRatePlayback = FrameRatePlayback.Constant;
            controllerSettings.CapFrameRate = false;
            controllerSettings.ExitPlayMode = false;
            if (shot.frames == 1) controllerSettings.SetRecordModeToSingleFrame(0);
            else controllerSettings.SetRecordModeToFrameInterval(0, shot.frames - 1);
            controllerSettings.AddRecorderSettings(imageSettings);
            controller = new RecorderController(controllerSettings);
            controller.PrepareRecording();
            TryCollectTiming(() =>
            {
                if (shotTiming == null || timingClock == null) return;
                shotTiming.recorderSetupMilliseconds = timingClock.Elapsed.TotalMilliseconds;
                timingClock.Restart();
            });
            if (!controller.StartRecording()) throw new InvalidOperationException("Recorder failed to start.");
            if (director) director.Play();
            Set("phase", "capturing");
        }

        static void Tick()
        {
            if (!Running || !EditorApplication.isPlaying) return;
            try
            {
                if (Get("phase") == "warming" && Time.frameCount >= readyFrame)
                {
                    StartRecorder();
                    return;
                }
                if (Get("phase") != "capturing" || controller == null) return;
                if (!controller.IsRecording())
                {
                    TryCollectTiming(() =>
                    {
                        if (shotTiming == null || timingClock == null) return;
                        shotTiming.captureMilliseconds = timingClock.Elapsed.TotalMilliseconds;
                        Set("timing", JsonUtility.ToJson(shotTiming));
                    });
                    Set("phase", "verify");
                    EditorApplication.ExitPlaymode();
                }
            }
            catch (Exception ex) { Debug.LogException(ex); Abort(ex.Message); }
        }

        public static void Stop()
        {
            if (Running) Abort("Queue stopped; completed shots are retained.");
        }

        static void Abort(string message)
        {
            if (!Running) return;
            Set("phase", "aborted");
            Set("status", message);
            if (EditorApplication.isPlayingOrWillChangePlaymode) EditorApplication.ExitPlaymode();
            else Finish(message);
        }

        static bool Cleanup()
        {
            var ok = true;
            void Attempt(Action action)
            {
                try { action(); }
                catch (Exception ex) { ok = false; Debug.LogException(ex); }
            }

            Attempt(() => { if (controller != null && controller.IsRecording()) controller.StopRecording(); });
            controller = null;
            Attempt(() => { if (imageSettings) UnityEngine.Object.DestroyImmediate(imageSettings); });
            Attempt(() => { if (controllerSettings) UnityEngine.Object.DestroyImmediate(controllerSettings); });
            imageSettings = null;
            controllerSettings = null;
            Attempt(() => { quality?.Dispose(); });
            quality = null;
            director = null;
            timingClock = null;
            shotTiming = null;
            return ok;
        }

        static void Finish(string message)
        {
            try { if (!Cleanup()) message += " Cleanup failed; inspect Console."; }
            finally
            {
                var savedScenes = Get("scenes");
                Set("queue", ""); Set("phase", ""); Set("scenes", ""); Set("queueHash", ""); Set("queueSignature", ""); Set("shotSignature", "");
                TryCollectTiming(() => { Set("timing", ""); Set("timingEnvironment", ""); });
                Set("status", message);
                try
                {
                    if (savedScenes != "") EditorSceneManager.RestoreSceneManagerSetup(
                        JsonUtility.FromJson<SavedScenes>(savedScenes).scenes.Select(s => new SceneSetup
                            { path = s.path, isLoaded = s.isLoaded, isActive = s.isActive }).ToArray());
                }
                catch (Exception ex) { Set("status", message + " Scene restore failed."); Debug.LogException(ex); }
                Debug.Log("[Cinematic] " + message);
            }
        }
    }
}
