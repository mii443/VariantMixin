using UnityEditor;
using UnityEngine;

namespace VariantMixin.Editor.Pipeline
{
    internal static class Sanitizer
    {
        public static bool Sanitize(MixinApplyState state)
        {
            foreach (var comp in state.DestroyStandaloneComponents)
            {
                if (comp == null || comp is Transform) continue;
                Object.DestroyImmediate(comp);
                if (comp != null)
                {
                    VariantMixinErrorReport.Error($"「{comp.name}」の除外対象 {comp.GetType().Name} が" +
                        "破棄後も残っています。RequireComponent などの依存関係を確認してください。", comp);
                    return false;
                }
            }
            foreach (var go in state.DestroySubtreeRoots)
                if (go != null) Object.DestroyImmediate(go);

            foreach (var go in state.ClonedGameObjects)
                if (go != null) GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
            return true;
        }
    }
}
