using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.TestTools;

namespace UnityStudio.Tests.PlayMode
{
    public sealed class StudioClipTests
    {
        [UnityTest]
        public IEnumerator AuthoredClipEvaluatesAtDirectorTime()
        {
            var owner = new GameObject("Studio clip test");
            var clip = new AnimationClip();
            var asset = ScriptableObject.CreateInstance<MatPom.Studio.StudioClipAsset>();
            var graph = PlayableGraph.Create("Studio clip test");
            try
            {
                asset.clip = clip;
                var animator = owner.AddComponent<Animator>();
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var playable = asset.CreatePlayable(graph, owner);
                Assert.IsTrue(playable.IsValid());
                Assert.AreEqual(typeof(AnimationClipPlayable), playable.GetPlayableType());
                var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
                output.SetSourcePlayable(playable);
                graph.Play();
                graph.Evaluate(0.25f);
                yield return null;
                Assert.AreEqual(0.25d, playable.GetTime(), 1e-5d);
            }
            finally
            {
                graph.Destroy();
                Object.Destroy(asset);
                Object.Destroy(clip);
                Object.Destroy(owner);
            }
        }

        [UnityTest]
        public IEnumerator PlayableDirectorMovesBoundTransformWithStudioClipAsset()
        {
            var rig = new GameObject("Studio rig test");
            var child = new GameObject("ChildTarget");
            child.transform.SetParent(rig.transform, false);
            var directorObj = new GameObject("Studio director test");
            var clip = new AnimationClip { frameRate = 24f };
            clip.SetCurve("ChildTarget", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0f, 0f, 1f, 10f));
            var asset = ScriptableObject.CreateInstance<MatPom.Studio.StudioClipAsset>();
            asset.clip = clip;
            try
            {
                var animator = rig.AddComponent<Animator>();
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var director = directorObj.AddComponent<PlayableDirector>();
                director.playOnAwake = false;
                director.extrapolationMode = DirectorWrapMode.Hold;
                director.timeUpdateMode = DirectorUpdateMode.Manual;
                director.playableAsset = asset;
                director.SetGenericBinding(asset, animator);
                director.RebuildGraph();

                director.time = 0d;
                director.Evaluate();
                yield return null;
                float x0 = child.transform.localPosition.x;

                director.time = 0.5d;
                director.Evaluate();
                yield return null;
                float xMid = child.transform.localPosition.x;

                director.time = 1.0d;
                director.Evaluate();
                yield return null;
                float xEnd = child.transform.localPosition.x;

                Assert.AreEqual(0f, x0, 1e-3f, "t=0");
                Assert.AreEqual(5f, xMid, 1e-2f, "t=0.5");
                Assert.AreEqual(10f, xEnd, 1e-2f, "t=1.0");
            }
            finally
            {
                Object.Destroy(asset);
                Object.Destroy(clip);
                Object.Destroy(directorObj);
                Object.Destroy(rig);
            }
        }
    }
}
