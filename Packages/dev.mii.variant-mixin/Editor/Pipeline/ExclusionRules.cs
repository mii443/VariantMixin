using System;
using System.Collections.Generic;
using UnityEngine;
using VariantMixin.Runtime;
using VRC.Core;
using VRC.SDK3.Avatars.Components;

namespace VariantMixin.Editor.Pipeline
{
    internal static class ExclusionRules
    {
        private static readonly HashSet<string> InternalProperties = new HashSet<string>(StringComparer.Ordinal)
        {
            "m_ObjectHideFlags", "m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
            "m_GameObject", "m_Script", "m_Father", "m_Children", "m_RootOrder", "m_Component"
        };

        public static bool IsAbsoluteExcludedComponent(Component comp) =>
            comp != null && IsAbsoluteExcludedType(comp.GetType());

        public static bool IsAbsoluteExcludedType(Type type) =>
            typeof(PipelineManager).IsAssignableFrom(type) || typeof(VariantMixinComponent).IsAssignableFrom(type);

        public static bool IsExcludedAddedComponent(Component comp) =>
            comp != null && IsExcludedAddedType(comp.GetType());

        public static bool IsExcludedAddedType(Type type) =>
            IsAbsoluteExcludedType(type) || typeof(VRCAvatarDescriptor).IsAssignableFrom(type);

        public static bool IsExcludedInSubtree(Component comp) => IsExcludedAddedComponent(comp);

        public static bool IsInternalSerializedProperty(string propertyPath)
        {
            if (string.IsNullOrEmpty(propertyPath)) return false;
            int dot = propertyPath.IndexOf('.');
            return InternalProperties.Contains(dot < 0 ? propertyPath : propertyPath.Substring(0, dot));
        }
    }
}
