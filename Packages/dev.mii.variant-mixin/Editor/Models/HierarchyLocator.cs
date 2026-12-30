using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VariantMixin.Editor.Models
{
    public readonly struct PathSegment : IEquatable<PathSegment>
    {
        public readonly string Name;
        public readonly int SameNameIndex;

        public PathSegment(string name, int sameNameIndex)
        {
            Name = name;
            SameNameIndex = sameNameIndex;
        }

        public bool Equals(PathSegment other) => Name == other.Name && SameNameIndex == other.SameNameIndex;
        public override bool Equals(object obj) => obj is PathSegment other && Equals(other);
        public override int GetHashCode() => (Name, SameNameIndex).GetHashCode();
        public override string ToString() => $"{Name}[{SameNameIndex}]";
    }

    public readonly struct NodeLocator : IEquatable<NodeLocator>
    {
        public readonly PathSegment[] Segments;

        public NodeLocator(PathSegment[] segments)
        {
            Segments = segments ?? throw new ArgumentNullException(nameof(segments));
        }

        // A default (uninitialized) locator must never resolve to the avatar root.
        public bool IsRoot => Segments != null && Segments.Length == 0;
        public string ToPathString() => Segments == null ? "<invalid>" : "/" + string.Join("/", Segments);
        public override string ToString() => ToPathString();

        public bool Equals(NodeLocator other) => Segments == other.Segments ||
            (Segments != null && other.Segments != null && Segments.SequenceEqual(other.Segments));
        public override bool Equals(object obj) => obj is NodeLocator other && Equals(other);

        public override int GetHashCode()
        {
            if (Segments == null) return 0;
            int hash = 17;
            foreach (var segment in Segments) hash = unchecked(hash * 31 + segment.GetHashCode());
            return hash;
        }
    }

    public readonly struct ComponentLocator : IEquatable<ComponentLocator>
    {
        public readonly NodeLocator Node;
        public readonly Type ComponentType;
        public readonly int SameTypeIndex;

        public ComponentLocator(NodeLocator node, Type componentType, int sameTypeIndex)
        {
            Node = node;
            ComponentType = componentType;
            SameTypeIndex = sameTypeIndex;
        }

        public bool Equals(ComponentLocator other) => Node.Equals(other.Node) &&
            ComponentType == other.ComponentType && SameTypeIndex == other.SameTypeIndex;
        public override bool Equals(object obj) => obj is ComponentLocator other && Equals(other);
        public override int GetHashCode() => (Node, ComponentType, SameTypeIndex).GetHashCode();
        public override string ToString() => $"{Node} ({ComponentType?.FullName}[{SameTypeIndex}])";
    }

    public static class HierarchyLocator
    {
        public static NodeLocator BuildNodeLocator(GameObject baseRoot, GameObject baseGo)
        {
            if (baseRoot == null) throw new ArgumentNullException(nameof(baseRoot));
            if (baseGo == null) throw new ArgumentNullException(nameof(baseGo));

            var segments = new Stack<PathSegment>();
            var root = baseRoot.transform;
            for (var current = baseGo.transform; current != root; current = current.parent)
            {
                var parent = current.parent;
                if (parent == null)
                    throw new ArgumentException("Object is outside the base hierarchy.", nameof(baseGo));

                var name = current.name;
                int index = 0;
                int siblingIndex = current.GetSiblingIndex();
                for (int i = 0; i < siblingIndex; i++)
                {
                    if (parent.GetChild(i).name == name) index++;
                }
                segments.Push(new PathSegment(name, index));
            }
            return new NodeLocator(segments.ToArray());
        }

        public static ComponentLocator BuildComponentLocator(GameObject baseRoot, GameObject baseGo, Component baseComp)
        {
            if (baseComp == null) throw new ArgumentNullException(nameof(baseComp));
            var node = BuildNodeLocator(baseRoot, baseGo);
            var componentType = baseComp.GetType();
            int index = 0;
            foreach (var c in baseGo.GetComponents<Component>())
            {
                if (c != null && c.GetType() == componentType)
                {
                    if (c == baseComp) return new ComponentLocator(node, componentType, index);
                    index++;
                }
            }
            throw new ArgumentException("Component does not belong to the base object.", nameof(baseComp));
        }

        public static GameObject ResolveNode(GameObject targetRoot, NodeLocator locator)
        {
            if (targetRoot == null || locator.Segments == null) return null;
            var current = targetRoot.transform;
            foreach (var segment in locator.Segments)
            {
                Transform match = null;
                int index = 0;
                for (int i = 0; i < current.childCount; i++)
                {
                    var child = current.GetChild(i);
                    if (child.name == segment.Name && index++ == segment.SameNameIndex)
                    {
                        match = child;
                        break;
                    }
                }
                if (match == null) return null;
                current = match;
            }
            return current.gameObject;
        }

        public static Component ResolveComponent(GameObject targetRoot, ComponentLocator locator)
        {
            var node = ResolveNode(targetRoot, locator.Node);
            if (node == null) return null;
            int index = 0;
            foreach (var c in node.GetComponents<Component>())
            {
                if (c != null && c.GetType() == locator.ComponentType && index++ == locator.SameTypeIndex)
                    return c;
            }
            return null;
        }
    }
}
