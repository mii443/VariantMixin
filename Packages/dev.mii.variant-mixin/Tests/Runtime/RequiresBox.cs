using UnityEngine;

namespace VariantMixin.Tests
{
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RequiresBox : MonoBehaviour
    {
        public BoxCollider box;
    }
}
