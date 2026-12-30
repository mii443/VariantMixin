using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VariantMixin.Editor.Pipeline
{
    internal static class ResultValidator
    {
        public static bool ValidateMixin(MixinApplyState state, GameObject sourceVariant)
        {
            bool success = true;
            foreach (var comp in state.RemappingTargets)
            {
                if (comp == null) continue;
                using var so = new SerializedObject(comp);
                foreach (var prop in ReferenceRemapper.ObjectReferences(so, state.PathsFor(comp)))
                {
                    var value = prop.objectReferenceValue;
                    if (value != null)
                    {
                        if (!ReferenceRemapper.IsInsideSourceVariant(value, sourceVariant)) continue;
                        ReportSourceReference(comp, prop.propertyPath, sourceVariant);
                    }
                    else
                    {
                        if (prop.objectReferenceInstanceIDValue == 0) continue;
                        string location = $"「{comp.name}」の {comp.GetType().Name}.{prop.propertyPath}";
                        if (state.PreExistingMissingReferences.Contains((comp, prop.propertyPath)))
                        {
                            VariantMixinErrorReport.Warning($"{location} に適用元からの Missing Reference があります。", comp);
                            continue;
                        }
                        VariantMixinErrorReport.Error($"{location} に新しい Missing Reference が発生しました。", comp);
                    }
                    success = false;
                }
            }
            return success;
        }

        public static bool ValidateFinal(IEnumerable<Component> allModifiedComponents,
            IReadOnlyList<GameObject> allAppliedSourceVariants) =>
            ValidateFinal(allModifiedComponents.Select(c => (c, (string[])null)), allAppliedSourceVariants);

        public static bool ValidateFinal(IEnumerable<(Component Component, string[] Paths)> allModifiedComponents,
            IReadOnlyList<GameObject> allAppliedSourceVariants)
        {
            bool success = true;
            foreach (var (comp, paths) in allModifiedComponents)
            {
                if (comp == null) continue;
                using var so = new SerializedObject(comp);
                foreach (var prop in ReferenceRemapper.ObjectReferences(so, paths))
                {
                    var value = prop.objectReferenceValue;
                    if (value == null) continue;
                    foreach (var source in allAppliedSourceVariants)
                    {
                        if (!ReferenceRemapper.IsInsideSourceVariant(value, source)) continue;
                        ReportSourceReference(comp, prop.propertyPath, source);
                        success = false;
                        break;
                    }
                }
            }
            return success;
        }

        private static void ReportSourceReference(Component comp, string path, GameObject source)
        {
            VariantMixinErrorReport.Error($"「{comp.name}」の {comp.GetType().Name}.{path} に" +
                $"適用元「{source.name}」への参照が残っています。", comp);
        }
    }
}
