using System;
using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace MatPom.Cinematic.Editor.Tests
{
    public sealed class CinematicTests
    {
        sealed class TestPipeline : RenderPipelineAsset
        {
            protected override RenderPipeline CreatePipeline() => null;
        }

        string directory;

        [Test]
        public void EmbeddedSourceFingerprintTracksSourceNotDocumentation()
        {
            string root = Path.Combine(Path.GetTempPath(), "studio-fingerprint-" + Guid.NewGuid().ToString("N"));
            string package = Path.Combine(root, "com.matpom.example");
            string editor = Path.Combine(package, "Editor");
            Directory.CreateDirectory(editor);
            try
            {
                string script = Path.Combine(editor, "Example.cs");
                File.WriteAllText(script, "original");
                string initial = QueueRunner.EmbeddedSourceFingerprint(root);
                File.WriteAllText(Path.Combine(package, "README.md"), "documentation");
                Assert.That(QueueRunner.EmbeddedSourceFingerprint(root), Is.EqualTo(initial));
                File.WriteAllText(script, "changed");
                Assert.That(QueueRunner.EmbeddedSourceFingerprint(root), Is.Not.EqualTo(initial));
                File.WriteAllText(script, "original");
                Assert.That(QueueRunner.EmbeddedSourceFingerprint(root), Is.EqualTo(initial));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [SetUp]
        public void Setup()
        {
            directory = Path.Combine(Path.GetTempPath(), "cinematic-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }
        [TearDown] public void TearDown() => Directory.Delete(directory, true);

        void WriteFrame(int index)
        {
            var texture = new Texture2D(4, 4);
            try
            {
                var pixels = new Color[16];
                for (int i = 0; i < pixels.Length; i++) pixels[i] = index % 2 == 0 ? Color.red : Color.blue;
                texture.SetPixels(pixels);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(directory, $"frame_{index:0000}.png"), texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        [Test]
        public void MontageArgumentsHandleSpacesQuotesAndTrailingSeparators()
        {
            Assert.That(StudioWindow.QuoteEncoderArgument(""), Is.EqualTo("\"\""));
            Assert.That(StudioWindow.QuoteEncoderArgument("a b"), Is.EqualTo("\"a b\""));
            Assert.That(StudioWindow.QuoteEncoderArgument("a\"b"), Is.EqualTo("\"a\\\"b\""));
            Assert.That(StudioWindow.QuoteEncoderArgument(@"C:\My project\"), Is.EqualTo("\"C:\\My project\\\\\""));
        }

        [Test]
        public void MontageSelectionRequiresReceiptInsideRenderRoot()
        {
            string root = Path.Combine(directory, "renders");
            string shot = Path.Combine(root, "shot with spaces");
            Directory.CreateDirectory(shot);
            string receipt = Path.Combine(shot, "receipt.json");
            File.WriteAllText(receipt, "{}");
            Assert.That(StudioWindow.ReceiptSelection(receipt, root), Is.EqualTo(Path.GetFullPath(receipt)));
            string sibling = Path.Combine(directory, "renders-other");
            Directory.CreateDirectory(sibling);
            string outside = Path.Combine(sibling, "receipt.json");
            File.WriteAllText(outside, "{}");
            Assert.Throws<ArgumentException>(() => StudioWindow.ReceiptSelection(outside, root));
            Assert.Throws<ArgumentException>(() => StudioWindow.ReceiptSelection(Path.Combine(shot, "missing.json"), root));
            Assert.Throws<ArgumentException>(() => StudioWindow.ReceiptSelection(Path.Combine(root, "missing", "receipt.json"), root));
        }

        [Test]
        public void RecorderTemplateKeepsWildcardOutsideFilesystemPathCombination()
        {
            string attempt = Path.Combine(directory, "attempt with spaces");
            string expected = Path.Combine(attempt, "frame_").Replace('\\', '/') + "<Frame>";
            Assert.That(QueueRunner.FrameOutputTemplate(attempt), Is.EqualTo(expected));
        }

        [Test]
        public void ProfileBenchmarkKeepsCaptureParametersConstant()
        {
            var shots = MatPom.Cinematic.Editor.RenderQueue.ProfileBenchmarkShots(null);
            CollectionAssert.AreEqual(new[] { CinematicMode.Draft, CinematicMode.LookDev, CinematicMode.Film, CinematicMode.Photo },
                Array.ConvertAll(shots, shot => shot.mode));
            CollectionAssert.AreEqual(new[] { "benchmark-draft", "benchmark-lookdev", "benchmark-film", "benchmark-photo" },
                Array.ConvertAll(shots, shot => shot.id));
            foreach (var shot in shots)
            {
                Assert.AreEqual(120, shot.frames);
                Assert.AreEqual(30, shot.fps);
                Assert.AreEqual(1920, shot.width);
                Assert.AreEqual(1080, shot.height);
                Assert.AreEqual(30, shot.warmupFrames);
            }
        }

        [Test]
        public void OptionalTimingCollectionDoesNotPropagateFailure()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "[Cinematic] Timing collection unavailable: test");
            Assert.DoesNotThrow(() => QueueRunner.TryCollectTiming(() => throw new IOException("test")));
        }

        [Test]
        public void TimingSidecarBindsReceiptAndNeverOverwrites()
        {
            WriteFrame(0);
            WriteFrame(1);
            FrameSequence.Seal(directory, "test", 2, 4, 4, 30);
            string receipt = Path.Combine(directory, "receipt.json");
            var timing = new QueueRunner.ShotTiming
            {
                fingerprint = "test", frames = 2, width = 4, height = 4, fps = 30,
                mode = "Film", captureMilliseconds = 99
            };
            QueueRunner.WriteTiming(directory, timing);
            string sidecar = Path.Combine(directory, "timing.json");
            string original = File.ReadAllText(sidecar);
            var parsed = JsonUtility.FromJson<QueueRunner.ShotTiming>(original);
            using var sha = SHA256.Create();
            Assert.AreEqual(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(receipt))).Replace("-", "").ToLowerInvariant(), parsed.receiptSha256);
            Assert.AreEqual(99d, parsed.captureMilliseconds);
            timing.captureMilliseconds = 100;
            Assert.Throws<IOException>(() => QueueRunner.WriteTiming(directory, timing));
            Assert.AreEqual(original, File.ReadAllText(sidecar));
            Assert.IsTrue(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
        }

        [Test]
        public void SequenceRequiresContiguousDecodableFramesAndMatchingReceipt()
        {
            WriteFrame(0);
            Assert.Throws<InvalidDataException>(() => FrameSequence.Seal(directory, "test", 2, 4, 4, 30));
            WriteFrame(2);
            Assert.Throws<InvalidDataException>(() => FrameSequence.Seal(directory, "test", 2, 4, 4, 30));
            File.Delete(Path.Combine(directory, "frame_0002.png"));
            WriteFrame(1);
            FrameSequence.Seal(directory, "test", 2, 4, 4, 30);
            Assert.IsTrue(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 4, 4, 24));
            Assert.IsFalse(FrameSequence.Verify(directory, "different", 2, 4, 4, 30));
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 8, 4, 30));
            File.WriteAllText(Path.Combine(directory, "frame_0001.png"), "damaged");
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
        }

        [Test]
        public void SequenceRejectsUnexpectedNamesAndPreservesExistingReceipt()
        {
            WriteFrame(0);
            WriteFrame(2);
            Assert.Throws<InvalidDataException>(() => FrameSequence.Seal(directory, "test", 2, 4, 4, 30));
            File.Move(Path.Combine(directory, "frame_0002.png"), Path.Combine(directory, "frame_0001.png"));
            string stale = Path.Combine(directory, "receipt.json.tmp");
            File.WriteAllText(stale, "interrupted previous attempt");
            FrameSequence.Seal(directory, "test", 2, 4, 4, 30);
            string receipt = Path.Combine(directory, "receipt.json");
            var original = File.ReadAllBytes(receipt);
            Assert.Throws<IOException>(() => FrameSequence.Seal(directory, "different", 2, 4, 4, 30));
            CollectionAssert.AreEqual(original, File.ReadAllBytes(receipt));
            Assert.AreEqual("interrupted previous attempt", File.ReadAllText(stale));
            CollectionAssert.AreEqual(new[] { stale }, Directory.GetFiles(directory, "*.tmp"));
            Assert.IsTrue(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
            WriteFrame(2);
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
        }

        [Test]
        public void FailedReceiptPublicationCleansOnlyItsOwnTemporaryFile()
        {
            WriteFrame(0);
            string destination = Path.Combine(directory, "receipt.json");
            Directory.CreateDirectory(destination);
            string sentinel = Path.Combine(destination, "keep.txt");
            File.WriteAllText(sentinel, "existing data");
            string stale = Path.Combine(directory, "receipt.json.tmp");
            File.WriteAllText(stale, "existing temp");
            var error = Assert.Catch<Exception>(() => FrameSequence.Seal(directory, "test", 1, 4, 4, 30));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.AreEqual("existing data", File.ReadAllText(sentinel));
            Assert.AreEqual("existing temp", File.ReadAllText(stale));
            CollectionAssert.AreEqual(new[] { stale }, Directory.GetFiles(directory, "*.tmp"));
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 1, 4, 4, 30));
        }

        [Test]
        public void SequenceRejectsSameLengthCorruptionAndMalformedReceiptMetadata()
        {
            WriteFrame(0);
            WriteFrame(1);
            FrameSequence.Seal(directory, "test", 2, 4, 4, 30);
            string receipt = Path.Combine(directory, "receipt.json");
            string original = File.ReadAllText(receipt);
            File.WriteAllText(receipt, original.Replace("frame_0000.png", "frame_0001.png"));
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
            Assert.Throws<InvalidDataException>(() => FrameSequence.ReadVerified(directory));
            File.WriteAllText(receipt, original);
            string frame = Path.Combine(directory, "frame_0000.png");
            byte[] data = File.ReadAllBytes(frame);
            data[data.Length - 1] ^= 1;
            File.WriteAllBytes(frame, data);
            Assert.IsFalse(FrameSequence.Verify(directory, "test", 2, 4, 4, 30));
            Assert.Throws<InvalidDataException>(() => FrameSequence.ReadVerified(directory));
        }

        [Test]
        public void ReadVerifiedReturnsOrderedHashesAndRejectsBadReceipt()
        {
            WriteFrame(1);
            WriteFrame(0);
            FrameSequence.Seal(directory, "source", 2, 4, 4, 24);

            string HashFrame(int index)
            {
                using var sha = SHA256.Create();
                byte[] bytes = File.ReadAllBytes(Path.Combine(directory, $"frame_{index:0000}.png"));
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            }

            string first = HashFrame(0), second = HashFrame(1);
            Assert.AreNotEqual(first, second);
            var result = FrameSequence.ReadVerified(directory);
            Assert.AreEqual(("source", 2, 4, 4, 24), (result.fingerprint, result.frames, result.width, result.height, result.fps));
            CollectionAssert.AreEqual(new[] { first, second }, result.hashes);

            string receiptPath = Path.Combine(directory, "receipt.json");
            string receipt = File.ReadAllText(receiptPath);
            File.WriteAllText(receiptPath, receipt.Replace(first, second));
            Assert.IsFalse(FrameSequence.Verify(directory, "source", 2, 4, 4, 24));
            Assert.Throws<InvalidDataException>(() => FrameSequence.ReadVerified(directory));

            File.WriteAllText(receiptPath, "{}");
            Assert.IsFalse(FrameSequence.Verify(directory, "source", 2, 4, 4, 24));
            Assert.Throws<InvalidDataException>(() => FrameSequence.ReadVerified(directory));
        }

        [Test]
        public void MissingProfileDoesNotChangePipeline()
        {
            var before = QualitySettings.renderPipeline;
            var profiles = ScriptableObject.CreateInstance<CinematicProfiles>();
            try
            {
                Assert.Throws<ArgumentException>(() => QualityScope.Apply(profiles, CinematicMode.Draft));
                Assert.AreSame(before, QualitySettings.renderPipeline);
            }
            finally { UnityEngine.Object.DestroyImmediate(profiles); }
        }

        [Test]
        public void ScopeRestoresPipelineAndRendererVisibility()
        {
            var before = QualitySettings.renderPipeline;
            var profiles = ScriptableObject.CreateInstance<CinematicProfiles>();
            var pipeline = ScriptableObject.CreateInstance<TestPipeline>();
            profiles.draft = pipeline;
            var root = new GameObject("Test Proxy");
            var child = GameObject.CreatePrimitive(PrimitiveType.Cube);
            child.transform.SetParent(root.transform, false);
            var renderer = child.GetComponent<Renderer>();
            var proxy = root.AddComponent<ProxySet>();
            proxy.detail = new[] { renderer };
            try
            {
                using (QualityScope.Apply(profiles, CinematicMode.Draft))
                {
                    Assert.AreSame(pipeline, QualitySettings.renderPipeline);
                    Assert.IsTrue(renderer.forceRenderingOff);
                    Assert.Throws<InvalidOperationException>(() => QualityScope.Apply(profiles, CinematicMode.Draft));
                }
                Assert.AreSame(before, QualitySettings.renderPipeline);
                Assert.IsFalse(renderer.forceRenderingOff);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(profiles);
                UnityEngine.Object.DestroyImmediate(pipeline);
            }
        }

        [Test]
        public void ScenePreflightRejectsMissingDuplicateOrOffscreenCamera()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var shot = new RenderShot { id = "test-preflight" };
                Assert.IsFalse(QueueValidation.CheckScene(scene, shot).Valid);
                var camera = new GameObject("Camera") { tag = "MainCamera" };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camera, scene);
                var cam = camera.AddComponent<Camera>();
                Assert.IsTrue(QueueValidation.CheckScene(scene, shot).Valid);
                cam.targetDisplay = 1;
                Assert.IsFalse(QueueValidation.CheckScene(scene, shot).Valid);
                cam.targetDisplay = 0;
                var duplicate = new GameObject("Duplicate") { tag = "MainCamera" };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(duplicate, scene);
                duplicate.AddComponent<Camera>();
                Assert.IsFalse(QueueValidation.CheckScene(scene, shot).Valid);
                UnityEngine.Object.DestroyImmediate(duplicate);

                var director = new GameObject("Director").AddComponent<UnityEngine.Playables.PlayableDirector>();
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(director.gameObject, scene);
                director.playOnAwake = false;
                Assert.IsFalse(QueueValidation.CheckScene(scene, shot).Valid);
                UnityEngine.Object.DestroyImmediate(director.gameObject);
                var particle = new GameObject("Particle").AddComponent<ParticleSystem>();
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(particle.gameObject, scene);
                var main = particle.main;
                main.playOnAwake = true;
                var report = QueueValidation.CheckScene(scene, shot);
                Assert.IsTrue(report.Valid);
                Assert.IsNotEmpty(report.warnings);
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void ParticlePreflightReportsTimingRisksWithoutChangingScene()
        {
            var scene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            try
            {
                var camera = new GameObject("Camera") { tag = "MainCamera" };
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(camera, scene);
                camera.AddComponent<Camera>();
                var particle = new GameObject("Timed mist").AddComponent<ParticleSystem>();
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(particle.gameObject, scene);
                var main = particle.main;
                main.loop = true;
                main.playOnAwake = true;
                main.prewarm = true;
                main.useUnscaledTime = true;
                main.cullingMode = ParticleSystemCullingMode.Pause;
                particle.useAutoRandomSeed = true;
                var shot = new RenderShot { id = "particle-preflight", warmupFrames = 8 };
                var report = QueueValidation.CheckScene(scene, shot);
                Assert.IsTrue(report.Valid);
                foreach (string message in new[] { "Automatic random seed", "Autoplay", "prewarm", "Unscaled time", "Offscreen culling" })
                    Assert.IsTrue(report.warnings.Exists(w => w.Contains("Timed mist") && w.Contains(message)), message);
                Assert.IsTrue(main.playOnAwake);
                Assert.IsTrue(main.prewarm);
                Assert.IsTrue(main.useUnscaledTime);
                Assert.IsTrue(particle.useAutoRandomSeed);
                Assert.AreEqual(ParticleSystemCullingMode.Pause, main.cullingMode);

                particle.gameObject.SetActive(false);
                Assert.IsEmpty(QueueValidation.CheckScene(scene, shot).warnings, "Inactive effects should not warn.");
                particle.gameObject.SetActive(true);
                main.playOnAwake = false;
                main.prewarm = false;
                main.useUnscaledTime = false;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                particle.useAutoRandomSeed = false;
                particle.randomSeed = 42;
                Assert.IsEmpty(QueueValidation.CheckScene(scene, shot).warnings, "Passive seeded effect.");
            }
            finally
            {
                UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void ConfigurationPreflightRejectsMissingQueue()
        {
            Assert.IsFalse(QueueValidation.CheckConfiguration(null).Valid);
        }
    }
}
