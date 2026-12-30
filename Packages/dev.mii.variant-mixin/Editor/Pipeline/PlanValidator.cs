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
            return result;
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
