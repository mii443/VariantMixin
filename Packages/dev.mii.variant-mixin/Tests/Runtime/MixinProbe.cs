using UnityEngine;

namespace VariantMixin.Tests
{
    public sealed class MixinProbe : MonoBehaviour
    {
        public Object link;
        public Object other;
        [SerializeReference] public Node node;

        [System.Serializable]
        public sealed class Node
        {
            public Object link;
            [SerializeReference] public Node next;
        }
    }
}
