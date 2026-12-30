using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using nadena.dev.ndmf;
using nadena.dev.ndmf.platform;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using VariantMixin.Editor;
using VariantMixin.Editor.Models;
using VariantMixin.Editor.Pipeline;
using VariantMixin.Runtime;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VariantMixin.Tests
{
    public partial class VariantMixinTests
    {
        private const string Head = "Armature/Hips/Head";
        private const string Hand = "Armature/Hips/Hand";
        private Scene _scene;
        private GameObject[] _initialRoots;
        private readonly List<GameObject> _owned = new();
        private string _folder;
        private GameObject _base;

        [SetUp]
        public void SetUp()
        {
            _scene = SceneManager.GetActiveScene();
            _initialRoots = _scene.GetRootGameObjects();
            _folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(
                "Assets", "__VariantMixinTestTemp_" + Guid.NewGuid().ToString("N")));
            Assert.That(_folder, Does.StartWith("Assets/__VariantMixinTestTemp_"));
            _base = null;
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                foreach (var root in _owned)
                    if (root != null) Object.DestroyImmediate(root);
                _owned.Clear();
            }
            finally
            {
                if (AssetDatabase.IsValidFolder(_folder))
                    Assert.IsTrue(AssetDatabase.DeleteAsset(_folder), _folder);
            }
        }

        private GameObject Own(GameObject root)
        {
            _owned.Add(root);
            return root;
        }

        private static GameObject Child(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        private static GameObject At(GameObject root, string path)
        {
            var t = root.transform.Find(path);
            Assert.IsTrue(t != null, root.name + "/" + path);
            return t.gameObject;
        }

        private GameObject Save(GameObject go, string name)
        {
            string path = AssetDatabase.GenerateUniqueAssetPath($"{_folder}/{name}.prefab");
            var asset = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            Assert.IsTrue(asset != null, path);
            return asset;
        }

        private GameObject Base => _base != null ? _base : MakeBase();

        private GameObject MakeBase(Action<GameObject> customize = null)
        {
            var root = Own(new GameObject("Base"));
            var hips = Child(Child(root, "Armature"), "Hips");
            Child(hips, "Head");
            Child(hips, "Hand");
            customize?.Invoke(root);
            return _base = Save(root, "Base");
        }

        private GameObject Variant(Action<GameObject> edit, GameObject parent = null, string name = "Source")
        {
            var go = Own((GameObject)PrefabUtility.InstantiatePrefab(parent != null ? parent : Base, _scene));
            edit(go);
            var asset = Save(go, name);
            Assert.AreEqual(PrefabAssetType.Variant, PrefabUtility.GetPrefabAssetType(asset));
            return asset;
        }

        private GameObject Costume()
        {
            var go = Own(Object.Instantiate(Base));
            go.name = "Costume";
            return go;
        }

        private static VariantMixinComponent Mix(GameObject host, GameObject source,
            GameObject basis = null, int priority = 0)
        {
            var mix = host.AddComponent<VariantMixinComponent>();
            mix.sourceVariant = source;
            mix.basePrefab = basis;
            mix.priority = priority;
            return mix;
        }

        private static ValidatedMixinPlan Plan(GameObject target, VariantMixinComponent mix)
        {
            var source = SourceValidator.Validate(mix.sourceVariant, mix.basePrefab);
            Assert.IsTrue(source.IsValid, source.Message);
            return PlanValidator.Validate(DiffAnalyzer.Analyze(mix, source), target);
        }

        private static void CheckReports(List<ErrorContext> reports, ErrorSeverity severity, params string[] expected)
        {
            var messages = reports.Select(r => r.TheError.ToMessage()).ToArray();
            string details = string.Join("\n", messages);
            Assert.AreEqual(expected.Length, reports.Count, details);
            foreach (var entry in reports) Assert.AreEqual(severity, entry.TheError.Severity, details);
            foreach (string part in expected) StringAssert.Contains(part, details);
        }

        // Run only this pass so later plugins cannot hide a cleanup or rebinding failure.
        private static void Run(GameObject target, ErrorSeverity severity = ErrorSeverity.NonFatal,
            params string[] expected)
        {
            var context = new BuildContext(target, null);
            var execute = typeof(VariantMixinPass).GetMethod("Execute", BindingFlags.NonPublic | BindingFlags.Instance);
            var reports = ErrorReport.CaptureErrors(() => execute.Invoke(VariantMixinPass.Instance, new object[] { context }));
            Assert.IsEmpty(target.GetComponentsInChildren<VariantMixinComponent>(true));
            CheckReports(reports, severity, expected);
        }

        private GameObject Apply(GameObject source, GameObject basis = null)
        {
            var target = Costume();
            Mix(target, source, basis);
            Run(target);
            return target;
        }

        private T Asset<T>(string name) where T : ScriptableObject
        {
            var asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, $"{_folder}/{name}.asset");
            return asset;
        }

        private GameObject Avatar(GameObject source)
        {
            var avatar = Costume();
            avatar.AddComponent<Animator>();
            var d = avatar.AddComponent<VRCAvatarDescriptor>();
            d.customExpressions = true;
            d.expressionsMenu = Asset<VRCExpressionsMenu>("OriginalMenu");
            d.expressionParameters = Asset<VRCExpressionParameters>("OriginalParameters");
            d.expressionParameters.parameters = Array.Empty<VRCExpressionParameters.Parameter>();
            EditorUtility.SetDirty(d.expressionParameters);
            AssetDatabase.SaveAssetIfDirty(d.expressionParameters);
            Mix(avatar, source);
            return avatar;
        }

        private GameObject Build(GameObject avatar)
        {
            var clone = Own(Object.Instantiate(avatar));
            using var scope = new OverrideTemporaryDirectoryScope($"{_folder}/Build_{Guid.NewGuid():N}");
            var context = AvatarProcessor.ProcessAvatar(clone, AmbientPlatform.DefaultPlatform);
            Assert.IsTrue(context.Successful);
            Assert.IsEmpty(clone.GetComponentsInChildren<VariantMixinComponent>(true));
            return clone;
        }

        private static void Cleared(MixinProbe probe)
        {
            Assert.IsTrue(probe.link == null);
            using var so = new SerializedObject(probe);
            Assert.Zero(so.FindProperty(nameof(MixinProbe.link)).objectReferenceInstanceIDValue);
        }
    }
}
