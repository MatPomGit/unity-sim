using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MatPom.Characters.Editor.Tests
{
    public sealed class CharacterTests
    {
        [Test]
        public void RequiredBonesNeverGuessedFromTransformNames()
        {
            string[] missing = CharacterIntake.MissingRequiredBones(Array.Empty<HumanBone>());
            Assert.IsNotEmpty(missing);
            var mapping = new[] { new HumanBone { humanName = missing[0], boneName = "authored-bone" } };
            var supplied = CharacterIntake.MissingRequiredBones(mapping);
            Assert.AreEqual(missing.Length - 1, supplied.Length);
            CollectionAssert.DoesNotContain(supplied, missing[0]);
        }

        [Test]
        public void NeutralClipCatalogKeepsSourceAndRejectsChangedReceipt()
        {
            var folder = "Assets/CharacterTest-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder));
            var source = folder + "/Idle.anim";
            string guid = null;
            try
            {
                var clip = new AnimationClip { name = "Idle", frameRate = 30 };
                clip.SetCurve("", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0, 0, 1, 0));
                AssetDatabase.CreateAsset(clip, source);
                guid = AssetDatabase.AssetPathToGUID(source);
                string hash = AssetDatabase.GetAssetDependencyHash(source).ToString();
                string output = CharacterIntake.Output + "/" + guid + "/" + hash;
                Assert.IsTrue(CharacterIntake.Prepare(source));
                Assert.IsFalse(CharacterIntake.Prepare(source));
                Assert.AreEqual(hash, AssetDatabase.GetAssetDependencyHash(source).ToString());
                var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(output + "/Catalog.asset");
                Assert.IsNotNull(catalog);
                Assert.AreEqual(1, catalog.clips.Length);
                Assert.AreEqual(source, AssetDatabase.GetAssetPath(catalog.clips[0]));
                var report = JsonUtility.FromJson<CharacterIntake.Report>(File.ReadAllText(output + "/character.json"));
                Assert.IsFalse(report.clips[0].humanMotion);
                Assert.AreEqual("REVIEW_BINDINGS", report.clips[0].candidateStatus);
                report.catalogDependencyHash = "mismatch";
                File.WriteAllText(output + "/character.json", JsonUtility.ToJson(report));
                Assert.Throws<IOException>(() => CharacterIntake.Prepare(source));
            }
            finally
            {
                if (!string.IsNullOrEmpty(guid)) AssetDatabase.DeleteAsset(CharacterIntake.Output + "/" + guid);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void DemoGestureIsGenericAndCanBeSampled()
        {
            string folder = CharacterIntake.Inbox + "/Test-" + Guid.NewGuid().ToString("N");
            string guid = null;
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var prefabPath = CharacterIntake.PrepareDemoAsset(folder);
                var clipPath = Path.GetDirectoryName(prefabPath).Replace('\\', '/') + "/Gesture.anim";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
                Assert.IsNotNull(prefab);
                Assert.IsNotNull(clip);
                guid = AssetDatabase.AssetPathToGUID(clipPath);
                Assert.IsFalse(clip.humanMotion);
                Assert.IsFalse(prefab.GetComponent<Animator>().applyRootMotion);
                Assert.IsNull(prefab.GetComponent<Animator>().runtimeAnimatorController);
                Assert.IsEmpty(prefab.GetComponentsInChildren<Collider>(true));
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Assert.IsNotNull(instance);
                var pivot = instance.transform.Find("GesturePivot");
                Assert.IsNotNull(pivot);
                clip.SampleAnimation(instance, 0);
                var initial = pivot.localRotation;
                clip.SampleAnimation(instance, .6f);
                Assert.Greater(Quaternion.Angle(initial, pivot.localRotation), 30f);
                var hash = AssetDatabase.GetAssetDependencyHash(clipPath).ToString();
                var catalog = AssetDatabase.LoadAssetAtPath<CharacterCatalog>(
                    CharacterIntake.Output + "/" + guid + "/" + hash + "/Catalog.asset");
                Assert.IsNotNull(catalog);
                Assert.AreEqual(clip, catalog.clips[0]);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                if (!string.IsNullOrEmpty(guid)) AssetDatabase.DeleteAsset(CharacterIntake.Output + "/" + guid);
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void BindingPreflightFindsMissingPathAndPropertyWithoutChangingRig()
        {
            var root = new GameObject("Mannequin");
            var child = new GameObject("GesturePivot");
            var clip = new AnimationClip();
            try
            {
                root.AddComponent<Animator>();
                child.transform.SetParent(root.transform, false);
                var binding = EditorCurveBinding.FloatCurve("GesturePivot", typeof(Transform), "m_LocalPosition.x");
                AnimationUtility.SetEditorCurve(clip, binding, AnimationCurve.Linear(0, 0, 1, 1));
                var before = child.transform.localPosition;
                var good = CharacterIntake.InspectBindings(root, clip);
                Assert.AreEqual("GENERIC_BINDINGS_OK", good.status);
                Assert.AreEqual(1, good.floatBindings);
                Assert.IsEmpty(good.unresolved);
                var bad = EditorCurveBinding.FloatCurve("MissingBone", typeof(Transform), "m_LocalPosition.x");
                AnimationUtility.SetEditorCurve(clip, bad, AnimationCurve.Linear(0, 0, 1, 1));
                // Author a valid Light curve, then remove the component from the target.
                // Unity rejects invalid Transform property names before they reach the inspector.
                var light = child.AddComponent<Light>();
                var badProperty = EditorCurveBinding.FloatCurve("GesturePivot", typeof(Light), "m_Intensity");
                AnimationUtility.SetEditorCurve(clip, badProperty, AnimationCurve.Linear(0, 0, 1, 1));
                var withLight = CharacterIntake.InspectBindings(root, clip);
                CollectionAssert.DoesNotContain(withLight.unresolved, "GesturePivot:m_Intensity");
                UnityEngine.Object.DestroyImmediate(light);
                var result = CharacterIntake.InspectBindings(root, clip);
                Assert.AreEqual("REVIEW", result.status);
                CollectionAssert.Contains(result.unresolved, "MissingBone:m_LocalPosition.x");
                CollectionAssert.Contains(result.unresolved, "GesturePivot:m_Intensity");
                Assert.AreEqual(before, child.transform.localPosition);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // Two original, unskinned T-pose rigs, not imported production characters.
        static Avatar BuildFixture(GameObject root, float scale)
        {
            var bones = new Dictionary<string, Transform>();
            Transform Bone(string name, Transform parent, Vector3 position)
            {
                var joint = new GameObject(name).transform;
                joint.SetParent(parent, false);
                joint.localPosition = position * scale;
                bones.Add(name, joint);
                return joint;
            }
            var hips = Bone("Hips", root.transform, new Vector3(0, 1, 0));
            var spine = Bone("Spine", hips, Vector3.up * .22f);
            var chest = Bone("Chest", spine, Vector3.up * .27f);
            var neck = Bone("Neck", chest, Vector3.up * .18f);
            Bone("Head", neck, Vector3.up * .16f);
            foreach (var side in new[] { "Left", "Right" })
            {
                float sign = side == "Left" ? -1 : 1;
                var upperLeg = Bone(side + "UpperLeg", hips, new Vector3(sign * .12f, -.06f, 0));
                var lowerLeg = Bone(side + "LowerLeg", upperLeg, Vector3.down * .44f);
                var foot = Bone(side + "Foot", lowerLeg, Vector3.down * .43f);
                Bone(side + "Toes", foot, Vector3.forward * .15f);
                var shoulder = Bone(side + "Shoulder", chest, new Vector3(sign * .12f, .10f, 0));
                var upperArm = Bone(side + "UpperArm", shoulder, Vector3.right * sign * .15f);
                var lowerArm = Bone(side + "LowerArm", upperArm, Vector3.right * sign * .28f);
                Bone(side + "Hand", lowerArm, Vector3.right * sign * .25f);
            }
            var human = HumanTrait.BoneName.Where(name => bones.ContainsKey(name.Replace(" ", "")))
                .Select(name => new HumanBone
                {
                    humanName = name, boneName = bones[name.Replace(" ", "")].name,
                    limit = new HumanLimit { useDefaultValues = true }
                }).ToArray();
            Assert.IsEmpty(CharacterIntake.MissingRequiredBones(human));
            var skeleton = root.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone
            {
                name = t.name, position = t.localPosition, rotation = t.localRotation, scale = t.localScale
            }).ToArray();
            return AvatarBuilder.BuildHumanAvatar(root, new HumanDescription
            {
                human = human, skeleton = skeleton, upperArmTwist = .5f, lowerArmTwist = .5f,
                upperLegTwist = .5f, lowerLegTwist = .5f, armStretch = .05f, legStretch = .05f
            });
        }

        [Test]
        public void NativeHumanPoseTransfersBetweenTwoAuthoredRigs()
        {
            var a = new GameObject("OriginalRigA");
            var b = new GameObject("OriginalRigB");
            Avatar avatarA = null, avatarB = null;
            try
            {
                avatarA = BuildFixture(a, 1f);
                avatarB = BuildFixture(b, 1.25f);
                Assert.IsTrue(avatarA.isValid && avatarA.isHuman, "First authored rig");
                Assert.IsTrue(avatarB.isValid && avatarB.isHuman, "Second authored rig");
                a.AddComponent<Animator>().avatar = avatarA;
                var animatorB = b.AddComponent<Animator>();
                animatorB.avatar = avatarB;
                using var source = new HumanPoseHandler(avatarA, a.transform);
                using var target = new HumanPoseHandler(avatarB, b.transform);
                var pose = new HumanPose();
                source.GetHumanPose(ref pose);
                var left = animatorB.GetBoneTransform(HumanBodyBones.LeftFoot);
                var right = animatorB.GetBoneTransform(HumanBodyBones.RightFoot);
                Assert.IsNotNull(left);
                Assert.IsNotNull(right);
                target.SetHumanPose(ref pose);
                var beforeLeft = left.position;
                var beforeRight = right.position;
                int muscle = Array.FindIndex(HumanTrait.MuscleName, name => name == "Left Arm Down-Up");
                Assert.GreaterOrEqual(muscle, 0);
                float original = pose.muscles[muscle];
                pose.muscles[muscle] = original > 0.2f ? -0.5f : 0.5f;
                source.SetHumanPose(ref pose);
                source.GetHumanPose(ref pose);
                Assert.Greater(Mathf.Abs(pose.muscles[muscle] - original), .15f);
                target.SetHumanPose(ref pose);
                var transferred = new HumanPose();
                target.GetHumanPose(ref transferred);
                Assert.AreEqual(pose.muscles[muscle], transferred.muscles[muscle], .05f);
                Assert.Less(Vector3.Distance(beforeLeft, left.position), .05f);
                Assert.Less(Vector3.Distance(beforeRight, right.position), .05f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(a);
                UnityEngine.Object.DestroyImmediate(b);
                if (avatarA) UnityEngine.Object.DestroyImmediate(avatarA);
                if (avatarB) UnityEngine.Object.DestroyImmediate(avatarB);
            }
        }

        [Test]
        public void RejectsNonSourcePaths()
        {
            Assert.Throws<ArgumentException>(() => CharacterIntake.Prepare("Packages/non-model.anim"));
            Assert.Throws<ArgumentException>(() => CharacterIntake.Prepare("Assets/nonexistent.fbx"));
        }
    }
}
