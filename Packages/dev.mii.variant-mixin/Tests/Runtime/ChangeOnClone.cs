using UnityEngine;

namespace VariantMixin.Tests
{
    [ExecuteAlways]
    public sealed class ChangeOnClone : MonoBehaviour
    {
        public static Transform EnabledFor;

        private void OnEnable()
        {
            if (EnabledFor != null && transform.IsChildOf(EnabledFor))
                new GameObject("Unexpected").transform.SetParent(transform, false);
        }
    }
}
