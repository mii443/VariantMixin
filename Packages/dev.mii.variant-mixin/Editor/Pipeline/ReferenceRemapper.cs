using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VariantMixin.Runtime;
using Object = UnityEngine.Object;

namespace VariantMixin.Editor.Pipeline
{
    internal static class ReferenceRemapper
    {
        public static bool Remap(MixinApplyState state, GameObject sourceVariant, MissingReferencePolicy policy)
        {
            bool success = true;
            foreach (var comp in state.RemappingTargets)
            {
                if (comp == null) continue;
                using var so = new SerializedObject(comp);
                bool changed = false;
                foreach (var prop in ObjectReferences(so, state.PathsFor(comp)))
                {
                    var value = prop.objectReferenceValue;
                    if (value == null)
                    {
                        if (prop.objectReferenceInstanceIDValue != 0)
                            state.PreExistingMissingReferences.Add((comp, prop.propertyPath));
                        continue;
                    }

                    bool excluded = state.PendingDestroy.Contains(value);
                    if (!excluded)
                    {
                        if (!IsInsideSourceVariant(value, sourceVariant)) continue;
                        if (state.SourceToTargetMap.TryGetValue(value, out var target) && target != null)
                        {
                            prop.objectReferenceValue = target;
                            changed = true;
                            continue;
                        }
                    }

                    string reason = excluded ? "除外対象" : "移植先が見つからないオブジェクト";
                    string message = $"「{comp.name}」の {comp.GetType().Name}.{prop.propertyPath} が" +
                                     $"{reason}「{value.name}」を参照しているため、参照を解除しました。";
                    prop.objectReferenceValue = null;
                    changed = true;
                    if (policy == MissingReferencePolicy.BuildError)
                    {
                        VariantMixinErrorReport.Error(message, comp);
                        success = false;
                    }
                    else VariantMixinErrorReport.Warning(message, comp);
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
            return success;
        }

        internal static bool IsInsideSourceVariant(Object value, GameObject sourceVariant)
        {
            var transform = value switch
            {
                GameObject go => go.transform,
                Component comp => comp.transform,
                _ => null
            };
            return transform != null && transform.IsChildOf(sourceVariant.transform);
        }

        // The iterator is shared by remapping and both validation passes. Consume each
        // property before advancing. Managed reference IDs are local to the host object.
        internal static IEnumerable<SerializedProperty> ObjectReferences(SerializedObject so, string[] paths = null)
        {
            var visitedRefIds = new HashSet<long>();
            using var prop = so.GetIterator();
            bool enterChildren = true;
            while (prop.Next(enterChildren))
            {
                enterChildren = true;
                if (ExclusionRules.IsInternalSerializedProperty(prop.propertyPath))
                {
                    enterChildren = false;
                    continue;
                }
                if (prop.propertyType == SerializedPropertyType.ManagedReference)
                {
                    long id = prop.managedReferenceId;
                    if (id < 0 || !visitedRefIds.Add(id)) enterChildren = false;
                    continue;
                }
                if (prop.propertyType == SerializedPropertyType.ObjectReference)
                {
                    enterChildren = false;
                    if (paths == null || IsCopied(prop.propertyPath, paths)) yield return prop;
                }
            }
        }

        private static bool IsCopied(string path, string[] paths)
        {
            foreach (var root in paths)
                if (path == root || path.StartsWith(root + ".", System.StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
