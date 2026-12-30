using UnityEditor;
using UnityEngine;
using VariantMixin.Editor.Models;
using VariantMixin.Runtime;

namespace VariantMixin.Editor.Pipeline
{
    internal static class DiffAnalyzer
    {
        public static MixinPlan Analyze(VariantMixinComponent mixin, SourceValidationResult source) =>
            Analyze(new MixinSettings(mixin), source);

        public static MixinPlan Analyze(MixinSettings settings, SourceValidationResult source)
        {
            if (!source.IsValid)
                throw new System.ArgumentException("Source validation failed.", nameof(source));

            var plan = new MixinPlan
            {
                Settings = settings,
                ResolvedBase = source.ResolvedBase,
                BaseAssetPath = source.BaseAssetPath
            };
            Visit(plan, plan.SourceVariant, default);
            return plan;
        }

        private static void Visit(MixinPlan plan, GameObject sourceGo, NodeLocator parentLocator)
        {
            var baseGo = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(sourceGo, plan.BaseAssetPath);
            if (baseGo == null)
            {
                if (sourceGo.CompareTag("EditorOnly"))
                {
                    RecordEditorOnly(plan, sourceGo);
                    return;
                }

                // Only mapped nodes recurse, so this locator belongs to the corresponding Base parent.
                if (plan.Settings.ApplyAddedGameObjects)
                {
                    plan.AddedSubtrees.Add(new AddedSubtreeTask
                    {
                        SourceSubtreeRoot = sourceGo,
                        ParentLocator = parentLocator,
                        PreScanSummary = PreScan(plan, sourceGo)
                    });
                }
                return;
            }

            var node = HierarchyLocator.BuildNodeLocator(plan.ResolvedBase, baseGo);
            plan.BaseNodeMappings.Add(new BaseNodeMapping
            {
                SourceGo = sourceGo, BaseGo = baseGo, Locator = node
            });

            int missing = 0;
            foreach (var comp in sourceGo.GetComponents<Component>())
            {
                if (comp == null)
                {
                    missing++;
                    continue;
                }

                var baseComp = PrefabUtility.GetCorrespondingObjectFromSourceAtPath(comp, plan.BaseAssetPath);
                if (baseComp != null)
                {
                    plan.BaseComponentMappings.Add(new BaseComponentMapping
                    {
                        SourceComp = comp,
                        BaseComp = baseComp,
                        Locator = HierarchyLocator.BuildComponentLocator(plan.ResolvedBase, baseGo, baseComp)
                    });
                }
                else if (ExclusionRules.IsExcludedAddedComponent(comp))
                {
                    RecordExclusionAndNestedMixin(plan, comp, null);
                }
                else if (plan.Settings.ApplyAddedComponents)
                {
                    plan.AddedComponents.Add(new AddedComponentTask
                    {
                        SourceComponent = comp, TargetNodeLocator = node
                    });
                }
            }
            if (missing > 0) RecordMissingScripts(plan, sourceGo, missing);

            foreach (Transform child in sourceGo.transform)
                Visit(plan, child.gameObject, node);
        }

        private static SubtreePreScanSummary PreScan(MixinPlan plan, GameObject root)
        {
            var summary = new SubtreePreScanSummary();
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                var go = transform.gameObject;
                if (go != root && go.CompareTag("EditorOnly"))
                {
                    summary.EditorOnlyDescendants.Add(go);
                    RecordEditorOnly(plan, go);
                }

                int missing = 0;
                foreach (var comp in go.GetComponents<Component>())
                {
                    if (comp == null)
                    {
                        missing++;
                    }
                    else if (ExclusionRules.IsExcludedInSubtree(comp))
                    {
                        summary.ExcludedComponents.Add(comp);
                        RecordExclusionAndNestedMixin(plan, comp, root);
                    }
                }
                if (missing > 0)
                {
                    summary.MissingScriptCount += missing;
                    summary.MissingScriptGameObjects.Add(go);
                    RecordMissingScripts(plan, go, missing);
                }
            }
            return summary;
        }

        private static void RecordMissingScripts(MixinPlan plan, GameObject go, int count)
        {
            var message = $"「{go.name}」に Missing Script が {count} 件あります。該当コンポーネントをスキップします。";
            plan.AnalysisWarnings.Add(message);
            plan.ExcludedItems.Add(new ExcludedItemRecord
            {
                Subject = go, Reason = ExclusionReason.MissingScript, Message = message
            });
        }

        private static void RecordEditorOnly(MixinPlan plan, GameObject go)
        {
            plan.ExcludedItems.Add(new ExcludedItemRecord
            {
                Subject = go, Reason = ExclusionReason.EditorOnly,
                Message = $"「{go.name}」とその子階層は EditorOnly のため除外します。"
            });
        }

        private static void RecordExclusionAndNestedMixin(MixinPlan plan, Component comp, GameObject subtreeRoot)
        {
            plan.ExcludedItems.Add(new ExcludedItemRecord
            {
                Subject = comp, Reason = ExclusionReason.ExcludedComponent,
                Message = $"「{comp.gameObject.name}」の {comp.GetType().Name} は追加対象から除外します。"
            });

            // Empty markers are cleanup-only. Always exclude the component itself, even when it runs.
            if (comp is VariantMixinComponent mixin && mixin.enabled && mixin.sourceVariant != null &&
                (subtreeRoot != null || plan.Settings.ApplyAddedComponents) &&
                !ExclusionRules.IsEditorOnly(mixin.transform, plan.SourceVariant.transform))
                plan.NestedMixins.Add((new MixinSettings(mixin), subtreeRoot));
        }
    }
}
