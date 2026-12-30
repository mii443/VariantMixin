using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VariantMixin.Editor.Pipeline
{
    internal enum SourceValidationError
    {
        None,
        MissingSource,
        InvalidSourceRoot,
        NotVariant,
        InvalidBaseRoot,
        BaseNotAncestor,
        InheritanceCycle,
        MissingBase,
        SameAsSource,
        MissingBaseAssetPath,
        RootMismatch
    }

    internal sealed class SourceValidationResult
    {
        public SourceValidationError Error { get; }
        public bool IsValid => Error == SourceValidationError.None;
        public string Message { get; }
        public GameObject ResolvedBase { get; }
        public string BaseAssetPath { get; }

        internal SourceValidationResult(SourceValidationError error, string message,
            GameObject resolvedBase = null, string baseAssetPath = null)
        {
            Error = error;
            Message = message;
            ResolvedBase = resolvedBase;
            BaseAssetPath = baseAssetPath;
        }
    }

    internal static class SourceValidator
    {
        public static SourceValidationResult Validate(GameObject sourceVariant, GameObject basePrefab)
        {
            if (sourceVariant == null)
                return new SourceValidationResult(SourceValidationError.MissingSource,
                    "適用元の Prefab Variant を指定してください。");
            if (!IsAssetRoot(sourceVariant))
                return new SourceValidationResult(SourceValidationError.InvalidSourceRoot,
                    "適用元には Project 内の Prefab Variant のルートを指定してください。");
            if (PrefabUtility.GetPrefabAssetType(sourceVariant) != PrefabAssetType.Variant)
                return new SourceValidationResult(SourceValidationError.NotVariant,
                    "適用元は Prefab Variant である必要があります。");

            var resolvedBase = PrefabUtility.GetCorrespondingObjectFromSource(sourceVariant);
            if (basePrefab != null)
            {
                if (!IsAssetRoot(basePrefab))
                    return new SourceValidationResult(SourceValidationError.InvalidBaseRoot,
                        "Base には Project 内の Prefab のルートを指定してください。");
                if (basePrefab == sourceVariant)
                    return SameAsSource();

                var visited = new HashSet<GameObject> { sourceVariant };
                while (resolvedBase != null && resolvedBase != basePrefab)
                {
                    if (!visited.Add(resolvedBase))
                        return new SourceValidationResult(SourceValidationError.InheritanceCycle,
                            "Prefab Variant の継承関係が循環しています。");
                    resolvedBase = PrefabUtility.GetCorrespondingObjectFromSource(resolvedBase);
                }
                if (resolvedBase == null)
                    return new SourceValidationResult(SourceValidationError.BaseNotAncestor,
                        $"「{basePrefab.name}」は「{sourceVariant.name}」の継承元ではありません。");
            }

            if (resolvedBase == null)
                return new SourceValidationResult(SourceValidationError.MissingBase,
                    "適用元の直接の継承元を取得できません。");
            if (resolvedBase == sourceVariant)
                return SameAsSource();

            string path = AssetDatabase.GetAssetPath(resolvedBase);
            if (string.IsNullOrEmpty(path))
                return new SourceValidationResult(SourceValidationError.MissingBaseAssetPath,
                    "Base のアセットパスを取得できません。", resolvedBase);
            if (PrefabUtility.GetCorrespondingObjectFromSourceAtPath(sourceVariant, path) != resolvedBase)
                return new SourceValidationResult(SourceValidationError.RootMismatch,
                    "適用元のルートが Base のルートに対応していません。", resolvedBase, path);

            return new SourceValidationResult(SourceValidationError.None, string.Empty, resolvedBase, path);
        }

        private static bool IsAssetRoot(GameObject go) =>
            EditorUtility.IsPersistent(go) && go.transform.parent == null;

        private static SourceValidationResult SameAsSource() =>
            new SourceValidationResult(SourceValidationError.SameAsSource,
                "適用元と同じ Prefab Variant は Base に指定できません。");
    }
}
