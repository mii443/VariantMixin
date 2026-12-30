using UnityEngine;
using VRC.SDKBase;

namespace VariantMixin.Runtime
{
    public enum ConflictPolicy
    {
        KeepTarget,
        PreferSource,
        Error
    }

    public enum MissingReferencePolicy
    {
        ClearAndWarn,
        BuildError
    }

    [AddComponentMenu("Variant Mixin/Variant Mixin Applier")]
    [DisallowMultipleComponent]
    public class VariantMixinComponent : MonoBehaviour, IEditorOnly
    {
        [Header("差分の取得元")]
        [Tooltip("適用する変更を含む Prefab Variant を指定します。")]
        public GameObject sourceVariant;

        [Tooltip("差分の基準となる、適用元と適用先に共通の Prefab を指定します。")]
        public GameObject basePrefab;

        [Header("適用設定")]
        [Tooltip("適用元で追加された GameObject を子階層ごと適用します。")]
        public bool applyAddedGameObjects = true;

        [Tooltip("適用元で既存の GameObject に追加されたコンポーネントを適用します。")]
        public bool applyAddedComponents = true;

        [Tooltip("参照先が見つからない場合に、参照を解除して警告するか、ビルドエラーにするかを選びます。")]
        public MissingReferencePolicy missingReferencePolicy = MissingReferencePolicy.ClearAndWarn;

        [Tooltip("値が小さい順に適用します。同じ値の場合は Hierarchy の上から順に適用します。")]
        public int priority = 0;

        [Header("プロパティの変更")]
        [Tooltip("既存のオブジェクトに対するプロパティの変更も適用します。")]
        public bool applyPropertyModifications = false;

        [Tooltip("同じプロパティの変更が競合した場合に、適用先を維持するか、適用元を優先するか、エラーにするかを選びます。")]
        public ConflictPolicy propertyConflictPolicy = ConflictPolicy.KeepTarget;

        [Tooltip("プロパティの変更を適用する際に、Avatar Descriptor の変更も含めます。")]
        public bool includeAvatarDescriptorModifications = false;
    }
}
