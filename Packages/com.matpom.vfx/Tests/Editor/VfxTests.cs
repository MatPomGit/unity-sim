using NUnit.Framework;
using UnityEngine;
using UnityEditor;
using UnityEngine.Playables;
using UnityEngine.Timeline;

namespace MatPom.Vfx.Editor.Tests
{
    public sealed class VfxTests
    {
        [Test]
        public void QualityCapsIncrease()
        {
            Assert.AreEqual(128, VfxBuilder.ParticleCap(VfxQuality.Draft));
            Assert.Less(VfxBuilder.ParticleCap(VfxQuality.Draft), VfxBuilder.ParticleCap(VfxQuality.LookDev));
            Assert.Less(VfxBuilder.ParticleCap(VfxQuality.LookDev), VfxBuilder.ParticleCap(VfxQuality.Film));
            Assert.Less(VfxBuilder.ParticleCap(VfxQuality.Film), VfxBuilder.ParticleCap(VfxQuality.Photo));
        }

        [Test]
        public void TextureIsSoftAndDeterministic()
        {
            var a = VfxBuilder.CreateSoftTexture(); var b = VfxBuilder.CreateSoftTexture();
            try
            {
                Assert.Less(a.GetPixel(0, 0).a, 0.1f);
                Assert.Greater(a.GetPixel(32, 32).a, 0.9f);
                CollectionAssert.AreEqual(a.GetPixels32(), b.GetPixels32());
            }
            finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
        }

        [Test]
        public void InvalidPresetIsRejected()
        {
            var p = ScriptableObject.CreateInstance<VfxPreset>();
            try { p.duration = float.NaN; Assert.Throws<System.ArgumentException>(() => VfxBuilder.Validate(p)); }
            finally { Object.DestroyImmediate(p); }
        }

        [Test]
        public void DemoProducesPassiveReusablePrefabs()
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader || !shader.isSupported) Assert.Ignore("Graphics-capable URP required.");
            var original = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            string temporaryScene = "Assets/VfxTest-" + System.Guid.NewGuid().ToString("N") + ".unity";
            bool temporarySave = string.IsNullOrEmpty(original.path);
            string folder = null;
            try
            {
                if (temporarySave)
                {
                    Assert.IsTrue(Application.isBatchMode, "Save the active scene before running this test interactively.");
                    Assert.IsTrue(UnityEditor.SceneManagement.EditorSceneManager.SaveScene(original, temporaryScene));
                }
                string scene = VfxBuilder.GenerateDemo();
                folder = scene.Substring(0, scene.LastIndexOf('/'));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(scene));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/CloudTexture.asset"));
                foreach (VfxKind kind in System.Enum.GetValues(typeof(VfxKind)))
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(folder + "/" + kind + ".prefab");
                    Assert.IsNotNull(prefab);
                    var ps = prefab.GetComponent<ParticleSystem>();
                    Assert.IsFalse(ps.main.playOnAwake);
                    Assert.IsFalse(ps.collision.enabled);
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

        [TestCase(VfxKind.Campfire)]
        [TestCase(VfxKind.Mist)]
        [TestCase(VfxKind.Dust)]
        [TestCase(VfxKind.Rain)]
        public void SeededParticlesRepeatAfterClearAndResimulate(VfxKind kind)
        {
            var preset = ScriptableObject.CreateInstance<VfxPreset>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader) { Object.DestroyImmediate(preset); Assert.Ignore("URP required."); }
            var material = new Material(shader);
            ParticleSystem effect = null;
            try
            {
                preset.kind = kind;
                preset.seed = 123456;
                effect = VfxBuilder.CreateEffect(preset, material);
                Assert.IsFalse(effect.useAutoRandomSeed);
                Assert.AreEqual(123456u, effect.randomSeed);
                const float sampleTime = 3f;
                effect.Simulate(sampleTime, true, true, true);
                var first = new ParticleSystem.Particle[effect.main.maxParticles];
                int firstCount = effect.GetParticles(first);
                Assert.Greater(firstCount, 0, "Test requires emitted particles.");
                effect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                Assert.AreEqual(0, effect.particleCount);
                effect.Simulate(sampleTime, true, true, true);
                var second = new ParticleSystem.Particle[effect.main.maxParticles];
                int secondCount = effect.GetParticles(second);
                Assert.AreEqual(firstCount, secondCount);
                for (int i = 0; i < firstCount; i++)
                {
                    Assert.AreEqual(first[i].randomSeed, second[i].randomSeed, "Particle seed " + i);
                    Assert.That(Vector3.Distance(first[i].position, second[i].position),
                        Is.LessThan(0.0001f), "Particle position " + i);
                    Assert.That(Vector3.Distance(first[i].velocity, second[i].velocity),
                        Is.LessThan(0.0001f), "Particle velocity " + i);
                    Assert.That(Mathf.Abs(first[i].remainingLifetime - second[i].remainingLifetime),
                        Is.LessThan(0.0001f), "Particle lifetime " + i);
                }
                Assert.IsFalse(effect.main.playOnAwake);
            }
            finally
            {
                if (effect) Object.DestroyImmediate(effect.gameObject);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(preset);
            }
        }

        [TestCase(VfxKind.Mist)]
        [TestCase(VfxKind.Rain)]
        public void NativeTimelineRepeatsGeneratedEffectAfterSeek(VfxKind kind)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader) Assert.Ignore("URP required.");
            var preset = ScriptableObject.CreateInstance<VfxPreset>();
            var material = new Material(shader);
            var timeline = ScriptableObject.CreateInstance<TimelineAsset>();
            var owner = new GameObject("VFX Timeline test");
            ParticleSystem effect = null;
            ControlTrack track = null;
            ControlPlayableAsset control = null;
            PlayableDirector director = null;
            try
            {
                preset.kind = kind;
                preset.seed = 123456;
                effect = VfxBuilder.CreateEffect(preset, material);
                track = timeline.CreateTrack<ControlTrack>(null, "Timed particles");
                var clip = track.CreateDefaultClip();
                clip.start = .5;
                clip.duration = 4;
                control = (ControlPlayableAsset)clip.asset;
                control.sourceGameObject = new ExposedReference<GameObject> { defaultValue = effect.gameObject };
                control.active = false;
                control.updateParticle = true;
                control.updateDirector = false;
                control.updateITimeControl = false;
                control.searchHierarchy = false;
                control.particleRandomSeed = 123456;

                director = owner.AddComponent<PlayableDirector>();
                director.playOnAwake = false;
                director.timeUpdateMode = DirectorUpdateMode.Manual;
                director.extrapolationMode = DirectorWrapMode.Hold;
                director.playableAsset = timeline;
                director.RebuildGraph();

                director.time = 0;
                director.Evaluate();
                Assert.AreEqual(0, effect.particleCount, "Before the authored clip.");
                director.time = 2.5;
                director.Evaluate();
                var first = new ParticleSystem.Particle[effect.main.maxParticles];
                int count = effect.GetParticles(first);
                Assert.Greater(count, 0, "Control Track must actually emit particles.");
                director.time = 3.5;
                director.Evaluate();
                director.time = 0;
                director.Evaluate();
                director.time = 2.5;
                director.Evaluate();
                var replay = new ParticleSystem.Particle[effect.main.maxParticles];
                Assert.AreEqual(count, effect.GetParticles(replay), "Same authored time after backward seek.");
                for (int i = 0; i < count; i++)
                {
                    Assert.AreEqual(first[i].randomSeed, replay[i].randomSeed);
                    Assert.That(Vector3.Distance(first[i].position, replay[i].position), Is.LessThan(.001f));
                }
                Assert.IsFalse(effect.main.playOnAwake);
            }
            finally
            {
                if (director) director.Stop();
                Object.DestroyImmediate(owner);
                if (effect) Object.DestroyImmediate(effect.gameObject);
                if (control) Object.DestroyImmediate(control);
                if (track) Object.DestroyImmediate(track);
                Object.DestroyImmediate(timeline);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(preset);
            }
        }

        [TestCase(VfxKind.Campfire)]
        [TestCase(VfxKind.Mist)]
        [TestCase(VfxKind.Dust)]
        [TestCase(VfxKind.GlowSparks)]
        [TestCase(VfxKind.DecorativeFlash)]
        [TestCase(VfxKind.Rain)]
        [TestCase(VfxKind.Snow)]
        public void PresetsUseOnlyPassiveParticles(VfxKind kind)
        {
            var p = ScriptableObject.CreateInstance<VfxPreset>();
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader) { Object.DestroyImmediate(p); Assert.Ignore("URP required."); }
            var material = new Material(shader);
            ParticleSystem effect = null;
            try
            {
                p.kind = kind;
                effect = VfxBuilder.CreateEffect(p, material);
                Assert.IsFalse(effect.useAutoRandomSeed);
                Assert.IsFalse(effect.main.playOnAwake);
                Assert.IsFalse(effect.main.prewarm);
                Assert.IsFalse(effect.main.useUnscaledTime);
                Assert.AreEqual(1f, effect.main.simulationSpeed);
                Assert.AreEqual(ParticleSystemCullingMode.AlwaysSimulate, effect.main.cullingMode);
                Assert.LessOrEqual(effect.main.maxParticles, VfxBuilder.ParticleCap(p.quality));
                Assert.IsFalse(effect.collision.enabled); Assert.IsFalse(effect.trigger.enabled);
                Assert.IsFalse(effect.subEmitters.enabled);
                Assert.IsEmpty(effect.GetComponents<MonoBehaviour>());
            }
            finally
            {
                if (effect) Object.DestroyImmediate(effect.gameObject);
                Object.DestroyImmediate(material); Object.DestroyImmediate(p);
            }
        }
    }
}
