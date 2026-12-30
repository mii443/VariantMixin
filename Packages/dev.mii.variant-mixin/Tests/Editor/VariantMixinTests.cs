using System;
using System.IO;
using System.Linq;
using nadena.dev.ndmf;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Serialization;
using VariantMixin.Editor;
using VariantMixin.Editor.Pipeline;
using VariantMixin.Runtime;
using VRC.Core;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;
#if VARIANT_MIXIN_TEST_MA
using nadena.dev.modular_avatar.core;
#endif

namespace VariantMixin.Tests
{
    public partial class VariantMixinTests
    {
        [Test]
        public void T01_SubtreeKeepsLocalTransformAndName()
        {
            var source = Variant(r =>
            {
                var hat = Child(At(r, Head), "Hat");
                hat.transform.localPosition = new Vector3(1, -2, 3);
                hat.transform.localRotation = Quaternion.Euler(15, 30, 60);
                hat.transform.localScale = new Vector3(2, 1, 3);
                Child(hat, "Tip");
            });
            var target = Costume();
            At(target, Head).transform.localPosition = Vector3.up * 5;
            Mix(target, source);
            Run(target);
            var a = At(source, Head + "/Hat").transform;
            var b = At(target, Head + "/Hat").transform;
            Assert.AreEqual(a.localPosition, b.localPosition);
            Assert.Less(Quaternion.Angle(a.localRotation, b.localRotation), 0.01f);
            Assert.AreEqual(a.localScale, b.localScale);
            At(b.gameObject, "Tip");
            Assert.IsFalse(target.GetComponentsInChildren<Transform>(true).Any(t => t.name.Contains("(Clone)")));
        }

        [Test]
        public void T02_ExplicitBaseIncludesIntermediateVariant()
        {
            var mid = Variant(r => Child(At(r, Head), "MidHat"), Base, "Mid");
            var source = Variant(r => Child(At(r, Hand), "Ring"), mid);
            var target = Apply(source, Base);
            At(target, Head + "/MidHat");
            At(target, Hand + "/Ring");
        }

        [Test]
        public void T03_AddedComponentCopiesSerializedValues()
        {
            var source = Variant(r =>
            {
                var box = At(r, Head).AddComponent<BoxCollider>();
                box.size = new Vector3(3, 4, 5);
                box.isTrigger = true;
                box.enabled = false;
            });
            var box = At(Apply(source), Head).GetComponents<BoxCollider>().Single();
            Assert.AreNotSame(At(source, Head).GetComponent<BoxCollider>(), box);
            Assert.AreEqual(new Vector3(3, 4, 5), box.size);
            Assert.IsTrue(box.isTrigger);
            Assert.IsFalse(box.enabled);
        }

        [Test]
        public void T04_ConstraintRebindsInternalAndInheritedSources()
        {
            var source = Variant(r =>
            {
                var rig = Child(r, "Rig");
                var c = rig.AddComponent<PositionConstraint>();
                c.AddSource(new ConstraintSource { sourceTransform = Child(rig, "Aim").transform, weight = 1 });
                c.AddSource(new ConstraintSource { sourceTransform = At(r, Head).transform, weight = 0.5f });
            });
            var target = Apply(source);
            var constraint = At(target, "Rig").GetComponent<PositionConstraint>();
            Assert.AreEqual(At(target, "Rig/Aim").transform, constraint.GetSource(0).sourceTransform);
            Assert.AreEqual(At(target, Head).transform, constraint.GetSource(1).sourceTransform);
        }

        [Test]
        public void T05_SubtreeAndAddedComponentReferToEachOther()
        {
            var source = Variant(r =>
            {
                var a = Child(r, "Rig").AddComponent<MixinProbe>();
                var b = At(r, Head).AddComponent<MixinProbe>();
                a.link = b;
                b.link = a;
            });
            var target = Apply(source);
            var onHead = At(target, Head).GetComponent<MixinProbe>();
            var onRig = At(target, "Rig").GetComponent<MixinProbe>();
            Assert.AreEqual(onHead, onRig.link);
            Assert.AreEqual(onRig, onHead.link);
        }

        [Test]
        public void T06_SecondHairNeverFallsBackToFirst()
        {
            MakeBase(r =>
            {
                Child(At(r, Head), "Hair");
                Child(At(r, Head), "Hair");
            });
            var source = Variant(r => Child(At(r, Head).transform.GetChild(1).gameObject, "Pin"));
            var head = At(Apply(source), Head).transform;
            Assert.Zero(head.GetChild(0).childCount);
            Assert.AreEqual("Pin", head.GetChild(1).GetChild(0).name);
            var target = Costume();
            head = At(target, Head).transform;
            Object.DestroyImmediate(head.GetChild(1).gameObject);
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "Hair[1]");
            Assert.Zero(head.GetChild(0).childCount);
        }

        [Test]
        public void T08_PriorityAllowsLaterMixinToExtendFirst()
        {
            var a = Variant(r => Child(At(r, Head), "Hat"));
            var ab = Variant(r => Child(At(r, Head + "/Hat"), "Pin"), a);
            var target = Costume();
            Mix(Child(target, "EarlierInHierarchy"), ab, a, 10);
            Mix(Child(target, "LaterInHierarchy"), a, Base, 0);
            Run(target);
            At(target, Head + "/Hat/Pin");
            Assert.AreEqual(1, At(target, Head).transform.childCount);
        }

        [Test]
        public void T09_NoExtraObjectsOrMixinMarkersSurvive()
        {
            var source = Variant(r => Child(r, "Rig").AddComponent<VariantMixinComponent>());
            var target = Costume();
            Mix(target, source);
            Mix(Child(target, "Disabled"), source).enabled = false;
            var before = target.GetComponentsInChildren<Transform>(true);
            Run(target);
            CollectionAssert.AreEquivalent(before.Append(At(target, "Rig").transform),
                target.GetComponentsInChildren<Transform>(true));
            CollectionAssert.AreEquivalent(_initialRoots.Append(target), _scene.GetRootGameObjects());
        }

        [Test]
        public void T10_InvalidAssetsAndRootsReportErrors()
        {
            var source = Variant(r => Child(r, "Never"));
            var instance = Own((GameObject)PrefabUtility.InstantiatePrefab(source, _scene));
            var unrelated = Save(Own(new GameObject("Other")), "Other");
            void Reject(GameObject src, GameObject basis, SourceValidationError reason)
            {
                var result = SourceValidator.Validate(src, basis);
                Assert.AreEqual(reason, result.Error);
                var target = Costume();
                Mix(target, src, basis);
                Run(target, ErrorSeverity.Error, result.Message);
                Assert.IsNull(target.transform.Find("Never"));
            }
            Reject(Base, null, SourceValidationError.NotVariant);
            Reject(instance, Base, SourceValidationError.InvalidSourceRoot);
            Reject(source, unrelated, SourceValidationError.BaseNotAncestor);
            Reject(source, At(Base, Head), SourceValidationError.InvalidBaseRoot);
            Reject(source, source, SourceValidationError.SameAsSource);
        }

        [Test]
        public void T11_RenamedBoneUsesBaseName()
        {
            var source = Variant(r =>
            {
                var head = At(r, Head);
                head.name = "RenamedHead";
                PrefabUtility.RecordPrefabInstancePropertyModifications(head);
                Child(head, "Hat");
            });
            At(source, "Armature/Hips/RenamedHead/Hat");
            At(Apply(source), Head + "/Hat");
        }

        [Test]
        public void T12_RemovedColliderDoesNotShiftInheritedIdentity()
        {
            MakeBase(r =>
            {
                At(r, Head).AddComponent<BoxCollider>().center = Vector3.left;
                At(r, Head).AddComponent<BoxCollider>().center = Vector3.right;
            });
            var source = Variant(r =>
            {
                var head = At(r, Head);
                var boxes = head.GetComponents<BoxCollider>();
                Object.DestroyImmediate(boxes[0]);
                var added = head.AddComponent<BoxCollider>();
                added.center = Vector3.up;
                var probe = Child(r, "Rig").AddComponent<MixinProbe>();
                probe.link = boxes[1];
                probe.other = added;
            });
            Assert.AreEqual(2, At(source, Head).GetComponents<BoxCollider>().Length);
            var target = Apply(source);
            var result = At(target, Head).GetComponents<BoxCollider>();
            CollectionAssert.AreEqual(new[] { Vector3.left, Vector3.right, Vector3.up }, result.Select(c => c.center));
            var p = At(target, "Rig").GetComponent<MixinProbe>();
            Assert.AreEqual(result[1], p.link);
            Assert.AreEqual(result[2], p.other);
        }

        [Test]
        public void T13_SeparateSubtreesRebindBothDirections()
        {
            var source = Variant(r =>
            {
                var a = Child(At(r, Head), "A").AddComponent<MixinProbe>();
                var b = Child(At(r, Hand), "B").AddComponent<MixinProbe>();
                a.link = b.gameObject;
                b.link = a.transform;
            });
            var target = Apply(source);
            var first = At(target, Head + "/A");
            var second = At(target, Hand + "/B");
            Assert.AreEqual(second, first.GetComponent<MixinProbe>().link);
            Assert.AreEqual(first.transform, second.GetComponent<MixinProbe>().link);
        }

        private GameObject LinkedSource() => Variant(r =>
        {
            At(r, Hand).AddComponent<MixinProbe>().link = Child(At(r, Head), "Hat");
        });

        [Test]
        public void T14_DisabledSubtreesClearReferencesOrFail()
        {
            var source = LinkedSource();
            var target = Costume();
            Mix(target, source).applyAddedGameObjects = false;
            Run(target, ErrorSeverity.NonFatal, "Hat");
            Assert.IsNull(target.transform.Find(Head + "/Hat"));
            Cleared(At(target, Hand).GetComponent<MixinProbe>());

            var strict = Costume();
            var mix = Mix(strict, source);
            mix.applyAddedGameObjects = false;
            mix.missingReferencePolicy = MissingReferencePolicy.BuildError;
            Run(strict, ErrorSeverity.Error, "Hat");
            Assert.IsNull(At(strict, Hand).GetComponent<MixinProbe>());
        }

        [Test]
        public void T15_MissingParentSkipsSubtreeAndClearsLink()
        {
            var source = LinkedSource();
            var target = Costume();
            Object.DestroyImmediate(At(target, Head));
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "Head[0]", "MixinProbe.link");
            Cleared(At(target, Hand).GetComponent<MixinProbe>());
            Assert.IsFalse(target.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Hat"));
        }

        [Test]
        public void T16_NestedPrefabsInBaseAndAddedRig()
        {
            var part = Own(new GameObject("Part"));
            Child(part, "Socket");
            var nested = Save(part, "Part");
            MakeBase(r => PrefabUtility.InstantiatePrefab(nested, At(r, Head).transform));
            var source = Variant(r =>
            {
                var socket = At(r, Head + "/Part/Socket");
                var rig = Child(socket, "Rig");
                PrefabUtility.InstantiatePrefab(nested, rig.transform);
                rig.AddComponent<MixinProbe>().link = socket;
            });
            var head = At(Apply(source), Head);
            Assert.AreEqual(1, head.transform.childCount);
            At(head, "Part/Socket/Rig/Part/Socket");
            Assert.AreEqual(At(head, "Part/Socket"), At(head, "Part/Socket/Rig").GetComponent<MixinProbe>().link);
        }

        // Break the script GUID in a disposable text prefab only. Unity refuses to
        // save a prefab that already contains a missing script through its API.
        private static GameObject WithMissingScript(GameObject asset)
        {
            var probe = asset.GetComponentInChildren<MixinProbe>(true);
            Assert.IsTrue(probe != null);
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(probe)));
            Assert.IsTrue(Guid.TryParseExact(guid, "N", out _));
            string path = AssetDatabase.GetAssetPath(asset);
            string yaml = File.ReadAllText(path);
            StringAssert.Contains("m_Script: {fileID: 11500000, guid: " + guid, yaml);
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            File.WriteAllText(path, yaml.Replace("guid: " + guid, "guid: " + Guid.NewGuid().ToString("N")));
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }

        [Test]
        public void T17_SanitizeOnlyTransplantedObjects()
        {
            var source = WithMissingScript(Variant(r =>
            {
                var rig = Child(r, "Rig");
                rig.AddComponent<VRCAvatarDescriptor>();
                if (!rig.GetComponent<PipelineManager>()) rig.AddComponent<PipelineManager>();
                rig.AddComponent<MixinProbe>();
                Child(rig, "Hidden").tag = "EditorOnly";
                Child(rig, "Visible");
            }));
            var original = At(source, "Rig");
            Assert.IsNotNull(original.GetComponent<PipelineManager>());
            Assert.IsNotNull(original.GetComponent<VRCAvatarDescriptor>());
            Assert.AreEqual(1, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(original));
            var existing = Own(new GameObject("Existing"));
            existing.AddComponent<MixinProbe>();
            var target = Costume();
            var keep = Object.Instantiate(WithMissingScript(Save(existing, "Existing")), target.transform);
            Assert.AreEqual(1, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(keep));
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "Missing Script", "複製先");
            var copy = At(target, "Rig");
            Assert.IsNull(copy.GetComponent<PipelineManager>());
            Assert.IsNull(copy.GetComponent<VRCAvatarDescriptor>());
            Assert.Zero(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(copy));
            Assert.IsNull(copy.transform.Find("Hidden"));
            At(copy, "Visible");
            Assert.AreEqual(1, GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(keep));
        }

        [Test]
        public void T19_RepeatedSourceUsesAvatarRootAndWarnsAboutCollision()
        {
            var source = Variant(r => Child(At(r, Head), "Pin"));
            var target = Costume();
            Mix(Child(target, "One"), source);
            Mix(Child(target, "Two"), source);
            Run(target, ErrorSeverity.NonFatal, "同じ名前");
            var head = At(target, Head).transform;
            Assert.AreEqual(2, head.childCount);
            Assert.AreEqual("Pin", head.GetChild(0).name);
            Assert.AreEqual("Pin", head.GetChild(1).name);
        }

        private static string Snapshot(GameObject asset)
        {
            var path = AssetDatabase.GetAssetPath(asset);
            var objects = asset.GetComponentsInChildren<Transform>(true)
                .SelectMany(t => t.GetComponents<Component>().Cast<Object>().Prepend(t.gameObject));
            return AssetDatabase.AssetPathToGUID(path) + Convert.ToBase64String(File.ReadAllBytes(path)) +
                string.Join("\n", objects.Select(o => $"{o.GetInstanceID()} {EditorUtility.IsDirty(o)} {EditorJsonUtility.ToJson(o)}"));
        }

        [Test]
        public void T20_FullBuildLeavesSourceAndBaseUnchanged()
        {
            var source = Variant(r => Child(At(r, Head), "Hat").AddComponent<BoxCollider>().center = Vector3.up);
            var avatar = Avatar(source);
            var beforeBase = Snapshot(Base);
            var beforeSource = Snapshot(source);
            At(Build(avatar), Head + "/Hat");
            Assert.AreEqual(beforeBase, Snapshot(Base));
            Assert.AreEqual(beforeSource, Snapshot(source));
        }

#if VARIANT_MIXIN_TEST_MA
        [Test]
        public void T21_MergeAnimatorActuallyAddsFxLayer()
        {
            const string layer = "VariantMixinFX";
            var controller = AnimatorController.CreateAnimatorControllerAtPath($"{_folder}/Rig.controller");
            var layers = controller.layers;
            layers[0].name = layer;
            layers[0].stateMachine.AddState("MixinIdle");
            controller.layers = layers;
            AssetDatabase.SaveAssetIfDirty(controller);
            var source = Variant(r =>
            {
                var merge = Child(r, "Rig").AddComponent<ModularAvatarMergeAnimator>();
                merge.animator = controller;
                merge.layerType = VRCAvatarDescriptor.AnimLayerType.FX;
            });
            var avatar = Avatar(source);
            var result = Build(avatar);
            var fx = result.GetComponent<VRCAvatarDescriptor>().baseAnimationLayers
                .Single(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX);
            Assert.IsFalse(fx.isDefault);
            var merged = (AnimatorController)fx.animatorController;
            Assert.IsNotNull(merged);
            Assert.AreNotEqual(controller, merged);
            var added = merged.layers.Single(l => l.name.Contains(layer));
            Assert.IsTrue(added.stateMachine.states.Any(s => s.state.name == "MixinIdle"));
            Assert.IsEmpty(result.GetComponentsInChildren<ModularAvatarMergeAnimator>(true));
        }

        [Test]
        public void T22_MenuInstallerAndParametersActuallyMerge()
        {
            const string parameter = "MixinHatToggle";
            var menu = Asset<VRCExpressionsMenu>("Hat");
            menu.controls.Add(new VRCExpressionsMenu.Control
            {
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                name = "Hat",
                parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter },
                value = 1
            });
            EditorUtility.SetDirty(menu);
            AssetDatabase.SaveAssetIfDirty(menu);
            var source = Variant(r =>
            {
                var rig = Child(r, "Rig");
                rig.AddComponent<ModularAvatarMenuInstaller>().menuToAppend = menu;
                rig.AddComponent<ModularAvatarParameters>().parameters.Add(new ParameterConfig
                {
                    nameOrPrefix = parameter, syncType = ParameterSyncType.Bool, saved = true
                });
            });
            var avatar = Avatar(source);
            var result = Build(avatar).GetComponent<VRCAvatarDescriptor>();
            var toggle = result.expressionsMenu.controls.Single(c => c.name == "Hat");
            Assert.AreEqual(VRCExpressionsMenu.Control.ControlType.Toggle, toggle.type);
            Assert.AreEqual(parameter, toggle.parameter.name);
            var p = result.expressionParameters.parameters.Single(x => x.name == parameter);
            Assert.AreEqual(VRCExpressionParameters.ValueType.Bool, p.valueType);
            Assert.IsTrue(p.saved);
            var original = avatar.GetComponent<VRCAvatarDescriptor>();
            Assert.IsEmpty(original.expressionsMenu.controls);
            Assert.IsEmpty(original.expressionParameters.parameters);
        }
#endif

        [Test]
        public void T23_EditorHasNoMaDependencyAndBuildsWithoutMaComponents()
        {
            var assembly = typeof(VariantMixinPlugin).Assembly;
            var path = UnityEditor.Compilation.CompilationPipeline
                .GetAssemblyDefinitionFilePathFromAssemblyName(assembly.GetName().Name);
            StringAssert.DoesNotContain("nadena.dev.modular-avatar", File.ReadAllText(path));
            Assert.IsFalse(assembly.GetReferencedAssemblies().Any(a => a.Name.StartsWith("nadena.dev.modular-avatar")));
#if !VARIANT_MIXIN_TEST_MA
            Assert.IsFalse(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "nadena.dev.modular-avatar.core"));
#endif
            // MA's GCGameObjectsPass prunes transform-only leaves in a full build.
            var source = Variant(r => Child(At(r, Head), "Hat").AddComponent<BoxCollider>());
            Assert.IsNotNull(At(Build(Avatar(source)), Head + "/Hat").GetComponent<BoxCollider>());
        }

        [Test]
        public void T24_InspectorPreviewAndMenuKeepSavedSceneAndPrefabsClean()
        {
            // Unity cannot open another untitled scene alongside the EditMode runner's scratch scene.
            var scene = _scene;
            Assert.IsEmpty(scene.path);
            try
            {
                var source = WithMissingScript(Variant(r =>
                {
                    var rig = Child(At(r, Head), "Rig");
                    rig.AddComponent<VariantMixinComponent>();
                    rig.AddComponent<MixinProbe>();
                    Child(rig, "Hidden").tag = "EditorOnly";
                    Child(At(r, Head), "Hat");
                    Child(At(r, Hand), "Ring");
                    At(r, Head).AddComponent<BoxCollider>();
                    At(r, Hand).AddComponent<SphereCollider>();
                }));
                var avatar = Costume();
                avatar.AddComponent<VRCAvatarDescriptor>();
                Child(At(avatar, Head), "Hat");
                Object.DestroyImmediate(At(avatar, Hand));
                var mix = Mix(Child(avatar, "Mixin"), source);
                Assert.IsTrue(EditorSceneManager.SaveScene(scene, $"{_folder}/Preview.unity"));

                void AssertClean()
                {
                    Assert.AreEqual(scene, EditorSceneManager.GetActiveScene());
                    Assert.IsFalse(scene.isDirty);
                    Assert.IsNull(mix.basePrefab, "Auto-resolution must not write back to the component.");
                    foreach (var asset in new[] { source, Base })
                    foreach (var component in asset.GetComponentsInChildren<Component>(true))
                    {
                        if (component == null) continue; // Deliberate missing script.
                        Assert.IsFalse(EditorUtility.IsDirty(component.gameObject), component.gameObject.name);
                        Assert.IsFalse(EditorUtility.IsDirty(component), component.ToString());
                    }
                }

                AssertClean();
                var editor = UnityEditor.Editor.CreateEditor(mix);
                try
                {
                    Assert.IsInstanceOf<VariantMixinEditor>(editor);
                    var preview = ((VariantMixinEditor)editor).RunPreview();
                    AssertClean();
                    Assert.IsNotNull(preview);
                    Assert.AreEqual("このプレビューは現在の Hierarchy を基準にしており、先行 Mixin による生成物は反映されません。",
                        preview.Note);
                    Assert.AreEqual(3, preview.AddedGameObjects.Length);
                    var rig = preview.AddedGameObjects.Single(row => row.StartsWith("[OK] Rig"));
                    StringAssert.Contains("除外コンポーネント 1 / EditorOnly 1 / MissingScript 1", rig);
                    Assert.IsTrue(preview.AddedGameObjects.Any(row => row.StartsWith("[MissingParent] Ring")));
                    Assert.IsTrue(preview.AddedGameObjects.Any(row => row.StartsWith("[NameConflict] Hat")));
                    Assert.AreEqual(2, preview.AddedComponents.Length);
                    Assert.IsTrue(preview.AddedComponents.Any(row => row.StartsWith("[解決済み] BoxCollider")));
                    Assert.IsTrue(preview.AddedComponents.Any(row => row.StartsWith("[親欠損] SphereCollider")));
                    Assert.IsTrue(preview.Exclusions.Any(row => row.Contains("VariantMixinComponent")));
                    Assert.IsTrue(preview.Exclusions.Any(row => row.Contains("Hidden")));
                    StringAssert.Contains("Missing Script", preview.AnalysisWarnings.Single());
                    Assert.AreEqual(3, preview.ValidationWarnings.Length);
                    Assert.IsNull(At(avatar, Head).transform.Find("Rig"));
                    Assert.IsNull(At(avatar, Head).GetComponent<BoxCollider>());
                }
                finally
                {
                    Object.DestroyImmediate(editor);
                }

                Assert.IsNull(VariantMixinMenu.CreateMixinPrefabFromVariant(Base));
                Assert.IsNull(VariantMixinMenu.CreateMixinPrefabFromVariant(At(source, Head)));
                Assert.IsNull(VariantMixinMenu.CreateMixinPrefabFromVariant(avatar));
                var prefab = VariantMixinMenu.CreateMixinPrefabFromVariant(source);
                AssertClean();
                Assert.AreEqual($"{_folder}/{source.name}_Mixin.prefab", AssetDatabase.GetAssetPath(prefab));
                Assert.AreEqual(PrefabAssetType.Regular, PrefabUtility.GetPrefabAssetType(prefab));
                Assert.AreEqual(source, prefab.GetComponent<VariantMixinComponent>().sourceVariant);
                Assert.Zero(prefab.transform.childCount);
                var second = VariantMixinMenu.CreateMixinPrefabFromVariant(source);
                Assert.AreNotEqual(prefab, second);
                Assert.AreEqual(source, second.GetComponent<VariantMixinComponent>().sourceVariant);
                CollectionAssert.AreEquivalent(_initialRoots.Append(avatar), scene.GetRootGameObjects());
                AssertClean();
            }
            finally
            {
                if (!string.IsNullOrEmpty(scene.path))
                {
                    var empty = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    EditorSceneManager.SetActiveScene(empty);
                    EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static void AssertNoSourceReferences(GameObject target, params GameObject[] sources)
        {
            var components = target.GetComponentsInChildren<Component>(true);
            Assert.IsTrue(ResultValidator.ValidateFinal(components, sources));
            foreach (var p in target.GetComponentsInChildren<MixinProbe>(true))
            foreach (var value in new[] { p.link, p.other })
                if (value != null)
                    Assert.IsFalse(sources.Any(s => AssetDatabase.GetAssetPath(s) == AssetDatabase.GetAssetPath(value)));
        }

        [Test]
        public void T25_FinalValidationPreservesLegitimatePrefabLinks()
        {
            var prop = Save(Own(new GameObject("Prop")), "Prop");
            var source = Variant(r =>
            {
                var p = Child(r, "Rig").AddComponent<MixinProbe>();
                p.link = At(r, Head);
                p.other = prop;
            });
            var target = Costume();
            var existing = target.AddComponent<MixinProbe>();
            existing.link = prop;
            Mix(target, source);
            Run(target);
            var copy = At(target, "Rig").GetComponent<MixinProbe>();
            Assert.AreEqual(At(target, Head), copy.link);
            Assert.AreEqual(prop, copy.other);
            Assert.AreEqual(prop, existing.link);
            AssertNoSourceReferences(target, source);
            CheckMissingReferenceSeverity();
        }

        private void CheckMissingReferenceSeverity()
        {
            var asset = Asset<VRCExpressionsMenu>("Deleted");
            var source = Variant(r => Child(r, "Broken").AddComponent<MixinProbe>().link = asset);
            Assert.IsTrue(AssetDatabase.DeleteAsset(AssetDatabase.GetAssetPath(asset)));
            var target = Costume();
            var state = new MixinApplyState();
            Assert.IsTrue(DiffApplier.Apply(Plan(target, Mix(target, source)), state));
            var probe = At(target, "Broken").GetComponent<MixinProbe>();
            var transient = Child(target, "Transient");
            probe.other = transient;
            Assert.IsTrue(ReferenceRemapper.Remap(state, source, MissingReferencePolicy.ClearAndWarn));
            Assert.IsTrue(state.PreExistingMissingReferences.Contains((probe, nameof(MixinProbe.link))));
            bool valid = false;
            var warnings = ErrorReport.CaptureErrors(() => valid = ResultValidator.ValidateMixin(state, source));
            Assert.IsTrue(valid);
            CheckReports(warnings, ErrorSeverity.NonFatal, "適用元からの Missing Reference");

            // Only the second reference became missing after remapping.
            Object.DestroyImmediate(transient);
            var reports = ErrorReport.CaptureErrors(() => valid = ResultValidator.ValidateMixin(state, source));
            Assert.IsFalse(valid);
            Assert.AreEqual(2, reports.Count);
            var error = reports.Single(e => e.TheError.Severity == ErrorSeverity.Error).TheError;
            StringAssert.Contains("MixinProbe.other に新しい Missing Reference", error.ToMessage());
        }

        [Test]
        public void T26_EditorOnlyReferenceIsClearedBeforeDestruction()
        {
            var source = Variant(r =>
            {
                var rig = Child(r, "Rig");
                var hidden = Child(rig, "Hidden");
                hidden.tag = "EditorOnly";
                rig.AddComponent<MixinProbe>().link = hidden;
            });
            var target = Costume();
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "除外対象「Hidden」");
            Cleared(At(target, "Rig").GetComponent<MixinProbe>());
            Assert.IsNull(target.transform.Find("Rig/Hidden"));
        }

        [Test]
        public void T27_PipelineReferenceIsClearedBeforeDestruction()
        {
            var source = Variant(r =>
            {
                var rig = Child(r, "Rig");
                rig.AddComponent<MixinProbe>().link = rig.AddComponent<PipelineManager>();
            });
            var target = Costume();
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "除外対象「Rig」");
            var copy = At(target, "Rig");
            Cleared(copy.GetComponent<MixinProbe>());
            Assert.IsNull(copy.GetComponent<PipelineManager>());
        }

        [Test]
        public void T28_ManagedReferenceZeroCycleIsVisitedOnce()
        {
            var source = Variant(r =>
            {
                var p = Child(r, "Loop").AddComponent<MixinProbe>();
                p.node = new MixinProbe.Node { link = At(r, Head) };
                p.node.next = p.node;
                Assert.IsTrue(ManagedReferenceUtility.SetManagedReferenceIdForObject(p, p.node, 0));
            });
            var original = At(source, "Loop").GetComponent<MixinProbe>();
            using var so = new SerializedObject(original);
            Assert.Zero(so.FindProperty("node").managedReferenceId);
            Assert.AreSame(original.node, original.node.next);
            // Stop at a second hit even if a regression starts following the cycle.
            Assert.AreEqual(1, ReferenceRemapper.ObjectReferences(so)
                .Where(p => p.objectReferenceValue == At(source, Head)).Take(2).Count());
            var target = Apply(source);
            var node = At(target, "Loop").GetComponent<MixinProbe>().node;
            Assert.AreSame(node, node.next);
            Assert.AreEqual(At(target, Head), node.link);
        }

        [Test]
        public void T29_RequireComponentReusesAutoAddedBox()
        {
            var source = Variant(r =>
            {
                var dep = At(r, Head).AddComponent<RequiresBox>();
                dep.box = dep.GetComponent<BoxCollider>();
                dep.box.center = Vector3.forward;
            });
            var target = Costume();
            var plan = Plan(target, Mix(target, source));
            // Unity normally serializes the required component first. Exercise
            // the opposite task order, where AddComponent creates the box.
            Assert.AreEqual(2, plan.ComponentTasks.Count);
            if (!(plan.ComponentTasks[0].Task.SourceComponent is RequiresBox)) plan.ComponentTasks.Reverse();
            Assert.IsInstanceOf<RequiresBox>(plan.ComponentTasks[0].Task.SourceComponent);
            var state = new MixinApplyState();
            Assert.IsTrue(DiffApplier.Apply(plan, state));
            Assert.IsTrue(ReferenceRemapper.Remap(state, source, MissingReferencePolicy.BuildError));
            var head = At(target, Head);
            var box = head.GetComponents<BoxCollider>().Single();
            Assert.AreEqual(Vector3.forward, box.center);
            Assert.AreEqual(box, head.GetComponent<RequiresBox>().box);
            Assert.AreEqual(box, state.SourceToTargetMap[At(source, Head).GetComponent<BoxCollider>()]);
        }

        [Test]
        public void T30_ThreeAddedComponentsKeepDistinctReferences()
        {
            var source = Variant(r =>
            {
                var head = At(r, Head);
                var probes = Enumerable.Range(0, 3).Select(_ => head.AddComponent<MixinProbe>()).ToArray();
                for (int i = 0; i < 3; i++)
                {
                    probes[i].link = probes[(i + 1) % 3];
                    probes[i].other = Child(r, "Item" + i);
                }
            });
            var target = Apply(source);
            var copies = At(target, Head).GetComponents<MixinProbe>();
            Assert.AreEqual(3, copies.Length);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(copies[(i + 1) % 3], copies[i].link);
                Assert.AreEqual(At(target, "Item" + i), copies[i].other);
            }
        }

        [Test]
        public void T31_StrictErrorRollsBackOnlyCurrentMixinAndCleansAllMarkers()
        {
            var good = Variant(r => Child(r, "Committed"));
            var bad = Variant(r =>
            {
                var rig = Child(r, "Rollback");
                var hidden = Child(rig, "Hidden");
                hidden.tag = "EditorOnly";
                At(r, Head).AddComponent<BoxCollider>();
                rig.AddComponent<MixinProbe>().link = hidden;
            });
            var target = Costume();
            var head = At(target, Head);
            var existing = head.AddComponent<BoxCollider>();
            existing.center = Vector3.one;
            Mix(target, good);
            Mix(Child(target, "Bad"), bad, Base, 1).missingReferencePolicy = MissingReferencePolicy.BuildError;
            Mix(Child(target, "Never"), good, Base, 2);
            Run(target, ErrorSeverity.Error, "Hidden");
            Assert.IsNull(target.transform.Find("Rollback"));
            Assert.AreEqual(1, target.transform.Cast<Transform>().Count(t => t.name == "Committed"));
            Assert.AreEqual(existing, head.GetComponents<BoxCollider>().Single());
            Assert.AreEqual(Vector3.one, existing.center);
        }

        [Test]
        public void T32_DisabledAndInactiveMixinsAreRemovedWithoutApplying()
        {
            var source = Variant(r => Child(r, "Skipped"));
            var target = Costume();
            Mix(target, source).enabled = false;
            var inactive = Child(target, "Inactive");
            inactive.SetActive(false);
            Mix(Child(inactive, "EnabledChild"), source);
            Run(target);
            Assert.IsNull(target.transform.Find("Skipped"));
        }

        [Test]
        public void T33_InactiveGimmickStaysInactive()
        {
            var source = Variant(r => Child(At(r, Head), "Hat").SetActive(false));
            Assert.IsFalse(At(Apply(source), Head + "/Hat").activeSelf);
        }

        [Test]
        public void T34_EqualPriorityPreservesHierarchyOrder()
        {
            var a = Variant(r => Child(At(r, Head), "First"));
            var b = Variant(r => Child(At(r, Head), "Second"));
            var target = Costume();
            var first = Child(target, "Z");
            var second = Child(target, "A");
            Mix(second, b, Base, 5);
            Mix(first, a, Base, 5);
            Run(target);
            CollectionAssert.AreEqual(new[] { "First", "Second" },
                At(target, Head).transform.Cast<Transform>().Select(t => t.name));
        }

        [Test]
        public void T35_FinalValidationChecksEveryAppliedSource()
        {
            var a = Variant(r => Child(r, "A").AddComponent<MixinProbe>().link = At(r, Head));
            var b = Variant(r => Child(r, "B").AddComponent<MixinProbe>().link = At(r, Hand));
            var target = Costume();
            Mix(target, a);
            Mix(Child(target, "Second"), b);
            Run(target);
            var pa = At(target, "A").GetComponent<MixinProbe>();
            var pb = At(target, "B").GetComponent<MixinProbe>();
            Assert.AreEqual(At(target, Head), pa.link);
            Assert.AreEqual(At(target, Hand), pb.link);
            AssertNoSourceReferences(target, a, b);

            // Negative control: each copy leaks the other variant, which the
            // per-mixin check alone cannot detect.
            pa.link = At(b, Hand);
            pb.link = At(a, Head);
            bool valid = true;
            var reports = ErrorReport.CaptureErrors(() =>
                valid = ResultValidator.ValidateFinal(new[] { pa, pb }, new[] { a, b }));
            Assert.IsFalse(valid);
            CheckReports(reports, ErrorSeverity.Error, $"「{a.name}」", $"「{b.name}」");
        }

        [Test]
        public void T36_TwoFullBuildsUseFreshClonesOfSameAvatar()
        {
            var source = Variant(r =>
            {
                var hat = Child(At(r, Head), "Hat");
                hat.AddComponent<SphereCollider>();
                hat.transform.localPosition = Vector3.right;
                At(r, Hand).AddComponent<BoxCollider>().size = Vector3.one * 2;
            });
            var avatar = Avatar(source);
            var first = Build(avatar);
            var second = Build(avatar);
            foreach (var built in new[] { first, second })
            {
                Assert.AreEqual(1, At(built, Head).transform.childCount);
                Assert.AreEqual(Vector3.right, At(built, Head + "/Hat").transform.localPosition);
                Assert.AreEqual(Vector3.one * 2, At(built, Hand).GetComponents<BoxCollider>().Single().size);
            }
            CollectionAssert.AreEqual(first.GetComponentsInChildren<Transform>(true).Select(t => t.name),
                second.GetComponentsInChildren<Transform>(true).Select(t => t.name));
            Assert.IsNull(avatar.transform.Find(Head + "/Hat"));
            Assert.IsNull(At(avatar, Hand).GetComponent<BoxCollider>());
            Assert.AreEqual(source, avatar.GetComponent<VariantMixinComponent>().sourceVariant);
        }

        [Test]
        public void T37_TransformsAreOnlyDestroyedWithTheirGameObjects()
        {
            var source = Variant(r =>
            {
                var rig = Child(r, "Rig");
                var hidden = Child(rig, "Hidden");
                hidden.tag = "EditorOnly";
                var rect = new GameObject("Rect", typeof(RectTransform));
                rect.transform.SetParent(hidden.transform, false);
                rig.AddComponent<MixinProbe>().link = rect.transform;
            });
            var target = Costume();
            var plan = Plan(target, Mix(target, source));
            var state = new MixinApplyState();
            Assert.IsTrue(DiffApplier.Apply(plan, state));
            var hidden = At(target, "Rig/Hidden");
            var rect = At(hidden, "Rect").GetComponent<RectTransform>();
            Assert.IsTrue(state.PendingDestroy.Contains(hidden.transform));
            Assert.IsTrue(state.PendingDestroy.Contains(rect));
            state.ExcludeComponent(hidden.transform);
            state.ExcludeComponent(rect);
            Assert.IsEmpty(state.DestroyStandaloneComponents.OfType<Transform>());
            bool success = false;
            var reports = ErrorReport.CaptureErrors(() =>
                success = ReferenceRemapper.Remap(state, source, MissingReferencePolicy.ClearAndWarn));
            Assert.IsTrue(success);
            CheckReports(reports, ErrorSeverity.NonFatal, "Rect");
            Assert.IsTrue(Sanitizer.Sanitize(state));
            Assert.IsTrue(hidden == null && rect == null);
            Cleared(At(target, "Rig").GetComponent<MixinProbe>());
        }

        [Test]
        public void T38_StructureMismatchRollsBackEvenTheFailingClone()
        {
            var source = Variant(r =>
            {
                Child(r, "EarlierClone");
                Child(r, "Changed").AddComponent<ChangeOnClone>();
            });
            var target = Costume();
            Mix(target, source);
            try
            {
                ChangeOnClone.EnabledFor = target.transform;
                Run(target, ErrorSeverity.Error, "複製後");
            }
            finally
            {
                ChangeOnClone.EnabledFor = null;
            }
            Assert.IsNull(target.transform.Find("Changed"));
            Assert.IsNull(target.transform.Find("EarlierClone"));
            Assert.AreEqual(1, target.transform.childCount);
            Assert.Zero(At(source, "Changed").transform.childCount);
        }

        [Test]
        public void T39_RequireExcludedDependencyRevokesOnlyNewComponents()
        {
            var source = Variant(r => At(r, Head).AddComponent<RequiresPipeline>());
            var target = Costume();
            var head = At(target, Head);
            var existing = head.AddComponent<BoxCollider>();
            existing.center = Vector3.back;
            var before = head.GetComponents<Component>();
            Mix(target, source);
            Run(target, ErrorSeverity.NonFatal, "RequireComponent");
            Assert.IsNull(head.GetComponent<RequiresPipeline>());
            Assert.IsNull(head.GetComponent<PipelineManager>());
            CollectionAssert.AreEqual(before, head.GetComponents<Component>());
            Assert.AreEqual(Vector3.back, existing.center);
        }

        [Test]
        public void T40_FirstChanceMakesInstallerHierarchyAvailable()
        {
            var source = Variant(r => Child(Child(r, "Installer"), "Settings"));
            var avatar = Avatar(source);
            var context = new BuildContext(avatar, null);
            // Stop at FirstChance so a later pass cannot conceal an ordering regression.
            var process = typeof(AvatarProcessor).GetMethod("ProcessAvatar",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic,
                null, new[] { typeof(BuildContext), typeof(BuildPhase), typeof(BuildPhase) }, null);
            Assert.IsNotNull(process);
            process.Invoke(null, new object[] { context, BuildPhase.FirstChance, BuildPhase.FirstChance });
            At(avatar, "Installer/Settings");
            Assert.IsEmpty(avatar.GetComponentsInChildren<VariantMixinComponent>(true));
        }

        [Test]
        public void T41_FirstChanceIgnoresEditorOnlyMixinAndDescendants()
        {
            var target = Costume();
            var hidden = Child(target, "Hidden");
            hidden.tag = "EditorOnly";
            var source = Variant(r => Child(r, "Installer"));
            Mix(hidden, source);
            Mix(Child(hidden, "Nested"), source);
            Run(target);
            Assert.IsNull(target.transform.Find("Installer"));
        }
    }
}
