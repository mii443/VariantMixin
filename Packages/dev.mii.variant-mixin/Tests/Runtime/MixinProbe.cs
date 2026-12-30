using UnityEngine;

namespace VariantMixin.Tests
{
    public sealed class MixinProbe : MonoBehaviour
    {
        public Object link;
        public Object other;
        public int number;
        public Vector3 offset;
        public Object[] links = System.Array.Empty<Object>();
        public System.Collections.Generic.List<int> values = new();
        public Entry[] entries = System.Array.Empty<Entry>();
        [SerializeReference] public Node node;

        [System.Serializable]
        public struct Entry
        {
            public Object target;
            public int[] weights;
        }

        [System.Serializable]
        public sealed class Node
        {
            public Object link;
            [SerializeReference] public Node next;
        }
    }
}
