using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VariantMixin.Runtime;

namespace VariantMixin.Editor
{
    internal static class VariantMixinMenu
    {
        private const string MenuPath = "Assets/Create/Variant Mixin/Create Mixin Prefab from Variant";

        [MenuItem(MenuPath, true)]
        private static bool ValidateSelection() =>
            Selection.objects.Length == 1 && IsVariantRoot(Selection.activeObject as GameObject);

        private static bool IsVariantRoot(GameObject asset) =>
            asset != null && EditorUtility.IsPersistent(asset) && asset.transform.parent == null &&
            AssetDatabase.IsMainAsset(asset) && PrefabUtility.GetPrefabAssetType(asset) == PrefabAssetType.Variant;

        [MenuItem(MenuPath, false, 80)]
        private static void CreateFromSelection()
        {
            var prefab = CreateMixinPrefabFromVariant(Selection.activeObject as GameObject);
            if (prefab != null) Selection.activeObject = prefab;
        }

        internal static GameObject CreateMixinPrefabFromVariant(GameObject variantAsset)
        {
            if (!IsVariantRoot(variantAsset)) return null;

            string path = AssetDatabase.GetAssetPath(variantAsset);
            string output = AssetDatabase.GenerateUniqueAssetPath(
                Path.ChangeExtension(path, null) + "_Mixin.prefab");
            var scene = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = new GameObject(Path.GetFileNameWithoutExtension(output));
                SceneManager.MoveGameObjectToScene(root, scene);
                root.AddComponent<VariantMixinComponent>().sourceVariant = variantAsset;
                return PrefabUtility.SaveAsPrefabAsset(root, output);
            }
            finally
            {
                if (root != null) Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
