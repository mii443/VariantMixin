using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VariantMixin.Editor.Models;
using VariantMixin.Runtime;
using VRC.SDK3.Avatars.Components;
using Object = UnityEngine.Object;

namespace VariantMixin.Editor.Pipeline
{
    internal static class PropertyDiffUtility
    {
        private static readonly string[] GameObjectFields = { "m_IsActive", "m_Layer", "m_TagString" };

        // Separate tables matter when a Target field refers to a prefab asset outside
        // its own hierarchy. Only internal references get a Base locator.
        private sealed class Keys : Dictionary<Object, object>
        {
            private readonly GameObject _root;

            public Keys(GameObject root = null) => _root = root;

            public object Key(Object value)
            {
                if (TryGetValue(value, out var key)) return key;
                // If Source removed a referenced object, it has no mapping. Base and
                // Target can still agree on its locator. Source additions keep identity.
                if (_root == null) return value;
                if (value is GameObject go && go.transform.IsChildOf(_root.transform))
                    return this[value] = HierarchyLocator.BuildNodeLocator(_root, go);
                if (value is Component comp && comp.transform.IsChildOf(_root.transform))
                    return this[value] = HierarchyLocator.BuildComponentLocator(_root, comp.gameObject, comp);
                return value;
            }
        }

        public static void Analyze(ValidatedMixinPlan validated, GameObject avatarRoot)
        {
            var plan = validated.Plan;
            var basis = new Keys(plan.ResolvedBase);
            var source = new Keys();
            var target = new Keys(avatarRoot);
            foreach (var m in plan.BaseNodeMappings)
            {
                basis[m.BaseGo] = source[m.SourceGo] = m.Locator;
                if (validated.ResolvedBaseNodes.TryGetValue(m.SourceGo, out var go)) target[go] = m.Locator;
            }
            foreach (var m in plan.BaseComponentMappings)
            {
                basis[m.BaseComp] = source[m.SourceComp] = m.Locator;
                if (validated.ResolvedBaseComponents.TryGetValue(m.SourceComp, out var comp)) target[comp] = m.Locator;
            }

            foreach (var m in plan.BaseNodeMappings)
                if (!m.Locator.IsRoot && validated.ResolvedBaseNodes.TryGetValue(m.SourceGo, out var go))
                    Compare(m.BaseGo, m.SourceGo, go, m.Locator);

            foreach (var m in plan.BaseComponentMappings)
            {
                var comp = m.SourceComp;
                if (ExclusionRules.IsAbsoluteExcludedComponent(comp) ||
                    (comp is VRCAvatarDescriptor && !plan.Settings.IncludeAvatarDescriptorModifications) ||
                    (comp is Transform && m.Locator.Node.IsRoot)) continue;
                if (validated.ResolvedBaseComponents.TryGetValue(comp, out var resolved))
                    Compare(m.BaseComp, comp, resolved, m.Locator);
            }

            void Compare(Object original, Object from, Object to, object locator)
            {
                using var b = new SerializedObject(original);
                using var s = new SerializedObject(from);
                using var t = new SerializedObject(to);
                var visited = new HashSet<long>();
                if (from is GameObject)
                {
                    foreach (var field in GameObjectFields)
                    {
                        using var prop = s.FindProperty(field);
                        Inspect(prop);
                    }
                    return;
                }

                using var it = s.GetIterator();
                bool descend = true;
                while (it.Next(descend))
                {
                    descend = false;
                    if (ExclusionRules.IsInternalSerializedProperty(it.propertyPath)) continue;
                    if (it.propertyType == SerializedPropertyType.Generic && !IsArray(it) && it.hasChildren)
                    {
                        descend = true;
                        continue;
                    }
                    descend = Inspect(it);
                }

                bool Inspect(SerializedProperty sp)
                {
                    string path = sp.propertyPath;
                    using var bp = b.FindProperty(path);
                    using var tp = t.FindProperty(path);
                    if (bp == null || tp == null) return false;

                    // Diff individual fields of an existing managed object. A change
                    // of concrete type (including null) replaces the entire graph.
                    if (sp.propertyType == SerializedPropertyType.ManagedReference &&
                        sp.managedReferenceFullTypename == bp.managedReferenceFullTypename &&
                        sp.managedReferenceFullTypename == tp.managedReferenceFullTypename)
                        return sp.managedReferenceId >= 0 && visited.Add(sp.managedReferenceId);

                    if (Equal(bp, basis, sp, source) || Equal(sp, source, tp, target)) return false;
                    validated.PropertyChanges.Add(new PropertyChange
                    {
                        Source = from, Target = to, Path = path, Location = locator.ToString(),
                        Conflict = Equal(bp, basis, tp, target) ? null : plan.Settings.PropertyConflictPolicy
                    });
                    return false;
                }
            }
        }

        private static bool IsArray(SerializedProperty p) =>
            p.isArray && p.propertyType != SerializedPropertyType.String;

        private static bool Equal(SerializedProperty a, Keys left, SerializedProperty b, Keys right,
            HashSet<(long, long)> visited = null)
        {
            if (a.propertyType != b.propertyType) return false;
            if (a.propertyType == SerializedPropertyType.ObjectReference)
            {
                var x = a.objectReferenceValue;
                var y = b.objectReferenceValue;
                if (x == null || y == null) return a.objectReferenceInstanceIDValue == b.objectReferenceInstanceIDValue;
                var xKey = left.Key(x);
                var yKey = right.Key(y);
                return xKey is Object && yKey is Object ? x == y : Equals(xKey, yKey);
            }
            if (IsArray(a))
            {
                if (a.arraySize != b.arraySize) return false;
                for (int i = 0; i < a.arraySize; i++)
                {
                    using var x = a.GetArrayElementAtIndex(i);
                    using var y = b.GetArrayElementAtIndex(i);
                    if (!Equal(x, left, y, right, visited)) return false;
                }
                return true;
            }
            if (a.propertyType == SerializedPropertyType.ManagedReference)
            {
                if (a.managedReferenceFullTypename != b.managedReferenceFullTypename) return false;
                visited ??= new HashSet<(long, long)>();
                if (a.managedReferenceId < 0 || !visited.Add((a.managedReferenceId, b.managedReferenceId)))
                    return true;
            }
            else if (a.propertyType != SerializedPropertyType.Generic || !a.hasChildren)
                return SerializedProperty.DataEquals(a, b);

            foreach (var child in Children(a))
            {
                using var peer = b.FindPropertyRelative(child.name);
                if (peer == null || !Equal(child, left, peer, right, visited)) return false;
            }
            return true;
        }

        private static IEnumerable<SerializedProperty> Children(SerializedProperty parent)
        {
            using var child = parent.Copy();
            if (!child.Next(true)) yield break;
            while (child.depth > parent.depth)
            {
                yield return child;
                if (!child.Next(false)) break;
            }
        }

        public static bool ReportConflicts(ValidatedMixinPlan validated)
        {
            bool success = true;
            foreach (var change in validated.PropertyChanges)
            {
                if (!change.Conflict.HasValue) continue;
                if (change.Conflict == ConflictPolicy.Error)
                {
                    VariantMixinErrorReport.Error(change.ToString(), change.Target);
                    success = false;
                }
                else VariantMixinErrorReport.Warning(change.ToString(), change.Target);
            }
            return success;
        }

        public static void Apply(ValidatedMixinPlan validated, MixinApplyState state)
        {
            foreach (var group in validated.PropertyChanges.Where(c => c.ShouldApply).GroupBy(c => c.Target))
            {
                var paths = group.Select(c => c.Path).ToArray();
                state.Transaction.RecordProperties(group.Key, paths);
                using var source = new SerializedObject(group.First().Source);
                using var target = new SerializedObject(group.Key);
                foreach (var path in paths)
                {
                    using var prop = source.FindProperty(path);
                    Copy(prop, target);
                }
                target.ApplyModifiedPropertiesWithoutUndo();
                if (group.Key is Component component)
                {
                    state.RemappingTargets.Add(component);
                    state.ModifiedPaths.Add(component, paths);
                }
            }
        }

        // CopyFromSerializedProperty loses back-edges when the managed type changes.
        // Assigning the original instance would let remapping mutate the prefab.
        [System.Serializable]
        private sealed class ManagedGraph
        {
            [SerializeReference] public object Root;
        }

        private static void Copy(SerializedProperty source, SerializedObject target)
        {
            if (source.propertyType == SerializedPropertyType.ManagedReference)
            {
                using var dest = target.FindProperty(source.propertyPath);
                var graph = new ManagedGraph { Root = source.managedReferenceValue };
                dest.managedReferenceValue = JsonUtility.FromJson<ManagedGraph>(JsonUtility.ToJson(graph)).Root;
            }
            else if (IsArray(source))
            {
                using var dest = target.FindProperty(source.propertyPath);
                dest.arraySize = source.arraySize;
                for (int i = 0; i < source.arraySize; i++)
                {
                    using var element = source.GetArrayElementAtIndex(i);
                    Copy(element, target);
                }
            }
            else if (source.propertyType == SerializedPropertyType.Generic && source.hasChildren)
            {
                foreach (var child in Children(source)) Copy(child, target);
            }
            else target.CopyFromSerializedProperty(source);
        }
    }
}
