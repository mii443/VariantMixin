using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VariantMixin.Editor.Models;
using Object = UnityEngine.Object;

namespace VariantMixin.Editor.Pipeline
{
    internal sealed class MixinApplyState
    {
        public readonly Dictionary<Object, Object> SourceToTargetMap = new();
        // Includes descendants and transforms for reference detection only.
        public readonly HashSet<Object> PendingDestroy = new();
        public readonly List<Component> DestroyStandaloneComponents = new();
        public readonly List<GameObject> DestroySubtreeRoots = new();
        public readonly List<GameObject> ClonedGameObjects = new();
        public readonly List<Component> RemappingTargets = new();
        // Added components are scanned in full. Existing ones own only the copied fields.
        public readonly Dictionary<Component, string[]> ModifiedPaths = new();
        public string[] PathsFor(Component component) =>
            ModifiedPaths.TryGetValue(component, out var paths) ? paths : null;
        public readonly HashSet<(Component, string)> PreExistingMissingReferences = new();
        public readonly MixinTransaction Transaction;

        public MixinApplyState(MixinTransaction transaction = null)
        {
            Transaction = transaction ?? new MixinTransaction();
        }

        public void ExcludeComponent(Component component)
        {
            PendingDestroy.Add(component);
            if (!(component is Transform)) DestroyStandaloneComponents.Add(component);
        }
    }

    internal static class DiffApplier
    {
        public static bool Apply(ValidatedMixinPlan validated, MixinApplyState state,
            Action<GameObject> beforeStructureCheck = null)
        {
            if (!PropertyDiffUtility.ReportConflicts(validated)) return false;
            foreach (var pair in validated.ResolvedBaseNodes)
                state.SourceToTargetMap.Add(pair.Key, pair.Value);
            foreach (var pair in validated.ResolvedBaseComponents)
                state.SourceToTargetMap.Add(pair.Key, pair.Value);

            foreach (var item in validated.SubtreeTasks)
            {
                if (item.Status == SubtreeStatus.MissingParent) continue;
                var source = item.Task.SourceSubtreeRoot;
                var clone = Object.Instantiate(source, item.TargetParent.transform, false);
                state.Transaction.RecordSubtreeRoot(clone);
                clone.name = source.name;
                beforeStructureCheck?.Invoke(clone);
                if (!RegisterSubtree(source, clone, state)) return false;
            }

            foreach (var group in validated.ComponentTasks.Where(t => t.IsResolved).GroupBy(t => t.TargetGo))
            {
                if (!ApplyComponents(group.Key, group, state)) return false;
            }
            PropertyDiffUtility.Apply(validated, state);
            return true;
        }

        private static bool RegisterSubtree(GameObject source, GameObject clone, MixinApplyState state,
            bool excludedByParent = false)
        {
            var originals = source.GetComponents<Component>();
            var copies = clone.GetComponents<Component>();
            if (source.transform.childCount != clone.transform.childCount || originals.Length != copies.Length)
            {
                VariantMixinErrorReport.Error($"「{source.name}」の複製後に子またはコンポーネントの数が変化しました。", source);
                return false;
            }
            for (int i = 0; i < originals.Length; i++)
            {
                if ((originals[i] == null) != (copies[i] == null) ||
                    (originals[i] != null && originals[i].GetType() != copies[i].GetType()))
                {
                    VariantMixinErrorReport.Error($"「{source.name}」の複製後にコンポーネント [{i}] の型が一致しません。", source);
                    return false;
                }
            }

            state.ClonedGameObjects.Add(clone);
            // Below an EditorOnly root only verify structure and collect pending references.
            bool excluded = excludedByParent || source.CompareTag("EditorOnly");
            if (excluded)
            {
                if (!excludedByParent) state.DestroySubtreeRoots.Add(clone);
                state.PendingDestroy.Add(clone);
                foreach (var component in copies)
                    if (component != null) state.PendingDestroy.Add(component);
            }
            else
            {
                state.SourceToTargetMap.Add(source, clone);
                RegisterComponents(source, originals, copies, state);
            }

            for (int i = 0; i < source.transform.childCount; i++)
            {
                if (!RegisterSubtree(source.transform.GetChild(i).gameObject,
                    clone.transform.GetChild(i).gameObject, state, excluded)) return false;
            }
            return true;
        }

        private static void RegisterComponents(GameObject source, Component[] originals, Component[] copies,
            MixinApplyState state)
        {
            for (int i = 0; i < originals.Length; i++)
            {
                if (originals[i] == null)
                {
                    VariantMixinErrorReport.Warning($"「{source.name}」の Missing Script [{i}] を複製先から除去します。", source);
                }
                else if (ExclusionRules.IsExcludedInSubtree(originals[i]))
                {
                    state.ExcludeComponent(copies[i]);
                }
                else
                {
                    state.SourceToTargetMap.Add(originals[i], copies[i]);
                    state.RemappingTargets.Add(copies[i]);
                }
            }
        }

        private static bool ApplyComponents(GameObject target, IEnumerable<ValidatedComponentTask> tasks,
            MixinApplyState state)
        {
            var originalComponents = new HashSet<Component>(target.GetComponents<Component>());
            var claimedComponents = new HashSet<Component>();
            var autoAddedComponents = new List<Component>();

            foreach (var item in tasks)
            {
                var source = item.Task.SourceComponent;
                var type = source.GetType();
                var copy = autoAddedComponents.FirstOrDefault(c =>
                    c != null && c.GetType() == type && !claimedComponents.Contains(c));
                if (copy == null)
                {
                    var beforeAdd = new HashSet<Component>(target.GetComponents<Component>());
                    bool IsNew(Component c) => c != null && !(c is Transform) &&
                        !beforeAdd.Contains(c) && !originalComponents.Contains(c);
                    List<Component> NewDependencies() => target.GetComponents<Component>()
                        .Where(c => c != copy && IsNew(c)).ToList();

                    List<Component> newlyAutoAdded = null;
                    try
                    {
                        copy = target.AddComponent(type);
                        newlyAutoAdded = NewDependencies();
                        if (!IsNew(copy))
                        {
                            VariantMixinErrorReport.Warning($"「{target.name}」に {type.Name} を追加できませんでした。", source);
                            if (!RevokeDependencies(newlyAutoAdded)) return false;
                            continue;
                        }

                        var excluded = newlyAutoAdded.Find(ExclusionRules.IsExcludedAddedComponent);
                        if (excluded != null)
                        {
                            VariantMixinErrorReport.Warning($"「{target.name}」の {type.Name} は RequireComponent で" +
                                $"除外対象の {excluded.GetType().Name} を追加するため、追加を撤回します。", source);
                            if (!Revoke(copy) || !RevokeDependencies(newlyAutoAdded)) return false;
                            continue;
                        }
                        autoAddedComponents.AddRange(newlyAutoAdded);
                    }
                    finally
                    {
                        // Record only surviving additions, even when AddComponent throws.
                        // Rollback removes the dependent first, then its requirements.
                        foreach (var c in newlyAutoAdded ?? NewDependencies())
                            if (c != null) state.Transaction.RecordComponent(c);
                        if (IsNew(copy)) state.Transaction.RecordComponent(copy);
                    }
                }

                claimedComponents.Add(copy);
                EditorUtility.CopySerialized(source, copy);
                state.SourceToTargetMap.Add(source, copy);
                state.RemappingTargets.Add(copy);
            }

            foreach (var c in autoAddedComponents)
            {
                if (c == null || claimedComponents.Contains(c)) continue;
                if (ExclusionRules.IsExcludedAddedComponent(c)) state.ExcludeComponent(c);
                else state.RemappingTargets.Add(c);
            }
            return true;
        }

        private static bool RevokeDependencies(List<Component> dependencies)
        {
            for (int i = dependencies.Count - 1; i >= 0; i--)
                if (!Revoke(dependencies[i])) return false;
            return true;
        }

        private static bool Revoke(Component component)
        {
            if (component == null) return true;
            Object.DestroyImmediate(component);
            if (component == null) return true;
            VariantMixinErrorReport.Error($"RequireComponent による {component.GetType().Name} の追加を撤回できません。", component);
            return false;
        }
    }
}
