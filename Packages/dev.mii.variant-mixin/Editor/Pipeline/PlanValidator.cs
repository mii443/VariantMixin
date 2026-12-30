using System.Linq;
using UnityEngine;
using VariantMixin.Editor.Models;

namespace VariantMixin.Editor.Pipeline
{
    internal static class PlanValidator
    {
        public static ValidatedMixinPlan Validate(MixinPlan plan, GameObject avatarRoot)
        {
            var result = new ValidatedMixinPlan { Plan = plan };
            result.Warnings.AddRange(plan.AnalysisWarnings);

            foreach (var mapping in plan.BaseNodeMappings)
            {
                var target = HierarchyLocator.ResolveNode(avatarRoot, mapping.Locator);
                if (target != null) result.ResolvedBaseNodes.Add(mapping.SourceGo, target);
            }
            foreach (var mapping in plan.BaseComponentMappings)
            {
                var target = HierarchyLocator.ResolveComponent(avatarRoot, mapping.Locator);
                if (target != null) result.ResolvedBaseComponents.Add(mapping.SourceComp, target);
            }

            foreach (var task in plan.AddedSubtrees)
            {
                var parent = HierarchyLocator.ResolveNode(avatarRoot, task.ParentLocator);
                var validated = new ValidatedSubtreeTask
                {
                    Task = task, TargetParent = parent, Status = SubtreeStatus.OK
                };
                var name = task.SourceSubtreeRoot.name;
                if (parent == null)
                {
                    validated.Status = SubtreeStatus.MissingParent;
                    validated.WarningMessage = $"追加先の親 {task.ParentLocator} が見つからないため「{name}」をスキップします。";
                }
                else if (HasDirectChild(parent, name))
                {
                    validated.Status = SubtreeStatus.NameConflict;
                    validated.WarningMessage = $"{task.ParentLocator} の直下に「{name}」が既にあります。同じ名前で追加します。";
                }
                if (validated.WarningMessage != null) result.Warnings.Add(validated.WarningMessage);
                result.SubtreeTasks.Add(validated);
            }

            foreach (var task in plan.AddedComponents)
            {
                var validated = new ValidatedComponentTask
                {
                    Task = task,
                    TargetGo = HierarchyLocator.ResolveNode(avatarRoot, task.TargetNodeLocator)
                };
                if (!validated.IsResolved)
                {
                    validated.WarningMessage = $"追加先 {task.TargetNodeLocator} が見つからないため " +
                                               $"{task.SourceComponent.GetType().Name} をスキップします。";
                    result.Warnings.Add(validated.WarningMessage);
                }
                result.ComponentTasks.Add(validated);
            }

            // Stable across both added components and subtree markers, including priority ties.
            foreach (var (settings, subtree) in plan.NestedMixins.OrderBy(item => item.Settings.Priority))
            {
                var host = settings.Subject.gameObject;
                var anchor = subtree == null ? host : subtree.transform.parent.gameObject;
                if (!result.ResolvedBaseNodes.TryGetValue(anchor, out var target) ||
                    ExclusionRules.IsEditorOnly(target.transform, avatarRoot.transform)) continue;

                // Prefab assets cannot use activeInHierarchy to check a transplanted subtree.
                if (subtree == null ? target.activeInHierarchy : IsActiveInSubtree(host, subtree))
                    result.NestedMixins.Add(settings);
            }
            if (plan.Settings.ApplyPropertyModifications) PropertyDiffUtility.Analyze(result, avatarRoot);
            return result;
        }

        private static bool IsActiveInSubtree(GameObject host, GameObject root)
        {
            for (var current = host.transform; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf) return false;
                if (current.gameObject == root) return true;
            }
            return false;
        }

        private static bool HasDirectChild(GameObject parent, string name)
        {
            foreach (Transform child in parent.transform)
            {
                if (child.name == name) return true;
            }
            return false;
        }
    }
}
